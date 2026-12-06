using System;

namespace FalconHunter;

/// <summary>
/// Whether a falcon goes hunting now: not at night, nor in a storm (a thunderstorm, a snowstorm, the Mistlands' and the
/// Ashlands' storms), unless the Hunt At Night or Hunt In Storms settings let it. Read in the game asking (the weather
/// and the time of day are the same for every game near the player).
/// </summary>
internal static class FalconWeather
{
	/// <summary>Why the falcon won't hunt now, as the message it goes with ("refuse_night", "refuse_storm"), or null: it will.</summary>
	internal static string Refusal()
	{
		if (EnvMan.instance == null)
		{
			return null;
		}
		if (!(MainConfig.huntAtNight?.Value ?? false) && EnvMan.IsNight())
		{
			return "refuse_night";
		}
		if (!(MainConfig.huntInStorms?.Value ?? false) && IsStorm())
		{
			return "refuse_storm";
		}
		return null;
	}

	internal static bool CanHunt() => Refusal() == null;

	// The game's storms are the weathers named with "Storm" or "Thunder" (ThunderStorm, SnowStorm, Twilight_SnowStorm,
	// Mistlands_thunder, Ashlands_storm, Ashlands_SeaStorm)
	private static bool IsStorm()
	{
		string name = EnvMan.instance.GetCurrentEnvironment()?.m_name;
		return !string.IsNullOrEmpty(name) && (name.IndexOf("storm", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("thunder", StringComparison.OrdinalIgnoreCase) >= 0);
	}
}
