using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using DXVision;
using TABMP.Game;

namespace TABMP.MP;

/// <summary>
/// Multi-colony co-op (branch "multicolony", doc 26), stage 1: spawning only. With --colonies 2 a new map gets:
/// <list type="bullet">
/// <item>no zombies and no extras: the zombie layer is emptied, and doom villages, giants, mutants and ravens are set to 0
/// while the map is made (restored afterwards);</item>
/// <item>two command centers with their starting units, placed symmetrically about the map's centre along the screen's
/// horizontal (left and right), so both are equally far from the map's edges.</item>
/// </list>
/// The game makes the map as usual (one colony in the middle); this moves that colony to the first spot and copies the
/// command center and its starting units (from their templates) to the second. Map making is host-only, so this can't
/// desync. Who controls what, and the resource pools, are later stages.
/// </summary>
public static class MultiColony
{
	private static readonly BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	/// <summary>How far the colonies sit from the centre, as a share of the map's half-width along the screen's horizontal.</summary>
	public const double SpreadShare = 0.45;

	/// <summary>Extra free cells wanted around a command center (its starting units stand within this margin).</summary>
	private const int Margin = 4;

	public static bool On(Config cfg)
	{
		return cfg != null && cfg.Colonies >= 2;
	}

	/// <summary>Before the map is made: no doom villages, giants, mutants or ravens. Returns the undo.</summary>
	public static Action BeforeGenerate(object p, Config cfg)
	{
		if (!On(cfg))
		{
			return null;
		}
		if (cfg.ColonyExtras)
		{
			// mc13: the game makes its doom villages, giants, mutants and ravens (scaled on larger maps as with one colony);
			// AfterGenerate moves the ones too near a colony.
			return ZombieScale.BeforeGenerate(p, cfg);
		}
		object theme = Theme(p);
		if (theme == null)
		{
			Log.Warn("Multi-colony: the map theme wasn't found - extras left as they are");
			return null;
		}
		try
		{
			Type type = theme.GetType();
			PropertyInfo villages = type.GetProperty("NumDoomVillages", Inst);
			PropertyInfo ravens = type.GetProperty("NumRavens", Inst);
			PropertyInfo giants = type.GetProperty("NumInfectedGiants", Inst);
			PropertyInfo mutants = type.GetProperty("NumInfectedMutants", Inst);
			object v0 = villages.GetValue(theme);
			object r0 = ravens.GetValue(theme);
			object g0 = giants.GetValue(theme);
			object m0 = mutants.GetValue(theme);
			villages.SetValue(theme, new DXRange<int>(0, 0));
			ravens.SetValue(theme, new DXRange<int>(0, 0));
			giants.SetValue(theme, 0);
			mutants.SetValue(theme, 0);
			Log.Info("Multi-colony: no doom villages, giants, mutants or ravens on this map");
			return delegate
			{
				villages.SetValue(theme, v0);
				ravens.SetValue(theme, r0);
				giants.SetValue(theme, g0);
				mutants.SetValue(theme, m0);
			};
		}
		catch (Exception e)
		{
			Log.Error("Multi-colony: turning the extras off failed", e);
			return null;
		}
	}

	/// <summary>After the map is made, before it is painted: empties the zombie layer and places the colonies.</summary>
	public static void AfterGenerate(object level, object p, int seed, Config cfg)
	{
		if (!On(cfg))
		{
			return;
		}
		try
		{
			object drawer = Prop(Prop(level, "Extension"), "MapDrawer");
			IList extras = Prop(drawer, "ExtraEntities") as IList;
			Array zombies = CellsOf(Prop(drawer, "LayerZombies"));
			Array terrain = CellsOf(Prop(drawer, "LayerTerrain"));
			Array objects = CellsOf(Prop(drawer, "LayerObjects"));
			if (extras == null || zombies == null || terrain == null || objects == null)
			{
				Log.Warn("Multi-colony: the map's layers weren't found - left as the game made it");
				return;
			}
			// 1. The zombie layer is reshaped once the colonies are placed (mc8, PlaceZombies); placed zombie entities go.
			int nCells = zombies.GetLength(0);
			int cleared = 0;
			int removedZombies = 0;
			for (int num = extras.Count - 1; num >= 0; num--)
			{
				if (extras[num] is DXEntity dXEntity && IsZombie(dXEntity) && !(cfg.ColonyExtras && ExtraKind(dXEntity) != null))
				{
					extras.RemoveAt(num);
					removedZombies++;
				}
			}
			if (removedZombies > 0)
			{
				Log.Info($"Multi-colony: {removedZombies} placed zombies removed");
			}
			// 2. The game's colony: the command center and its starting units (the units near it).
			DXEntity cc = extras.OfType<DXEntity>().FirstOrDefault((DXEntity e) => e.GetType().Name == "CommandCenter");
			if (cc == null)
			{
				Log.Warn("Multi-colony: no command center on the map - nothing placed");
				return;
			}
			Point ccCell = cc.Cell;
			List<DXEntity> units = extras.OfType<DXEntity>().Where((DXEntity e) => e != cc && IsStartingUnit(e) && Dist(e.Cell, ccCell) <= 10.0).ToList();
			Log.Info($"Multi-colony: the game's colony at ({ccCell.X}, {ccCell.Y}): command center {cc.CellSize.Width}x{cc.CellSize.Height}, starting units: " + string.Join(", ", from u in units
				group u by u.GetType().Name into g
				select g.Key + " x" + g.Count()));
			// 3. The spots: symmetric about the playable area's centre along the screen's horizontal, which is the cell
			// direction (1, -1) (the playable area is the diamond |dx| + |dy| <= half-width in cells).
			int playable = (int)Math.Round((double)nCells * Convert.ToDouble(Prop(level, "FactorPlayableArea") ?? 1.0));
			Point centre = new Point(nCells / 2, nCells / 2);
			int t = (int)Math.Round((double)playable / 2.0 * SpreadShare / 2.0);
			Point[] wanted = new Point[2]
			{
				new Point(centre.X - t, centre.Y + t),
				new Point(centre.X + t, centre.Y - t)
			};
			int w = cc.CellSize.Width;
			int h = cc.CellSize.Height;
			// mc5 (user: no need for perfect symmetry or placement, just not right against trees, water or mountains):
			// each colony is searched on its own near its wanted spot; colony 2 keeps MinApart cells from colony 1. Tiers:
			// open ground with buildable room all round; then trees allowed (cleared); then only the colony itself buildable.
			int half = playable / 2;
			int bw = w + 2 * Margin;
			int bh = h + 2 * Margin;
			_buildable = BuildableRect(level);
			_room = new Size(w + 2 * DefenseRoom, h + 2 * DefenseRoom);
			int minApart = Math.Max(40, playable / 5);
			Point[] spots = new Point[2];
			List<Rectangle> claimed = new List<Rectangle>();
			for (int i = 0; i < 2; i++)
			{
				Point? point = null;
				int tier = 0;
				for (; tier < 3; tier++)
				{
					point = FindSpot(wanted[i], bw, bh, centre, half, terrain, objects, extras, cc, units, nCells, claimed, (i == 0) ? null : new Point?(spots[0]), minApart, tier >= 1, tier < 2);
					if (point.HasValue)
					{
						break;
					}
				}
				if (!point.HasValue)
				{
					Log.Warn($"Multi-colony: no spot for colony {i + 1} near ({wanted[i].X}, {wanted[i].Y}) - placed there anyway");
					point = wanted[i];
					tier = 3;
				}
				spots[i] = point.Value;
				claimed.Add(new Rectangle(spots[i].X - bw / 2, spots[i].Y - bh / 2, bw, bh));
				int num3 = ClearTrees(new Point[1] { spots[i] }, bw, bh, objects);
				Log.Info($"Multi-colony: colony {i + 1} at ({spots[i].X}, {spots[i].Y}), {Dist(spots[i], wanted[i]):0} cells from its wanted spot ({wanted[i].X}, {wanted[i].Y}); " + new string[4] { "open ground with room to build", "trees cleared", "little room to build", "no free spot found" }[tier] + ((num3 > 0) ? $" ({num3} tree cells cleared)" : ""));
			}
			// mc6: even starts (--even-starts): the same guarantees around every colony (EvenStart).
			if (cfg.EvenStarts)
			{
				// 0.20.2 (issue #2): the forest, stone and iron blobs keep off the map's pickups, wrecks, ruins and oil
				// pools and the cell around them (they used to grow over them: a crate under a tree)
				_keepFree = MapTidy.AroundExtras(extras, 1);
				Random random = new Random(seed * 13 + 5);
				try
				{
					for (int i = 0; i < 2; i++)
					{
						EvenStart(i + 1, spots[i], terrain, objects, centre, half, random);
					}
				}
				finally
				{
					_keepFree = null;
				}
			}
			// mc13: the doom villages away from the colonies (before the zombies, which avoid their buildings).
			List<(Point c, int r)> villages = new List<(Point, int)>();
			if (cfg.ColonyExtras)
			{
				villages = PlaceVillages(extras, terrain, objects, spots, w, h, centre, half, nCells, new Random(seed * 19 + 3));
			}
			// mc8: zombies for several colonies.
			PlaceZombies(zombies, terrain, objects, spots, ccCell, centre, half, p, theme0: Theme(p), seed, cfg);
			if (cfg.ColonyExtras)
			{
				PlaceRoamers(extras, zombies, terrain, objects, spots, ccCell, villages, centre, half, w, h, new Random(seed * 23 + 9));
			}
			// 4. Colony 1 = the game's colony, moved. Colony 2 = copies from the templates.
			Point offset1 = new Point(spots[0].X - ccCell.X, spots[0].Y - ccCell.Y);
			cc.Cell = spots[0];
			foreach (DXEntity item in units)
			{
				item.Cell = new Point(item.CellX + offset1.X, item.CellY + offset1.Y);
			}
			DXEntity cc2 = Copy(cc);
			if (cc2 == null)
			{
				Log.Warn("Multi-colony: the command center couldn't be copied - only one colony");
				return;
			}
			cc2.Cell = spots[1];
			extras.Add(cc2);
			List<DXEntity> units2 = new List<DXEntity>();
			foreach (DXEntity item2 in units)
			{
				DXEntity dXEntity2 = Copy(item2);
				if (dXEntity2 != null)
				{
					dXEntity2.Cell = new Point(item2.CellX - spots[0].X + spots[1].X, item2.CellY - spots[0].Y + spots[1].Y);
					extras.Add(dXEntity2);
					units2.Add(dXEntity2);
				}
			}
			// mc5: both colonies' spots are cleared of generated entities after both exist (mc4's fallback put colony 2
			// on colony 1 and removed colony 1's units as "in the way").
			List<DXEntity> keep = new List<DXEntity>(units);
			keep.AddRange(units2);
			keep.Add(cc);
			keep.Add(cc2);
			ClearAround(spots[0], w, h, extras, cc, keep);
			ClearAround(spots[1], w, h, extras, cc2, keep);
			double d = Dist(spots[0], spots[1]);
			Log.Info($"Multi-colony: 2 colonies at ({spots[0].X}, {spots[0].Y}) and ({spots[1].X}, {spots[1].Y}) (wanted ({wanted[0].X}, {wanted[0].Y}) and ({wanted[1].X}, {wanted[1].Y})), {d:0} cells apart; edge distance (|dx|+|dy| from the centre vs the half-width {playable / 2}): {Diamond(spots[0], centre)} and {Diamond(spots[1], centre)}; colony 2 got {units2.Count} of {units.Count} starting units");
		}
		catch (Exception e)
		{
			Log.Error("Multi-colony: placing the colonies failed", e);
		}
	}

