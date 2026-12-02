using HarmonyLib;

namespace FalconHunter;

[HarmonyPatch(typeof(ItemDrop), "Awake")]
internal static class ItemDrop_Awake_FalconEgg
{
	private static void Postfix(ItemDrop __instance)
	{
		if (__instance.m_itemData?.m_shared?.m_name == "$item_falconegg" && __instance.GetComponent<FalconEggInWater>() == null)
		{
			__instance.gameObject.AddComponent<FalconEggInWater>();
		}
	}
}
