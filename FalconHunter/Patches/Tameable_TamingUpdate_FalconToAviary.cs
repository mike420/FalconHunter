using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// A wild falcon tamed by the game's taming (fed, after the Taming Time, whether or not anyone is near) goes to a free
/// aviary perch, if there is one (<see cref="FalconAviary.SendToFreePerch"/>); with none free it glides down and waits on
/// the ground where it was tamed, following nobody, until called (FalconFlightBehavior.GetSettleDirection).
/// (The game's taming runs every 3 seconds in the game running the falcon.)
/// </summary>
[HarmonyPatch(typeof(Tameable), "TamingUpdate")]
internal static class Tameable_TamingUpdate_FalconToAviary
{
	// Whether it was a wild falcon before this taming step
	private static void Prefix(Tameable __instance, out bool __state)
	{
		Character falcon = __instance.m_character;
		__state = FalconFlightBehavior.IsFalcon(falcon) && !falcon.IsTamed();
	}

	// Tamed just now: off to an aviary (with none free, it stays and lands where it is)
	private static void Postfix(Tameable __instance, bool __state)
	{
		Character falcon = __instance.m_character;
		if (__state && falcon != null && falcon.IsTamed() && !falcon.IsDead())
		{
			FalconAviary.SendToFreePerch(falcon);
		}
	}
}
