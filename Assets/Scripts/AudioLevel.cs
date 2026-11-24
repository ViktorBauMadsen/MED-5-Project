using System.Collections.Generic;
using UnityEngine;

// Evens out the loudness of voice clips that were recorded at different levels.
// Leveled(clip) returns a copy of the clip scaled to the same average loudness (RMS), with a soft limiter
// so boosted clips don't clip. Copies are made once per clip and cached.
// Needs the clip's Load Type to be "Decompress On Load" (the default); otherwise the clip is returned as is.
public static class AudioLevel
{
    // Average loudness every voice clip is brought to (0.1 ≈ -20 dBFS). MuseumNarrator sets this from its inspector.
    public static float TargetRms = 0.1f;
    const float MaxGain = 8f;

    static readonly Dictionary<AudioClip, AudioClip> cache = new Dictionary<AudioClip, AudioClip>();
    static readonly Dictionary<(AudioClip, float), AudioClip> targetCache = new Dictionary<(AudioClip, float), AudioClip>();

    // Domain reload is off: clear cached clips from the previous Play session.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache()
    {
        cache.Clear();
        targetCache.Clear();
    }

    public static AudioClip Leveled(AudioClip clip)
    {
        if (clip == null)
            return null;
        if (cache.TryGetValue(clip, out var leveled) && leveled != null)
            return leveled;

        leveled = CreateLeveled(clip, TargetRms) ?? clip;
        cache[clip] = leveled;
        return leveled;
    }

    // Same, but to a loudness of its own (used by RoomSoundscape for the story sound effects).
    public static AudioClip Leveled(AudioClip clip, float targetRms)
    {
        if (clip == null)
            return null;
        if (targetCache.TryGetValue((clip, targetRms), out var leveled) && leveled != null)
            return leveled;

        leveled = CreateLeveled(clip, targetRms) ?? clip;
        targetCache[(clip, targetRms)] = leveled;
        return leveled;
    }

    static AudioClip CreateLeveled(AudioClip clip, float targetRms)
    {
        if (clip.loadType != AudioClipLoadType.DecompressOnLoad)
        {
            Debug.LogWarning($"[AudioLevel] '{clip.name}' isn't Decompress On Load, so its volume can't be leveled.", clip);
            return null;
        }
        if (clip.loadState != AudioDataLoadState.Loaded)
            clip.LoadAudioData();

        var data = new float[clip.samples * clip.channels];
        if (data.Length == 0 || !clip.GetData(data, 0))
            return null;

        double sum = 0;
        foreach (var s in data)
            sum += s * s;
        float rms = Mathf.Sqrt((float)(sum / data.Length));
        if (rms < 1e-5f)
            return null; // silent clip

        float gain = Mathf.Min(targetRms / rms, MaxGain);
        for (int i = 0; i < data.Length; i++)
            data[i] = SoftLimit(data[i] * gain);

        var copy = AudioClip.Create(clip.name + " (leveled)", clip.samples, clip.channels, clip.frequency, false);
        copy.SetData(data, 0);
        return copy;
    }

    // Linear up to 0.8, then curves smoothly towards 1 instead of hard clipping.
    static float SoftLimit(float x)
    {
        const float knee = 0.8f;
        float a = Mathf.Abs(x);
        if (a <= knee)
            return x;
        float over = (a - knee) / (1f - knee);
        return Mathf.Sign(x) * (knee + (1f - knee) * (over / (1f + over)));
    }
}
