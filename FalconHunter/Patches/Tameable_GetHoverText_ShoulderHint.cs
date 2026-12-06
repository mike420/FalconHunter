using System;
using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// A tamed falcon's hover text: its name (given with the game's rename) in place of "Falcon", its level and kills, and,
/// for a falcon this player commands, the Mount Key's tap (hunt) and hold (to or off the arm).
/// </summary>
[HarmonyPatch(typeof(Tameable), "GetHoverText")]
internal static class Tameable_GetHoverText_ShoulderHint
{
	private static void Postfix(Tameable __instance, ref string __result)
	{
		if (!__instance.gameObject.name.StartsWith("FH_Falcon") || string.IsNullOrEmpty(__result))
		{
			return;
		}
		Character component = __instance.GetComponent<Character>();
		if (component == null || !component.IsTamed())
		{
			return;
		}
		// The game's text starts with the creature's name ("Falcon ( Tame, Happy )")
		string name = FalconNames.GetName(__instance);
		string species = __instance.GetName();
		if (name.Length > 0 && species.Length > 0 && __result.StartsWith(species, StringComparison.Ordinal))
		{
			__result = name + __result.Substring(species.Length);
		}
		if (FalconLevel.Enabled)
		{
			string level = Translations.T("falcon_level_line", FalconLevel.GetLevel(__instance), FalconLevel.GetKills(__instance));
			int lineEnd = __result.IndexOf('\n');
			__result = lineEnd < 0 ? __result + "\n" + level : __result.Substring(0, lineEnd) + "\n" + level + __result.Substring(lineEnd);
		}
		ShoulderFalcon component2 = __instance.GetComponent<ShoulderFalcon>();
		// Only on a falcon this player's key commands: not one on another player's arm or following someone else
		string follow = component2 != null ? component2.GetFollowName() : "";
		if (component2 == null || component2.IsOnOtherPlayersArm || Player.m_localPlayer == null || (follow.Length > 0 && follow != Player.m_localPlayer.GetPlayerName()))
		{
			return;
		}
		string key = "[<color=yellow><b>" + ShoulderFalcon.GetKeyDisplayName() + "</b></color>]";
		// Tap: hunt; hold: set down from the arm, or call to it (only with a falconry glove on)
		__result = __result + "\n" + key + " " + Localization.instance.Localize("$falcon_hunt");
		if (component2.IsOnShoulder || FalconryGlove.IsWorn(Player.m_localPlayer))
		{
			string hold = component2.IsOnShoulder ? "$falcon_dismount" : "$falcon_arm";
			__result = __result + "  |  " + Localization.instance.Localize("$falcon_hold") + " " + key + " " + Localization.instance.Localize(hold);
		}
	}
}
