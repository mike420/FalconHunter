using System;
using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

/// <summary>Every trader (Haldor, Hildir, the Bog Witch, and any a mod adds) sells the Falcon Egg, at the Egg Price setting.</summary>
[HarmonyPatch(typeof(Trader), "Start")]
internal static class Trader_Start_FalconEgg
{
	private static void Postfix(Trader __instance)
	{
		if (!MainConfig.Enabled || __instance.m_items == null || ObjectDB.instance == null)
		{
			return;
		}
		ItemDrop egg = ObjectDB.instance.GetItemPrefab(AddPrefabs.EggName)?.GetComponent<ItemDrop>();
		if (egg == null)
		{
			return;
		}
		foreach (Trader.TradeItem item in __instance.m_items)
		{
			if (IsEgg(item))
			{
				item.m_price = Price();
				return;
			}
		}
		// The game's shop reads the tooltip, name and buy effects of every item, so none are left unset
		__instance.m_items.Add(new Trader.TradeItem
		{
			m_prefab = egg,
			m_stack = 1,
			m_price = Price(),
			m_requiredGlobalKey = "",
			m_buyPlayerEffects = new EffectList(),
			m_name = "",
			m_tooltip = "",
			m_buyKey = "",
			m_incrementKey = ""
		});
	}

	/// <summary>The price changed (or came from the server): traders already in the world charge it too.</summary>
	internal static void OnPriceChanged(object sender, EventArgs e)
	{
		foreach (Trader trader in UnityEngine.Object.FindObjectsByType<Trader>(FindObjectsSortMode.None))
		{
			if (trader.m_items == null)
			{
				continue;
			}
			foreach (Trader.TradeItem item in trader.m_items)
			{
				if (IsEgg(item))
				{
					item.m_price = Price();
				}
			}
		}
	}

	private static int Price() => MainConfig.eggPrice?.Value ?? 50;

	private static bool IsEgg(Trader.TradeItem item) => item != null && item.m_prefab != null && item.m_prefab.name == AddPrefabs.EggName;
}
