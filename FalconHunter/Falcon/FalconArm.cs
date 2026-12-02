using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Raises a player's left forearm, falconer style, while a falcon is perched on it: the upper arm hangs at their side
/// and the forearm points forward with the fist at chest height. A perched falcon calls <see cref="Perch"/> every frame
/// (on every client, so other players see it too); when it stops, the arm blends back down. The pose is laid over the
/// animation after it has played, and drops while the player attacks, blocks, dodges, emotes, sits or swims.
/// </summary>
public class FalconArm : MonoBehaviour
{
	// Where the bones point, in the player's own space (x: out to their left, y: up, z: forward)
	private static readonly Vector3 UpperArmDirection = new Vector3(0.3f, -0.85f, 0.3f);
	private static readonly Vector3 ForearmDirection = new Vector3(-0.15f, 0.15f, 1f);

	// The falcon's feet: along the forearm from the wrist (over the middle of the hand), and up from the wrist bone.
	// In game 0.08 / 0.04 left it standing on air above the fingertips (about 6 cm too high).
	private const float PerchAlongForearm = 0.05f;
	private const float PerchAbove = -0.02f;

	// Seconds to raise or lower the arm
	private const float BlendTime = 0.3f;

	private Player m_player;
	private Transform m_upperArm;
	private Transform m_forearm;
	private Transform m_hand;
	private bool m_bonesLooked;
	private float m_weight;
	private int m_requestedFrame = -10;
	private int m_appliedFrame = -1;

	public static FalconArm For(Player player)
	{
		FalconArm arm = player.GetComponent<FalconArm>();
		if (arm == null)
		{
			arm = player.gameObject.AddComponent<FalconArm>();
		}
		arm.enabled = true;
		return arm;
	}

	/// <summary>Keeps the arm raised this frame and returns where a perched falcon's feet go.</summary>
	public Vector3 Perch()
	{
		m_requestedFrame = Time.frameCount;
		Apply();
		Transform body = transform;
		if (m_hand == null || m_forearm == null)
		{
			// No humanoid bones: in front of the left side of the chest
			return body.position + body.up * 1.35f + body.forward * 0.35f - body.right * 0.2f;
		}
		Vector3 along = (m_hand.position - m_forearm.position).normalized;
		return m_hand.position + along * PerchAlongForearm + body.up * PerchAbove;
	}

	private void Awake()
	{
		m_player = GetComponent<Player>();
	}

	// Blends the arm back down once no falcon asks for it (and applies it if this runs before the falcon's own LateUpdate)
	private void LateUpdate()
	{
		Apply();
		if (m_weight <= 0f && Time.frameCount - m_requestedFrame > 1)
		{
			enabled = false;
		}
	}

	private void Apply()
	{
		// The animation sets the bones again every frame, so the pose is laid over it once a frame
		if (m_appliedFrame == Time.frameCount)
		{
			return;
		}
		m_appliedFrame = Time.frameCount;

		bool wanted = Time.frameCount - m_requestedFrame <= 1 && !Busy();
		m_weight = Mathf.MoveTowards(m_weight, wanted ? 1f : 0f, Time.deltaTime / BlendTime);
		if (m_weight <= 0f || !FindBones())
		{
			return;
		}

		Transform body = transform;
		Vector3 Direction(Vector3 local) => (-body.right * local.x + body.up * local.y + body.forward * local.z).normalized;
		float weight = Mathf.SmoothStep(0f, 1f, m_weight);

		Quaternion upper = m_upperArm.rotation;
		Quaternion upperPosed = Quaternion.FromToRotation(m_forearm.position - m_upperArm.position, Direction(UpperArmDirection)) * upper;
		m_upperArm.rotation = Quaternion.Slerp(upper, upperPosed, weight);

		// From where the elbow is now
		Quaternion forearm = m_forearm.rotation;
		Quaternion forearmPosed = Quaternion.FromToRotation(m_hand.position - m_forearm.position, Direction(ForearmDirection)) * forearm;
		m_forearm.rotation = Quaternion.Slerp(forearm, forearmPosed, weight);
	}

	private bool Busy()
	{
		if (m_player == null)
		{
			return true;
		}
		return m_player.IsDead() || m_player.InAttack() || m_player.IsBlocking() || m_player.InDodge() || m_player.InEmote()
			|| m_player.IsSitting() || m_player.IsSwimming() || (m_player == Player.m_localPlayer && m_player.IsAttached());
	}

	private bool FindBones()
	{
		if (!m_bonesLooked)
		{
			m_bonesLooked = true;
			Animator animator = m_player != null ? m_player.GetComponentInChildren<Animator>() : null;
			if (animator != null && animator.isHuman)
			{
				m_upperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
				m_forearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
				m_hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
			}
			if (m_upperArm == null || m_forearm == null || m_hand == null)
			{
				Jotunn.Logger.LogWarning("[FalconArm] The player's left arm bones weren't found; the falcon perches without raising the arm.");
			}
		}
		return m_upperArm != null && m_forearm != null && m_hand != null;
	}
}
