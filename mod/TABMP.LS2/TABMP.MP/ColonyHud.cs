using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DXVision;
using HarmonyLib;
using TABMP.Game;
using TABMP.Sim;

namespace TABMP.MP;

/// <summary>
/// 0.20.2 (community suggestions): in a multi-colony game each player's HUD is about their own colony.
/// <list type="bullet">
/// <item>Announcements (Class55, the game's map events): a building or defence finished, a unit trained, research
/// done, units, buildings or walls attacked and buildings infected are shown (message, sound and minimap marker) only to
/// the player who owns the entity. They used to come up for both players. These methods only show things (each PC
/// already decides by its own camera whether to show one), so the game goes on the same on both PCs.</item>
/// <item>The army counters at the right of the screen (Class54.method_37: living player units by type) count only this
/// player's units, not both colonies'.</item>
/// </list>
/// <item>A unit becoming a veteran and units deserting (a colony out of gold) are announced only to that colony's player;
/// and the desertion (ZXLevelState.method_89, run for each colony by its command center) now takes only that colony's
/// units, and adds only its units' resource production (it counted every player's).</item>
/// <item>Determinism: everything that is now shown on one PC only runs in visual scope with colonies on (the game's
/// message queue, the minimap marker, Class55's announcement methods; the sound manager already does), so nothing
/// shown or not shown touches the shared ids, randoms or deferred work.</item>
/// Games with one colony are unchanged (--no-own-hud for A/B).
/// </summary>
public static class ColonyHud
{
	private static bool _installed;

	private static int _hidden;

	private static bool Active
	{
		get
		{
			if (Ownership.On && Colonies.On)
			{
				if (Config.Current != null)
				{
					return Config.Current.OwnHud;
				}
				return true;
			}
			return false;
		}
	}

	private static int Me => Session.Instance?.Me ?? 0;

