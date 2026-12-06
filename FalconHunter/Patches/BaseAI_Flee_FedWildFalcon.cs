using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// A wild falcon that has eaten doesn't flee from anything (people, fire, being hurt): it keeps circling over the spot
/// where it ate until it is tamed (<see cref="FalconFlightBehavior.IsFedWild"/>), rather than flying off out of reach.
/// </summary>
[HarmonyPatch(typeof(BaseAI), "Flee")]
internal static class BaseAI_Flee_FedWildFalcon
{
	private static bool Prefix(BaseAI __instance, float dt, ref bool __result)
	{
		FalconFlightBehavior flight = __instance.GetComponent<FalconFlightBehavior>();
		if (flight == null || !flight.IsFedWild())
		{
			return true;
		}
		// Circles where it ate instead (its home spot, set when it ate)
		__instance.IdleMovement(dt);
		__result = true;
		return false;
	}
}
