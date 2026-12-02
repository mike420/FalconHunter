using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

[HarmonyPatch(typeof(Tameable), "Awake")]
internal static class Tameable_Awake_FalconTaming
{
	private static EffectList MakeEffects(params GameObject[] prefabs)
	{
		List<EffectList.EffectData> list = new List<EffectList.EffectData>();
		foreach (GameObject gameObject in prefabs)
		{
			if (gameObject != null)
			{
				list.Add(new EffectList.EffectData
				{
					m_prefab = gameObject,
					m_enabled = true
				});
			}
		}
		return new EffectList
		{
			m_effectPrefabs = list.ToArray()
		};
	}

	private static void Postfix(Tameable __instance)
	{
		if (!__instance.gameObject.name.StartsWith("FH_Falcon"))
		{
			return;
		}
		__instance.m_fedDuration = 600f;
		__instance.m_commandable = true;
		ZNetScene instance = ZNetScene.instance;
		if (instance != null)
		{
			// Visual only: taming, soothing and petting make no sound
			GameObject hearts = instance.GetPrefab(AddPrefabs.SilentTamedEffectName);
			GameObject love = instance.GetPrefab("vfx_boar_love");
			__instance.m_tamedEffect = MakeEffects(hearts);
			__instance.m_sootheEffect = MakeEffects(hearts);
			__instance.m_petEffect = MakeEffects(love);
			Jotunn.Logger.LogDebug("Falcon Tameable VFX: tamed=" + (hearts?.name ?? "none") + ", pet=" + (love?.name ?? "none") + ", no sound");
		}
		ApplySettings(__instance);
		if (__instance.GetComponent<ShoulderFalcon>() == null)
		{
			__instance.gameObject.AddComponent<ShoulderFalcon>();
		}
		Jotunn.Logger.LogDebug($"Falcon Tameable: taming={__instance.m_tamingTime}s, breeding={MainConfig.breedingEnabled?.Value}, shoulder-ready");
	}

	/// <summary>A Taming or Breeding setting changed (or came from the server): falcons already in the world take it too.</summary>
	internal static void OnSettingChanged(object sender, EventArgs e)
	{
		foreach (Character character in Character.GetAllCharacters())
		{
			Tameable tameable = character != null && character.gameObject.name.StartsWith("FH_Falcon") ? character.GetComponent<Tameable>() : null;
			if (tameable != null)
			{
				ApplySettings(tameable);
			}
		}
	}

	// Taming time, and breeding (on or off, and its settings)
	private static void ApplySettings(Tameable __instance)
	{
		__instance.m_tamingTime = MainConfig.tamingTime?.Value ?? 120f;
		Procreation procreation = __instance.GetComponent<Procreation>();
		ZNetScene instance = ZNetScene.instance;
		// What it lays: without it (the asset bundle not loaded) there is no breeding
		GameObject egg = instance != null ? instance.GetPrefab(AddPrefabs.EggName) : null;
		if (!(MainConfig.breedingEnabled?.Value ?? false) || egg == null)
		{
			if (procreation != null)
			{
				UnityEngine.Object.Destroy(procreation);
			}
			return;
		}
		if (procreation == null)
		{
			procreation = __instance.gameObject.AddComponent<Procreation>();
		}
		procreation.m_updateInterval = 10f;
		procreation.m_totalCheckRange = 20f;
		procreation.m_maxCreatures = MainConfig.breedingMaxNearby?.Value ?? 4;
		procreation.m_partnerCheckRange = 10f;
		procreation.m_pregnancyChance = 0.33f;
		procreation.m_pregnancyDuration = MainConfig.pregnancyDuration?.Value ?? 600f;
		procreation.m_requiredLovePoints = 2;
		procreation.m_spawnOffset = 1f;
		procreation.m_minOffspringLevel = 1;
		// A pregnant falcon lays an egg with its own stars as the egg's quality, and the egg hatches a falcon with
		// those stars when it hatches in a nesting box (FalconNestBox)
		procreation.m_offspring = egg;
		GameObject gameObject2 = instance.GetPrefab("vfx_boar_love");
		if (gameObject2 != null)
		{
			procreation.m_loveEffects = new EffectList
			{
				m_effectPrefabs = new EffectList.EffectData[1]
				{
					new EffectList.EffectData
					{
						m_prefab = gameObject2,
						m_enabled = true
					}
				}
			};
		}
	}
}
