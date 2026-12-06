using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// What the Wild Spawns Maximum counts. The game counts every falcon in the area round a player (about 160 m each way),
/// before it spawns more. For falcons that count is made of the wild ones near a player only (<see cref="NearRange"/>):
/// not tamed falcons (following, perched, on an arm), nor wild ones far off, which (out of the game's simulation range,
/// frozen where they are) would stop any falcon spawning near the player where it can be seen and tamed. So wild ones
/// don't build up over the whole area, the count is the Maximum (spawning stops) once there are three times the Maximum wild
/// ones in the area.
/// </summary>
[HarmonyPatch(typeof(SpawnSystem), nameof(SpawnSystem.GetNrOfZDOInstances))]
internal static class SpawnSystem_GetNrOfZDOInstances_WildFalcons
{
	// Wild falcons this near a player count toward the Maximum (across the ground); with this many times the Maximum wild
	// ones in the whole area, spawning stops
	private const int AreaCeiling = 3;
	private const float NearRange = 80f;

	private static int s_falconHash;
	private static readonly List<Vector3> s_players = new List<Vector3>();

	// (Only for the spawn lists' checks, now and then, so the prefab's name is read here)
	private static void Postfix(GameObject prefab, List<ZDO> ZDOs, bool eventCreaturesOnly, ref int __result)
	{
		if (__result == 0 || prefab == null || ZDOs == null || prefab.name != AddPrefabs.FalconName)
		{
			return;
		}
		if (s_falconHash == 0)
		{
			s_falconHash = AddPrefabs.FalconName.GetStableHashCode();
		}
		s_players.Clear();
		foreach (Player player in Player.GetAllPlayers())
		{
			if (player != null)
			{
				s_players.Add(player.transform.position);
			}
		}
		int wild = 0;
		int near = 0;
		foreach (ZDO zdo in ZDOs)
		{
			if (zdo == null || zdo.GetPrefab() != s_falconHash || (eventCreaturesOnly && !zdo.GetBool(ZDOVars.s_eventCreature)) || zdo.GetBool(ZDOVars.s_tamed))
			{
				continue;
			}
			wild++;
			Vector3 position = zdo.GetPosition();
			foreach (Vector3 player in s_players)
			{
				if (Utils.DistanceXZ(position, player) <= NearRange)
				{
					near++;
					break;
				}
			}
		}
		int maximum = MainConfig.spawnMaximum?.Value ?? 4;
		int count = wild >= maximum * AreaCeiling ? maximum : near;
		Jotunn.Logger.LogDebug($"[WildSpawn] falcons round the player: {__result}, wild {wild}, wild within {NearRange:F0} m {near}: counted {count} of the Maximum {maximum}");
		__result = count;
	}
}