	/// <summary>Quiet zone shape: inside QuietCore x the radius nothing; out to the radius, a ramp like the game's cone.</summary>
	private const double QuietCore = 0.4;

	/// <summary>Half the band's width, in cells of "how much nearer one colony is than the next" (|d1 - d2| / 2).</summary>
	public const int BandHalfWidth = 6;

	/// <summary>mc11: the band reaches out to where the nearest colony is this many times the colonies' distance apart away.</summary>
	private const double BandReach = 1.0;

	/// <summary>Chance per open cell in the band of a zombie group, per unit of infected population.</summary>
	private const double BandChance = 0.28;

	/// <summary>
	/// mc8: zombies for several colonies. The game made its zombie layer around one command center at the map's middle;
	/// this reshapes it around the colonies:
	/// <list type="number">
	/// <item>Quiet zones: around every colony, groups thin out like the game's own cone (nothing within QuietCore of the
	/// radius, (d/R)^2 kept beyond), R = the theme's MinDistanceForWeakInfected, or less when the colonies are close.</item>
	/// <item>The game's own quiet zone at the middle (no colony there any more) is filled in at the normal density.</item>
	/// <item>Types by the distance to the nearest colony (the game's rule and distances; stretched with the map's width
	/// when "Zombie types: stretched"), so a colony near the edge gets weak zombies around it, and the strong and
	/// powerful ones are where every colony is far away.</item>
	/// <item>The band: where two colonies are about equally near (|d1 - d2| &lt;= 2 BandHalfWidth), outside the quiet
	/// zones, extra groups on open ground: mostly weak, with medium, strong and a few powerful ones in proportion to the
	/// infected population setting.</item>
	/// </list>
	/// </summary>
	private static void PlaceZombies(Array zombies, Array terrain, Array objects, Point[] colonies, Point oldCc, Point centre, int half, object p, object theme0, int seed, Config cfg)
	{
		try
		{
			Type enumType = zombies.GetType().GetElementType();
			object none = Enum.ToObject(enumType, 0);
			int n = zombies.GetLength(0);
			Random random = new Random(seed * 7 + 11);
			double pop = Convert.ToDouble(Prop(p, "FactorZombiePopulation") ?? 1.0);
			double area = ZombieScale.AreaFactor(p);
			int spread = Math.Max(0, Math.Min(2, cfg.ZombieSpread));
			double weakR = Convert.ToDouble(Prop(theme0, "MinDistanceForWeakInfected") ?? 34);
			double med0 = Convert.ToDouble(Prop(theme0, "MinDistanceForMediumInfected") ?? 52);
			double strong0 = Convert.ToDouble(Prop(theme0, "MinDistanceForStrongInfected") ?? 70);
			double pow0 = Convert.ToDouble(Prop(theme0, "MinDistanceForPowerfulInfected") ?? 92);
			double apart = double.MaxValue;
			for (int i = 0; i < colonies.Length; i++)
			{
				for (int j = i + 1; j < colonies.Length; j++)
				{
					apart = Math.Min(apart, Dist(colonies[i], colonies[j]));
				}
			}
			// mc44: every colony gets the game's own quiet zone (the theme's MinDistanceForWeakInfected, 34 cells). It used to
			// shrink to leave room for the band when the colonies were close: at x1 they are only 55-70 apart, so the zone
			// was 20-24 cells (empty within 15-18 instead of the game's 26), and the band, ten times the map's density,
			// began right at its edge - a first building's noise pulled zombies into the base within seconds. The zones
			// may now overlap; the band only fills what lies outside them (none on the line between close colonies).
			double quiet = (cfg.SmallQuietZones ? Math.Max(12.0, Math.Min(weakR, apart / 2.0 - (double)BandHalfWidth - 4.0)) : weakR);
			// mc9: the game's quiet zone is a cone subtracted from the zombie noise, with cells above 1 - f kept
			// (f = InfectedFactor x population): a cell keeps its zombies with about 1 - s/f, s = 1 - r^2/R^2, i.e. none
			// within sqrt(1 - f) R (about 3/4 of R).
			double f = Convert.ToDouble(Prop(theme0, "InfectedFactor") ?? 0.38) * pop;
			f = Math.Max(0.05, Math.Min(0.95, f));
			// The zombie groups per open cell on the game's map, away from its own zone: the density used to fill that zone.
			int openCells = 0;
			int zCells = 0;
			for (int x0 = 1; x0 < n - 1; x0++)
			{
				for (int y0 = 1; y0 < n - 1; y0++)
				{
					if (Dist(new Point(x0, y0), oldCc) > weakR + 4.0 && Open(terrain, objects, x0, y0))
					{
						openCells++;
						if (Convert.ToInt32(zombies.GetValue(x0, y0)) != 0)
						{
							zCells++;
						}
					}
				}
			}
			double density = ((openCells > 0) ? ((double)zCells / (double)openCells) : 0.2);
			int before = 0;
			int removed = 0;
			int thinned = 0;
			int filled = 0;
			int band = 0;
			int keptGame = 0;
			// Pass 1 (mc10): which cells have zombies. Draws in a fixed order per cell, whatever happens: the same seed and
			// options make the same map.
			List<(int x, int y, string name, double d, bool inBand, bool isBand, int r, double u)> kept = new List<(int, int, string, double, bool, bool, int, double)>();
			for (int x = 1; x < n - 1; x++)
			{
				for (int y = 1; y < n - 1; y++)
				{
					Point point = new Point(x, y);
					double d = double.MaxValue;
					double d2 = double.MaxValue;
					int dd = int.MaxValue;
					foreach (Point b in colonies)
					{
						double num = Dist(point, b);
						if (num < d)
						{
							d2 = d;
							d = num;
						}
						else if (num < d2)
						{
							d2 = num;
						}
						dd = Math.Min(dd, Diamond(point, b));
					}
					object value = zombies.GetValue(x, y);
					bool has = Convert.ToInt32(value) != 0;
					string name = (has ? value.ToString() : null);
					double k = random.NextDouble();
					double k2 = random.NextDouble();
					double kSpread = random.NextDouble();
					double u = random.NextDouble();
					int r = random.Next(30, 100);
					int count = 1 + random.Next(3);
					if (has)
					{
						before += CountOf(name);
					}
					bool game = has;
					bool isBand = false;
					// 2. The game's own quiet zone at the middle, filled in (outside the colonies' quiet zones).
					double num2 = Dist(point, oldCc);
					// mc11: zombies are only added inside the playable diamond (the grid above x1 is 512 wide)
					bool inside = Diamond(point, centre) <= half;
					if (!has && inside && num2 < weakR && Open(terrain, objects, x, y) && k2 < density * Math.Min(1.0, (1.0 - num2 * num2 / (weakR * weakR)) / f))
					{
						has = true;
						name = "Weak" + count;
						filled++;
					}
					// 4. The band between colonies.
					// mc11: only between the colonies (d <= their distance apart), not along the whole bisector to the map's
					// edges: |d1 - d2| <= 12 widens with the distance, and at x1.5 it added ~9,000 groups.
					bool inBand = colonies.Length >= 2 && d2 - d <= (double)(2 * BandHalfWidth) && d >= quiet && d <= apart * BandReach;
					if (!has && inside && inBand && Open(terrain, objects, x, y) && k2 < BandChance * pop * cfg.BandDensity)
					{
						has = true;
						isBand = true;
						name = "Weak" + count;
						band++;
					}
					if (!has)
					{
						continue;
					}
					// 1. Quiet zones (the band starts outside them).
					if (!isBand && d < quiet && k >= 1.0 - (1.0 - d * d / (quiet * quiet)) / f)
					{
						zombies.SetValue(none, x, y);
						removed++;
						continue;
					}
					// mc10: the larger-map spread, by the diamond distance to the nearest colony (ZombieScale.Keep: near =
					// normal density within a normal map's reach of a colony and fewer beyond; even = a normal map's
					// share everywhere; vanilla = all). At x1 everything stays.
					// mc11: by the nearer of the map's centre and the nearest colony (the colonies sit off the centre, so
					// by the colony alone the far side of the map was thinned more than on a one-colony map); never at x1.
					if (area > 1.0001 && kSpread >= ZombieScale.Keep(spread, area, Math.Min(dd, Diamond(point, centre))))
					{
						zombies.SetValue(none, x, y);
						thinned++;
						continue;
					}
					if (game)
					{
						keptGame += CountOf(name);
					}
					kept.Add((x, y, name, d, inBand, isBand, r, u));
				}
			}
			// How far the type distances stretch (as ZombieScale): by the map's width; for "near", as if the kept
			// zombies filled a normal-density map (so most strong and powerful groups don't land in the thinned outskirts).
			double stretch = 1.0;
			if (cfg.ZombieTypes == 0)
			{
				stretch = Math.Sqrt(area);
				if (spread == 0 && before > 0)
				{
					double normal = (double)before / area;
					stretch = Math.Max(1.0, Math.Min(stretch, Math.Sqrt((double)keptGame / normal)));
				}
			}
			double med = med0 * stretch;
			double strong = strong0 * stretch;
			double pow = pow0 * stretch;
			// Pass 2: the types.
			int[] byClass = new int[4];
			string[] classes = new string[4] { "Weak", "Medium", "Strong", "Powerful" };
			foreach (var c in kept)
			{
				string name = c.name;
				string cls = ClassOf(name);
				if (cls != null)
				{
					int level = ((cls == "Powerful") ? ((name == "Powerful1") ? 2 : 3) : Math.Max(1, Math.Min(3, CountOf(name))));
					string to;
					if (c.isBand)
					{
						to = BandType(c.u, pop, c.d, pow);
					}
					else
					{
						// 3. Types by the nearest colony; in the band the game's own groups follow the band's mix.
						to = ((c.d < med || c.r < 50) ? "Weak" : ((c.r >= 60 && c.d >= pow) ? "Powerful" : ((c.d >= strong) ? "Strong" : "Medium")));
						if (c.inBand && to != "Weak")
						{
							to = BandType(c.u, pop, c.d, pow);
						}
					}
					name = ((to == "Powerful") ? ((level <= 2) ? "Powerful1" : "Powerful2") : (to + level));
					byClass[Array.IndexOf(classes, to)] += CountOf(name);
				}
				zombies.SetValue(Enum.Parse(enumType, name), c.x, c.y);
			}
			string[] spreadText = new string[3] { "near (normal density within a normal map's reach of the centre or a colony, fewer beyond)", "even (a normal map's share everywhere)", "vanilla (normal density everywhere)" };
			Log.Info($"Multi-colony zombies: map area x{area:0.##}, spread {spreadText[spread]}: {thinned} groups thinned; quiet zones of {quiet:0} cells around each colony{(cfg.SmallQuietZones ? " (--small-quiet-zones)" : "")} (theme {weakR:0}, colonies {apart:0} apart; empty within {Math.Sqrt(1.0 - f) * quiet:0}, like the game's), {removed} groups removed; the game's own zone at ({oldCc.X}, {oldCc.Y}) filled with {filled} groups at the map's density ({density:0.000} groups per open cell); band ({2 * BandHalfWidth} cells wide, density x{cfg.BandDensity:0.##}) {band} groups; types by the nearest colony, " + ((cfg.ZombieTypes == 0) ? $"stretched x{stretch:0.00}" : "at the game's distances") + $" (medium {med:0}, strong {strong:0}, powerful {pow:0} cells); {before} zombies before, now weak {byClass[0]}, medium {byClass[1]}, strong {byClass[2]}, powerful {byClass[3]} ({byClass.Sum()} in all, x{(before > 0 ? (double)byClass.Sum() / before : 1.0):0.00}; a normal map of this kind ~{(double)before / area:0}; population x{pop:0.##})");
		}
		catch (Exception e)
		{
			Log.Error("Multi-colony: placing the zombies failed (the map keeps the game's zombies)", e);
		}
	}

