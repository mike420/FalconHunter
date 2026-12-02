using System;
using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// A falcon's health (one star; more stars multiply it, as for any creature) from the Health setting. The game keeps a
/// creature's maximum health in its save data from when it spawned, so falcons already in the world are brought to the
/// setting too: when they load, and when the setting changes. Each keeps the same share of its health it had.
/// </summary>
[HarmonyPatch(typeof(Humanoid), "Awake")]
internal static class Humanoid_Awake_FalconHealth
{
	// Before the game sets up its maximum health (in Character.Awake, which Humanoid.Awake calls first)
	private static void Prefix(Humanoid __instance)
	{
		if (IsFalcon(__instance))
		{
			__instance.m_health = SettingHealth();
		}
	}

	private static void Postfix(Humanoid __instance)
	{
		if (IsFalcon(__instance))
		{
			Apply(__instance);
		}
	}

	internal static void OnHealthSettingChanged(object sender, EventArgs e)
	{
		float health = SettingHealth();
		foreach (Character character in Character.GetAllCharacters())
		{
			if (IsFalcon(character))
			{
				character.m_health = health;
				Apply(character);
			}
		}
	}

	private static float SettingHealth() => MainConfig.falconHealth?.Value ?? 40f;

	private static bool IsFalcon(Character character) => character != null && character.gameObject.name.StartsWith("FH_Falcon");

	// Only the owner writes its health
	private static void Apply(Character falcon)
	{
		ZNetView view = falcon.GetComponent<ZNetView>();
		if (view == null || !view.IsValid() || !view.IsOwner() || falcon.IsDead())
		{
			return;
		}
		float oldMax = falcon.GetMaxHealth();
		float newMax = falcon.GetMaxHealthBase() * falcon.GetLevel();
		if (oldMax <= 0f || Math.Abs(newMax - oldMax) < 0.01f)
		{
			return;
		}
		float share = falcon.GetHealth() / oldMax;
		falcon.SetMaxHealth(newMax);
		falcon.SetHealth(Math.Max(1f, share * newMax));
		Jotunn.Logger.LogDebug($"[FalconHunter] {falcon.name}: max health {oldMax:0} -> {newMax:0}");
	}
}
