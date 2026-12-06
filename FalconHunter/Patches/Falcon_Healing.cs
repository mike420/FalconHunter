using HarmonyLib;

namespace FalconHunter;

/// <summary>
/// How a falcon heals. The game heals a fed tamed creature a sliver every 2 seconds (all its health over an hour: about
/// 0.02 for a falcon), each sliver shown as a "+0" over its head; a falcon's is healed without that text. Eating is what
/// heals it visibly: each meal a tamed falcon eats gives back <see cref="MealHealShare"/> of its health (the game itself
/// heals no creature for eating).
/// </summary>
internal static class Falcon_Healing
{
	// Share of its full health a meal gives back (40 health: 10 a meal)
	private const float MealHealShare = 0.25f;

	// Set while the game's regeneration runs for a falcon (on the main thread only)
	private static bool s_silentHeal;

	[HarmonyPatch(typeof(BaseAI), "UpdateRegeneration")]
	private static class Regeneration
	{
		// (Every creature, every frame: a set lookup, not the object's name)
		private static void Prefix(BaseAI __instance)
		{
			s_silentHeal = FalconFlightBehavior.IsFalcon(__instance.m_character);
		}

		// (A finalizer, so the flag is cleared even if the game's code throws)
		private static void Finalizer()
		{
			s_silentHeal = false;
		}
	}

	[HarmonyPatch(typeof(Character), nameof(Character.Heal))]
	private static class SilentRegeneration
	{
		private static void Prefix(ref bool showText)
		{
			if (s_silentHeal)
			{
				showText = false;
			}
		}
	}

	[HarmonyPatch(typeof(Tameable), "OnConsumedItem")]
	private static class MealHeals
	{
		private static void Postfix(Tameable __instance)
		{
			Character character = __instance.m_character;
			if (FalconFlightBehavior.IsFalcon(character) && character.IsTamed() && !character.IsDead())
			{
				character.Heal(character.GetMaxHealth() * MealHealShare);
			}
		}
	}
}
