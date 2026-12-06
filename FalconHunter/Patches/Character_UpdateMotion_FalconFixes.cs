using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

[HarmonyPatch(typeof(Character), "UpdateMotion")]
internal static class Character_UpdateMotion_FalconFixes
{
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
		if (__instance.m_flying && FalconFlightBehavior.IsFalcon(__instance) && !__instance.IsTamed())
		{
			// Going down to food it spotted: straight there, ignoring the AI's wandering and the altitude limits
			FalconFlightBehavior flight = __instance.GetComponent<FalconFlightBehavior>();
			if (flight != null && flight.GetFoodDiveDirection(out Vector3 dive))
			{
				__instance.m_moveDir = dive;
				Vector3 look = new Vector3(dive.x, 0f, dive.z);
				if (look.sqrMagnitude > 0.01f)
				{
					__instance.m_lookDir = look.normalized;
				}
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
