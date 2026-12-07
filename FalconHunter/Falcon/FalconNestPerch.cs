using System.Collections.Generic;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// A falcon on a perch: one that hatched onto a nesting box's, or one set down off the arm onto an aviary's. It sits
/// there, held still and facing the way the perch faces (<see cref="IFalconPerchHolder.PerchFacing"/>), until a player
/// calls it (the Mount Key: tap to hunt, hold for the arm; or the Use key, to follow). Which piece (its kind, and where it
/// stands) and perch it is on is saved with the falcon, so every game shows it there, and it is still there after the
/// world is loaded again. (Not by the piece's ZDOID: the game numbers every object anew each time the world loads.)
/// </summary>
public class FalconNestPerch : MonoBehaviour
{
	private const string ZDO_PERCHED = "FH_perched";
	private const string ZDO_NEST_POS = "FH_perch_nest_pos";
	private const string ZDO_PERCH = "FH_perch_index";
	// Which kind of piece (its prefab's hash): saved from when aviaries came in, so none saved means a nesting box
	private const string ZDO_PERCH_PIECE = "FH_perch_piece";

	// The piece is the one of its kind standing this close to the saved spot
	private const float NestMatchDistance = 0.3f;

	// Leaving the perch, it flies this far out the front (and this far up) before it goes on (FalconFlightBehavior.SetPerchExit)
	private const float PerchExitDistance = 2.5f;
	private const float PerchExitRise = 0.3f;

	// How often it looks for its box while the box isn't found, and how many looks in a row without the box in the
	// game's data before the box counts as gone (that data can arrive a moment after the falcon's, as the world loads)
	private const float NestSearchInterval = 1f;
	private const int NestMissingChecks = 3;

	// A hungry falcon on its perch eats food lying, or in a chest, this near (EatWhilePerched), looking this often
	private const float PerchFoodRange = 10f;
	private const float PerchEatInterval = 2f;
	private static int s_itemMask;
	private static int s_chestMask;
	private static int ItemMask => s_itemMask != 0 ? s_itemMask : (s_itemMask = LayerMask.GetMask("item"));
	// (Chests are building pieces; a cart's is a vehicle)
	private static int ChestMask => s_chestMask != 0 ? s_chestMask : (s_chestMask = LayerMask.GetMask("Default", "piece", "piece_nonsolid", "vehicle"));
	private static readonly HashSet<Container> s_chests = new HashSet<Container>();
	private Tameable m_tameable;
	private float m_eatTimer;

	private static int s_nestPrefabHash;
	private static int s_aviaryPrefabHash;

	// The falconry hood (the prefab's inactive child, skinned to the head): worn while it sits on an aviary perch, in every
	// game (from its saved data). Not found (an older asset bundle): nothing is shown
	private const string HoodName = "Hood";
	private GameObject m_hood;
	private bool m_hoodLooked;
	private static readonly List<ZDO> s_sectorZdos = new List<ZDO>();

	private ZNetView m_nview;
	private Character m_character;
	private MonsterAI m_ai;
	private Rigidbody m_body;
	private ShoulderFalcon m_shoulder;
	private Animator m_animator;

	// Held on the perch in this game
	private bool m_holding;

	// Its piece (a nesting box or an aviary), once found loaded in this game
	private MonoBehaviour m_nest;
	private float m_nextNestSearch;
	private int m_nestMissing;

	private void Awake()
	{
		m_nview = GetComponent<ZNetView>();
		m_character = GetComponent<Character>();
		m_ai = GetComponent<MonsterAI>();
		m_body = GetComponent<Rigidbody>();
		Transform visual = transform.Find("Visual");
		m_animator = visual != null ? visual.GetComponent<Animator>() : null;
	}

	private void Start()
	{
		m_shoulder = GetComponent<ShoulderFalcon>();
	}

