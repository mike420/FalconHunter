using UnityEngine;

namespace FalconHunter;

/// <summary>
/// A Falcon Egg lying in the world: water (the sea, a lake or a river) destroys it. Eggs don't hatch on the ground,
/// only in a nesting box (<see cref="FalconNestBox"/>).
/// </summary>
public class FalconEggInWater : MonoBehaviour
{
	// How often it checks for water
	private const float WaterCheckInterval = 0.5f;

	private ZNetView m_nview;

	private float m_waterCheckTimer;

	private void Awake()
	{
		m_nview = GetComponent<ZNetView>();
	}

	private void FixedUpdate()
	{
		if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner())
		{
			return;
		}
		m_waterCheckTimer -= Time.fixedDeltaTime;
		if (m_waterCheckTimer > 0f)
		{
			return;
		}
		m_waterCheckTimer = WaterCheckInterval;
		if (IsInWater())
		{
			// Dropped (or laid) in water, the egg is lost: the whole stack
			Jotunn.Logger.LogDebug("Falcon egg destroyed by water at " + base.transform.position.ToString());
			m_nview.Destroy();
		}
	}

	// Under the surface of water: not tar
	private bool IsInWater()
	{
		Vector3 position = base.transform.position;
		return Floating.GetLiquidLevel(position, 1f, LiquidType.Water) > position.y;
	}
}
