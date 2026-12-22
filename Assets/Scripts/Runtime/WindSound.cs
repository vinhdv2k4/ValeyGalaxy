using UnityEngine;

/// <summary>
/// The looping "wind" cue with its Volume variable (0 to 100): the gusts of a windy fall day, and what builds up while
/// the Junimos restore a room.
/// </summary>
internal static class WindSound
{
    private static AudioSource source;

    internal static void Play(float volume)
    {
        AudioClip clip = GameAudio.Clip("wind");
        if (clip == null) return;
        if (source == null)
        {
            source = new GameObject("Wind").AddComponent<AudioSource>();
            Object.DontDestroyOnLoad(source.gameObject);
            source.loop = true;
            source.playOnAwake = false;
        }
        source.clip = clip;
        SetVolume(volume);
        source.Play();
    }

    internal static void SetVolume(float volume)
    {
        if (source != null) source.volume = GameAudio.SoundVolume * Mathf.Clamp01(volume / 100f);
    }

    internal static void Stop()
    {
        if (source != null) source.Stop();
    }
}
