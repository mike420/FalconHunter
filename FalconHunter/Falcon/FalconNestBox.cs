using System;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// The falcon nesting box: its builder places Falcon Eggs in it with the Use key (or by using an egg on it), up to
/// <see cref="MaxEggs"/>, each at a random spot on its gravel. An egg hatches after the Hatch Time setting into a tamed
/// falcon (with the stars the egg had) on one of its three perches, where it waits until a player calls it. Eggs only hatch here. The eggs are kept in the
/// box's own save data, and drop as items if the box is destroyed.
/// </summary>
public class FalconNestBox : MonoBehaviour, Hoverable, Interactable, IFalconPerchHolder
{
	internal const int MaxEggs = 3;

	private const string EggItemName = "$item_falconegg";
	private const string GravelName = "nest_box_gravel";
	private static readonly string[] PerchNames = { "perch_point_01", "perch_point_02", "perch_point_03" };

	// How often the owner checks for hatching, and every game for eggs to show
	private const float CheckInterval = 0.5f;

	// A perch is taken when a falcon is this close to it
	private const float PerchTakenDistance = 0.4f;

	// With every perch taken, a falcon hatches on the ground this far in front of the box
	private const float GroundSpawnDistance = 1.5f;

	private static int s_groundMask;

	private static int GroundMask => s_groundMask != 0 ? s_groundMask : (s_groundMask = LayerMask.GetMask("Default", "static_solid", "terrain", "piece", "vehicle"));

	// Each egg's slot in the box's save data: when it was placed (0: the slot is empty), its stars (quality), where it
	// lies (in the box's own space) and which way it is turned
	private static readonly string[] TimeKeys = SlotKeys("time");
	private static readonly string[] QualityKeys = SlotKeys("quality");
	private static readonly string[] PositionKeys = SlotKeys("pos");
	private static readonly string[] YawKeys = SlotKeys("yaw");

	private ZNetView m_nview;
	private Piece m_piece;
	private Transform[] m_perches;
	// The top of the gravel, as points in the box's own space
	private Vector3[] m_gravel;
	private readonly GameObject[] m_eggVisuals = new GameObject[MaxEggs];
	private uint m_shownRevision = uint.MaxValue;
	private float m_checkTimer;

	private static string[] SlotKeys(string name)
	{
		string[] keys = new string[MaxEggs];
		for (int i = 0; i < MaxEggs; i++)
		{
			keys[i] = "FH_nest_egg" + i + "_" + name;
		}
		return keys;
	}

	private static float HatchTime => MainConfig.hatchTime?.Value ?? 120f;

	private void Awake()
	{
		m_nview = GetComponent<ZNetView>();
		m_piece = GetComponent<Piece>();
		// The building ghost has no save data: it only shows the box
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		m_perches = new Transform[PerchNames.Length];
		for (int i = 0; i < PerchNames.Length; i++)
		{
			m_perches[i] = FindChild(transform, PerchNames[i]);
		}
		m_gravel = ReadGravel();
		m_nview.Register<int>("FH_NestAddEgg", RPC_AddEgg);
		WearNTear wear = GetComponent<WearNTear>();
		if (wear != null)
		{
			wear.m_onDestroyed += OnBoxDestroyed;
		}
		m_checkTimer = UnityEngine.Random.Range(0f, CheckInterval);
	}