	/// <summary>mc13: what kind of generated extra this is: "village" (a doom building), "giant", "mutant", "raven", or null.</summary>
	private static string ExtraKind(DXEntity e)
	{
		string tn = e.TemplateName ?? "";
		for (Type type = e.GetType(); type != null; type = type.BaseType)
		{
			if (type.Name == "DoomBuilding")
			{
				return "village";
			}
		}
		if (tn.IndexOf("Giant", StringComparison.OrdinalIgnoreCase) >= 0 || e.GetType().Name.IndexOf("Giant", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "giant";
		}
		if (tn.IndexOf("Mutant", StringComparison.OrdinalIgnoreCase) >= 0 || e.GetType().Name.IndexOf("Mutant", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "mutant";
		}
		if (tn.IndexOf("Raven", StringComparison.OrdinalIgnoreCase) >= 0 || e.GetType().Name.IndexOf("Raven", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "raven";
		}
		return null;
	}

	/// <summary>mc13: a village's centre may not be nearer a colony than this (the game: 16 + 1.4 x size, max-axis; here at
	/// least 25 + size straight-line, so its clearing never reaches a colony's even-start iron at 18-23).</summary>
	private static bool VillageFarEnough(Point v, int r, Point[] colonies)
	{
		foreach (Point c in colonies)
		{
			int maxAxis = Math.Max(Math.Abs(v.X - c.X), Math.Abs(v.Y - c.Y));
			if (maxAxis < (int)(16f + (float)r * 1.4f) || Dist(v, c) < (double)(25 + r))
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// mc13: the game placed its doom villages (a big doom building and smaller ones around it, on a cleared circle) at
	/// the old command center's distances. A village too near a colony is moved whole: a new centre at the game's own
	/// rules measured from every colony (and at most n/2 - 60 - size from the map's centre, as the game), at least 20 from
	/// the other villages, its circle clear of other generated things; the circle is cleared like the game does it (objects
	/// removed, water to earth) and the buildings shifted. The old site keeps its clearing. Returns every village (centre,
	/// radius).
	/// </summary>
	private static List<(Point c, int r)> PlaceVillages(IList extras, Array terrain, Array objects, Point[] colonies, int ccW, int ccH, Point centre, int half, int n, Random random)
	{
		List<DXEntity> nests = extras.OfType<DXEntity>().Where((DXEntity e) => ExtraKind(e) == "village").ToList();
		List<List<DXEntity>> groups = new List<List<DXEntity>>();
		// The villages are at least 20 apart and their buildings within their size (5..12) of the centre: link within 9.
		foreach (DXEntity nest in nests)
		{
			List<List<DXEntity>> near = groups.Where((List<DXEntity> g) => g.Any((DXEntity o) => Dist(o.Cell, nest.Cell) <= 9.0)).ToList();
			List<DXEntity> joined = new List<DXEntity> { nest };
			foreach (List<DXEntity> g2 in near)
			{
				joined.AddRange(g2);
				groups.Remove(g2);
			}
			groups.Add(joined);
		}
		List<(Point c, int r)> result = new List<(Point, int)>();
		List<(Point c, int r, List<DXEntity> g)> villages = new List<(Point, int, List<DXEntity>)>();
		foreach (List<DXEntity> g3 in groups)
		{
			// the centre: the biggest building (the game puts it at the centre first)
			DXEntity main = g3.OrderByDescending((DXEntity e) => e.CellSize.Width * e.CellSize.Height).First();
			int r = Math.Max(5, (int)Math.Ceiling(g3.Max((DXEntity e) => Dist(e.Cell, main.Cell))) + 1);
			villages.Add((main.Cell, r, g3));
		}
		int moved = 0;
		int failed = 0;
		List<string> notes = new List<string>();
		for (int i = 0; i < villages.Count; i++)
		{
			var v = villages[i];
			if (VillageFarEnough(v.c, v.r, colonies))
			{
				result.Add((v.c, v.r));
				continue;
			}
			HashSet<DXEntity> own = new HashSet<DXEntity>(v.g);
			Point? found = null;
			for (int tries = 0; tries < 20000 && !found.HasValue; tries++)
			{
				Point q = new Point(random.Next(v.r + 2, n - v.r - 2), random.Next(v.r + 2, n - v.r - 2));
				if (Diamond(q, centre) > half - EdgeMargin - v.r || Math.Max(Math.Abs(q.X - centre.X), Math.Abs(q.Y - centre.Y)) > n / 2 - 60 - v.r && n <= 256)
				{
					continue;
				}
				if (!VillageFarEnough(q, v.r, colonies))
				{
					continue;
				}
				if (result.Any(((Point c, int r) o) => Dist(o.c, q) < 20.0) || villages.Where((_, j) => j > i).Any(o => Dist(o.c, q) < 20.0))
				{
					continue;
				}
				bool clear = true;
				foreach (object extra in extras)
				{
					if (extra is DXEntity e && !own.Contains(e) && e.GetType().Name != "UnitGenerator" && Dist(e.Cell, q) <= (double)(v.r + 3))
					{
						clear = false;
						break;
					}
				}
				if (clear)
				{
					found = q;
				}
			}
			if (!found.HasValue)
			{
				failed++;
				result.Add((v.c, v.r));
				notes.Add($"({v.c.X}, {v.c.Y}) r {v.r}: no spot, left");
				continue;
			}
			Point to = found.Value;
			object earth = Enum.ToObject(terrain.GetType().GetElementType(), 0);
			object noObject = Enum.ToObject(objects.GetType().GetElementType(), 0);
			for (int x = to.X - v.r; x <= to.X + v.r; x++)
			{
				for (int y = to.Y - v.r; y <= to.Y + v.r; y++)
				{
					if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1 || Dist(new Point(x, y), to) > (double)v.r)
					{
						continue;
					}
					string t = terrain.GetValue(x, y).ToString();
					if (t != "Earth" && t != "Grass")
					{
						terrain.SetValue(earth, x, y);
					}
					objects.SetValue(noObject, x, y);
				}
			}
			foreach (DXEntity e2 in v.g)
			{
				e2.Cell = new Point(e2.CellX - v.c.X + to.X, e2.CellY - v.c.Y + to.Y);
			}
			moved++;
			notes.Add($"({v.c.X}, {v.c.Y}) -> ({to.X}, {to.Y}) r {v.r}, {v.g.Count} buildings");
			result.Add((to, v.r));
		}
		Log.Info($"Multi-colony: {villages.Count} doom villages ({nests.Count} buildings); {moved} moved away from the colonies" + ((failed > 0) ? $", {failed} left (no spot)" : "") + ((notes.Count > 0) ? (": " + string.Join("; ", notes)) : "") + "; nearest colony now " + string.Join(", ", result.Select(((Point c, int r) x) => colonies.Min((Point c) => Dist(c, x.c)).ToString("0"))));
		return result;
	}

	/// <summary>
	/// mc13: the giants (at least 70 from the command center in the game, 40 apart), the mutants (64, 10 apart) and the
	/// ravens (the game: anywhere within n/4 of the command center).
	/// <list type="bullet">
	/// <item>A giant or mutant nearer a colony than the game allows is moved to a random open cell inside the map, at the
	/// game's distances from every colony and from the others, not in a village.</item>
	/// <item>Ravens: each keeps where it was relative to the game's command center, but around the colonies in turn
	/// (raven 1 by colony 1, raven 2 by colony 2, ...), so every colony gets its share at the game's distances.</item>
	/// </list>
	/// No zombie groups are left on the village buildings.
	/// </summary>
	private static void PlaceRoamers(IList extras, Array zombies, Array terrain, Array objects, Point[] colonies, Point oldCc, List<(Point c, int r)> villages, Point centre, int half, int ccW, int ccH, Random random)
	{
		int n = zombies.GetLength(0);
		List<Rectangle> colonyBoxes = colonies.Select((Point c) => new Rectangle(c.X - ccW / 2 - Margin, c.Y - ccH / 2 - Margin, ccW + 2 * Margin, ccH + 2 * Margin)).ToList();
		Func<Point, bool> inVillage = (Point q) => villages.Any(((Point c, int r) v) => Dist(v.c, q) <= (double)(v.r + 1));
		int[] moved = new int[3];
		int[] total = new int[3];
		string[] kinds = new string[3] { "giant", "mutant", "raven" };
		Dictionary<string, List<DXEntity>> placed = new Dictionary<string, List<DXEntity>>
		{
			{ "giant", new List<DXEntity>() },
			{ "mutant", new List<DXEntity>() }
		};
		int ravenIndex = 0;
		foreach (DXEntity e in extras.OfType<DXEntity>().ToList())
		{
			string kind = ExtraKind(e);
			if (kind == null || kind == "village")
			{
				continue;
			}
			int k = Array.IndexOf(kinds, kind);
			total[k]++;
			if (kind == "raven")
			{
				Point c = colonies[ravenIndex % colonies.Length];
				ravenIndex++;
				Point want = new Point(c.X + e.CellX - oldCc.X, c.Y + e.CellY - oldCc.Y);
				Point? spot = null;
				for (int rr = 0; rr <= 12 && !spot.HasValue; rr++)
				{
					for (int dx = -rr; dx <= rr && !spot.HasValue; dx++)
					{
						for (int dy = -rr; dy <= rr; dy++)
						{
							if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != rr)
							{
								continue;
							}
							Point q = new Point(want.X + dx, want.Y + dy);
							if (q.X > 1 && q.Y > 1 && q.X < n - 2 && q.Y < n - 2 && Diamond(q, centre) <= half - EdgeMargin && Open(terrain, objects, q.X, q.Y) && !colonyBoxes.Any((Rectangle b) => b.Contains(q)) && !inVillage(q))
							{
								spot = q;
								break;
							}
						}
					}
				}
				if (spot.HasValue && spot.Value != e.Cell)
				{
					e.Cell = spot.Value;
					moved[k]++;
				}
				continue;
			}
			double min = (kind == "giant") ? 70.0 : 64.0;
			double apartMin = (kind == "giant") ? 40.0 : 10.0;
			List<DXEntity> others = placed[kind];
			bool ok = colonies.All((Point c) => Dist(c, e.Cell) >= min) && !others.Any((DXEntity o) => Math.Max(Math.Abs(o.CellX - e.CellX), Math.Abs(o.CellY - e.CellY)) <= apartMin);
			if (!ok)
			{
				for (int tries = 0; tries < 20000; tries++)
				{
					Point q = new Point(random.Next(2, n - 2), random.Next(2, n - 2));
					if (Diamond(q, centre) > half - EdgeMargin || !Open(terrain, objects, q.X, q.Y) || inVillage(q))
					{
						continue;
					}
					if (colonies.Any((Point c) => Dist(c, q) < min) || others.Any((DXEntity o) => Math.Max(Math.Abs(o.CellX - q.X), Math.Abs(o.CellY - q.Y)) <= apartMin))
					{
						continue;
					}
					e.Cell = q;
					moved[k]++;
					break;
				}
			}
			others.Add(e);
		}
		// No zombie groups on the village buildings (the game keeps its zombie noise off them).
		object none = Enum.ToObject(zombies.GetType().GetElementType(), 0);
		int cleared = 0;
		foreach (DXEntity nest in extras.OfType<DXEntity>().Where((DXEntity e) => ExtraKind(e) == "village"))
		{
			Rectangle a = nest.CellArea;
			if (a.Width <= 0)
			{
				a = new Rectangle(nest.CellX, nest.CellY, 1, 1);
			}
			for (int x = a.Left - 1; x <= a.Right; x++)
			{
				for (int y = a.Top - 1; y <= a.Bottom; y++)
				{
					if (x >= 0 && y >= 0 && x < n && y < n && Convert.ToInt32(zombies.GetValue(x, y)) != 0)
					{
						zombies.SetValue(none, x, y);
						cleared++;
					}
				}
			}
		}
		string Dists(string kind) => string.Join(", ", extras.OfType<DXEntity>().Where((DXEntity e) => ExtraKind(e) == kind).Select((DXEntity e) => colonies.Min((Point c) => Dist(c, e.Cell)).ToString("0")));
		Log.Info($"Multi-colony: giants {total[0]} ({moved[0]} moved; nearest colony {Dists("giant")}), mutants {total[1]} ({moved[1]} moved; {Dists("mutant")}), ravens {total[2]} ({moved[2]} placed around the colonies in turn); {cleared} zombie groups cleared off village buildings");
	}

	/// <summary>
	/// The band's mix: mostly weak; medium 10 %, strong 3 % and (far enough out for the theme) powerful 1 % at population
	/// x1, in proportion to the population (so Brutal x1.2 has a few more, Very Easy far fewer).
	/// </summary>
	private static string BandType(double u, double pop, double d, double pow)
	{
		double num = 0.01 * pop * ((d >= pow * 0.6) ? 1.0 : 0.0);
		double num2 = 0.03 * pop;
		double num3 = 0.1 * pop;
		if (u < num)
		{
			return "Powerful";
		}
		if (u < num + num2)
		{
			return "Strong";
		}
		if (u < num + num2 + num3)
		{
			return "Medium";
		}
		return "Weak";
	}

	private static string ClassOf(string name)
	{
		if (name == null)
		{
			return null;
		}
		string[] array = new string[4] { "Weak", "Medium", "Strong", "Powerful" };
		foreach (string text in array)
		{
			if (name.StartsWith(text, StringComparison.Ordinal))
			{
				return text;
			}
		}
		return null;
	}

	private static int CountOf(string name)
	{
		if (string.IsNullOrEmpty(name) || !char.IsDigit(name[name.Length - 1]))
		{
			return 1;
		}
		return name[name.Length - 1] - 48;
	}

	private static bool Open(Array terrain, Array objects, int x, int y)
	{
		string text = terrain.GetValue(x, y)?.ToString();
		if ((text == "Earth" || text == "Grass") && objects.GetValue(x, y)?.ToString() == "None")
		{
			return true;
		}
		return false;
	}

	/// <summary>
	/// mc6, "even starts": reshapes the ground around a colony so every colony gets what the game guarantees its own
	/// central command center (Class44: at least 18 tree cells within 11 cells of the command center's area, 4 stone
	/// cells within 10 cells (5 or more away), 10 iron cells within 25 cells (18 or more away)), a little more generous:
	/// <list type="bullet">
	/// <item>a clearing: within ClearRadius every cell becomes open earth (water filled in, mountains and trees removed),
	/// with a ragged edge out to ClearRadius + 3;</item>
	/// <item>forest, stone and iron topped up with small blobs where there's too little, at the game's distances.</item>
	/// </list>
	/// Gold, oil and pickups are left as the map has them.
	/// </summary>
	private static void EvenStart(int n, Point c, Array terrain, Array objects, Point centre, int half, Random random)
	{
		Type elementType = terrain.GetType().GetElementType();
		Type elementType2 = objects.GetType().GetElementType();
		object earth = Enum.Parse(elementType, "Earth");
		object none = Enum.Parse(elementType2, "None");
		int nCells = terrain.GetLength(0);
		int water = 0;
		int removed = 0;
		for (int x = c.X - ClearRadius - 3; x <= c.X + ClearRadius + 3; x++)
		{
			for (int y = c.Y - ClearRadius - 3; y <= c.Y + ClearRadius + 3; y++)
			{
				if (x < 1 || y < 1 || x >= nCells - 1 || y >= nCells - 1)
				{
					continue;
				}
				double num = Dist(new Point(x, y), c);
				// Full clearing inside the radius; beyond it, less and less (a ragged edge).
				if (num > (double)ClearRadius && random.NextDouble() > ((double)ClearRadius + 3.0 - num) / 3.0)
				{
					continue;
				}
				string text = terrain.GetValue(x, y)?.ToString();
				if (text != "Earth" && text != "Grass")
				{
					terrain.SetValue(earth, x, y);
					water++;
				}
				string text2 = objects.GetValue(x, y)?.ToString();
				if (text2 == "Mountain" || (text2 == "Tree" && num <= (double)ClearRadius))
				{
					objects.SetValue(none, x, y);
					removed++;
				}
			}
		}
		int trees = Count(objects, c, ForestBox, "Tree");
		int stone = Count(objects, c, 10, "MineralStone");
		int iron = Count(objects, c, 25, "MineralIron");
		int addedTrees = TopUp(objects, terrain, c, "Tree", trees, MinForest, ClearRadius + 2, ForestBox - 1, 2.6, centre, half, random);
		int addedStone = TopUp(objects, terrain, c, "MineralStone", stone, MinStone, Math.Max(6, ClearRadius - 1), 10, 1.6, centre, half, random);
		int addedIron = TopUp(objects, terrain, c, "MineralIron", iron, MinIron, 18, 23, 2.1, centre, half, random);
		Log.Info($"Multi-colony: even start for colony {n}: clearing of {ClearRadius} cells ({water} water/rough cells filled, {removed} mountain/tree cells removed); forest {trees} -> {trees + addedTrees} (want {MinForest}), stone {stone} -> {stone + addedStone} (want {MinStone}), iron {iron} -> {iron + addedIron} (want {MinIron})");
	}

	public const int ClearRadius = 8;

	private const int ForestBox = 14;

	private const int MinForest = 24;

	private const int MinStone = 6;

	private const int MinIron = 12;

	/// <summary>Cells of one object type within a box of +-r around c.</summary>
	private static int Count(Array objects, Point c, int r, string what)
	{
		int num = 0;
		int length = objects.GetLength(0);
		for (int x = Math.Max(0, c.X - r); x <= Math.Min(length - 1, c.X + r); x++)
		{
			for (int y = Math.Max(0, c.Y - r); y <= Math.Min(length - 1, c.Y + r); y++)
			{
				if (objects.GetValue(x, y)?.ToString() == what)
				{
					num++;
				}
			}
		}
		return num;
	}

	/// <summary>
	/// Adds round blobs of <paramref name="what"/> (radius blobR) on open earth at distance minD..maxD from c until there
	/// are at least <paramref name="want"/> cells; each blob goes in the direction (of 12 tried, from a random start) with
	/// the most open cells. Returns the cells added.
	/// </summary>
	private static int TopUp(Array objects, Array terrain, Point c, string what, int have, int want, int minD, int maxD, double blobR, Point centre, int half, Random random)
	{
		object value = Enum.Parse(objects.GetType().GetElementType(), what);
		int num = 0;
		int length = objects.GetLength(0);
		for (int i = 0; i < 4; i++)
		{
			if (have + num >= want)
			{
				break;
			}
			double num2 = random.NextDouble() * Math.PI * 2.0;
			Point point = Point.Empty;
			int num3 = 0;
			for (int j = 0; j < 12; j++)
			{
				double num4 = num2 + (double)j * Math.PI / 6.0;
				double num5 = (double)minD + random.NextDouble() * (double)(maxD - minD);
				Point point2 = new Point(c.X + (int)Math.Round(Math.Cos(num4) * num5), c.Y + (int)Math.Round(Math.Sin(num4) * num5));
				int num6 = BlobCells(objects, terrain, point2, blobR, c, minD - 1, centre, half, null);
				if (num6 > num3)
				{
					num3 = num6;
					point = point2;
				}
			}
			if (num3 == 0)
			{
				break;
			}
			// mc7: an irregular blob grown cell by cell (mc6 stamped a disc, which looked round or square where the map
			// has few trees around it).
			num += GrowBlob(objects, terrain, point, (int)Math.Round(Math.PI * blobR * blobR * (0.8 + random.NextDouble() * 0.5)), c, minD - 1, centre, half, value, random);
		}
		return num;
	}

	/// <summary>
	/// mc7: grows an irregular patch of up to <paramref name="target"/> open-earth cells from <paramref name="start"/>: each
	/// step takes the frontier cell with the lowest score, where the score is the distance along a randomly stretched and
	/// turned ellipse plus a random amount (and patches can bud a second lobe). Returns the cells set.
	/// </summary>
	private static int GrowBlob(Array objects, Array terrain, Point start, int target, Point c, int keepOut, Point centre, int half, object value, Random random)
	{
		int length = objects.GetLength(0);
		double num = random.NextDouble() * Math.PI;
		double num2 = 1.0 + random.NextDouble() * 1.4;
		double cos = Math.Cos(num);
		double sin = Math.Sin(num);
		HashSet<Point> hashSet = new HashSet<Point>();
		Dictionary<Point, double> dictionary = new Dictionary<Point, double>();
		Point origin = start;
		// A second lobe sometimes: growth is measured from a seed that jumps once the patch is half grown.
		bool flag = random.NextDouble() < 0.5;
		Point point = new Point(start.X + (int)Math.Round(cos * (2.0 + random.NextDouble() * 2.0)), start.Y + (int)Math.Round(sin * (2.0 + random.NextDouble() * 2.0)));
		Func<Point, bool> ok = delegate(Point q)
		{
			if (q.X < 1 || q.Y < 1 || q.X >= length - 1 || q.Y >= length - 1 || Dist(q, c) < (double)keepOut || Math.Abs(q.X - centre.X) + Math.Abs(q.Y - centre.Y) > half - EdgeMargin || hashSet.Contains(q) || (_keepFree != null && _keepFree.Contains(q)))
			{
				return false;
			}
			string text = terrain.GetValue(q.X, q.Y)?.ToString();
			return (text == "Earth" || text == "Grass") && objects.GetValue(q.X, q.Y)?.ToString() == "None";
		};
		Func<Point, double> score = delegate(Point q)
		{
			double num3 = (double)(q.X - origin.X);
			double num4 = (double)(q.Y - origin.Y);
			double num5 = num3 * cos + num4 * sin;
			double num6 = (0.0 - num3) * sin + num4 * cos;
			return Math.Sqrt(num5 * num5 / (num2 * num2) + num6 * num6) + random.NextDouble() * 1.6;
		};
		if (!ok(start))
		{
			return 0;
		}
		dictionary[start] = 0.0;
		while (hashSet.Count < target && dictionary.Count > 0)
		{
			Point key = dictionary.OrderBy((KeyValuePair<Point, double> kv) => kv.Value).First().Key;
			dictionary.Remove(key);
			if (!ok(key))
			{
				continue;
			}
			hashSet.Add(key);
			if (value != null)
			{
				objects.SetValue(value, key.X, key.Y);
			}
			if (flag && hashSet.Count == target / 2)
			{
				origin = point;
			}
			Point[] array = new Point[4]
			{
				new Point(key.X + 1, key.Y),
				new Point(key.X - 1, key.Y),
				new Point(key.X, key.Y + 1),
				new Point(key.X, key.Y - 1)
			};
			foreach (Point point2 in array)
			{
				if (!dictionary.ContainsKey(point2) && ok(point2))
				{
					dictionary[point2] = score(point2);
				}
			}
		}
		return hashSet.Count;
	}

	/// <summary>The open-earth cells of a blob (not too close to the colony, inside the map); sets them to value if given.</summary>
	private static int BlobCells(Array objects, Array terrain, Point b, double r, Point c, int keepOut, Point centre, int half, object value)
	{
		int num = 0;
		int length = objects.GetLength(0);
		int num2 = (int)Math.Ceiling(r);
		for (int x = b.X - num2; x <= b.X + num2; x++)
		{
			for (int y = b.Y - num2; y <= b.Y + num2; y++)
			{
				if (x < 1 || y < 1 || x >= length - 1 || y >= length - 1 || Dist(new Point(x, y), b) > r || Dist(new Point(x, y), c) < (double)keepOut || Math.Abs(x - centre.X) + Math.Abs(y - centre.Y) > half - EdgeMargin || (_keepFree != null && _keepFree.Contains(new Point(x, y))))
				{
					continue;
				}
				string text = terrain.GetValue(x, y)?.ToString();
				if ((text == "Earth" || text == "Grass") && objects.GetValue(x, y)?.ToString() == "None")
				{
					if (value != null)
					{
						objects.SetValue(value, x, y);
					}
					num++;
				}
			}
		}
		return num;
	}

	/// <summary>0.20.2: cells the even-start blobs leave alone (the map's extras and the cell around them).</summary>
	private static HashSet<Point> _keepFree;

	/// <summary>Within the playable diamond, at least this many cells from its edge (the game's border zone is ~14).</summary>
	private const int EdgeMargin = 18;

	/// <summary>mc4: buildable cells wanted on every side of a command center (room for walls and towers).</summary>
	public const int DefenseRoom = 8;

	private static RectangleF? _buildable;

	private static Size _room;

	/// <summary>The scene rectangle in which the game lets you build (null if it couldn't be worked out).</summary>
	private static RectangleF? BuildableRect(object level)
	{
		try
		{
			object obj = Prop(level, "PlayableArea");
			if (!(obj is RectangleF rectangleF))
			{
				return null;
			}
			int nCells = Convert.ToInt32(Prop(level, "NCells"));
			float num = (float)nCells * Convert.ToSingle(Prop(level, "FactorPlayableArea") ?? 1f);
			int num2 = 12 + Convert.ToInt32(Prop(Prop(level, "Extension"), "ExtraCellsInBuildableLimit") ?? 0);
			if (num < 200f)
			{
				num2 -= 4;
			}
			else if (num < 220f)
			{
				num2 -= 3;
			}
			else if (num < 255f)
			{
				num2 -= 2;
			}
			RectangleF value = rectangleF;
			value.Inflate(-num2, -num2);
			Log.Info($"Multi-colony: buildable scene area {value.X:0.#},{value.Y:0.#} {value.Width:0.#}x{value.Height:0.#} (playable {rectangleF.Width:0.#}x{rectangleF.Height:0.#}, limit {num2})");
			return value;
		}
		catch (Exception e)
		{
			Log.Error("Multi-colony: working out the buildable area failed", e);
			return null;
		}
	}

	private static bool Buildable(int x, int y)
	{
		if (!_buildable.HasValue)
		{
			return true;
		}
		return _buildable.Value.Contains(DXWorldGrid.ScenePointFromWorldCell(x, y));
	}

	/// <summary>
	/// A mirrored pair of spots: wanted[0] + o and wanted[1] - o for the smallest offset o (spiral, up to 48 cells) where
	/// both areas are placeable. First pass: open ground only; second pass: trees allowed (returned in trees).
	/// </summary>
	private static Point[] FindPair(Point[] wanted, int bw, int bh, Point centre, int half, Array terrain, Array objects, IList extras, DXEntity cc, List<DXEntity> units, int nCells, out int trees)
	{
		List<Rectangle> taken = Taken(extras, cc, units);
		for (int pass = 0; pass < 2; pass++)
		{
			for (int r = 0; r <= 48; r++)
			{
				for (int dx = -r; dx <= r; dx++)
				{
					for (int dy = -r; dy <= r; dy++)
					{
						if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
						{
							continue;
						}
						Point a = new Point(wanted[0].X + dx, wanted[0].Y + dy);
						Point b = new Point(wanted[1].X - dx, wanted[1].Y - dy);
						// mc4: trees are allowed from the start (mc3 searched open ground first and drifted far out
						// to find it); the first pass takes spots that are at most 60 % trees.
						int ta = Placeable(a, bw, bh, centre, half, terrain, objects, taken, nCells, treesOk: true);
						if (ta < 0 || (pass == 0 && ta > bw * bh * 6 / 10))
						{
							continue;
						}
						int tb = Placeable(b, bw, bh, centre, half, terrain, objects, taken, nCells, treesOk: true);
						if (tb < 0 || (pass == 0 && tb > bw * bh * 6 / 10))
						{
							continue;
						}
						trees = ta + tb;
						return new Point[2] { a, b };
					}
				}
			}
		}
		trees = 0;
		return null;
	}

	/// <summary>mc5: the nearest placeable spot (spiral, up to 64 cells) away from the claimed areas and at least minApart
	/// cells from <paramref name="other"/>.</summary>
	private static Point? FindSpot(Point wanted, int bw, int bh, Point centre, int half, Array terrain, Array objects, IList extras, DXEntity cc, List<DXEntity> units, int nCells, List<Rectangle> claimed, Point? other, int minApart, bool treesOk, bool useRoom)
	{
		List<Rectangle> taken = Taken(extras, cc, units);
		taken.AddRange(claimed);
		for (int r = 0; r <= 64; r++)
		{
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dy = -r; dy <= r; dy++)
				{
					if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
					{
						continue;
					}
					Point point = new Point(wanted.X + dx, wanted.Y + dy);
					if ((!other.HasValue || !(Dist(point, other.Value) < (double)minApart)) && Placeable(point, bw, bh, centre, half, terrain, objects, taken, nCells, treesOk, useRoom) >= 0)
					{
						return point;
					}
				}
			}
		}
		return null;
	}

	/// <summary>The nearest single placeable spot (open ground, then with trees), or null.</summary>
	private static Point? FindFreeSpot(Point wanted, int bw, int bh, Point centre, int half, Array terrain, Array objects, IList extras, DXEntity cc, List<DXEntity> units, int nCells)
	{
		List<Rectangle> taken = Taken(extras, cc, units);
		for (int pass = 0; pass < 2; pass++)
		{
			for (int r = 0; r <= 60; r++)
			{
				for (int dx = -r; dx <= r; dx++)
				{
					for (int dy = -r; dy <= r; dy++)
					{
						if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r)
						{
							Point point = new Point(wanted.X + dx, wanted.Y + dy);
							int num = Placeable(point, bw, bh, centre, half, terrain, objects, taken, nCells, pass == 1);
							if (num >= 0)
							{
								if (num > 0)
								{
									ClearTrees(new Point[1] { point }, bw, bh, objects);
								}
								return point;
							}
						}
					}
				}
			}
		}
		return null;
	}

