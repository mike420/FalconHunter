using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

[HarmonyPatch(typeof(Character), "UpdateMotion")]
internal static class Character_UpdateMotion_FalconFixes
{
	// How fast a fed wild falcon circling over where it ate turns to face the way it flies (degrees a second)
	private const float CircleTurnRate = 180f;

	// Runs for every creature, every physics step: what isn't a falcon is let through on cheap checks alone
	private static bool Prefix(Character __instance)
	{
		if (FalconFlightBehavior.IsInFollowFlight(__instance))
		{
			ZNetView component = __instance.m_nview;
			if (component != null && component.IsValid() && component.IsOwner())
			{
				// The game's own flying turns gravity off here, every physics step, because ZSyncTransform turns it back
				// on (to what the prefab had) every frame. Skipping that motion, the falcon has to do it itself, or it
				// falls while it flies.
				__instance.m_body.useGravity = false;
				return false;
			}
		}
		if (__instance.m_flying && FalconFlightBehavior.IsFalcon(__instance))
		{
			// Circling over where it ate (wild, fed), going down to food it spotted (wild), or to the ground to wait there
			// (tamed, following nobody): steered here, ignoring the AI's wandering and the altitude limits
			FalconFlightBehavior flight = __instance.GetComponent<FalconFlightBehavior>();
			if (flight != null && flight.GetTamingCircleDirection(out Vector3 circle))
			{
				// Fed, circling over where it ate: at its slow speed, not off at full speed
				__instance.m_run = false;
				__instance.m_moveDir = circle;
				Vector3 heading = new Vector3(circle.x, 0f, circle.z);
				if (heading.sqrMagnitude > 0.01f)
				{
					heading.Normalize();
					__instance.m_lookDir = heading;
					// Faces the way it flies: the game's own turning, slow for a falcon, lags round so tight a circle,
					// and it flew sideways or backwards
					Quaternion facing = Quaternion.LookRotation(heading, Vector3.up);
					__instance.transform.rotation = Quaternion.RotateTowards(__instance.transform.rotation, facing, CircleTurnRate * Time.fixedDeltaTime);
				}
				return true;
			}
			if (flight != null && (flight.GetFoodDiveDirection(out Vector3 dive) || flight.GetSettleDirection(out dive)))
			{
				__instance.m_moveDir = dive;
				Vector3 look = new Vector3(dive.x, 0f, dive.z);
				if (look.sqrMagnitude > 0.01f)
				{
					__instance.m_lookDir = look.normalized;
				}
				return true;
			}
			if (__instance.IsTamed())
			{
				return true;
			}
			Vector3 moveDir = __instance.m_moveDir;
			bool flag = false;
			float num = moveDir.x * moveDir.x + moveDir.z * moveDir.z;
			if (num < 0.09f)
			{
				Vector3 forward = __instance.transform.forward;
				moveDir.x = forward.x;
				moveDir.z = forward.z;
				flag = true;
			}
			BaseAI component2 = __instance.GetComponent<BaseAI>();
			if (component2 != null && ZoneSystem.instance != null)
			{
				float groundHeight = ZoneSystem.instance.GetGroundHeight(__instance.transform.position);
				float num2 = __instance.transform.position.y - groundHeight;
				bool flag2 = true;
				// Close to the ground with nobody within 150 m, it isn't pushed back up
				if (Mathf.Abs(num2) < 2f && Player.GetClosestPlayer(__instance.transform.position, 150f) == null)
				{
					flag2 = false;
				}
				if (flag2)
				{
					if (num2 < component2.m_flyAltitudeMin)
					{
						float num3 = component2.m_flyAltitudeMin - num2;
						moveDir.y = Mathf.Clamp(num3 * 0.15f, 0.1f, 1f);
						flag = true;
					}
					else if (num2 > component2.m_flyAltitudeMax)
					{
						float num4 = num2 - component2.m_flyAltitudeMax;
						moveDir.y = 0f - Mathf.Clamp(num4 * 0.15f, 0.1f, 1f);
						flag = true;
					}
				}
			}
			if (flag)
			{
				__instance.m_moveDir = moveDir.normalized;
			}
		}
		return true;
	}
}
