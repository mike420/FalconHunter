using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Plays one of the falcon's sounds at its volume setting (<see cref="MainConfig.SoundVolume"/>). The sound prefabs are a
/// plain AudioSource (no ZSFX), so the source doesn't play on awake: this sets its volume and then starts it.
/// </summary>
internal sealed class FalconSoundVolume : MonoBehaviour
{
	public string m_sound;

	// The AudioSource's own volume in the prefab, which the setting scales
	public float m_baseVolume = 1f;

	private void Awake()
	{
		AudioSource source = GetComponent<AudioSource>();
		if (source == null)
		{
			return;
		}
		float volume = m_baseVolume * MainConfig.SoundVolume(m_sound);
		source.volume = volume;
		if (volume > 0f)
		{
			source.Play();
		}
	}
}