	/// <summary>
	/// -1 if a colony can't stand here; else the number of tree cells in its area (0 when open). The area must be inside
	/// the grid and the playable diamond (EdgeMargin from its edge), all earth or grass, with no mountain or other object
	/// (trees only when allowed) and no generated entity in it.
	/// </summary>
	private static int Placeable(Point p, int bw, int bh, Point centre, int half, Array terrain, Array objects, List<Rectangle> taken, int nCells, bool treesOk, bool useRoom = true)
	{
		Rectangle area = new Rectangle(p.X - bw / 2, p.Y - bh / 2, bw, bh);
		if (area.Left < 2 || area.Top < 2 || area.Right > nCells - 2 || area.Bottom > nCells - 2)
		{
			return -1;
		}
		int limit = half - EdgeMargin;
		Point[] array = new Point[4]
		{
			new Point(area.Left, area.Top),
			new Point(area.Right, area.Top),
			new Point(area.Left, area.Bottom),
			new Point(area.Right, area.Bottom)
		};
		foreach (Point point in array)
		{
			if (Math.Abs(point.X - centre.X) + Math.Abs(point.Y - centre.Y) > limit)
			{
				return -1;
			}
		}
		// mc4: room to build all round (the buildable area is a rectangle on screen: its corners decide).
		Size size = (useRoom ? _room : new Size(bw, bh));
		Rectangle room = new Rectangle(p.X - size.Width / 2, p.Y - size.Height / 2, size.Width, size.Height);
		if (!Buildable(room.Left, room.Top) || !Buildable(room.Right - 1, room.Top) || !Buildable(room.Left, room.Bottom - 1) || !Buildable(room.Right - 1, room.Bottom - 1))
		{
			return -1;
		}
		foreach (Rectangle item in taken)
		{
			if (item.IntersectsWith(area))
			{
				return -1;
			}
		}
		int num = 0;
		for (int x = area.Left; x < area.Right; x++)
		{
			for (int y = area.Top; y < area.Bottom; y++)
			{
				string text = terrain.GetValue(x, y)?.ToString();
				if (text != "Earth" && text != "Grass")
				{
					return -1;
				}
				string text2 = objects.GetValue(x, y)?.ToString();
				if (text2 == "None")
				{
					continue;
				}
				if (!treesOk || text2 != "Tree")
				{
					return -1;
				}
				num++;
			}
		}
		return num;
	}