	/// <summary>Sits the falcon (in the game running it) on this nesting box's or aviary's perch, at once.</summary>
	internal void PerchOn<T>(T nest, int perch) where T : MonoBehaviour, IFalconPerchHolder
	{
		ZNetView nestView = nest != null ? nest.GetComponent<ZNetView>() : null;
		if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner() || nestView == null || !nestView.IsValid())
		{
			return;
		}
		EnsureTamed();
		m_nview.GetZDO().Set(ZDO_PERCHED, value: true);
		m_nview.GetZDO().Set(ZDO_NEST_POS, nest.transform.position);
		m_nview.GetZDO().Set(ZDO_PERCH, perch);
		m_nview.GetZDO().Set(ZDO_PERCH_PIECE, nestView.GetZDO().GetPrefab());
		m_nest = nest;
		m_nestMissing = 0;
		Hold(FindPerch(out IFalconPerchHolder box), box);
	}

	/// <summary>
	/// A falcon on a perch is tamed (in the game running it): one hatched there, one set down off the arm, and any found
	/// on a perch wild (as a world from an older version can have). Without the game's tamed message or count: only the
	/// saved state, as taming would set it.
	/// </summary>
	internal void EnsureTamed()
	{
		if (m_character == null || m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner() || m_character.IsTamed())
		{
			return;
		}
		if (m_ai != null)
		{
			m_ai.MakeTame();
		}
		if (!m_character.m_tamed)
		{
			m_character.m_tamed = true;
			m_nview.GetZDO().Set(ZDOVars.s_tamed, value: true);
		}
		Jotunn.Logger.LogDebug("[NestPerch] " + name + " tamed (hatched, or found wild on a perch)");
	}

	/// <summary>Off the perch (called by a player, in the game running it): free to move again.</summary>
	internal void Release()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		if (m_nview.IsOwner() && IsPerched())
		{
			// Out the front first, the way it faces on the perch, and a little up (an aviary's roof and walls are round it)
			Transform perch = FindPerch(out IFalconPerchHolder box);
			if (perch != null && box != null)
			{
				Vector3 exit = box.PerchPosition(perch) + box.PerchFacing(perch) * Vector3.forward * PerchExitDistance + Vector3.up * PerchExitRise;
				GetComponent<FalconFlightBehavior>()?.SetPerchExit(exit);
			}
		}
		m_nest = null;
		m_nestMissing = 0;
		if (m_nview.IsOwner() && m_nview.GetZDO().GetBool(ZDO_PERCHED))
		{
			m_nview.GetZDO().Set(ZDO_PERCHED, value: false);
			Jotunn.Logger.LogDebug("[NestPerch] " + name + " off the perch");
		}
		LetGo();
	}

	/// <summary>Sitting on a nesting box's or an aviary's perch.</summary>
	internal bool IsPerched()
	{
		return m_nview != null && m_nview.IsValid() && m_nview.GetZDO().GetBool(ZDO_PERCHED);
	}

	private void Update()
	{
		UpdateHood();
		if (!IsPerched())
		{
			LetGo();
			return;
		}
		if (!m_nview.IsOwner())
		{
			// Run by another game (or by none yet, for a moment as the world loads): that game holds it on the perch,
			// and the game's syncing shows it there here. Its physics isn't frozen in this game, where the syncing
			// sets its body's speed, which a frozen (kinematic) body doesn't take
			LetGo();
			return;
		}
		if (m_ai != null && m_ai.GetFollowTarget() != null)
		{
			// Told to follow (the Use key on it): it takes off from the perch (rather than stepping off it) and flies
			// round the player it follows
			Release();
			GetComponent<FalconFlightBehavior>()?.CommandTakeoff();
			return;
		}
		Transform perch = FindPerch(out IFalconPerchHolder box);
		if (box == null && m_nestMissing >= NestMissingChecks)
		{
			// Its box (or aviary) was destroyed: the game running it lets it go
			Release();
			return;
		}
		EnsureTamed();
		// (Its box not loaded yet, as the world loads: held where it is, which is where it was saved, on the perch)
		Hold(perch, box);
		EatWhilePerched();
	}

	private void UpdateHood()
	{
		if (!m_hoodLooked)
		{
			m_hoodLooked = true;
			foreach (Transform child in GetComponentsInChildren<Transform>(true))
			{
				if (child.name == HoodName)
				{
					m_hood = child.gameObject;
					break;
				}
			}
		}
		if (m_hood == null)
		{
			return;
		}
		if (s_aviaryPrefabHash == 0)
		{
			s_aviaryPrefabHash = AddPrefabs.AviaryName.GetStableHashCode();
		}
		bool wear = IsPerched() && m_nview.GetZDO().GetInt(ZDO_PERCH_PIECE) == s_aviaryPrefabHash && m_character != null && !m_character.IsDead();
		if (m_hood.activeSelf != wear)
		{
			m_hood.SetActive(wear);
		}
	}

	// Hungry on its perch (in the game running it, which holds it there): it eats food lying within PerchFoodRange, or
	// takes it from a chest that near, without leaving the perch, as the game's own eating needs it to walk to the food.
	// A chest only when this game runs it and nobody has it open (as the game itself gives a chest to whoever opens it),
	// and only one the player of this game could open (not a private one of someone else's, nor behind another's ward)
	private void EatWhilePerched()
	{
		m_eatTimer -= Time.deltaTime;
		if (m_eatTimer > 0f)
		{
			return;
		}
		m_eatTimer = PerchEatInterval;
		if (!WantsToEat())
		{
			return;
		}
		if (!EatFromGround())
		{
			EatFromChest();
		}
	}

	// Tamed, alive and hungry, and something it eats
	private bool WantsToEat()
	{
		if (m_tameable == null)
		{
			m_tameable = GetComponent<Tameable>();
		}
		return m_ai != null && m_ai.m_consumeItems != null && m_ai.m_consumeItems.Count > 0 && m_character != null && !m_character.IsDead()
			&& m_character.IsTamed() && m_tameable != null && m_tameable.IsHungry();
	}

	/// <summary>
	/// On a player's arm (in the game running it, that player's): hungry, it eats one piece of its food from that player's
	/// inventory, as on a perch it eats from a chest (fed and healed). False: not hungry, or nothing there it eats.
	/// </summary>
	internal bool EatFromInventory(Player player)
	{
		Inventory inventory = player != null ? player.GetInventory() : null;
		if (inventory == null || !WantsToEat())
		{
			return false;
		}
		foreach (ItemDrop.ItemData item in inventory.GetAllItems())
		{
			if (CanEat(item))
			{
				ItemDrop food = item.m_dropPrefab != null ? item.m_dropPrefab.GetComponent<ItemDrop>() : null;
				string name = item.m_shared.m_name;
				inventory.RemoveItem(item, 1);
				Eaten(food, "on the arm, from " + player.GetPlayerName() + "'s inventory (" + name + ")");
				return true;
			}
		}
		return false;
	}

	private bool EatFromGround()
	{
		ItemDrop nearest = null;
		float nearestDistance = float.MaxValue;
		foreach (Collider collider in Physics.OverlapSphere(transform.position, PerchFoodRange, ItemMask))
		{
			ItemDrop item = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<ItemDrop>() : null;
			ZNetView view = item != null ? item.GetComponent<ZNetView>() : null;
			// (Not one a falcon is carrying back from a hunt)
			if (view == null || !view.IsValid() || !CanEat(item.m_itemData) || FalconLoot.IsClaimed(item))
			{
				continue;
			}
			float distance = Vector3.Distance(transform.position, item.transform.position);
			if (distance < nearestDistance)
			{
				nearest = item;
				nearestDistance = distance;
			}
		}
		if (nearest == null)
		{
			return false;
		}
		// (Not run by this game: the game asks for it, and it is eaten at the next look)
		if (nearest.RemoveOne())
		{
			Eaten(nearest, "from the ground");
		}
		return true;
	}

	private void EatFromChest()
	{
		Player player = Player.m_localPlayer;
		long playerId = Game.instance != null ? Game.instance.GetPlayerProfile().GetPlayerID() : 0L;
		s_chests.Clear();
		foreach (Collider collider in Physics.OverlapSphere(transform.position, PerchFoodRange, ChestMask))
		{
			Container chest = collider.GetComponentInParent<Container>();
			if (chest == null || !s_chests.Add(chest))
			{
				continue;
			}
			ZNetView view = chest.GetComponent<ZNetView>();
			// (A tombstone is a chest too: a dead player's belongings are left alone)
			if (view == null || !view.IsValid() || !view.IsOwner() || chest.IsInUse() || (chest.m_wagon != null && chest.m_wagon.InUse())
				|| chest.GetComponent<TombStone>() != null || player == null || !chest.CheckAccess(playerId)
				|| !PrivateArea.CheckAccess(chest.transform.position, 0f, flash: false))
			{
				continue;
			}
			Inventory inventory = chest.GetInventory();
			if (inventory == null)
			{
				continue;
			}
			foreach (ItemDrop.ItemData item in inventory.GetAllItems())
			{
				if (CanEat(item))
				{
					// (Taken out as the game takes it, which saves the chest)
					ItemDrop food = item.m_dropPrefab != null ? item.m_dropPrefab.GetComponent<ItemDrop>() : null;
					string name = item.m_shared.m_name;
					inventory.RemoveItem(item, 1);
					Eaten(food, "from " + chest.m_name + " (" + name + ")");
					s_chests.Clear();
					return;
				}
			}
		}
		s_chests.Clear();
	}

	private bool CanEat(ItemDrop.ItemData item)
	{
		if (item == null)
		{
			return false;
		}
		foreach (ItemDrop food in m_ai.m_consumeItems)
		{
			if (food != null && food.m_itemData.m_shared.m_name == item.m_shared.m_name)
			{
				return true;
			}
		}
		return false;
	}

	// As the game's own eating does: what eating does for it (fed, and healed: Tameable, Falcon_Healing), the eating
	// sound, and its eating animation
	private void Eaten(ItemDrop food, string where)
	{
		m_ai.m_onConsumedItem?.Invoke(food);
		if (m_character is Humanoid humanoid)
		{
			humanoid.m_consumeItemEffects.Create(transform.position, Quaternion.identity);
		}
		if (m_animator != null)
		{
			m_animator.SetTrigger("consume");
		}
		Jotunn.Logger.LogDebug("[NestPerch] " + name + " ate, " + where);
	}

	// Its piece, if it is loaded in this game. While it isn't, the game's data for the piece's zone is searched (at most
	// once a NestSearchInterval) for a piece of its kind at the saved spot: found, it is waited for; not found, that counts
	// toward the piece being gone.
	private IFalconPerchHolder GetNest()
	{
		if (m_nest != null)
		{
			return m_nest as IFalconPerchHolder;
		}
		if (Time.time < m_nextNestSearch || ZDOMan.instance == null || ZNetScene.instance == null)
		{
			return null;
		}
		m_nextNestSearch = Time.time + NestSearchInterval;
		ZDO nestZdo = FindNestZDO();
		if (nestZdo == null)
		{
			m_nestMissing++;
			return null;
		}
		m_nestMissing = 0;
		ZNetView nestView = ZNetScene.instance.FindInstance(nestZdo);
		m_nest = nestView != null ? nestView.GetComponent<IFalconPerchHolder>() as MonoBehaviour : null;
		// (Unity's own null check: a component that is gone counts as none)
		return m_nest != null ? m_nest as IFalconPerchHolder : null;
	}

	// The piece of its kind standing at the saved spot, in the game's data for its zone (null: none there)
	private ZDO FindNestZDO()
	{
		if (s_nestPrefabHash == 0)
		{
			s_nestPrefabHash = AddPrefabs.NestBoxName.GetStableHashCode();
		}
		int piece = m_nview.GetZDO().GetInt(ZDO_PERCH_PIECE, s_nestPrefabHash);
		Vector3 nestPosition = m_nview.GetZDO().GetVec3(ZDO_NEST_POS, Vector3.zero);
		s_sectorZdos.Clear();
		ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(nestPosition), new SimulationDistance(0, 0), s_sectorZdos);
		ZDO found = null;
		foreach (ZDO zdo in s_sectorZdos)
		{
			if (zdo != null && zdo.GetPrefab() == piece && (zdo.GetPosition() - nestPosition).sqrMagnitude < NestMatchDistance * NestMatchDistance)
			{
				found = zdo;
				break;
			}
		}
		s_sectorZdos.Clear();
		return found;
	}

	// Kept exactly on the perch after anything else has moved it this frame
	private void LateUpdate()
	{
		if (m_holding && IsPerched() && m_nview.IsOwner())
		{
			Transform perch = FindPerch(out IFalconPerchHolder box);
			if (perch != null)
			{
				Place(perch, box);
			}
		}
	}

	private Transform FindPerch(out IFalconPerchHolder box)
	{
		box = GetNest();
		return box?.GetPerch(m_nview.GetZDO().GetInt(ZDO_PERCH));
	}

	// Held still: no movement of its own and no physics, on the perch (when its box is found). Its AI stays on, so
	// the game still counts it as a falcon (breeding's Max Nearby, wild spawns), but with its movement off it can't
	// move it, and it follows nobody
	private void Hold(Transform perch, IFalconPerchHolder box)
	{
		if (m_shoulder != null && (m_shoulder.IsOnShoulder || m_shoulder.IsOnOtherPlayersArm))
		{
			return;
		}
		if (m_character != null)
		{
			m_character.m_flying = false;
			if (m_character.enabled)
			{
				m_character.enabled = false;
			}
		}
		if (m_body != null && !m_body.isKinematic)
		{
			m_body.linearVelocity = Vector3.zero;
			m_body.angularVelocity = Vector3.zero;
			m_body.isKinematic = true;
			m_body.useGravity = false;
		}
		if (!m_holding)
		{
			m_holding = true;
			if (m_animator != null)
			{
				m_animator.SetBool("flying", value: false);
				m_animator.SetFloat("forward_speed", 0f);
				m_animator.SetFloat("anim_speed", 1f);
			}
		}
		if (perch != null && box != null)
		{
			Place(perch, box);
		}
	}

	// On the perch, facing the way its piece says
	private void Place(Transform perch, IFalconPerchHolder box)
	{
		transform.SetPositionAndRotation(box.PerchPosition(perch), box.PerchFacing(perch));
	}

	// Free again (unless it has just gone onto someone's arm, which holds it its own way)
	private void LetGo()
	{
		if (!m_holding)
		{
			return;
		}
		m_holding = false;
		if (m_shoulder != null && (m_shoulder.IsOnShoulder || m_shoulder.IsOnOtherPlayersArm))
		{
			return;
		}
		// In another game (it is now run elsewhere) the game's syncing keeps its gravity off, as FalconFlightBehavior
		// does while it flies
		bool runElsewhere = m_nview != null && m_nview.IsValid() && !m_nview.IsOwner();
		if (m_character != null)
		{
			m_character.enabled = true;
		}
		if (m_body != null)
		{
			m_body.isKinematic = false;
			m_body.useGravity = !runElsewhere;
		}
	}
}
