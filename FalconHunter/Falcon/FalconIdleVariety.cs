using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Each falcon plays its idle (perched, standing, on an arm) at its own point in the loop and at its own slightly
/// different speed, so falcons side by side, as on a nesting box, don't look about in step. The values are this
/// falcon's in this game only (nothing to sync: each game picks its own). Needs the animator's idle_speed and
/// idle_offset parameters (the bundle built by FalconBuilder); without them it does nothing.
/// </summary>
public class FalconIdleVariety : MonoBehaviour
{
	private static readonly int IdleSpeedId = Animator.StringToHash("idle_speed");
	private static readonly int IdleOffsetId = Animator.StringToHash("idle_offset");

	// How much faster or slower than the clip a falcon's idle can play
	private const float SpeedVariation = 0.15f;

	private Animator m_animator;
	private bool m_hasParameters;
	private float m_speed;
	private float m_offset;

	private void Awake()
	{
		Transform visual = transform.Find("Visual");
		m_animator = visual != null ? visual.GetComponent<Animator>() : null;
		m_hasParameters = HasFloat(m_animator, IdleSpeedId) && HasFloat(m_animator, IdleOffsetId);
		m_speed = Random.Range(1f - SpeedVariation, 1f + SpeedVariation);
		m_offset = Random.value;
		Apply();
	}

	// The animator puts its parameters back to their defaults when it is switched off and on again, so they are set
	// again whenever they differ
	private void LateUpdate()
	{
		if (m_hasParameters && m_animator.isActiveAndEnabled && (m_animator.GetFloat(IdleSpeedId) != m_speed || m_animator.GetFloat(IdleOffsetId) != m_offset))
		{
			Apply();
		}
	}

	private void Apply()
	{
		if (!m_hasParameters || !m_animator.isActiveAndEnabled)
		{
			return;
		}
		m_animator.SetFloat(IdleSpeedId, m_speed);
		m_animator.SetFloat(IdleOffsetId, m_offset);
	}

	private static bool HasFloat(Animator animator, int id)
	{
		if (animator == null)
		{
			return false;
		}
		foreach (AnimatorControllerParameter parameter in animator.parameters)
		{
			if (parameter.nameHash == id && parameter.type == AnimatorControllerParameterType.Float)
			{
				return true;
			}
		}
		return false;
	}
}