	private static List<Rectangle> Taken(IList extras, DXEntity cc, List<DXEntity> units)
	{
		List<Rectangle> list = new List<Rectangle>();
		foreach (object extra in extras)
		{
			if (extra is DXEntity dXEntity && dXEntity != cc && !units.Contains(dXEntity) && !(dXEntity.GetType().Name == "UnitGenerator"))
			{
				Rectangle cellArea = dXEntity.CellArea;
				list.Add((cellArea.Width > 0) ? cellArea : new Rectangle(dXEntity.CellX, dXEntity.CellY, 1, 1));
			}
		}
		return list;
	}

	/// <summary>Removes the trees from the colonies' areas (the map is the host's own until it's saved).</summary>
	private static int ClearTrees(Point[] spots, int bw, int bh, Array objects)
	{
		int cleared = 0;
		Type elementType = objects.GetType().GetElementType();
		object value = Enum.Parse(elementType, "None");
		foreach (Point point in spots)
		{
			for (int x = point.X - bw / 2; x < point.X - bw / 2 + bw; x++)
			{
				for (int y = point.Y - bh / 2; y < point.Y - bh / 2 + bh; y++)
				{
					if (objects.GetValue(x, y)?.ToString() == "Tree")
					{
						objects.SetValue(value, x, y);
						cleared++;
					}
				}
			}
		}
		return cleared;
	}

