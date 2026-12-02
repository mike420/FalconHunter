using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

[HarmonyPatch(typeof(Humanoid), "Awake")]
internal static class Humanoid_Awake_FalconFaction
{
	private static void Postfix(Humanoid __instance)
	{
		if (__instance.gameObject.name.StartsWith("FH_Falcon"))
		{
			__instance.m_faction = Character.Faction.AnimalsVeg;
			__instance.m_defaultItems = Array.Empty<GameObject>();
			ZNetScene instance = ZNetScene.instance;
			if (!(instance == null))
			{
				GameObject prefab = instance.GetPrefab("FH_SFX_Hit");
				GameObject gameObject = instance.GetPrefab("vfx_HitSparks") ?? instance.GetPrefab("vfx_clubhit");
				__instance.m_hitEffects = MakeEffects(prefab, gameObject);
				GameObject prefab2 = instance.GetPrefab("FH_SFX_Death");
				GameObject gameObject2 = FindVisualEffect(instance.GetPrefab("Boar")?.GetComponent<Humanoid>()?.m_deathEffects);
				__instance.m_deathEffects = MakeEffects(prefab2, gameObject2);
				Jotunn.Logger.LogDebug("Falcon VFX: hit=" + (gameObject?.name ?? "none") + ", death=" + (gameObject2?.name ?? "none"));
			}
		}
	}

	private static GameObject FindVisualEffect(EffectList effects)
	{
		if (effects?.m_effectPrefabs == null)
		{
			return null;
		}
		EffectList.EffectData[] effectPrefabs = effects.m_effectPrefabs;
		foreach (EffectList.EffectData effectData in effectPrefabs)
		{
			if (!(effectData.m_prefab == null) && effectData.m_prefab.GetComponentInChildren<ParticleSystem>(includeInactive: true) != null && effectData.m_prefab.GetComponent<AudioSource>() == null)
			{
				return effectData.m_prefab;
			}
		}
		return null;
	}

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
}
