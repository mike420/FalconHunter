using System.Collections.Generic;
using System.Linq;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// The Falconry Glove: a utility item that only looks, a leather glove made from a copy of the player's own left hand. Its models and icon are
/// built in the Unity project (FH_FalconryGlove_Model, FH_FalconryGlove_Icon); the item itself is made from Megingjord,
/// whose own models it takes the place of: "attach" on the ground, and "attach_skin" worn, which the game puts on the
/// body's bones when it is equipped (its mesh's bind poses are for those bones, in their order).
/// </summary>
internal static class FalconryGlove
{
	internal const string ItemName = "FH_FalconryGlove";
	private const string BaseItemName = "BeltStrength";
	private const string ModelName = "FH_FalconryGlove_Model";
	private const string IconName = "FH_FalconryGlove_Icon";

	/// <summary>Whether the player wears a falconry glove: a falcon only perches on a gloved arm.</summary>
	internal static bool IsWorn(Player player)
	{
		// (Read straight from the utility slot, where it is worn: this is asked every frame, so no list is made)
		ItemDrop.ItemData item = player != null ? player.m_utilityItem : null;
		return item != null && (item.m_dropPrefab != null ? item.m_dropPrefab.name == ItemName : item.m_shared.m_name == "$item_falconryglove");
	}

	public static void Add(AssetBundle bundle)
	{
		GameObject model = bundle.LoadAsset<GameObject>(ModelName);
		Sprite icon = bundle.LoadAsset<Sprite>(IconName);
		Transform ground = model != null ? model.transform.Find("attach") : null;
		Transform worn = model != null ? model.transform.Find("attach_skin") : null;
		SkinnedMeshRenderer wornRenderer = worn != null ? worn.GetComponent<SkinnedMeshRenderer>() : null;
		if (icon == null || ground == null || wornRenderer == null || wornRenderer.sharedMesh == null)
		{
			Jotunn.Logger.LogError("The falconry glove's models aren't all in the asset bundle: the glove isn't added.");
			return;
		}
		GameObject player = PrefabManager.Cache.GetPrefab<GameObject>("Player");
		SkinnedMeshRenderer body = player != null ? player.GetComponent<VisEquipment>()?.m_bodyModel : null;
		if (body == null || body.rootBone == null)
		{
			Jotunn.Logger.LogError("The player model wasn't found: the falconry glove isn't added.");
			return;
		}
		// The glove's bind poses are one per body bone, in the body's order
		if (wornRenderer.sharedMesh.bindposes.Length != body.bones.Length)
		{
			Jotunn.Logger.LogError($"The falconry glove is made for {wornRenderer.sharedMesh.bindposes.Length} bones but the player model has {body.bones.Length}: the glove isn't added.");
			return;
		}

		CustomItem item = new CustomItem(ItemName, BaseItemName, new ItemConfig
		{
			Name = "$item_falconryglove",
			Description = "$item_falconryglove_desc",
			Icons = new[] { icon },
			Weight = 1f,
			CraftingStation = CraftingStations.Workbench,
			MinStationLevel = 1,
			Requirements = new[]
			{
				new RequirementConfig { Item = "LeatherScraps", Amount = 6, Recover = true },
				new RequirementConfig { Item = "DeerHide", Amount = 2, Recover = true }
			}
		});
		if (item.ItemPrefab == null || item.ItemDrop == null)
		{
			Jotunn.Logger.LogError(BaseItemName + " wasn't found: the falconry glove isn't added.");
			return;
		}
		SetUpPrefab(item.ItemPrefab, ground.gameObject, worn.gameObject, body);
		SetUpItem(item.ItemDrop.m_itemData.m_shared);
		ItemManager.Instance.AddItem(item);
	}

	// Only looks: none of Megingjord's strength, armour or effects
	private static void SetUpItem(ItemDrop.ItemData.SharedData shared)
	{
		shared.m_equipStatusEffect = null;
		shared.m_setStatusEffect = null;
		shared.m_setName = "";
		shared.m_setSize = 0;
		shared.m_armor = 0f;
		shared.m_armorPerLevel = 0f;
		shared.m_maxQuality = 1;
		shared.m_useDurability = false;
		shared.m_movementModifier = 0f;
		shared.m_eitrRegenModifier = 0f;
		shared.m_homeItemsStaminaModifier = 0f;
		shared.m_heatResistanceModifier = 0f;
		shared.m_jumpStaminaModifier = 0f;
		shared.m_attackStaminaModifier = 0f;
		shared.m_blockStaminaModifier = 0f;
		shared.m_dodgeStaminaModifier = 0f;
		shared.m_swimStaminaModifier = 0f;
		shared.m_sneakStaminaModifier = 0f;
		shared.m_runStaminaModifier = 0f;
		shared.m_damageModifiers = new List<HitData.DamageModPair>();
		shared.m_equipEffect = new EffectList();
		shared.m_teleportable = true;
	}

	// Megingjord's models (on the ground and worn) and its glow go; the glove's take their place
	private static void SetUpPrefab(GameObject prefab, GameObject ground, GameObject worn, SkinnedMeshRenderer body)
	{
		int itemLayer = prefab.layer;
		foreach (Transform child in prefab.transform.Cast<Transform>().ToList())
		{
			if (child.name == "attach")
			{
				itemLayer = child.gameObject.layer;
			}
			Object.DestroyImmediate(child.gameObject);
		}
		// (The renderer can only go once its particle system has)
		foreach (ParticleSystem particles in prefab.GetComponents<ParticleSystem>())
		{
			Object.DestroyImmediate(particles);
		}
		foreach (ParticleSystemRenderer particles in prefab.GetComponents<ParticleSystemRenderer>())
		{
			Object.DestroyImmediate(particles);
		}
		LODGroup lod = prefab.GetComponent<LODGroup>();
		if (lod != null)
		{
			Object.DestroyImmediate(lod);
		}

		GameObject onGround = Object.Instantiate(ground, prefab.transform, false);
		onGround.name = "attach";
		onGround.layer = itemLayer;

		GameObject wornCopy = Object.Instantiate(worn, prefab.transform, false);
		wornCopy.name = "attach_skin";
		wornCopy.SetActive(false);
		// As the body's, which the game gives it again when it is worn: its bones and the box it is drawn within
		SkinnedMeshRenderer renderer = wornCopy.GetComponent<SkinnedMeshRenderer>();
		renderer.rootBone = body.rootBone;
		renderer.bones = body.bones;
		renderer.localBounds = body.localBounds;
	}
}