	/// <summary>Removes generated entities (pickups, ruins, ...) that would overlap a colony.</summary>
	private static void ClearAround(Point spot, int w, int h, IList extras, DXEntity cc, List<DXEntity> units)
	{
		Rectangle rectangle = new Rectangle(spot.X - w / 2 - 2, spot.Y - h / 2 - 2, w + 4, h + 4);
		for (int num = extras.Count - 1; num >= 0; num--)
		{
			if (extras[num] is DXEntity dXEntity && dXEntity != cc && !units.Contains(dXEntity) && dXEntity.GetType().Name != "CommandCenter" && rectangle.Contains(dXEntity.Cell))
			{
				Log.Info($"Multi-colony: removed {dXEntity.GetType().Name} at ({dXEntity.CellX}, {dXEntity.CellY}) from a colony's spot");
				extras.RemoveAt(num);
			}
		}
	}

	/// <summary>A new entity from the same template (null if there is none).</summary>
	private static DXEntity Copy(DXEntity e)
	{
		object template = e.Template;
		if (template == null)
		{
			return null;
		}
		// mc2: DXEntityTemplate.CreateInstance(DXRandom random = null) - one optional parameter (mc1 looked for none).
		MethodInfo method = template.GetType().GetMethods(Inst).FirstOrDefault((MethodInfo m) => m.Name == "CreateInstance" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "DXRandom");
		return method?.Invoke(template, new object[1]) as DXEntity;
	}

