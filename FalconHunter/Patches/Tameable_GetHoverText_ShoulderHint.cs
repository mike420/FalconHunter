using HarmonyLib;

namespace FalconHunter;

[HarmonyPatch(typeof(Tameable), "GetHoverText")]
internal static class Tameable_GetHoverText_ShoulderHint
{
	private static void Postfix(Tameable __instance, ref string __result)
	{
		if (!__instance.gameObject.name.StartsWith("FH_Falcon"))
		{
			return;
		}
		Character component = __instance.GetComponent<Character>();
		if (!(component == null) && component.IsTamed())
		{
			ShoulderFalcon component2 = __instance.GetComponent<ShoulderFalcon>();
			// Only on a falcon this player's key commands: not one on another player's arm or following someone else
			string follow = component2 != null ? component2.GetFollowName() : "";
			if (component2 == null || component2.IsOnOtherPlayersArm || Player.m_localPlayer == null || (follow.Length > 0 && follow != Player.m_localPlayer.GetPlayerName()))
			{
				return;
			}
			string key = "[<color=yellow><b>" + ShoulderFalcon.GetKeyDisplayName() + "</b></color>]";
			// Tap: hunt; hold: set down from the arm, or call to it
			string hold = component2.IsOnShoulder ? "$falcon_dismount" : "$falcon_arm";
			__result = __result + "\n" + key + " " + Localization.instance.Localize("$falcon_hunt") + "  |  " + Localization.instance.Localize("$falcon_hold") + " " + key + " " + Localization.instance.Localize(hold);
		}
	}
}
