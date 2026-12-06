using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

[HarmonyPatch(typeof(MonsterAI), "Awake")]
internal static class MonsterAI_Awake_FalconSetup
{
	private static void Postfix(MonsterAI __instance)
	{
		if (__instance.gameObject.name.StartsWith("FH_Falcon"))
		{
			SetupFalconAI(__instance);
			SetupFalconCharacter(__instance);
			// Before the flight, which looks it up as it starts
			if (__instance.GetComponent<FalconLoot>() == null)
			{
				__instance.gameObject.AddComponent<FalconLoot>();
			}
			if (__instance.GetComponent<FalconFlightBehavior>() == null)
			{
				__instance.gameObject.AddComponent<FalconFlightBehavior>();
			}
			if (__instance.GetComponent<FalconLevelLook>() == null)
			{
				__instance.gameObject.AddComponent<FalconLevelLook>();
			}
			if (__instance.GetComponent<FalconNestPerch>() == null)
			{
				__instance.gameObject.AddComponent<FalconNestPerch>();
			}
			if (__instance.GetComponent<FalconIdleVariety>() == null)
			{
				__instance.gameObject.AddComponent<FalconIdleVariety>();
			}
		}
	}

	private static void SetupFalconAI(MonsterAI ai)
	{
		ai.m_consumeRange = 2f;
		ai.m_consumeSearchInterval = 2f;
		ai.m_enableHuntPlayer = false;
		ai.m_attackPlayerObjects = false;
		ai.m_interceptTimeMax = 0f;
		ai.m_interceptTimeMin = 0f;
		ai.m_maxChaseDistance = 1f;
		ai.m_follow = null;
		ai.m_fleeIfNotAlerted = true;
		ai.m_fleeIfLowHealth = 1f;
		ai.m_viewRange = 10f;
		ai.m_viewAngle = 90f;
		ai.m_hearRange = 6f;
		ai.m_alertRange = 5f;
		// A wild falcon roams this far round where it spawned (near a player: AddPrefabs' spawn distances), so it is seen
		ai.m_randomMoveRange = FalconFlightBehavior.WildRoamRange;
		ZNetScene instance = ZNetScene.instance;
		if (instance != null)
		{
			GameObject prefab = instance.GetPrefab("FH_SFX_Chirp");
			if (prefab != null)
			{
				ai.m_idleSound = new EffectList
				{
					m_effectPrefabs = new EffectList.EffectData[1]
					{
						new EffectList.EffectData
						{
							m_prefab = prefab,
							m_enabled = true
						}
					}
				};
				// About one screech a minute: a check every 20 s with a 1 in 3 chance. The game starts this timer in
				// BaseAI.Awake, before this postfix, so it is restarted with the new interval (at a random point,
				// so falcons nearby don't screech together)
				ai.m_idleSoundInterval = 20f;
				ai.m_idleSoundChance = 0.33f;
				ai.CancelInvoke("DoIdleSound");
				ai.InvokeRepeating("DoIdleSound", Random.Range(5f, ai.m_idleSoundInterval), ai.m_idleSoundInterval);
				Jotunn.Logger.LogDebug("Falcon SFX: idle screech wired (every 20s, 33% chance)");
			}
			GameObject prefab2 = instance.GetPrefab("FH_SFX_Squawk");
			if (prefab2 != null)
			{
				ai.m_alertedEffects = new EffectList
				{
					m_effectPrefabs = new EffectList.EffectData[1]
					{
						new EffectList.EffectData
						{
							m_prefab = prefab2,
							m_enabled = true
						}
					}
				};
				Jotunn.Logger.LogDebug("Falcon SFX: alerted squawk wired");
			}
		}
		Jotunn.Logger.LogDebug("Falcon AI configured: randomFly=true, range=" + FalconFlightBehavior.WildRoamRange + ", airDuration=45, altitude=prefab(5/15/3), consumeSearchInterval=2, fleeIfNotAlerted=true, viewRange=10");
	}

	private static void SetupFalconCharacter(MonsterAI ai)
	{
		Character component = ai.GetComponent<Character>();
		if (!(component == null))
		{
			Jotunn.Logger.LogDebug($"Falcon Character: keeping prefab fly speeds (slow={component.m_flySlowSpeed}, fast={component.m_flyFastSpeed}, turn={component.m_flyTurnSpeed}, accel={component.m_acceleration})");
		}
	}
}
