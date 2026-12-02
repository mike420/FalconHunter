using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Starred falcons look different, as many of the game's creatures do: one star a dark falcon, two stars a white one
/// (like a gyrfalcon), with their barring still showing. The falcon's shaders (FalconHunter/Plumage and
/// FalconHunter/Feathers in the bundle) recolour the plumage only, so the yellow feet and cere and the eyes keep
/// their colour.
/// </summary>
public class FalconLevelLook : MonoBehaviour
{
	private static readonly int TintId = Shader.PropertyToID("_PlumageTint");
	private static readonly int LiftId = Shader.PropertyToID("_PlumageLift");

	// For 1 star, 2 stars (and more, from other mods, as 2): the plumage's colour multiplied by Tint, then taken this
	// share of the way to white (Lift)
	private static readonly (Color Tint, float Lift)[] Looks =
	{
		(new Color(0.58f, 0.54f, 0.5f), 0f),
		(Color.white, 0.55f),
	};

	private Character m_character;
	private Renderer[] m_renderers;
	private MaterialPropertyBlock m_block;

	private void Start()
	{
		m_character = GetComponent<Character>();
		Transform visual = transform.Find("Visual");
		m_renderers = visual != null ? visual.GetComponentsInChildren<Renderer>(includeInactive: true) : new Renderer[0];
		m_block = new MaterialPropertyBlock();
		if (m_character != null)
		{
			m_character.m_onLevelSet += ApplyLevel;
			ApplyLevel(m_character.GetLevel());
		}
	}

	private void OnDestroy()
	{
		if (m_character != null)
		{
			m_character.m_onLevelSet -= ApplyLevel;
		}
	}

	private void ApplyLevel(int level)
	{
		Color tint = Color.white;
		float lift = 0f;
		if (level > 1)
		{
			(tint, lift) = Looks[Mathf.Min(level - 2, Looks.Length - 1)];
		}
		foreach (Renderer renderer in m_renderers)
		{
			if (renderer == null)
			{
				continue;
			}
			renderer.GetPropertyBlock(m_block);
			m_block.SetColor(TintId, tint);
			m_block.SetFloat(LiftId, lift);
			renderer.SetPropertyBlock(m_block);
		}
	}
}
