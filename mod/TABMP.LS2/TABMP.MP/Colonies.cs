using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DXVision;
using HarmonyLib;
using TABMP.Game;
using TABMP.Sim;

namespace TABMP.MP;

/// <summary>
/// Multi-colony stage 2 (mc15, doc 26): one colony state per player. The game keeps the colony - resources, production,
/// workers, food, energy, population, research, mayors, its command center - in one ZXLevelState, and all its code
/// reaches it through one accessor (ZXLevelState.smethod_0). With ownership on, player 1 gets a copy, and the accessor
/// answers with the acting player's state:
/// <list type="bullet">
/// <item>in the simulation: the updating entity's owner, or the running command's player; anyone else (zombies, the
/// level's own events) acts as player 0;</item>
/// <item>outside the simulation (the HUD, drawing, input): this PC's player.</item>
/// </list>
/// The copy shares everything that belongs to the world - the entities, the fog (shared vision), the zombie noise grid,
/// the waves, script variables - by reference; value fields that belong to the world are kept equal after every tick
/// (a change on either side wins). Per player: the resource and colony numbers, research (one-off commands finished),
/// mayors, bonus templates, per-template counts, control groups and the command center.
/// <para>The colony numbers are recomputed per player once per tick (LevelStats), with the game's "is it the player's"
/// test (Team == Player) answering "no" for the other players' entities (TeamAs, rewritten into method_53).</para>
/// <para>Rebuilt at every lockstep start on both PCs: player 1's state is a copy of player 0's (a new game: the same
/// start), and over a save and reload (a resync) player 1's own values are carried in start.bin.</para>
/// </summary>
public static class Colonies
{
	/// <summary>Per-player colony states are in use.</summary>
	public static volatile bool On;

	/// <summary>The states by player (index 0 is the game's own).</summary>
	private static object[] _states = new object[0];

	private static Type _lsType;

	private static MethodInfo _clone;

	/// <summary>Per-player fields (decompiled names). Everything else is the world's.</summary>
	private static readonly string[] PerPlayerValueNames = Enumerable.Range(2, 44).Select((int i) => "int_" + i).Concat(new string[4] { "float_0", "nullable_1", "bool_2", "point_0" }).ToArray();

	private static readonly string[] PerPlayerRefNames = new string[11] { "commandCenter_0", "dictionary_2", "list_2", "list_3", "list_4", "list_5", "dictionary_3", "dictionary_5", "dictionary_6", "dictionary_7", "list_7" };

	private static FieldInfo[] _perPlayer;

	/// <summary>Runtime field -> decompiled name (the runtime names are obfuscated).</summary>
	private static readonly Dictionary<FieldInfo, string> _dname = new Dictionary<FieldInfo, string>();

	private static string DName(FieldInfo f)
	{
		if (!_dname.TryGetValue(f, out var value))
		{
			return f.Name;
		}
		return value;
	}

	/// <summary>World value fields kept equal between the states, with the value last made equal.</summary>
	private static FieldInfo[] _shared;

	private static object[] _sharedLast;

	/// <summary>Player 1's carried state from before a save (or from start.bin), applied at the next start.</summary>
	private static byte[] _carry;

	private static Func<object, int> _team;

	public static int Players => _states.Length;

	/// <summary>Installed before the game runs, so no code calls an inlined copy of the accessor.</summary>
	private static bool _installed;

	public static void InstallEarly(Harmony h)
	{
		if (_installed)
		{
			return;
		}
		_installed = true;
		try
		{
			h.Patch(G.M("ZX.ZXLevelState::smethod_0"), new HarmonyMethod(typeof(Colonies), "Accessor_Prefix"));
			Log.Info("Colonies: colony state accessor patched");
		}
		catch (Exception e)
		{
			Log.Error("Colonies: patching the colony state accessor failed", e);
		}
		PatchInstanceLimits(h);
		try
		{
			h.Patch(G.M("Class54::get_CurrentCommandCenter"), new HarmonyMethod(typeof(Colonies), "HudCC_Prefix"));
			Log.Info("Colonies: the HUD's command center patched");
		}
		catch (Exception e)
		{
			Log.Error("Colonies: patching the colony state accessor failed", e);
		}
		// mc34: after the HUD's command center getter - a patched method compiled before it is patched keeps the
		// game's own getter inlined (the energy sweep read this PC's command center for every colony: desyncs)
		ColonyParams.InstallEarly(h);
		ColonyPower.InstallEarly(h);
		ColonyHud.InstallEarly(h);
		// mc40: colonists wander between their own colony's buildings
		try
		{
			_scList = G.F("ZX.Systems.SysColonists::list_0");
			_scIndex = G.F("ZX.Systems.SysColonists::int_0");
			_scLock = G.F("ZX.Systems.SysColonists::dxsimpleLock_0");
			h.Patch(G.M("ZX.Systems.SysColonists::method_1"), new HarmonyMethod(typeof(Colonies), "Wander_Prefix"));
			Log.Info("Colonies: colonists' wandering patched (a building of their own colony)");
		}
		catch (Exception e2)
		{
			Log.Error("Colonies: patching the colonists' wandering failed", e2);
		}
	}

	private static FieldInfo _scList;

	private static FieldInfo _scIndex;

	private static FieldInfo _scLock;

	private static int _wanderLogged;

