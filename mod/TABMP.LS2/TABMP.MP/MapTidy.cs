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
/// 0.20.2 (issue #2, last comment): trees next to the map's supply wrecks, crates and oil pools.
/// <para>
/// The game's map maker puts a supply wreck (a vehicle with two crates at its corner) on a 4x4 patch of open ground,
/// but the vehicle and crates can reach past the patch into the forest, and the large trees in a forest are drawn up to
/// about twice their cell: a crate under a tree couldn't be picked up, and trees and the vehicle were drawn through
/// each other. In multi-colony games the even-start forest blobs could also grow over them (MultiColony now keeps them
/// off). After a new map is made (host only; the map goes to the other players in the save), the trees on and within
/// one cell of every crate, wreck and oil pool are removed - nothing further, so no clearing shows.
/// </para>
/// </summary>
public static class MapTidy
{
	private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	/// <summary>A new map's level, just made: clears the trees around its crates, wrecks and oil pools.</summary>
	public static void AfterGenerate(object level, Config cfg)
	{
		if (cfg != null && !cfg.MapTidy)
		{
			Log.Info("Map tidy: trees around supply wrecks, crates and oil pools left as the game made them (--no-map-tidy)");
			return;
		}
		try
		{
			object drawer = Prop(Prop(level, "Extension"), "MapDrawer");
			IList extras = Prop(drawer, "ExtraEntities") as IList;
			Array objects = CellsOf(Prop(drawer, "LayerObjects"));
			if (extras == null || objects == null)
			{
				Log.Warn("Map tidy: the map's layers weren't found - left as the game made it");
				return;
			}
			List<DXEntity> crates = extras.OfType<DXEntity>().Where((DXEntity e) => IsA(e, "PickableItem")).ToList();
			List<DXEntity> pools = extras.OfType<DXEntity>().Where((DXEntity e) => IsA(e, "OilSource")).ToList();
			// A wreck: a plain map object (not a zombie, person, building, crate or pool) touching a crate.
			List<DXEntity> wrecks = extras.OfType<DXEntity>().Where((DXEntity e) => !IsA(e, "PickableItem") && !IsA(e, "OilSource") && !IsA(e, "Zombie") && !IsA(e, "Human") && !IsA(e, "Building") && crates.Any((DXEntity c) => Inflate(e.CellArea, 1).IntersectsWith(c.CellArea))).ToList();
			object none = Enum.Parse(objects.GetType().GetElementType(), "None");
			int n = objects.GetLength(0);
			int cleared = 0;
			foreach (DXEntity item in crates.Concat(pools).Concat(wrecks))
			{
				Rectangle r = Inflate(item.CellArea, 1);
				for (int x = Math.Max(0, r.Left); x < Math.Min(n, r.Right); x++)
				{
					for (int y = Math.Max(0, r.Top); y < Math.Min(n, r.Bottom); y++)
					{
						if (objects.GetValue(x, y)?.ToString() == "Tree")
						{
							objects.SetValue(none, x, y);
							cleared++;
						}
					}
				}
			}
			string kinds = string.Join(", ", wrecks.GroupBy((DXEntity e) => e.GetType().Name).Select((IGrouping<string, DXEntity> g) => $"{g.Key} x{g.Count()}"));
			Log.Info($"Map tidy: {cleared} tree cells removed on and within 1 cell of {crates.Count} crates, {wrecks.Count} wrecks ({kinds}) and {pools.Count} oil pools");
		}
		catch (Exception e)
		{
			Log.Error("Map tidy: clearing trees around the map's extras failed - left as the game made it", e);
		}
	}

	/// <summary>The cells of the map's extras (all but zombies) and <paramref name="ring"/> cells around them.</summary>
	public static HashSet<Point> AroundExtras(IList extras, int ring)
	{
		HashSet<Point> set = new HashSet<Point>();
		if (extras == null)
		{
			return set;
		}
		foreach (DXEntity item in extras.OfType<DXEntity>())
		{
			if (IsA(item, "Zombie"))
			{
				continue;
			}
			Rectangle r = Inflate(item.CellArea, ring);
			for (int x = r.Left; x < r.Right; x++)
			{
				for (int y = r.Top; y < r.Bottom; y++)
				{
					set.Add(new Point(x, y));
				}
			}
		}
		return set;
	}

	private static Rectangle Inflate(Rectangle r, int by)
	{
		return new Rectangle(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);
	}

	private static bool IsA(object e, string name)
	{
		for (Type type = e.GetType(); type != null; type = type.BaseType)
		{
			if (type.Name == name)
			{
				return true;
			}
		}
		return false;
	}

	private static Array CellsOf(object layer)
	{
		return layer?.GetType().GetField("_Cells", Inst)?.GetValue(layer) as Array;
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
