using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

[HarmonyPatch(typeof(MonsterAI), "FindClosestConsumableItem")]
internal static class MonsterAI_FindClosestConsumableItem_FalconFix
{
	private static bool Prefix(MonsterAI __instance, float maxRange, ref ItemDrop __result)
	{
		// (Every creature that eats: a set lookup, not the object's name)
		if (!FalconFlightBehavior.IsFalcon(__instance.m_character))
		{
			return true;
		}
		Character component = __instance.GetComponent<Character>();
		if (component != null && component.m_flying)
		{
			__result = null;
			return false;
		}
		int mask = LayerMask.GetMask("item");
		Collider[] array = Physics.OverlapSphere(__instance.transform.position, maxRange, mask);
		ItemDrop itemDrop = null;
		float num = 999999f;
		Collider[] array2 = array;
		foreach (Collider collider in array2)
		{
			if (!collider.attachedRigidbody)
			{
				continue;
			}
			ItemDrop component2 = collider.attachedRigidbody.GetComponent<ItemDrop>();
			if (component2 == null)
			{
				continue;
			}
			ZNetView component3 = component2.GetComponent<ZNetView>();
			if (component3 == null || !component3.IsValid())
			{
				continue;
			}
			bool flag = false;
			foreach (ItemDrop consumeItem in __instance.m_consumeItems)
			{
				if (consumeItem != null && component2.m_itemData.m_shared.m_name == consumeItem.m_itemData.m_shared.m_name)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				float num2 = Vector3.Distance(component2.transform.position, __instance.transform.position);
				if (num2 < num)
				{
					itemDrop = component2;
					num = num2;
				}
			}
		}
		__result = itemDrop;
		return false;
	}
}