	/// <summary>
	/// mc40: SysColonists.method_1, "a random working building" for a colonist to walk to (30 % of the time the command
	/// center, else the next building in the game's list of every player building, in turn). With colonies on, the next
	/// building of the acting player's (the colonist's owner's) colony; none: their command center, as the game does with
	/// an empty list. Same lock and turn counter as the game, so it stays the same on every PC.
	/// </summary>
	private static bool Wander_Prefix(object __instance, ref object __result)
	{
		if (!On)
		{
			return true;
		}
		int acting = Ownership.Acting;
		if (acting < 0)
		{
			return true;
		}
		DXSimpleLock dXSimpleLock = _scLock.GetValue(__instance) as DXSimpleLock;
		object obj = null;
		dXSimpleLock?.Enter();
		try
		{
			if (_scList.GetValue(__instance) is IList { Count: var count } list && count > 0)
			{
				int num = (int)_scIndex.GetValue(__instance);
				for (int i = 1; i <= count; i++)
				{
					int num2 = (num + i) % count;
					if (list[num2] is DXEntity e && Math.Max(0, Ownership.Of(e)) == acting)
					{
						_scIndex.SetValue(__instance, num2);
						obj = e;
						break;
					}
				}
			}
		}
		finally
		{
			dXSimpleLock?.Exit();
		}
		if (obj == null)
		{
			_ccField = _ccField ?? G.F("ZX.ZXLevelState::commandCenter_0");
			object obj2 = StateOf(acting);
			obj = ((obj2 != null) ? _ccField.GetValue(obj2) : null);
		}
		if (_wanderLogged++ == 0)
		{
			Log.Info($"Colonies: a colonist of player {acting} wanders to {obj?.GetType().Name} (its own colony's buildings only)");
		}
		__result = obj;
		return false;
	}

	private static int _teamSites;

	/// <summary>The acting player's colony state (see the class summary).</summary>
	private static bool Accessor_Prefix(ref object __result)
	{
		if (!On)
		{
			return true;
		}
		int num = Ownership.Acting;
		if (num < 0)
		{
			if (SimContext.InSim)
			{
				// mc36: an unowned entity's update (a zombie): the colony of the nearest command center
				num = Ownership.Target;
				if (num <= 0)
				{
					return true;
				}
			}
			else
			{
				num = Session.Instance?.Me ?? 0;
			}
		}
		if (num <= 0)
		{
			return true;
		}
		object[] states = _states;
		if (num >= states.Length || states[num] == null)
		{
			return true;
		}
		__result = states[num];
		return false;
	}

	private static FieldInfo _ccField;

	/// <summary>
	/// mc17: the HUD's own "current command center" (Class54, set at load to the first player command center; the build
	/// menu is shown only for it, and colonists and zombie behaviours use it) answers per player like the colony state:
	/// the acting player's, or this PC's player outside the simulation.
	/// </summary>
	private static bool HudCC_Prefix(ref object __result)
	{
		if (!On)
		{
			return true;
		}
		int num = Ownership.Acting;
		if (num < 0)
		{
			num = (SimContext.InSim ? Math.Max(0, Ownership.Target) : (Session.Instance?.Me ?? 0));
		}
		object[] states = _states;
		if (num < 0 || num >= states.Length)
		{
			return true;
		}
		if (_ccField == null)
		{
			_ccField = G.F("ZX.ZXLevelState::commandCenter_0");
		}
		if (!(_ccField?.GetValue(states[num]) is DXEntity { Disposed: false } dXEntity))
		{
			return true;
		}
		__result = dXEntity;
		return false;
	}

	private static MethodInfo _entitiesOfType;

