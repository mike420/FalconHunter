using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

/// <summary>Marks one of the falcon's sounds (put on its prefab, so every copy has it), naming which, for its volume setting.</summary>
internal sealed class FalconSoundVolume : MonoBehaviour
{
	public string m_sound;
}

/// <summary>
/// The falcon's sounds play at their volume setting (<see cref="MainConfig.SoundVolume"/>): the game keeps a sound's volume
/// modifier while it plays, so it is set as each one starts.
/// </summary>
[HarmonyPatch(typeof(ZSFX), nameof(ZSFX.Play))]
internal static class ZSFX_Play_FalconVolume
{
	private static void Prefix(ZSFX __instance, out float __state)
	{
		__state = -1f;
		FalconSoundVolume sound = __instance.GetComponent<FalconSoundVolume>();
		if (sound != null)
		{
			__state = MainConfig.SoundVolume(sound.m_sound);
			__instance.SetVolumeModifier(__state);
		}
	}

	private static void Postfix(ZSFX __instance, float __state)
	{
		// Play starts it at full volume and the modifier only comes in on the next update: scaled now, so the first frame isn't louder
		if (__state >= 0f && __instance.m_fadeInDuration <= 0f)
		{
			AudioSource source = __instance.GetComponent<AudioSource>();
			if (source != null && source.isPlaying)
			{
				source.volume *= __state;
			}
		}
	}
}