	public static void InstallEarly(Harmony h)
	{
		if (_installed)
		{
			return;
		}
		_installed = true;
		int n = 0;
		foreach (string item in new string[4] { "Class55::method_2", "Class55::method_6", "Class55::method_7", "Class55::method_8" })
		{
			try
			{
				MethodInfo methodInfo = G.M(item);
				if (methodInfo == null)
				{
					Log.Warn("Colony HUD: " + item + " not found - its announcements go to every player");
					continue;
				}
				h.Patch(methodInfo, new HarmonyMethod(typeof(ColonyHud), "Announce_Prefix"));
				n++;
			}
			catch (Exception e)
			{
				Log.Error("Colony HUD: patching " + item + " failed", e);
			}
		}
		// Visual scope (with colonies on) for the announcement methods and the HUD's message queue and minimap marker.
		foreach (string item2 in new string[6] { "Class55::method_2", "Class55::method_7", "Class55::method_8", "Class54::method_67", "Class54::method_70", "Class55::method_6" })
		{
			try
			{
				MethodInfo methodInfo3 = G.M(item2);
				if (methodInfo3 != null)
				{
					bool hud = item2.StartsWith("Class54");
					h.Patch(methodInfo3, new HarmonyMethod(typeof(ColonyHud), hud ? "Hud_Prefix" : "Scope_Prefix"), null, null, new HarmonyMethod(typeof(ColonyHud), "Scope_Finalizer"));
				}
			}
			catch (Exception e3)
			{
				Log.Error("Colony HUD: visual scope for " + item2 + " failed", e3);
			}
		}
		// Veterans and desertions: their message and sound only for the colony's player.
		int quiet = 0;
		foreach (string item3 in new string[2] { "ZX.Entities.Human::method_41", "ZX.ZXLevelState::method_89" })
		{
			try
			{
				MethodInfo methodInfo4 = G.M(item3);
				if (methodInfo4 != null)
				{
					bool vet = item3.Contains("Human");
					// Human.method_41 has an exception filter (a finalizer can't be added): a postfix restores the flag
					// there (the method catches its own exceptions)
					if (vet)
					{
						h.Patch(methodInfo4, new HarmonyMethod(typeof(ColonyHud), "Veteran_Prefix"), new HarmonyMethod(typeof(ColonyHud), "Quiet_Postfix"));
					}
					else
					{
						h.Patch(methodInfo4, new HarmonyMethod(typeof(ColonyHud), "Desert_Prefix"), null, new HarmonyMethod(typeof(ColonyHud), "Desert_Transpiler"), new HarmonyMethod(typeof(ColonyHud), "Quiet_Finalizer"));
					}
					quiet++;
				}
			}
			catch (Exception e4)
			{
				Log.Error("Colony HUD: patching " + item3 + " failed", e4);
			}
		}
		int soundsPatched = 0;
		foreach (string item4 in new string[2] { "method_14", "method_22" })
		{
			try
			{
				MethodInfo methodInfo5 = G.M("Class51::" + item4);
				if (methodInfo5 != null)
				{
					h.Patch(methodInfo5, new HarmonyMethod(typeof(ColonyHud), "Sound_Prefix"));
					soundsPatched++;
				}
			}
			catch (Exception e5)
			{
				Log.Error("Colony HUD: patching the sound " + item4 + " failed", e5);
			}
		}
		try
		{
			MethodInfo methodInfo6 = G.M("Class51::method_26");
			if (methodInfo6 != null)
			{
				h.Patch(methodInfo6, null, new HarmonyMethod(typeof(ColonyHud), "Alert_Postfix"));
			}
		}
		catch (Exception e6)
		{
			Log.Error("Colony HUD: watching the alert sounds failed", e6);
		}
		Log.Info($"Colony HUD: veteran and desertion notices for their colony's player only ({quiet} of 2 methods, {soundsPatched} of 2 sound methods); desertion picks only the colony's own units ({_desertSites} unit lists)");
		bool counters = false;
		try
		{
			MethodInfo methodInfo2 = G.M("Class54::method_37");
			if (methodInfo2 != null)
			{
				h.Patch(methodInfo2, null, null, new HarmonyMethod(typeof(ColonyHud), "Counters_Transpiler"));
				counters = _countSites > 0;
			}
		}
		catch (Exception e2)
		{
			Log.Error("Colony HUD: patching the army counters failed", e2);
		}
		Log.Info($"Colony HUD: {n} announcement methods patched (shown to the entity's owner only with colonies on); army counters {(counters ? "count this player's units only with colonies on" : "NOT patched")}");
	}

	/// <summary>Class55.method_2/6/7/8 (entity first): skipped for another player's entity.</summary>
	private static bool Announce_Prefix(object __0, ref bool __result)
	{
		if (!Active || !(__0 is DXEntity dXEntity))
		{
			return true;
		}
		int num = Ownership.Of(dXEntity);
		if (num < 0 || num == Me)
		{
			return true;
		}
		__result = false;
		if (_hidden++ < 5)
		{
			Log.Info($"Colony HUD: an announcement about player {num}'s {dXEntity.GetType().Name} not shown here (player {Me})");
		}
		return false;
	}

	private static int _countSites;

	private static int _desertSites;

	/// <summary>On this thread: a veteran or desertion notice about another player's colony is being made.</summary>
	[ThreadStatic]
	private static bool _quiet;

	private static void Scope_Prefix(out bool __state)
	{
		__state = Active;
		if (__state)
		{
			SimContext.EnterVisual();
		}
	}

	/// <summary>The HUD's message queue and minimap marker: skipped for another colony's notice; else in visual scope.</summary>
	private static bool Hud_Prefix(out bool __state)
	{
		__state = false;
		if (!Active)
		{
			return true;
		}
		if (_quiet)
		{
			return false;
		}
		__state = true;
		SimContext.EnterVisual();
		return true;
	}

	private static Exception Scope_Finalizer(Exception __exception, bool __state)
	{
		if (__state)
		{
			SimContext.ExitVisual();
		}
		return __exception;
	}

	private static bool Sound_Prefix()
	{
		return !_quiet;
	}

	private static void Veteran_Prefix(object __instance, out bool __state)
	{
		__state = _quiet;
		if (Active && __instance is DXEntity e)
		{
			int num = Ownership.Of(e);
			if (num >= 0 && num != Me)
			{
				_quiet = true;
			}
		}
	}

	private static void Desert_Prefix(out bool __state)
	{
		__state = _quiet;
		if (Active)
		{
			int num = Math.Max(0, Ownership.Acting);
			if (num != Me)
			{
				_quiet = true;
			}
		}
	}

	private static int _alertsLogged;

	/// <summary>Diagnostic (the first 12 per run): the game's alert sound (Class51.method_26) - played (sound id) or not (0).</summary>
	private static void Alert_Postfix(object __0, object __1, int __result)
	{
		if (_alertsLogged < 12 && Session.LockstepRunning)
		{
			_alertsLogged++;
			Log.Info($"Alert sound: {__0} at {__1}: {((__result != 0) ? ("played (" + __result + ")") : "not played (on screen, too soon after the last one, muted or no sound)")}; quiet {_quiet}, visual {SimContext.InVisual}, thread {System.Threading.Thread.CurrentThread.ManagedThreadId}");
		}
	}

	private static void Quiet_Postfix(bool __state)
	{
		_quiet = __state;
	}

	private static Exception Quiet_Finalizer(Exception __exception, bool __state)
	{
		_quiet = __state;
		return __exception;
	}

	/// <summary>ZXLevelState.method_89: its EntitiesOfType&lt;Human&gt;() / &lt;Unit&gt;() lists give the acting colony's own.</summary>
	private static IEnumerable<CodeInstruction> Desert_Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo own = AccessTools.Method(typeof(ColonyHud), "OwnedOfType");
		foreach (CodeInstruction instruction in instructions)
		{
			if ((instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call) && instruction.operand is MethodInfo methodInfo && methodInfo.Name == "EntitiesOfType" && methodInfo.IsGenericMethod && methodInfo.GetParameters().Length == 0 && !methodInfo.IsStatic)
			{
				_desertSites++;
				yield return new CodeInstruction(OpCodes.Call, own.MakeGenericMethod(methodInfo.GetGenericArguments())).WithLabels(instruction.labels).WithBlocks(instruction.blocks);
			}
			else
			{
				yield return instruction;
			}
		}
	}