	private void Update()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		m_checkTimer -= Time.deltaTime;
		if (m_checkTimer > 0f)
		{
			return;
		}
		m_checkTimer = CheckInterval;
		if (m_nview.IsOwner())
		{
			HatchDueEggs();
		}
		ShowEggs();
	}

	private void OnDestroy()
	{
		for (int i = 0; i < MaxEggs; i++)
		{
			if (m_eggVisuals[i] != null)
			{
				Destroy(m_eggVisuals[i]);
			}
		}
	}

	// ----- Placing eggs -----

	public bool Interact(Humanoid user, bool hold, bool alt)
	{
		if (hold)
		{
			return false;
		}
		ItemDrop.ItemData egg = FindEgg(user);
		if (!CanPlace(user, egg != null))
		{
			return false;
		}
		return PlaceEgg(user, egg);
	}

	public bool UseItem(Humanoid user, ItemDrop.ItemData item)
	{
		if (item == null || item.m_shared.m_name != EggItemName)
		{
			return false;
		}
		if (!CanPlace(user, haveEgg: true))
		{
			return true;
		}
		return PlaceEgg(user, item);
	}

	// Its builder, with an egg, and room in the box (each refusal told to the player)
	private bool CanPlace(Humanoid user, bool haveEgg)
	{
		if (m_nview == null || !m_nview.IsValid() || !(user is Player player) || player != Player.m_localPlayer)
		{
			return false;
		}
		if (!IsBuilder())
		{
			player.Message(MessageHud.MessageType.Center, "$falcon_nest_not_yours");
			return false;
		}
		if (FreeSlot() < 0)
		{
			player.Message(MessageHud.MessageType.Center, "$falcon_nest_full");
			return false;
		}
		if (!haveEgg)
		{
			player.Message(MessageHud.MessageType.Center, "$falcon_nest_no_egg");
			return false;
		}
		return true;
	}

	// One egg from the player's inventory into the box (the game running the box puts it in)
	private bool PlaceEgg(Humanoid user, ItemDrop.ItemData egg)
	{
		int quality = Mathf.Max(1, egg.m_quality);
		if (!user.GetInventory().RemoveItem(egg, 1))
		{
			return false;
		}
		m_nview.InvokeRPC("FH_NestAddEgg", quality);
		user.Message(MessageHud.MessageType.TopLeft, "$falcon_nest_placed");
		return true;
	}

	private void RPC_AddEgg(long sender, int quality)
	{
		if (!m_nview.IsValid() || !m_nview.IsOwner())
		{
			return;
		}
		int slot = FreeSlot();
		if (slot < 0)
		{
			// Filled by someone else at the same moment: the egg isn't lost, it lands by the box
			DropEgg(quality, transform.position + transform.forward * 1f + Vector3.up * 0.5f);
			return;
		}
		ZDO zdo = m_nview.GetZDO();
		zdo.Set(PositionKeys[slot], PickEggSpot(slot));
		zdo.Set(YawKeys[slot], UnityEngine.Random.Range(0f, 360f));
		zdo.Set(QualityKeys[slot], quality);
		zdo.Set(TimeKeys[slot], ZNet.instance.GetTime().Ticks);
		Jotunn.Logger.LogDebug($"[NestBox] egg (quality {quality}) placed in slot {slot}");
	}

	private bool IsBuilder()
	{
		// A box with no builder (spawned by a command) takes anyone's eggs
		return m_piece == null || m_piece.GetCreator() == 0L || m_piece.IsCreator();
	}

	private static ItemDrop.ItemData FindEgg(Humanoid user)
	{
		foreach (ItemDrop.ItemData item in user.GetInventory().GetAllItems())
		{
			if (item.m_shared.m_name == EggItemName)
			{
				return item;
			}
		}
		return null;
	}

	private int FreeSlot()
	{
		for (int i = 0; i < MaxEggs; i++)
		{
			if (m_nview.GetZDO().GetLong(TimeKeys[i]) == 0L)
			{
				return i;
			}
		}
		return -1;
	}

	private int EggCount()
	{
		return MaxEggs - CountEmpty();
	}

	private int CountEmpty()
	{
		int empty = 0;
		for (int i = 0; i < MaxEggs; i++)
		{
			if (m_nview.GetZDO().GetLong(TimeKeys[i]) == 0L)
			{
				empty++;
			}
		}
		return empty;
	}

	// A random spot on the gravel, clear of the other eggs (in the box's own space)
	private Vector3 PickEggSpot(int slot)
	{
		if (m_gravel == null || m_gravel.Length == 0)
		{
			return Vector3.up * 0.1f;
		}
		Vector3 min = m_gravel[0], max = m_gravel[0];
		foreach (Vector3 p in m_gravel)
		{
			min = Vector3.Min(min, p);
			max = Vector3.Max(max, p);
		}
		// Kept off the edges of the gravel
		Vector3 inset = (max - min) * 0.2f;
		float spacing = EggSize() * 1.2f;
		Vector3 best = Vector3.zero;
		float bestClearance = -1f;
		for (int attempt = 0; attempt < 30; attempt++)
		{
			Vector3 spot = GravelPoint(UnityEngine.Random.Range(min.x + inset.x, max.x - inset.x), UnityEngine.Random.Range(min.z + inset.z, max.z - inset.z));
			float clearance = float.MaxValue;
			for (int i = 0; i < MaxEggs; i++)
			{
				if (i != slot && m_nview.GetZDO().GetLong(TimeKeys[i]) != 0L)
				{
					Vector3 other = m_nview.GetZDO().GetVec3(PositionKeys[i], Vector3.zero);
					clearance = Mathf.Min(clearance, new Vector2(spot.x - other.x, spot.z - other.z).magnitude);
				}
			}
			if (clearance >= spacing)
			{
				return spot;
			}
			if (clearance > bestClearance)
			{
				bestClearance = clearance;
				best = spot;
			}
		}
		return best;
	}

	// The top of the gravel at this point (in the box's own space)
	private Vector3 GravelPoint(float x, float z)
	{
		float radius = 0.05f;
		for (int tries = 0; tries < 4; tries++, radius *= 2f)
		{
			float top = float.MinValue;
			foreach (Vector3 p in m_gravel)
			{
				if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) <= radius * radius && p.y > top)
				{
					top = p.y;
				}
			}
			if (top > float.MinValue)
			{
				return new Vector3(x, top, z);
			}
		}
		// Nothing near: the highest point of the gravel
		float highest = float.MinValue;
		foreach (Vector3 p in m_gravel)
		{
			highest = Mathf.Max(highest, p.y);
		}
		return new Vector3(x, highest, z);
	}

	private Vector3[] ReadGravel()
	{
		Transform gravel = FindChild(transform, GravelName);
		MeshFilter filter = gravel != null ? gravel.GetComponent<MeshFilter>() : null;
		Mesh mesh = filter != null ? filter.sharedMesh : null;
		if (mesh == null)
		{
			Jotunn.Logger.LogWarning("[NestBox] " + GravelName + " not found: eggs are placed in the middle of the box");
			return null;
		}
		Vector3[] points;
		if (mesh.isReadable)
		{
			points = mesh.vertices;
		}
		else
		{
			// Without the mesh's points: the corners of its top
			Bounds b = mesh.bounds;
			points = new[] { b.min, b.max, new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.max.z) };
			Jotunn.Logger.LogWarning("[NestBox] " + GravelName + " mesh isn't readable: eggs use its bounds");
		}
		for (int i = 0; i < points.Length; i++)
		{
			points[i] = transform.InverseTransformPoint(gravel.TransformPoint(points[i]));
		}
		return points;
	}

	// ----- Hatching -----

	private void HatchDueEggs()
	{
		ZDO zdo = m_nview.GetZDO();
		long now = ZNet.instance.GetTime().Ticks;
		for (int i = 0; i < MaxEggs; i++)
		{
			long placed = zdo.GetLong(TimeKeys[i]);
			if (placed != 0L && TimeSpan.FromTicks(now - placed).TotalSeconds >= HatchTime)
			{
				int quality = Mathf.Max(1, zdo.GetInt(QualityKeys[i], 1));
				zdo.Set(TimeKeys[i], 0L);
				Hatch(quality);
			}
		}
	}

	private void Hatch(int level)
	{
		GameObject falconPrefab = ZNetScene.instance?.GetPrefab(AddPrefabs.FalconName);
		if (falconPrefab == null)
		{
			Jotunn.Logger.LogError("[NestBox] " + AddPrefabs.FalconName + " prefab not found");
			return;
		}
		int perchIndex = FreePerch();
		Transform perch = GetPerch(perchIndex);
		Vector3 position = perch != null ? perch.position : GroundSpot();
		Quaternion rotation = transform.rotation;
		GameObject spawnEffect = ZNetScene.instance.GetPrefab("vfx_spawn");
		if (spawnEffect != null)
		{
			Instantiate(spawnEffect, position, Quaternion.identity);
		}
		GameObject falcon = Instantiate(falconPrefab, position, rotation);
		if (level > 1)
		{
			falcon.GetComponent<Character>()?.SetLevel(level);
		}
		Tameable tameable = falcon.GetComponent<Tameable>();
		tameable?.Tame();
		FalconNestPerch perched = falcon.GetComponent<FalconNestPerch>();
		// A hatchling is tamed, on a perch or (none free) on the ground: made sure of here, as the game's taming above
		// doesn't when it can't (no MonsterAI found yet, or the falcon counted tamed already)
		perched?.EnsureTamed();
		if (perch != null && perched != null)
		{
			// It waits on the perch until a player calls it
			perched.PerchOn(this, perchIndex);
		}
		else if (tameable != null)
		{
			// No perch free: on the ground, it follows the nearest player
			Player closest = Player.GetClosestPlayer(position, 30f);
			if (closest != null)
			{
				tameable.Command(closest, message: false);
			}
		}
		Jotunn.Logger.LogDebug($"[NestBox] a falcon (level {level}) hatched at {position}");
	}

	/// <summary>Perch 0, 1 or 2 (null: no such perch).</summary>
	public Transform GetPerch(int index)
	{
		return m_perches != null && index >= 0 && index < m_perches.Length ? m_perches[index] : null;
	}

	/// <summary>A falcon on one of its perches faces out of the box (away from its middle).</summary>
	/// <summary>A falcon stands right on the perch point.</summary>
	public Vector3 PerchPosition(Transform perch)
	{
		return perch.position;
	}

	public Quaternion PerchFacing(Transform perch)
	{
		Vector3 outward = perch.position - transform.position;
		outward.y = 0f;
		return outward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(outward.normalized, Vector3.up) : transform.rotation;
	}

	// The number of a perch no falcon is on, chosen at random (none: -1)
	private int FreePerch()
	{
		if (m_perches == null)
		{
			return -1;
		}
		int[] free = new int[m_perches.Length];
		int count = 0;
		for (int i = 0; i < m_perches.Length; i++)
		{
			if (m_perches[i] != null && !IsTaken(m_perches[i].position))
			{
				free[count++] = i;
			}
		}
		return count > 0 ? free[UnityEngine.Random.Range(0, count)] : -1;
	}

	/// <summary>A falcon on the perch at this spot (or just put onto it): a nesting box's or an aviary's.</summary>
	internal static bool IsTaken(Vector3 perch)
	{
		// (Only the falcons: not every creature, nor their names)
		foreach (Character character in FalconFlightBehavior.AllFalcons)
		{
			if (character != null && !character.IsDead() && Vector3.Distance(character.transform.position, perch) < PerchTakenDistance)
			{
				return true;
			}
		}
		return false;
	}

	// All perches taken: on the ground in front of the box (the floor or terrain it stands on)
	private Vector3 GroundSpot()
	{
		Vector3 spot = transform.position + transform.forward * GroundSpawnDistance + transform.right * UnityEngine.Random.Range(-0.5f, 0.5f);
		if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, GroundMask, QueryTriggerInteraction.Ignore))
		{
			return hit.point;
		}
		return new Vector3(spot.x, ZoneSystem.instance != null ? ZoneSystem.instance.GetGroundHeight(spot) : spot.y, spot.z);
	}

	// The box is destroyed or taken down (in the game running it): its eggs aren't lost
	private void OnBoxDestroyed()
	{
		if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner())
		{
			return;
		}
		ZDO zdo = m_nview.GetZDO();
		for (int i = 0; i < MaxEggs; i++)
		{
			if (zdo.GetLong(TimeKeys[i]) != 0L)
			{
				Vector3 spot = transform.TransformPoint(zdo.GetVec3(PositionKeys[i], Vector3.zero)) + Vector3.up * 0.3f;
				DropEgg(Mathf.Max(1, zdo.GetInt(QualityKeys[i], 1)), spot);
				zdo.Set(TimeKeys[i], 0L);
			}
		}
	}

	private static void DropEgg(int quality, Vector3 position)
	{
		GameObject eggPrefab = ZNetScene.instance?.GetPrefab(AddPrefabs.EggName);
		if (eggPrefab == null)
		{
			return;
		}
		ItemDrop drop = Instantiate(eggPrefab, position, Quaternion.identity).GetComponent<ItemDrop>();
		if (drop != null && quality > 1)
		{
			drop.SetQuality(quality);
		}
	}

	// ----- Showing the eggs (in every game) -----

	private void ShowEggs()
	{
		ZDO zdo = m_nview.GetZDO();
		if (zdo.DataRevision == m_shownRevision)
		{
			return;
		}
		m_shownRevision = zdo.DataRevision;
		for (int i = 0; i < MaxEggs; i++)
		{
			bool hasEgg = zdo.GetLong(TimeKeys[i]) != 0L;
			if (!hasEgg)
			{
				if (m_eggVisuals[i] != null)
				{
					Destroy(m_eggVisuals[i]);
					m_eggVisuals[i] = null;
				}
				continue;
			}
			if (m_eggVisuals[i] == null)
			{
				m_eggVisuals[i] = MakeEggVisual();
				if (m_eggVisuals[i] == null)
				{
					continue;
				}
			}
			Transform egg = m_eggVisuals[i].transform;
			egg.localRotation = Quaternion.Euler(0f, zdo.GetFloat(YawKeys[i]), 0f);
			// Its bottom on the gravel
			egg.localPosition = zdo.GetVec3(PositionKeys[i], Vector3.zero) + Vector3.up * EggBottomOffset();
		}
	}

	// The egg item's model alone (no item, physics or save data), in the box
	private GameObject MakeEggVisual()
	{
		Transform model = EggModel();
		if (model == null)
		{
			return null;
		}
		GameObject egg = Instantiate(model.gameObject, transform);
		egg.name = "FH_nest_egg";
		return egg;
	}

	private static Transform EggModel()
	{
		GameObject eggPrefab = ZNetScene.instance?.GetPrefab(AddPrefabs.EggName);
		return eggPrefab != null ? eggPrefab.transform.Find("Visual") : null;
	}

	private static Bounds EggBounds()
	{
		Transform model = EggModel();
		Mesh mesh = model != null ? model.GetComponent<MeshFilter>()?.sharedMesh : null;
		if (mesh == null)
		{
			return new Bounds(Vector3.zero, Vector3.one * 0.1f);
		}
		Bounds b = mesh.bounds;
		Vector3 scale = model.localScale;
		return new Bounds(Vector3.Scale(b.center, scale), Vector3.Scale(b.size, scale));
	}

	// How far the model's pivot is above its bottom
	private static float EggBottomOffset() => -EggBounds().min.y;

	private static float EggSize()
	{
		Bounds b = EggBounds();
		return Mathf.Max(b.size.x, b.size.z);
	}

	// ----- Hover text -----

	public string GetHoverText()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return "";
		}
		string text = GetHoverName() + "\n$falcon_nest_eggs: " + EggCount() + "/" + MaxEggs;
		ZDO zdo = m_nview.GetZDO();
		long now = ZNet.instance.GetTime().Ticks;
		for (int i = 0; i < MaxEggs; i++)
		{
			long placed = zdo.GetLong(TimeKeys[i]);
			if (placed != 0L)
			{
				float progress = Mathf.Clamp01((float)(TimeSpan.FromTicks(now - placed).TotalSeconds / HatchTime)) * 100f;
				text += $"\n<color=#FFA500>$falcon_hatching: {progress:F0}%</color>";
			}
		}
		if (IsBuilder() && FreeSlot() >= 0)
		{
			text += "\n[<color=yellow><b>$KEY_Use</b></color>] $falcon_nest_place";
		}
		return Localization.instance.Localize(text);
	}

	public string GetHoverName()
	{
		return Localization.instance.Localize(m_piece != null ? m_piece.m_name : "$falcon_nesting_box");
	}

	public float GetHoverOffset() => 0f;

	private static Transform FindChild(Transform parent, string name)
	{
		foreach (Transform child in parent)
		{
			if (child.name == name)
			{
				return child;
			}
			Transform found = FindChild(child, name);
			if (found != null)
			{
				return found;
			}
		}
		return null;
	}
}
