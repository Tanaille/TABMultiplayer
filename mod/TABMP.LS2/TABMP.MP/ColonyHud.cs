using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DXVision;
using HarmonyLib;
using TABMP.Game;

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
