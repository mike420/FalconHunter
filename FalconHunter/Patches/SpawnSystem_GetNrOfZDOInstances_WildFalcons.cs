using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// The Wild Spawns Maximum counts wild falcons only. The game counts every falcon in the area around a player before it
/// spawns more (by prefab, from their saved data), tamed ones too: with a few of the player's own falcons about (following,
/// on a perch, on the arm), wild ones never spawned. For falcons the count leaves out the tamed.
/// </summary>
[HarmonyPatch(typeof(SpawnSystem), nameof(SpawnSystem.GetNrOfZDOInstances))]
internal static class SpawnSystem_GetNrOfZDOInstances_WildFalcons
{
	private static int s_falconHash;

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
		int wild = 0;
		foreach (ZDO zdo in ZDOs)
		{
			if (zdo != null && zdo.GetPrefab() == s_falconHash && (!eventCreaturesOnly || zdo.GetBool(ZDOVars.s_eventCreature)) && !zdo.GetBool(ZDOVars.s_tamed))
			{
				wild++;
			}
		}
		__result = wild;
	}
}