	private static int _inGameLogged;

	private static double _inGameAt;

	/// <summary>
	/// mc2: once the level is running (and again 10 s later), logs every command center and starting unit actually in
	/// the game: where it is, whether it's enabled, in the scene and drawn. To see what became of the placed colonies.
	/// </summary>
	public static void InGameFrame(Config cfg)
	{
		if (!On(cfg) || _inGameLogged >= 2)
		{
			return;
		}
		try
		{
			DXGame current = DXGame.Current;
			if (current == null)
			{
				return;
			}
			double num = (double)Environment.TickCount / 1000.0;
			if (_inGameLogged == 0 && _inGameAt == 0.0)
			{
				_inGameAt = num + 3.0;
				return;
			}
			if (num < _inGameAt)
			{
				return;
			}
			_inGameLogged++;
			_inGameAt = num + 10.0;
			Type type = G.T("ZX.Entities.CommandCenter");
			Type type2 = G.T("ZX.Entities.Unit");
			List<DXEntity> list = current.EntitiesOfType(type).ToList();
			Log.Info($"Multi-colony (in game, check {_inGameLogged}): {list.Count} command center(s), {current.EntitiesOfType(type2).Count()} units, {current.EntitiesOfType(typeof(DXEntity)).Count()} entities in all");
			foreach (DXEntity item in list)
			{
				Log.Info($"  CommandCenter id {item.ID} at ({item.CellX}, {item.CellY}), position ({item.Position.X:0.0}, {item.Position.Y:0.0}), enabled {Prop(item, "Enabled") ?? "?"}, disposed {item.Disposed}, in scene {item.InScene}, scene object {((item.SceneObject == null) ? "none" : ("visible " + item.SceneObject.Visible))}");
			}
			foreach (DXEntity item2 in current.EntitiesOfType(type2).Where((DXEntity u) => IsStartingUnit(u)).Take(12))
			{
				Log.Info($"  {item2.GetType().Name} id {item2.ID} at ({item2.CellX}, {item2.CellY}), enabled {Prop(item2, "Enabled") ?? "?"}");
			}
		}
		catch (Exception e)
		{
			_inGameLogged = 2;
			Log.Error("Multi-colony: the in-game check failed", e);
		}
	}

