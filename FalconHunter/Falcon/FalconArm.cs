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

	// (Fields, not constants: the perch editor, FalconPerchTuner, changes them in game.)
	// The falcon's feet: on the back of the hand, this share of the way from the wrist to the middle finger's knuckle
	// (measured along the hand itself, so they stay on it however the wrist bends), and this far up from the bones'
	// line (below it: its toes curl round the hand). 5 cm along the forearm from the wrist left it at the wrist.
	internal static float PerchAlongHand = 0.95f;
	internal static float PerchAbove = 0.035f;
	// Without the finger bone: this far along the forearm's line from the wrist
	internal static float PerchAlongForearm = 0.075f;
	// And this much further forward, the way the player faces, so the falcon sits over the fist rather than back on the arm
	internal static float PerchForward = -0.005f;
	// And this much to the player's right (less than 0: to their left)
	internal static float PerchSide = 0.055f;

	// Seconds to raise or lower the arm
	private const float BlendTime = 0.3f;

	private Player m_player;
	private Transform m_upperArm;
	private Transform m_forearm;
	private Transform m_hand;
	private Transform m_knuckle;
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
		if (m_knuckle != null)
		{
			return Vector3.Lerp(m_hand.position, m_knuckle.position, PerchAlongHand) + body.up * PerchAbove + body.forward * PerchForward + body.right * PerchSide;
		}
		Vector3 along = (m_hand.position - m_forearm.position).normalized;
		return m_hand.position + along * PerchAlongForearm + body.up * PerchAbove + body.forward * PerchForward + body.right * PerchSide;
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
				// The middle finger's first bone starts at its knuckle (named so in the game's rig, if the avatar
				// doesn't map the fingers)
				m_knuckle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
				if (m_knuckle == null && m_hand != null)
				{
					m_knuckle = m_hand.Find("LeftHandMiddle1");
				}
			}
			if (m_upperArm == null || m_forearm == null || m_hand == null)
			{
				Jotunn.Logger.LogWarning("[FalconArm] The player's left arm bones weren't found; the falcon perches without raising the arm.");
			}
			else if (m_knuckle == null)
			{
				Jotunn.Logger.LogDebug("[FalconArm] The player's left middle finger bone wasn't found; the falcon perches along the forearm's line.");
			}
		}
		return m_upperArm != null && m_forearm != null && m_hand != null;
	}
}
