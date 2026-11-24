using UnityEngine;

// Generates simple procedural sound effects, used until real sound design is in place.
// Any script with an empty AudioClip field can fall back to one of these.
public static class PlaceholderAudio
{
    const int SampleRate = 44100;

    static AudioClip correct, wrong, hum, thud, touch, press, whoosh, arrive;

    // Clips made at runtime are destroyed when Play mode ends, but with domain reload disabled
    // (Enter Play Mode Options) these static fields survive into the next session. `== null` uses Unity's
    // destroyed-object check (unlike `??=`), so a stale clip gets regenerated instead of reused.
    // Correct: bright rising arpeggio (C-E-G-C). Wrong: two soft, gently falling notes, a "not quite" rather than an error buzzer.
    public static AudioClip Correct => correct == null ? correct = Tones("Correct", new[] { 523f, 659f, 784f, 1047f }, 0.12f) : correct;
    public static AudioClip Wrong => wrong == null ? wrong = Tones("Wrong", new[] { 392f, 330f }, 0.25f, 0.3f) : wrong;
    // Short soft tick: "your button press was registered".
    public static AudioClip Press => press == null ? press = Decaying("Press", 1046f, 0.06f, 60f, 0f) : press;
    // Soft noise swell for teleporting.
    public static AudioClip Whoosh => whoosh == null ? whoosh = NoiseSwell("Whoosh", 0.35f) : whoosh;
    // Gentle "you have arrived" after a teleport: two soft, low bell notes (G4 -> C5) with a slow attack. No noise,
    // nothing sharp (the old whoosh was too loud/harsh).
    public static AudioClip Arrive => arrive == null ? arrive = SoftChime("Arrive", new[] { 392f, 523f }, 0.22f, 0.5f) : arrive;
    public static AudioClip Hum =>hum == null ? hum = HumPulse("Hum", 110f, 0.8f) : hum;
    public static AudioClip Thud => thud == null ? thud = Decaying("Thud", 70f, 0.25f, 18f, 0.5f) : thud;
    public static AudioClip Touch => touch == null ? touch = Decaying("Touch", 1568f, 0.08f, 40f, 0f) : touch;

    // Sequence of sine notes, each fading out to avoid clicks.
    static AudioClip Tones(string name, float[] frequencies, float noteLength, float gain = 0.5f)
    {
        int noteSamples = (int)(SampleRate * noteLength);
        var data = new float[noteSamples * frequencies.Length];
        for (int n = 0; n < frequencies.Length; n++)
        {
            for (int i = 0; i < noteSamples; i++)
            {
                float t = (float)i / SampleRate;
                float fadeOut = 1f - (float)i / noteSamples;
                float fadeIn = Mathf.Min(1f, i / (SampleRate * 0.005f)); // 5 ms, avoids clicks
                data[n * noteSamples + i] = Mathf.Sin(2f * Mathf.PI * frequencies[n] * t) * fadeIn * fadeOut * gain;
            }
        }
        return Create(name, data);
    }

    // Overlapping soft bell notes: 20 ms fade in, long exponential tail, a quiet octave overtone for warmth.
    static AudioClip SoftChime(string name, float[] frequencies, float noteSpacing, float tail)
    {
        int step = (int)(SampleRate * noteSpacing);
        int length = step * (frequencies.Length - 1) + (int)(SampleRate * tail * 3f);
        var data = new float[length];
        for (int n = 0; n < frequencies.Length; n++)
        {
            for (int i = 0; i + n * step < length; i++)
            {
                float t = (float)i / SampleRate;
                float fadeIn = Mathf.Min(1f, t / 0.02f);
                float env = fadeIn * Mathf.Exp(-t / tail);
                float wave = Mathf.Sin(2f * Mathf.PI * frequencies[n] * t) + 0.2f * Mathf.Sin(4f * Mathf.PI * frequencies[n] * t);
                data[n * step + i] += wave * env * 0.3f;
            }
        }
        // fade the very end so it never clicks
        int fade = SampleRate / 50;
        for (int i = 0; i < fade; i++) data[length - 1 - i] *= (float)i / fade;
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

    // Filtered noise that swells in and out (a "whoosh").
    static AudioClip NoiseSwell(string name, float length)
    {
        var rng = new System.Random(name.GetHashCode());
        var data = new float[(int)(SampleRate * length)];
        float smooth = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            smooth += (noise - smooth) * 0.08f; // simple low-pass: softer, less hissy
            float envelope = Mathf.Sin(Mathf.PI * i / data.Length);
            data[i] = smooth * envelope * 1.5f;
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