	/// <summary>
	/// mc22: limits per building type (MaxInstances: one research workshop, one of each wonder; the colonists needed
	/// growing with each one built) count every entity of the type in the game (DXGame.EntitiesOfType(Type)). In the
	/// build and research commands' code (ZX.Commands.Build, ZX.Commands.Technology and their compiler-made classes)
	/// those calls are rewritten to <see cref="OwnEntitiesOfType"/>: only the acting player's entities.
	/// </summary>
	private static void PatchInstanceLimits(Harmony h)
	{
		int num = 0;
		int num2 = 0;
		try
		{
			_entitiesOfType = AccessTools.Method(typeof(DXGame), "EntitiesOfType", new Type[1] { typeof(Type) });
			List<Type> list = new List<Type>();
			foreach (string item in new string[2] { "ZX.Commands.Build", "ZX.Commands.Technology" })
			{
				Type type = G.T(item);
				if (type != null)
				{
					list.Add(type);
					list.AddRange(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic));
				}
			}
			foreach (Type item2 in list)
			{
				MethodInfo[] methods = item2.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
				foreach (MethodInfo methodInfo in methods)
				{
					if (methodInfo.IsAbstract || methodInfo.ContainsGenericParameters)
					{
						continue;
					}
					try
					{
						if (!PatchProcessor.ReadMethodBody(methodInfo).Any((KeyValuePair<OpCode, object> i) => i.Value is MethodInfo mi && mi == _entitiesOfType))
						{
							continue;
						}
						h.Patch(methodInfo, null, null, new HarmonyMethod(typeof(Colonies), "Limits_Transpiler"));
						num++;
					}
					catch (Exception ex)
					{
						num2++;
						Log.Warn("Colonies: building limit in " + item2.Name + "::" + methodInfo.Name + " not made per player: " + ex.Message);
					}
				}
			}
			Log.Info($"Colonies: building-type limits counted per player in {num} methods" + ((num2 > 0) ? $" ({num2} failed)" : ""));
		}
		catch (Exception e)
		{
			Log.Error("Colonies: patching the building-type limits failed", e);
		}
	}

	private static IEnumerable<CodeInstruction> Limits_Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo operand = AccessTools.Method(typeof(Colonies), "OwnEntitiesOfType");
		foreach (CodeInstruction instruction in instructions)
		{
			if (instruction.Calls(_entitiesOfType))
			{
				instruction.opcode = OpCodes.Call;
				instruction.operand = operand;
			}
			yield return instruction;
		}
	}

	/// <summary>The game's entities of a type, only the acting player's (this PC's player outside the simulation)
	/// when colonies are on; all of them otherwise (and in the simulation with nobody acting).</summary>
	public static IEnumerable<DXEntity> OwnEntitiesOfType(DXGame g, Type t)
	{
		IEnumerable<DXEntity> enumerable = g.EntitiesOfType(t);
		if (!On)
		{
			return enumerable;
		}
		int p = Ownership.Acting;
		if (p < 0)
		{
			if (SimContext.InSim)
			{
				return enumerable;
			}
			p = Session.Instance?.Me ?? 0;
		}
		return enumerable.Where((DXEntity e) => Ownership.Of(e) == p).ToList();
	}

	/// <summary>method_53's "Team == Player" tests go through <see cref="TeamAs"/>.</summary>
	private static IEnumerable<CodeInstruction> Team_Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo getTeam = G.M("ZX.Entities.ZXEntity::get_Team");
		MethodInfo teamAs = AccessTools.Method(typeof(Colonies), "TeamAs");
		foreach (CodeInstruction instruction in instructions)
		{
			if (getTeam != null && instruction.Calls(getTeam))
			{
				instruction.opcode = OpCodes.Call;
				instruction.operand = teamAs;
				_teamSites++;
			}
			yield return instruction;
		}
	}

	/// <summary>An entity's team as the acting player sees it: another player's entity is "None" (3), not "Player".</summary>
	public static int TeamAs(object e)
	{
		if (_team == null)
		{
			MethodInfo getMethod = G.M("ZX.Entities.ZXEntity::get_Team");
			System.Linq.Expressions.ParameterExpression parameterExpression = System.Linq.Expressions.Expression.Parameter(typeof(object), "o");
			_team = System.Linq.Expressions.Expression.Lambda<Func<object, int>>(System.Linq.Expressions.Expression.Convert(System.Linq.Expressions.Expression.Call(System.Linq.Expressions.Expression.Convert(parameterExpression, getMethod.DeclaringType), getMethod), typeof(int)), new System.Linq.Expressions.ParameterExpression[1] { parameterExpression }).Compile();
		}
		int num = _team(e);
		if (num == 0 && On)
		{
			int acting = Ownership.Acting;
			if (acting >= 0)
			{
				int num2 = Ownership.Of(e as DXEntity);
				if (num2 >= 0 && num2 != acting)
				{
					return 3;
				}
			}
		}
		return num;
	}

	private static void Init(object ls)
	{
		if (_lsType != null)
		{
			return;
		}
		_lsType = ls.GetType();
		_clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
		List<FieldInfo> list = new List<FieldInfo>();
		foreach (string item in PerPlayerValueNames.Concat(PerPlayerRefNames))
		{
			FieldInfo fieldInfo = G.F("ZX.ZXLevelState::" + item);
			if (fieldInfo != null)
			{
				list.Add(fieldInfo);
				_dname[fieldInfo] = item;
			}
			else
			{
				Log.Warn("Colonies: level state field " + item + " not found");
			}
		}
		_perPlayer = list.ToArray();
		HashSet<FieldInfo> per = new HashSet<FieldInfo>(_perPlayer);
		List<FieldInfo> list2 = new List<FieldInfo>();
		for (Type type = _lsType; type != null && type != typeof(object); type = type.BaseType)
		{
			FieldInfo[] fields = type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (FieldInfo fieldInfo2 in fields)
			{
				if (fieldInfo2.FieldType.IsValueType && !per.Contains(fieldInfo2))
				{
					list2.Add(fieldInfo2);
				}
			}
		}
		_shared = list2.OrderBy((FieldInfo f) => G.NeutralTypeName(f.DeclaringType) + "::" + G.NeutralFieldName(f), StringComparer.Ordinal).ToArray();
		Log.Info($"Colonies: {_perPlayer.Length} per-player fields, {_shared.Length} world value fields kept equal: " + string.Join(", ", _shared.Select((FieldInfo f) => G.ReadableFieldName("ZX.ZXLevelState", f.Name))));
	}

	/// <summary>The lockstep starts (after Ownership.Begin, both PCs): one state per player.</summary>
	public static void Begin(DXGame g)
	{
		On = false;
		_states = new object[0];
		ColonyParams.Reset();
		ColonyPower.Reset();
		byte[] carry = _carry;
		_carry = null;
		if (!Ownership.On)
		{
			return;
		}
		object obj = Hud.LevelStateCurrent.Invoke(null, null);
		if (obj == null)
		{
			Log.Warn("Colonies: no colony state - one shared colony");
			return;
		}
		try
		{
			Init(obj);
			List<DXEntity> source = Engine.Entities(g).Where((DXEntity e) => e != null && !e.Disposed && e.GetType().Name == "CommandCenter").ToList();
			int num = Math.Max(2, source.Select((DXEntity c) => Ownership.Of(c)).DefaultIfEmpty(0).Max() + 1);
			object[] array = new object[num];
			array[0] = obj;
			for (int i = 1; i < num; i++)
			{
				array[i] = MakeCopy(obj);
			}
			FieldInfo cc = G.F("ZX.ZXLevelState::commandCenter_0");
			FieldInfo ccCell = G.F("ZX.ZXLevelState::nullable_1");
			for (int j = 0; j < num; j++)
			{
				DXEntity dXEntity = source.Where((DXEntity c) => Ownership.Of(c) == j).OrderBy((DXEntity c) => c.ID).FirstOrDefault();
				if (dXEntity != null && cc != null && cc.FieldType.IsInstanceOfType(dXEntity))
				{
					cc.SetValue(array[j], dXEntity);
					ccCell?.SetValue(array[j], dXEntity.Cell);
					// mc36: where the infected head (DefaultCellInfectedDestiny): this colony's command center
					if (carry == null)
					{
						G.F("ZX.ZXLevelState::point_0")?.SetValue(array[j], dXEntity.Cell);
					}
				}
			}
			string text = "";
			if (carry != null)
			{
				text = ApplyCarry(carry, array);
			}
			_sharedLast = _shared.Select((FieldInfo f) => f.GetValue(obj)).ToArray();
			_states = array;
			RefreshCCs();
			On = true;
			Log.Info("Colonies: entities nobody owns (zombies, giants, mutants) face the nearest command center's colony; infected head for: " + string.Join(", ", Enumerable.Range(0, num).Select((int p) => $"player {p} {G.F("ZX.ZXLevelState::point_0")?.GetValue(array[p])}")));
			ColonyParams.Begin(array);
			ColonyPower.Begin(num);
			RecomputeCCSupply(g);
			PointHudAtMyColony();
			Log.Info($"Colonies on: {num} colony states" + text + "; " + string.Join("; ", Enumerable.Range(0, num).Select((int p) => $"player {p}: " + Describe(array[p]))));
		}
		catch (Exception e)
		{
			Log.Error("Colonies: making the per-player colony states failed - one shared colony", e);
			On = false;
			_states = new object[0];
		}
	}

	/// <summary>
	/// 0.20.2 (issue #4): a command center's supply (Building.method_47: food, energy and workers, with its colony's
	/// CommandCenterExtra... bonuses from picked-up supplies) was last worked out while the level loaded, outside the
	/// simulation, with this PC's player's colony - so the other player's command center had their bonus on their PC
	/// and player 0's on the other (a desync at tick 0 after every reload, e.g. energy 70 vs 30). It's worked out again
	/// here, on both PCs alike, with each command center's owner's colony (--no-cc-supply-fix).
	/// </summary>
	private static void RecomputeCCSupply(DXGame g)
	{
		if (Config.Current != null && !Config.Current.CCSupplyFix)
		{
			Log.Info("Colonies: command centers' supply left as loaded (--no-cc-supply-fix)");
			return;
		}
		try
		{
			MethodInfo m47 = G.M("ZX.Entities.Building::method_47");
			Type bt = G.T("ZX.Entities.Building");
			PropertyInfo energy = bt?.GetProperty("TotalEnergySupply");
			PropertyInfo food = bt?.GetProperty("TotalFoodSupply");
			PropertyInfo workers = bt?.GetProperty("TotalWorkersSupply");
			Func<DXEntity, string> show = (DXEntity e) => $"energy {energy?.GetValue(e)}, food {food?.GetValue(e)}, workers {workers?.GetValue(e)}";
			if (m47 == null)
			{
				Log.Warn("Colonies: Building.method_47 not found - command centers' supply left as loaded");
				return;
			}
			List<string> list = new List<string>();
			foreach (DXEntity item in (from e in Engine.Entities(g)
				where e != null && !e.Disposed && e.GetType().Name == "CommandCenter"
				orderby e.ID
				select e).ToList())
			{
				int p = Math.Max(0, Ownership.Of(item));
				string before = show(item);
				int saved = Ownership.Enter(p);
				try
				{
					m47.Invoke(item, null);
				}
				finally
				{
					Ownership.Restore(saved);
				}
				string after = show(item);
				list.Add($"player {p}: " + ((before == after) ? (after + " (unchanged)") : (before + " -> " + after)));
			}
			Log.Info($"Colonies: {list.Count} command centers' supply worked out with their owner's colony ({string.Join("; ", list)})");
		}
		catch (Exception e)
		{
			Log.Warn("Colonies: working out the command centers' supply: " + (e.InnerException ?? e).Message);
		}
	}

	/// <summary>
	/// mc18: the HUD's own command center field (Class54.commandCenter_0) - the build menu lists its commands, the
	/// "select command center" key and the camera use it - is set to this PC's player's command center. The HUD sets it
	/// at load to the first command center; reads from other classes go through the patched getter.
	/// </summary>
	private static void PointHudAtMyColony()
	{
		try
		{
			int num = Session.Instance?.Me ?? 0;
			object obj = G.M("Class54::smethod_1").Invoke(null, null);
			FieldInfo fieldInfo = G.F("Class54::commandCenter_0");
			if (_ccField == null)
			{
				_ccField = G.F("ZX.ZXLevelState::commandCenter_0");
			}
			if (obj == null || fieldInfo == null || !(_ccField.GetValue(StateOf(num)) is DXEntity dXEntity))
			{
				Log.Warn("Colonies: the HUD's command center couldn't be set");
				return;
			}
			fieldInfo.SetValue(obj, dXEntity);
			// mc41: the game selected its "first" command center as the level started (Class54: CurrentCommandCenter =
			// the first CC, then method_2(true) selects it) - on the PC whose colony that isn't, the other player's CC
			// stayed selected and the command panel showed its build menu. method_2(true) does what the game does when
			// the selection isn't the HUD's CC: clears the selection, closes any command category, selects our CC.
			try
			{
				G.M("Class54::method_2")?.Invoke(obj, new object[1] { true });
			}
			catch (Exception ex2)
			{
				Log.Warn("Colonies: selecting our command center: " + (ex2.InnerException ?? ex2).Message);
			}
			try
			{
				PropertyInfo property = obj.GetType().GetProperty("NewCameraCenter");
				object obj2 = dXEntity.SceneObject?.GetType().GetProperty("Center")?.GetValue(dXEntity.SceneObject);
				if (property != null && obj2 != null)
				{
					property.SetValue(obj, obj2);
				}
			}
			catch
			{
			}
			Log.Info($"Colonies: the HUD's command center is player {num}'s at ({dXEntity.CellX}, {dXEntity.CellY})");
		}
		catch (Exception ex)
		{
			Log.Warn("Colonies: setting the HUD's command center: " + (ex.InnerException ?? ex).Message);
		}
	}

	private static FieldInfo _hudCCField;

	/// <summary>mc24 diagnostics: a build order (captured here, or replayed) with what the game says about it on each
	/// selected entity - visible / possible, and the reason when not - and the HUD's command center at the time.</summary>
	public static void LogBuild(string what, object cmd, List<DXEntity> sel)
	{
		try
		{
			Type type = G.T("ZX.Commands.Build");
			if (cmd == null || type == null || !type.IsInstanceOfType(cmd))
			{
				return;
			}
			object obj = cmd.GetType().GetProperty("Entity")?.GetValue(cmd);
			MethodInfo methodInfo = G.M("ZX.Commands.ZXCommand::vmethod_17");
			MethodInfo methodInfo2 = G.M("ZX.Commands.ZXCommand::vmethod_18");
			FieldInfo fieldInfo = G.F("ZX.Commands.ZXCommand::string_1");
			List<string> list = new List<string>();
			foreach (DXEntity item in sel)
			{
				bool flag = (bool)methodInfo2.Invoke(cmd, new object[1] { item });
				bool flag2 = (bool)methodInfo.Invoke(cmd, new object[1] { item });
				list.Add($"{item.GetType().Name}#{item.ID:X} (player {Ownership.Of(item)}): visible {flag}, possible {flag2}" + (flag2 ? "" : (" - " + fieldInfo?.GetValue(cmd))));
			}
			object obj2 = G.M("Class54::smethod_1").Invoke(null, null);
			_hudCCField = _hudCCField ?? G.F("Class54::commandCenter_0");
			DXEntity dXEntity = ((obj2 == null) ? null : (_hudCCField.GetValue(obj2) as DXEntity));
			Log.Info($"Build {what}: {obj?.GetType().Name} acting {Ownership.Acting}, HUD's CC #{dXEntity?.ID:X} (player {Ownership.Of(dXEntity)}); " + string.Join("; ", list));
		}
		catch (Exception ex)
		{
			Log.Warn("Build log: " + (ex.InnerException ?? ex).Message);
		}
	}

	private static readonly object NoSwap = new object();

	/// <summary>mc23: sets the HUD's own command center field to player p's while their command runs; returns what to
	/// give back to <see cref="RestoreHudCC"/>.</summary>
	public static object SetHudCC(int p)
	{
		if (!On || p < 0)
		{
			return NoSwap;
		}
		try
		{
			object obj = G.M("Class54::smethod_1").Invoke(null, null);
			_hudCCField = _hudCCField ?? G.F("Class54::commandCenter_0");
			_ccField = _ccField ?? G.F("ZX.ZXLevelState::commandCenter_0");
			if (obj == null || _hudCCField == null || !(_ccField.GetValue(StateOf(p)) is DXEntity dXEntity))
			{
				return NoSwap;
			}
			object value = _hudCCField.GetValue(obj);
			_hudCCField.SetValue(obj, dXEntity);
			return value;
		}
		catch
		{
			return NoSwap;
		}
	}

	public static void RestoreHudCC(object saved)
	{
		if (saved == NoSwap)
		{
			return;
		}
		try
		{
			object obj = G.M("Class54::smethod_1").Invoke(null, null);
			if (obj != null)
			{
				_hudCCField.SetValue(obj, saved);
			}
		}
		catch
		{
		}
	}

	/// <summary>Player p's state (player 0's for an unknown player), or null when off.</summary>
	/// <summary>mc29: the player whose colony state this is (-1 if none).</summary>
	public static int IndexOf(object state)
	{
		object[] states = _states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i] == state)
			{
				return i;
			}
		}
		return -1;
	}

	public static object StateOf(int p)
	{
		object[] states = _states;
		if (states.Length == 0)
		{
			return null;
		}
		return states[(p >= 0 && p < states.Length) ? p : 0];
	}

	/// <summary>A copy of the colony state: the world shared, the player's own collections fresh copies.</summary>
	private static object MakeCopy(object ls)
	{
		object obj = _clone.Invoke(ls, null);
		foreach (FieldInfo item in _perPlayer)
		{
			if (!item.FieldType.IsValueType)
			{
				object value = item.GetValue(ls);
				string text = DName(item);
				item.SetValue(obj, CopyCollection(value, text == "list_2" || text == "list_3" || text == "list_7", item.FieldType));
			}
		}
		// the dictionaries' locks
		foreach (string item2 in new string[2] { "dxsimpleLock_1", "dxsimpleLock_2" })
		{
			FieldInfo fieldInfo = G.F("ZX.ZXLevelState::" + item2);
			if (fieldInfo != null)
			{
				try
				{
					fieldInfo.SetValue(obj, Activator.CreateInstance(fieldInfo.FieldType, nonPublic: true));
				}
				catch
				{
				}
			}
		}
		return obj;
	}

	/// <summary>A copy of a list, dictionary or array of lists (empty when <paramref name="empty"/>); null stays null.</summary>
	private static object CopyCollection(object v, bool empty, Type declared)
	{
		if (v == null)
		{
			return null;
		}
		Type type = v.GetType();
		if (type.IsArray)
		{
			Array array = (Array)v;
			Array array2 = Array.CreateInstance(type.GetElementType(), array.Length);
			for (int i = 0; i < array.Length; i++)
			{
				object value = array.GetValue(i);
				array2.SetValue((value == null) ? null : CopyCollection(value, empty, type.GetElementType()), i);
			}
			return array2;
		}
		if (v is IDictionary dictionary)
		{
			IDictionary dictionary2 = (IDictionary)Activator.CreateInstance(type);
			if (!empty)
			{
				foreach (DictionaryEntry item in dictionary)
				{
					dictionary2[item.Key] = item.Value;
				}
			}
			return dictionary2;
		}
		if (v is IList list)
		{
			IList list2 = (IList)Activator.CreateInstance(type);
			if (!empty)
			{
				foreach (object item2 in list)
				{
					list2.Add(item2);
				}
			}
			return list2;
		}
		// an entity (the command center) or anything else: the same object
		return v;
	}

	/// <summary>After every tick (both PCs): the world's value fields made equal again (a change on either side wins).</summary>
	private static DXEntity[] _ccs = new DXEntity[0];

	/// <summary>mc37: players whose command center is overrun or gone (updated after every tick, on every PC).</summary>
	private static bool[] _out = new bool[0];

	public static bool IsOut(int p)
	{
		bool[] @out = _out;
		if (On && p >= 0 && p < @out.Length)
		{
			return @out[p];
		}
		return false;
	}

	private static int _nearestLogged;

	/// <summary>mc36: each colony's command center (from its state), for <see cref="NearestPlayer"/>.</summary>
	private static void RefreshCCs()
	{
		object[] states = _states;
		DXEntity[] array = new DXEntity[states.Length];
		_ccField = _ccField ?? G.F("ZX.ZXLevelState::commandCenter_0");
		for (int i = 0; i < states.Length; i++)
		{
			array[i] = _ccField.GetValue(states[i]) as DXEntity;
		}
		_ccs = array;
		bool[] array2 = new bool[array.Length];
		bool[] @out = _out;
		for (int j = 0; j < array.Length; j++)
		{
			array2[j] = array[j] == null || array[j].Disposed || Fallen.IsInfected(array[j]);
			if (array2[j] && (j >= @out.Length || !@out[j]) && On)
			{
				int num = Session.Instance?.Me ?? (-1);
				Log.Info($"Colonies: player {j}'s colony has fallen at tick {SimContext.Tick} - out (their orders are dropped; zombies go for the other colonies)");
				Session.Instance?.ShowNotice((j == num) ? "Your command center has fallen - your colony is out. You can keep watching." : $"Player {j + 1}'s command center has fallen - their colony is out.", 10000);
			}
		}
		_out = array2;
	}

	/// <summary>mc36: the player whose command center is nearest to an entity (-1: none standing).</summary>
	public static int NearestPlayer(DXEntity e)
	{
		DXEntity[] ccs = _ccs;
		int result = -1;
		float num = float.MaxValue;
		System.Drawing.PointF position = e.Position;
		for (int i = 0; i < ccs.Length; i++)
		{
			DXEntity dXEntity = ccs[i];
			if (dXEntity != null && !dXEntity.Disposed && (i >= _out.Length || !_out[i]))
			{
				System.Drawing.PointF position2 = dXEntity.Position;
				float num2 = position2.X - position.X;
				float num3 = position2.Y - position.Y;
				float num4 = num2 * num2 + num3 * num3;
				if (num4 < num)
				{
					num = num4;
					result = i;
				}
			}
		}
		return result;
	}

	public static void AfterTick()
	{
		if (!On)
		{
			return;
		}
		RefreshCCs();
		object[] states = _states;
		for (int i = 0; i < _shared.Length; i++)
		{
			FieldInfo fieldInfo = _shared[i];
			object obj = _sharedLast[i];
			object obj2 = fieldInfo.GetValue(states[0]);
			object obj3 = obj2;
			if (object.Equals(obj2, obj))
			{
				for (int j = 1; j < states.Length; j++)
				{
					object value = fieldInfo.GetValue(states[j]);
					if (!object.Equals(value, obj))
					{
						obj3 = value;
						break;
					}
				}
			}
			for (int k = 0; k < states.Length; k++)
			{
				if (!object.Equals(fieldInfo.GetValue(states[k]), obj3))
				{
					fieldInfo.SetValue(states[k], obj3);
				}
			}
			_sharedLast[i] = obj3;
		}
	}

	private static FieldInfo _teamField;

	private static Action<object, int> _setTeam;

	private static Func<object, int> _getTeam;

	/// <summary>
	/// mc16: before player p's colony stats are worked out (method_53 counts every entity whose team is Player; its
	/// "catch when" filters keep Harmony from rewriting it), the other players' entities are set to team None (3) and
	/// back afterwards (<see cref="ShowOthers"/>). The recompute runs on the tick thread before a tick, where nothing
	/// else updates entities. Returns the entities changed.
	/// </summary>
	public static List<DXEntity> HideOthers(int p)
	{
		List<DXEntity> list = new List<DXEntity>();
		if (!On)
		{
			return list;
		}
		if (_setTeam == null)
		{
			_teamField = G.F("ZX.Entities.ZXEntity::zxteamType_0");
			System.Linq.Expressions.ParameterExpression o = System.Linq.Expressions.Expression.Parameter(typeof(object), "o");
			System.Linq.Expressions.ParameterExpression v = System.Linq.Expressions.Expression.Parameter(typeof(int), "v");
			System.Linq.Expressions.MemberExpression fld = System.Linq.Expressions.Expression.Field(System.Linq.Expressions.Expression.Convert(o, _teamField.DeclaringType), _teamField);
			_setTeam = System.Linq.Expressions.Expression.Lambda<Action<object, int>>(System.Linq.Expressions.Expression.Assign(fld, System.Linq.Expressions.Expression.Convert(v, _teamField.FieldType)), new System.Linq.Expressions.ParameterExpression[2] { o, v }).Compile();
			_getTeam = System.Linq.Expressions.Expression.Lambda<Func<object, int>>(System.Linq.Expressions.Expression.Convert(fld, typeof(int)), new System.Linq.Expressions.ParameterExpression[1] { o }).Compile();
		}
		DXGame current = DXGame.Current;
		foreach (KeyValuePair<ulong, byte> entry in Ownership.Entries)
		{
			if (entry.Value == p)
			{
				continue;
			}
			DXEntity entityByID = current.GetEntityByID(entry.Key);
			if (entityByID != null && !entityByID.Disposed && _teamField.DeclaringType.IsInstanceOfType(entityByID) && _getTeam(entityByID) == 0)
			{
				_setTeam(entityByID, 3);
				list.Add(entityByID);
			}
		}
		return list;
	}

	public static void ShowOthers(List<DXEntity> hidden)
	{
		foreach (DXEntity item in hidden)
		{
			_setTeam(item, 0);
		}
	}

	private static bool _clockLogged;

	/// <summary>The players' colony numbers for the checksum (player 0's are in the checksum's globals already).</summary>
	public static ulong ExtraHash()
	{
		if (!On)
		{
			return 0uL;
		}
		ulong num = 1469598103934665603uL ^ ColonyParams.Hash();
		object[] states = _states;
		// mc21: research (one-off commands finished), bonus templates and mayors, every player's (these are
		// collections, so the checksum's globals never saw them: a client granted every technology still matched)
		for (int j = 0; j < states.Length; j++)
		{
			foreach (FieldInfo item2 in _perPlayer)
			{
				string text = DName(item2);
				if (text == "dictionary_2" || text == "dictionary_3" || text == "list_5")
				{
					num = (num ^ CollectionHash(item2.GetValue(states[j]))) * 1099511628211L;
				}
			}
		}
		// 0.20.2 (issue #4): the real-clock fields (TotalTimePausedSeconds: the pause button adds the pause's wall-clock
		// length to this PC's player's colony) are left out, as the checksum's globals leave them out of player 0's
		HashSet<string> clock = (Config.Current == null || Config.Current.ColonyClockFix) ? TABMP.Sim.Checksum.ClockFields(_lsType) : null;
		if (clock != null && !_clockLogged)
		{
			_clockLogged = true;
			Log.Info("Colonies: real-clock fields left out of the other colonies' checksum: " + string.Join(", ", _perPlayer.Where((FieldInfo f) => clock.Contains(f.Name)).Select(DName)));
		}
		for (int i = 1; i < states.Length; i++)
		{
			foreach (FieldInfo item in _perPlayer)
			{
				if (item.FieldType.IsValueType && (clock == null || !clock.Contains(item.Name)))
				{
					num = (num ^ (ulong)ValueBits(item.GetValue(states[i]))) * 1099511628211L;
				}
			}
		}
		return num;
	}

	/// <summary>An order-free hash of a dictionary's entries or a list's length.</summary>
	private static ulong CollectionHash(object v)
	{
		if (v is IDictionary dictionary)
		{
			ulong num = (ulong)dictionary.Count;
			foreach (DictionaryEntry item in dictionary)
			{
				ulong num2 = (ulong)ValueBits(item.Key) * 0x9E3779B97F4A7C15uL + (ulong)ValueBits(item.Value);
				num += num2 ^ (num2 >> 31);
			}
			return num;
		}
		if (v is IList list)
		{
			return (ulong)(list.Count + 1);
		}
		return 0uL;
	}

	private static long ValueBits(object v)
	{
		if (v == null)
		{
			return 0L;
		}
		if (v is float value)
		{
			return BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
		}
		if (v is double value2)
		{
			return BitConverter.DoubleToInt64Bits(value2);
		}
		if (v is bool flag)
		{
			return flag ? 1 : 0;
		}
		if (v is System.Drawing.Point point)
		{
			return ((long)point.X << 32) ^ (uint)point.Y;
		}
		try
		{
			return Convert.ToInt64(v);
		}
		catch
		{
			return v.GetHashCode();
		}
	}

	private static string Describe(object ls)
	{
		try
		{
			Type type = ls.GetType();
			return string.Join(" ", new string[6] { "Wood", "Stone", "Iron", "Oil", "Gold", "MaxColonists" }.Select((string n) => n + " " + type.GetProperty(n)?.GetValue(ls)));
		}
		catch
		{
			return "?";
		}
	}

	/// <summary>Before the session's save: the other players' own values, to carry over the reload.</summary>
	public static void SnapshotForSave()
	{
		_carry = null;
		if (_states.Length < 2 || !Ownership.On)
		{
			return;
		}
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream))
			{
				binaryWriter.Write(_states.Length);
				for (int i = 1; i < _states.Length; i++)
				{
					binaryWriter.Write(_perPlayer.Length);
					foreach (FieldInfo item in _perPlayer)
					{
						string text = DName(item);
						binaryWriter.Write(text);
						if (text == "commandCenter_0" || text == "list_2" || text == "list_3" || text == "list_7")
						{
							binaryWriter.Write((byte)0);
							continue;
						}
						byte[] array = Ser(item.FieldType, item.GetValue(_states[i]));
						if (array == null)
						{
							binaryWriter.Write((byte)0);
							Log.Warn("Colonies: " + text + " (" + item.FieldType.Name + ") can't be carried over");
							continue;
						}
						binaryWriter.Write((byte)1);
						binaryWriter.Write(array.Length);
						binaryWriter.Write(array);
					}
				}
			}
			_carry = memoryStream.ToArray();
			Log.Info($"Colonies: player 1's colony state kept for the reload ({_carry.Length} bytes; {Describe(_states[1])})");
		}
		catch (Exception e)
		{
			Log.Error("Colonies: keeping the colony states failed", e);
			_carry = null;
		}
	}

	/// <summary>At the end of start.bin (after the owners).</summary>
	public static void Write(BinaryWriter w)
	{
		w.Write(0x314C4F43);
		byte[] array = _carry ?? new byte[0];
		w.Write(array.Length);
		w.Write(array);
	}

	public static void Read(BinaryReader r)
	{
		_carry = null;
		Stream baseStream = r.BaseStream;
		if (baseStream.Length - baseStream.Position < 8 || r.ReadInt32() != 0x314C4F43)
		{
			return;
		}
		int num = r.ReadInt32();
		if (num > 0)
		{
			_carry = r.ReadBytes(num);
			Log.Info($"Colonies: colony states received with the start state ({num} bytes)");
		}
	}

	private static string ApplyCarry(byte[] carry, object[] states)
	{
		int num = 0;
		using (BinaryReader binaryReader = new BinaryReader(new MemoryStream(carry)))
		{
			int num2 = binaryReader.ReadInt32();
			Dictionary<string, FieldInfo> dictionary = _perPlayer.ToDictionary((FieldInfo f) => DName(f));
			for (int i = 1; i < num2; i++)
			{
				int num3 = binaryReader.ReadInt32();
				for (int j = 0; j < num3; j++)
				{
					string key = binaryReader.ReadString();
					if (binaryReader.ReadByte() == 0)
					{
						continue;
					}
					byte[] b = binaryReader.ReadBytes(binaryReader.ReadInt32());
					if (i < states.Length && dictionary.TryGetValue(key, out var value))
					{
						value.SetValue(states[i], Deser(value.FieldType, b));
						num++;
					}
				}
			}
		}
		return $", {num} carried values applied";
	}

	// A small serializer for the colony state's own fields: primitives, enums, strings, nullable and plain structs,
	// lists and dictionaries of those. Returns null for anything else.
	private static byte[] Ser(Type t, object v)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter w = new BinaryWriter(memoryStream);
		if (!SerValue(w, t, v, 0))
		{
			return null;
		}
		w.Flush();
		return memoryStream.ToArray();
	}

	private static bool SerValue(BinaryWriter w, Type t, object v, int depth)
	{
		if (depth > 4)
		{
			return false;
		}
		if (t == typeof(string))
		{
			w.Write(v != null);
			if (v != null)
			{
				w.Write((string)v);
			}
			return true;
		}
		if (t.IsPrimitive || t.IsEnum || (t.IsValueType && StateSync.IsPlain(t)))
		{
			StateSync.WriteValue(w, t, v);
			return true;
		}
		if (t.IsValueType)
		{
			foreach (FieldInfo item in StructFieldsOf(t))
			{
				if (!SerValue(w, item.FieldType, item.GetValue(v), depth + 1))
				{
					return false;
				}
			}
			return true;
		}
		if (v == null)
		{
			w.Write(-1);
			return true;
		}
		if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<, >))
		{
			Type[] genericArguments = t.GetGenericArguments();
			IDictionary dictionary = (IDictionary)v;
			w.Write(dictionary.Count);
			foreach (DictionaryEntry item2 in dictionary)
			{
				if (!SerValue(w, genericArguments[0], item2.Key, depth + 1) || !SerValue(w, genericArguments[1], item2.Value, depth + 1))
				{
					return false;
				}
			}
			return true;
		}
		if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
		{
			Type t2 = t.GetGenericArguments()[0];
			IList list = (IList)v;
			w.Write(list.Count);
			foreach (object item3 in list)
			{
				if (!SerValue(w, t2, item3, depth + 1))
				{
					return false;
				}
			}
			return true;
		}
		return false;
	}

	private static object Deser(Type t, byte[] b)
	{
		using BinaryReader r = new BinaryReader(new MemoryStream(b));
		return DeserValue(r, t, 0);
	}

	private static object DeserValue(BinaryReader r, Type t, int depth)
	{
		if (t == typeof(string))
		{
			if (!r.ReadBoolean())
			{
				return null;
			}
			return r.ReadString();
		}
		if (t.IsPrimitive || t.IsEnum || (t.IsValueType && StateSync.IsPlain(t)))
		{
			return StateSync.ReadValue(r, t);
		}
		if (t.IsValueType)
		{
			object obj = Activator.CreateInstance(t);
			foreach (FieldInfo item in StructFieldsOf(t))
			{
				item.SetValue(obj, DeserValue(r, item.FieldType, depth + 1));
			}
			return obj;
		}
		int num = r.ReadInt32();
		if (num < 0)
		{
			return null;
		}
		if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<, >))
		{
			Type[] genericArguments = t.GetGenericArguments();
			IDictionary dictionary = (IDictionary)Activator.CreateInstance(t);
			for (int i = 0; i < num; i++)
			{
				object key = DeserValue(r, genericArguments[0], depth + 1);
				dictionary[key] = DeserValue(r, genericArguments[1], depth + 1);
			}
			return dictionary;
		}
		Type t2 = t.GetGenericArguments()[0];
		IList list = (IList)Activator.CreateInstance(t);
		for (int j = 0; j < num; j++)
		{
			list.Add(DeserValue(r, t2, depth + 1));
		}
		return list;
	}

	private static FieldInfo[] StructFieldsOf(Type t)
	{
		return (from f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
			orderby f.MetadataToken
			select f).ToArray();
	}

	/// <summary>Repairs: player p's per-player value fields as name/value text (to compare and correct).</summary>
	public static IEnumerable<(string name, object value, FieldInfo f)> PlayerValues(int p)
	{
		object ls = StateOf(p);
		if (ls == null)
		{
			yield break;
		}
		foreach (FieldInfo item in _perPlayer)
		{
			if (item.FieldType.IsValueType)
			{
				yield return (DName(item), item.GetValue(ls), item);
			}
		}
	}

	/// <summary>The session ends or a new game starts.</summary>
	public static void Reset()
	{
		On = false;
		_states = new object[0];
		_carry = null;
	}
}
