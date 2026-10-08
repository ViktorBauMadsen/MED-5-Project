using UnityEngine;

// Generates simple procedural sound effects, used until real sound design is in place.
// Any script with an empty AudioClip field can fall back to one of these.
public static class PlaceholderAudio
{
    const int SampleRate = 44100;

    static AudioClip correct, wrong, hum, thud, touch;

    // Clips made at runtime are destroyed when Play mode ends, but with domain reload disabled
    // (Enter Play Mode Options) these static fields survive into the next session. `== null` uses Unity's
    // destroyed-object check (unlike `??=`), so a stale clip gets regenerated instead of reused.
    public static AudioClip Correct => correct == null ? correct = Tones("Correct", new[] { 660f, 880f }, 0.15f) : correct;
    public static AudioClip Wrong => wrong == null ? wrong = Tones("Wrong", new[] { 220f, 165f }, 0.2f) : wrong;
    public static AudioClip Hum => hum == null ? hum = HumPulse("Hum", 110f, 0.8f) : hum;
    public static AudioClip Thud => thud == null ? thud = Decaying("Thud", 70f, 0.25f, 18f, 0.5f) : thud;
    public static AudioClip Touch => touch == null ? touch = Decaying("Touch", 1568f, 0.08f, 40f, 0f) : touch;

    // Sequence of sine notes, each fading out to avoid clicks.
    static AudioClip Tones(string name, float[] frequencies, float noteLength)
    {
        int noteSamples = (int)(SampleRate * noteLength);
        var data = new float[noteSamples * frequencies.Length];
        for (int n = 0; n < frequencies.Length; n++)
        {
            for (int i = 0; i < noteSamples; i++)
            {
                float t = (float)i / SampleRate;
                float fadeOut = 1f - (float)i / noteSamples;
                data[n * noteSamples + i] = Mathf.Sin(2f * Mathf.PI * frequencies[n] * t) * fadeOut * 0.5f;
            }
        }
        return Create(name, data);
    }

    // A single low hum that swells in and fades out. The overtones keep it localizable in 3D
    // (a pure low sine is hard to pinpoint).
    static AudioClip HumPulse(string name, float frequency, float length)
    {
        float[] harmonics = { 1f, 0.5f, 0.3f, 0.15f, 0.08f };
        float norm = 0f;
        foreach (var h in harmonics) norm += h;

        var data = new float[Mathf.RoundToInt(SampleRate * length)];
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float wave = 0f;
            for (int h = 0; h < harmonics.Length; h++)
                wave += harmonics[h] * Mathf.Sin(2f * Mathf.PI * frequency * (h + 1) * t);
            float envelope = Mathf.Sin(Mathf.PI * i / data.Length); // 0 -> 1 -> 0, no clicks
            data[i] = wave / norm * envelope * 0.6f;
        }
        return Create(name, data);
    }

    // Single sine with exponential decay (bell / knock); noise adds a percussive, less tonal quality.
    static AudioClip Decaying(string name, float frequency, float length, float decay, float noise)
    {
        var rng = new System.Random(name.GetHashCode());
        var data = new float[(int)(SampleRate * length)];
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float tone = Mathf.Sin(2f * Mathf.PI * frequency * t);
            float hiss = (float)(rng.NextDouble() * 2.0 - 1.0);
            data[i] = Mathf.Lerp(tone, hiss, noise) * Mathf.Exp(-decay * t) * 0.6f;
        }
        return Create(name, data);
    }

    static AudioClip Create(string name, float[] data)
    {
        var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