	/// <summary>With colonies on: the acting colony's entities of a type (unowned ones count for player 0).</summary>
	public static IEnumerable<T> OwnedOfType<T>(DXGame game) where T : DXEntity
	{
		IEnumerable<T> enumerable = game.EntitiesOfType<T>();
		if (!Active)
		{
			return enumerable;
		}
		int p = Math.Max(0, Ownership.Acting);
		return enumerable.Where(delegate(T e)
		{
			int num = Ownership.Of(e);
			return num == p || (num < 0 && p == 0);
		});
	}

	private static IEnumerable<CodeInstruction> Counters_Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo mine = AccessTools.Method(typeof(ColonyHud), "MineOfType");
		foreach (CodeInstruction instruction in instructions)
		{
			if ((instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call) && instruction.operand is MethodInfo methodInfo && methodInfo.Name == "EntitiesOfType" && methodInfo.GetParameters().Length == 1 && methodInfo.GetParameters()[0].ParameterType == typeof(Type) && !methodInfo.IsStatic)
			{
				_countSites++;
				yield return new CodeInstruction(OpCodes.Call, mine).WithLabels(instruction.labels).WithBlocks(instruction.blocks);
			}
			else
			{
				yield return instruction;
			}
		}
	}

	/// <summary>The army counters' entity list: with colonies on, this player's entities only (unowned ones count for player 0).</summary>
	public static IEnumerable<DXEntity> MineOfType(DXGame game, Type type)
	{
		IEnumerable<DXEntity> enumerable = game.EntitiesOfType(type);
		if (!Active)
		{
			return enumerable;
		}
		int me = Me;
		return enumerable.Where(delegate(DXEntity e)
		{
			int num = Ownership.Of(e);
			return num == me || (num < 0 && me == 0);
		});
	}
}