	private static bool IsZombie(DXEntity e)
	{
		for (Type type = e.GetType(); type != null; type = type.BaseType)
		{
			if (type.Name == "Zombie")
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>A colonist unit (rangers, soldiers, ...): a ZX unit that isn't a building, a zombie or a pickup.</summary>
	private static bool IsStartingUnit(DXEntity e)
	{
		bool flag = false;
		for (Type type = e.GetType(); type != null; type = type.BaseType)
		{
			string name = type.Name;
			if (name == "Building" || name == "Zombie" || name.StartsWith("Pickable", StringComparison.Ordinal))
			{
				return false;
			}
			if (name == "HumanArmyUnit" || name == "Human" || name == "Unit")
			{
				flag = true;
			}
		}
		return flag;
	}

	private static double Dist(Point a, Point b)
	{
		return Math.Sqrt((double)((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)));
	}

	private static int Diamond(Point a, Point c)
	{
		return Math.Abs(a.X - c.X) + Math.Abs(a.Y - c.Y);
	}

	private static Array CellsOf(object layer)
	{
		return layer?.GetType().GetField("_Cells", Inst)?.GetValue(layer) as Array;
	}

	private static object Theme(object p)
	{
		object obj = Prop(p, "ThemeType");
		if (obj != null && G.M("ZX.GameSystems.ZXMapTheme::smethod_2").Invoke(null, null) is IDictionary dictionary && dictionary.Contains(obj))
		{
			return dictionary[obj];
		}
		return null;
	}

	private static object Prop(object o, string name)
	{
		if (o == null)
		{
			return null;
		}
		try
		{
			return o.GetType().GetProperty(name, Inst)?.GetValue(o);
		}
		catch
		{
			return null;
		}
	}
}
