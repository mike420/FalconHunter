using UnityEngine;

namespace FalconHunter;

/// <summary>
/// A falcon that hatched onto a nesting box's perch sits there, held still and facing out of the box, until a player
/// calls it (the Mount Key: tap to hunt, hold for the arm; or the Use key, to follow). Which box and perch it is on is
/// saved with the falcon, so every game shows it there, and it is still there after the world is loaded again.
/// </summary>
public class FalconNestPerch : MonoBehaviour
{
	private const string ZDO_NEST = "FH_perch_nest";
	private const string ZDO_PERCH = "FH_perch_index";

	private ZNetView m_nview;
	private Character m_character;
	private MonsterAI m_ai;
	private Rigidbody m_body;
	private ShoulderFalcon m_shoulder;
	private Animator m_animator;

	// Held on the perch in this game
	private bool m_holding;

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
	internal void PerchOn(ZDOID nest, int perch)
	{
		if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner())
		{
			return;
		}
		m_nview.GetZDO().Set(ZDO_NEST, nest);
		m_nview.GetZDO().Set(ZDO_PERCH, perch);
		Hold(FindPerch(out Transform box), box);
	}

	/// <summary>Off the perch (called by a player, in the game running it): free to move again.</summary>
	internal void Release()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		if (m_nview.IsOwner() && m_nview.GetZDO().GetZDOID(ZDO_NEST) != ZDOID.None)
		{
			m_nview.GetZDO().Set(ZDO_NEST, ZDOID.None);
			Jotunn.Logger.LogDebug("[NestPerch] " + name + " off the perch");
		}
		LetGo();
	}

	/// <summary>Sitting on a nesting box's perch.</summary>
	internal bool IsPerched()
	{
		return m_nview != null && m_nview.IsValid() && m_nview.GetZDO().GetZDOID(ZDO_NEST) != ZDOID.None;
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
		if (perch == null && box == null && !NestExists())
		{
			// Its box was destroyed: the game running it lets it go
			Release();
			return;
		}
		// (Its box not loaded yet, as the world loads: held where it is, which is where it was saved, on the perch)
		Hold(perch, box);
	}

	private bool NestExists()
	{
		ZDOID nestId = m_nview.GetZDO().GetZDOID(ZDO_NEST);
		return nestId != ZDOID.None && ZDOMan.instance != null && ZDOMan.instance.GetZDO(nestId) != null;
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
		ZDOID nestId = m_nview.GetZDO().GetZDOID(ZDO_NEST);
		GameObject nestObject = nestId != ZDOID.None ? ZNetScene.instance?.FindInstance(nestId) : null;
		FalconNestBox nest = nestObject != null ? nestObject.GetComponent<FalconNestBox>() : null;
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
