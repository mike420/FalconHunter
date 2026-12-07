using System;
using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// A falcon's health (one star; more stars multiply it, as for any creature) from the Health setting, with the bonus of
/// its level (<see cref="FalconLevel"/>). The game keeps a creature's maximum health in its save data from when it
/// spawned, so falcons already in the world are brought to the settings too: when they load, when a setting changes,
/// and when one gains a level. Each keeps the same share of its health it had.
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
			// Water doesn't hurt it (the game's Wet effect damages a creature that doesn't tolerate water, as the falcon's
			// prefab had it, so one that fell or landed in water died)
			__instance.m_tolerateWater = true;
		}
	}

	private static void Postfix(Humanoid __instance)
	{
		if (IsFalcon(__instance))
		{
			ApplyTo(__instance);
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
				ApplyTo(character);
			}
		}
	}

	private static float SettingHealth() => MainConfig.falconHealth?.Value ?? 40f;

	private static bool IsFalcon(Character character) => character != null && character.gameObject.name.StartsWith("FH_Falcon");

	// Only the owner writes its health
	internal static void ApplyTo(Character falcon)
	{
		ZNetView view = falcon.GetComponent<ZNetView>();
		if (view == null || !view.IsValid() || !view.IsOwner() || falcon.IsDead())
		{
			return;
		}
		float oldMax = falcon.GetMaxHealth();
		float newMax = falcon.GetMaxHealthBase() * falcon.GetLevel() * FalconLevel.HealthMultiplier(falcon);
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
