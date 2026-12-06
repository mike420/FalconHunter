using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// The local player is hurt by a creature: their falcons go after it (the Defend Falconer setting). A player's damage is
/// applied in their own game, so this runs there, where their falcons are called from (see <see cref="ShoulderFalcon.Defend"/>).
/// </summary>
[HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
internal static class Character_ApplyDamage_FalconDefend
{
	private static void Postfix(Character __instance, HitData hit)
	{
		if (hit == null || !(MainConfig.defendEnabled?.Value ?? false) || __instance != Player.m_localPlayer)
		{
			return;
		}
		ShoulderFalcon.Defend(Player.m_localPlayer, hit.GetAttacker());
	}
}
