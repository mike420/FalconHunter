using UnityEngine;

namespace FalconHunter;

/// <summary>
/// A tamed falcon's level, from the kills it has made (saved with the falcon, so every game reads the same). Level 1 at
/// no kills; level L at Kills Per Level × (1 + 2 + ... + (L - 1)) kills, up to Max Level. Each level above 1 adds the
/// Damage, Health and Range Per Level settings. Kills are counted even with levelling off; while it is off every falcon
/// is level 1. (Not its stars: those are the game's own creature level, which this adds to.)
/// </summary>
internal static class FalconLevel
{
	internal const string ZDO_KILLS = "FH_kills";

	internal static bool Enabled => MainConfig.levellingEnabled?.Value ?? true;

	private static int KillsPerLevel => Mathf.Max(1, MainConfig.killsPerLevel?.Value ?? 5);

	private static int MaxLevel => Mathf.Max(1, MainConfig.maxLevel?.Value ?? 10);

	internal static int GetKills(Component falcon)
	{
		ZNetView view = falcon != null ? falcon.GetComponent<ZNetView>() : null;
		return view != null && view.IsValid() ? view.GetZDO().GetInt(ZDO_KILLS) : 0;
	}

	internal static int GetLevel(Component falcon) => Enabled ? LevelForKills(GetKills(falcon)) : 1;

	internal static int LevelForKills(int kills)
	{
		int level = 1;
		while (level < MaxLevel && kills >= KillsForLevel(level + 1))
		{
			level++;
		}
		return level;
	}

	private static int KillsForLevel(int level) => KillsPerLevel * (level - 1) * level / 2;

	/// <summary>Its strike damage multiplied by this.</summary>
	internal static float DamageMultiplier(Component falcon) => 1f + (MainConfig.damagePerLevel?.Value ?? 10f) / 100f * (GetLevel(falcon) - 1);

	/// <summary>Its maximum health multiplied by this.</summary>
	internal static float HealthMultiplier(Component falcon) => 1f + (MainConfig.healthPerLevel?.Value ?? 10f) / 100f * (GetLevel(falcon) - 1);

	/// <summary>Metres added to its hunt range.</summary>
	internal static float RangeBonus(Component falcon) => (MainConfig.rangePerLevel?.Value ?? 2f) * (GetLevel(falcon) - 1);

	/// <summary>
	/// A kill, counted in the game running the falcon. A level gained raises its health and is told to the player it
	/// follows (when that is this game's player), with the falcon's chirp.
	/// </summary>
	internal static void AddKill(Character falcon, Player player)
	{
		ZNetView view = falcon != null ? falcon.GetComponent<ZNetView>() : null;
		if (view == null || !view.IsValid() || !view.IsOwner())
		{
			return;
		}
		int levelBefore = GetLevel(falcon);
		view.GetZDO().Set(ZDO_KILLS, GetKills(falcon) + 1);
		int level = GetLevel(falcon);
		if (level <= levelBefore)
		{
			return;
		}
		Jotunn.Logger.LogDebug($"[FalconLevel] {falcon.name}: level {level} ({GetKills(falcon)} kills)");
		Humanoid_Awake_FalconHealth.ApplyTo(falcon);
		FalconNames.Tell(player, falcon, "levelup", level);
		ShoulderFalcon.PlayChirp(falcon);
	}
}
