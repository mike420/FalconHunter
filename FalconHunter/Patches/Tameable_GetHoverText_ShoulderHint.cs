using System;
using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// A tamed falcon's hover text: its name (given with the game's rename) in place of "Falcon", its level and kills, who it
/// follows (for everyone: in multiplayer, whose falcon it is), and, for a falcon this player commands, the Mount Key's tap (hunt) and hold (to or off the arm).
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
		string follow = component2 != null ? component2.GetFollowName() : "";
		// The Use key commands it (the game's Command: following someone, it stays; otherwise it follows you), so it says
		// that rather than the game's "Pet"
		string pet = "] " + Localization.instance.Localize("$hud_pet");
		int petAt = __result.IndexOf(pet, StringComparison.Ordinal);
		if (petAt >= 0)
		{
			string command = Translations.T(follow.Length > 0 ? "falcon_cmd_stay" : "falcon_cmd_follow");
			__result = __result.Substring(0, petAt) + "] " + command + __result.Substring(petAt + pet.Length);
		}
		if (follow.Length > 0)
		{
			// Under the first line ("Falcon ( Tame, Happy )") and the level
			string following = Translations.T("falcon_state_following") + " " + follow;
			int afterLevel = __result.IndexOf('\n');
			if (afterLevel >= 0 && FalconLevel.Enabled)
			{
				afterLevel = __result.IndexOf('\n', afterLevel + 1);
			}
			__result = afterLevel < 0 ? __result + "\n" + following : __result.Substring(0, afterLevel) + "\n" + following + __result.Substring(afterLevel);
		}
		// Only on a falcon this player's key commands: not one on another player's arm or following someone else
		if (!MainConfig.Enabled || component2 == null || component2.IsOnOtherPlayersArm || Player.m_localPlayer == null || (follow.Length > 0 && follow != Player.m_localPlayer.GetPlayerName()))
		{
			return;
		}
		string key = "[<color=yellow><b>" + ShoulderFalcon.GetKeyDisplayName() + "</b></color>]";
		// Tap: hunt; hold: set down from the arm, or call to it (only with a falconry glove on and no other falcon
		// on the arm: holding sends that one off)
		__result = __result + "\n" + key + " " + Localization.instance.Localize("$falcon_hunt");
		if (component2.IsOnShoulder || (ShoulderFalcon.MountedFalcon == null && FalconryGlove.IsWorn(Player.m_localPlayer)))
		{
			string hold = component2.IsOnShoulder ? "$falcon_dismount" : "$falcon_arm";
			__result = __result + "  |  " + Localization.instance.Localize("$falcon_hold") + " " + key + " " + Localization.instance.Localize(hold);
		}
	}
}
