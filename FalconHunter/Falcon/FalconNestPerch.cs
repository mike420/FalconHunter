using System.Collections.Generic;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// A falcon that hatched onto a nesting box's perch sits there, held still and facing out of the box, until a player
/// calls it (the Mount Key: tap to hunt, hold for the arm; or the Use key, to follow). Which box (by where the box
/// stands) and perch it is on is saved with the falcon, so every game shows it there, and it is still there after the
/// world is loaded again. (Not by the box's ZDOID: the game numbers every object anew each time the world loads.)
/// </summary>
public class FalconNestPerch : MonoBehaviour
{
	private const string ZDO_PERCHED = "FH_perched";
	private const string ZDO_NEST_POS = "FH_perch_nest_pos";
	private const string ZDO_PERCH = "FH_perch_index";

	// The box is the nesting box standing this close to the saved spot
	private const float NestMatchDistance = 0.3f;

	// How often it looks for its box while the box isn't found, and how many looks in a row without the box in the
	// game's data before the box counts as gone (that data can arrive a moment after the falcon's, as the world loads)
	private const float NestSearchInterval = 1f;
	private const int NestMissingChecks = 3;

	private static int s_nestPrefabHash;
	private static readonly List<ZDO> s_sectorZdos = new List<ZDO>();

	private ZNetView m_nview;
	private Character m_character;
	private MonsterAI m_ai;
	private Rigidbody m_body;
	private ShoulderFalcon m_shoulder;
	private Animator m_animator;

	// Held on the perch in this game
	private bool m_holding;

	// Its box, once found loaded in this game
	private FalconNestBox m_nest;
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

	/// <summary>Sits the falcon (just hatched, in the game running it) on this box's perch.</summary>
	internal void PerchOn(FalconNestBox nest, int perch)
	{
		if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner() || nest == null)
		{
			return;
		}
		m_nview.GetZDO().Set(ZDO_PERCHED, value: true);
		m_nview.GetZDO().Set(ZDO_NEST_POS, nest.transform.position);
		m_nview.GetZDO().Set(ZDO_PERCH, perch);
		m_nest = nest;
		m_nestMissing = 0;
		Hold(FindPerch(out Transform box), box);
	}

	/// <summary>Off the perch (called by a player, in the game running it): free to move again.</summary>
	internal void Release()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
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

	/// <summary>Sitting on a nesting box's perch.</summary>
	internal bool IsPerched()
	{
		return m_nview != null && m_nview.IsValid() && m_nview.GetZDO().GetBool(ZDO_PERCHED);
	}

	private void Update()
	{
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
		Transform perch = FindPerch(out Transform box);
		if (box == null && m_nestMissing >= NestMissingChecks)
		{
			// Its box was destroyed: the game running it lets it go
			Release();
			return;
		}
		// (Its box not loaded yet, as the world loads: held where it is, which is where it was saved, on the perch)
		Hold(perch, box);
	}

	// Its box, if it is loaded in this game. While it isn't, the game's data for the box's zone is searched (at most once
	// a NestSearchInterval) for a nesting box at the saved spot: found, it is waited for; not found, that counts toward
	// the box being gone.
	private FalconNestBox GetNest()
	{
		if (m_nest != null)
		{
			return m_nest;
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
		m_nest = nestView != null ? nestView.GetComponent<FalconNestBox>() : null;
		return m_nest;
	}

	// The nesting box standing at the saved spot, in the game's data for its zone (null: none there)
	private ZDO FindNestZDO()
	{
		if (s_nestPrefabHash == 0)
		{
			s_nestPrefabHash = AddPrefabs.NestBoxName.GetStableHashCode();
		}
		Vector3 nestPosition = m_nview.GetZDO().GetVec3(ZDO_NEST_POS, Vector3.zero);
		s_sectorZdos.Clear();
		ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(nestPosition), new SimulationDistance(0, 0), s_sectorZdos);
		ZDO found = null;
		foreach (ZDO zdo in s_sectorZdos)
		{
			if (zdo != null && zdo.GetPrefab() == s_nestPrefabHash && (zdo.GetPosition() - nestPosition).sqrMagnitude < NestMatchDistance * NestMatchDistance)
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
			Transform perch = FindPerch(out Transform box);
			if (perch != null)
			{
				Place(perch, box);
			}
		}
	}

	private Transform FindPerch(out Transform box)
	{
		box = null;
		FalconNestBox nest = GetNest();
		if (nest == null)
		{
			return null;
		}
		box = nest.transform;
		return nest.GetPerch(m_nview.GetZDO().GetInt(ZDO_PERCH));
	}

	// Held still: no movement of its own and no physics, on the perch (when its box is found). Its AI stays on, so
	// the game still counts it as a falcon (breeding's Max Nearby, wild spawns), but with its movement off it can't
	// move it, and it follows nobody
	private void Hold(Transform perch, Transform box)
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

	// On the perch, facing out of the box (away from its middle)
	private void Place(Transform perch, Transform box)
	{
		Vector3 outward = perch.position - box.position;
		outward.y = 0f;
		Quaternion rotation = outward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(outward.normalized, Vector3.up) : box.rotation;
		transform.SetPositionAndRotation(perch.position, rotation);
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
