using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Story sound effects for one artifact room ("lydrum"). Put it next to the ArtifactRoom.
// 1. Story: when the room's artifact intro starts, every cue plays at its time as a 3D sound placed around the
//    player's head, and can fly from one position to another (e.g. an arrow passing from the left ear to the right).
// 2. Atmosphere: after the intro, cues marked "Atmosphere" (whale, water, arrows, crowd...) come back now and then,
//    on a random side, only while nobody is talking, until the room is solved, so the player stays "in the moment".
//    Story beats that would be confusing on repeat (footsteps, putting on the suit, the beheading...) are NOT marked:
//    they play once, during the intro only, and fade out when the narrator finishes.
// Positions are in meters relative to the player's head when the cue starts, turned with the room
// (x = right, y = up, z = forward along the path). Without an HRTF spatializer plugin Unity only pans left/right +
// fades with distance, so the strongest effects move sideways.
// Select the room to see the cue positions as gizmos.
[RequireComponent(typeof(ArtifactRoom))]
public class RoomSoundscape : MonoBehaviour
{
    [Serializable]
    public class Cue
    {
        [Tooltip("Just a note for the team, e.g. \"Arrow flies past\".")]
        public string label;
        public AudioClip clip;
        [Tooltip("Seconds into the narration when Pause Narration For Cues is enabled. Use a sentence break; cues with the same time play in list order during one pause. Otherwise seconds after the intro starts.")]
        [Min(0f)] public float time;
        [Tooltip("Start position relative to the player's head (m): x = right, y = up, z = forward.")]
        public Vector3 from;
        [Tooltip("End position. Same as From = the sound stays put.")]
        public Vector3 to;
        [Tooltip("Place the path relative to the listener's facing direction when this sound starts, so left/right follow their ears instead of the room.")]
        public bool listenerRelative;
        [Tooltip("Seconds to travel from From to To (0 = the whole clip).")]
        [Min(0f)] public float moveTime;
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("1 = fully 3D (heard from its position). Lower = more \"everywhere\", for big sounds like a crowd or a splash around you.")]
        [Range(0f, 1f)] public float spatialBlend = 1f;
        [Tooltip("Pitch shift while moving fast (for flybys like an arrow). 0 = none.")]
        [Range(0f, 2f)] public float doppler;
        [Tooltip("Atmosphere: also comes back now and then after the story (whale, water, arrows, crowd). " +
                 "Off = a story beat that only plays during the intro (footsteps, voices, one-off events).")]
        public bool atmosphere;
    }

    // A sound that is playing right now.
    class Playing
    {
        public AudioSource source;
        public float baseVolume;
        public bool atmosphere;   // may keep playing after the intro
        public bool repeat;       // played by the atmosphere loop (ducked while someone talks)
    }

    [Tooltip("Master volume for this room's story sounds.")]
    [SerializeField, Range(0f, 1f)] float volume = 1f;
    [Tooltip("Within this distance (m) a sound plays at full volume; farther away it gets a little quieter (see Far Volume).")]
    [SerializeField, Min(0.1f)] float minDistance = 3f;
    public float MinDistance { get => minDistance; set => minDistance = value; }
    [SerializeField, Min(1f)] float maxDistance = 40f;
    [Tooltip("Volume of a sound at Far Distance and beyond (1 = no drop). Logarithmic rolloff made far sounds (the aurochs, " +
             "the whale, the drowning ~8-9 m away) about a third as loud as near ones; this keeps them clearly audible " +
             "while still sounding a bit farther away. Left/right panning is unchanged.")]
    [SerializeField, Range(0.1f, 1f)] float farVolume = 0.7f;
    [Tooltip("Distance (m) at which the volume has dropped to Far Volume (linear from Min Distance).")]
    [SerializeField, Min(0.5f)] float farDistance = 10f;
    [Tooltip("Bring every story sound to the same average loudness (like the narrator's voice), so quietly recorded " +
             "sounds (footsteps, the belt plate, axe sharpening, the suit...) are as clear as loud ones. Off = clips as recorded.")]
    [SerializeField] bool levelLoudness = true;
    [Tooltip("Average loudness (RMS) the story sounds are brought to. The narrator's voice is at 0.1 " +
             "(MuseumNarrator.targetLoudness); the sounds sit a bit higher because distance and left/right panning lower them.")]
    [SerializeField, Range(0.02f, 0.3f)] float soundLoudness = 0.15f;

    [Header("Fit to the story")]
    [Tooltip("Pause at authored sentence breaks, play all cues sharing that time in list order, then resume. Times refer to the voice recording, excluding pauses. Ignores Fit To Intro.")]
    [SerializeField] bool pauseNarrationForCues;
    public bool PauseNarrationForCues { get => pauseNarrationForCues; set => pauseNarrationForCues = value; }
    [Tooltip("Squeeze the cue times (same order, same spacing ratio) so the last sound ends before the artifact intro does. " +
             "Off = the times are used exactly as typed below.")]
    [SerializeField] bool fitToIntro = true;
    [Tooltip("With Fit To Intro: the last sound ends this many seconds before the intro ends.")]
    [SerializeField, Min(0f)] float endMargin = 0.5f;
    [Tooltip("When the intro ends (or is skipped), story beats still playing fade out and later ones are dropped. " +
             "Atmosphere cues play to their end.")]
    [SerializeField] bool fadeOutWhenIntroEnds = true;
    [SerializeField, Min(0.05f)] float fadeOutTime = 1.5f;

    [Header("Atmosphere after the story")]
    [Tooltip("Repeat the Atmosphere cues now and then after the intro, until the room is solved.")]
    [SerializeField] bool repeatAtmosphere = true;
    [Tooltip("Random silence (s) between two atmosphere sounds.")]
    [SerializeField] Vector2 atmosphereGap = new Vector2(6f, 14f);
    [Tooltip("Atmosphere repeats are this much quieter than in the story.")]
    [SerializeField, Range(0f, 1f)] float atmosphereVolume = 0.6f;
    [Tooltip("Repeats come from the left or the right at random (x is mirrored), so the world feels around you.")]
    [SerializeField] bool randomSide = true;
    [Tooltip("Volume of a repeat that is playing when someone starts talking (narrator or an artifact's description).")]
    [SerializeField, Range(0f, 1f)] float duckWhileTalking = 0.25f;

    [Header("Debug")]
    [Tooltip("Write each cue to the Console when it plays (\"[Story] Room_4 3.6 s: ...\"), to help tune the timing.")]
    [SerializeField] bool logCues = true;
    [SerializeField] List<Cue> cues = new List<Cue>();

    ArtifactRoom room;
    MuseumNarrator narrator;
    Coroutine timeline;
    Coroutine atmosphereLoop;
    readonly List<Playing> playing = new List<Playing>();
    float duck = 1f;

    public List<Cue> Cues => cues;

    void Awake()
    {
        room = GetComponent<ArtifactRoom>();
    }

    void Start()
    {
        narrator = FindAnyObjectByType<MuseumNarrator>();
        room.IntroStarted += Play;
        room.onSolved.AddListener(OnSolved);
        if (narrator != null) narrator.Skipped += OnSkipped;
        // Level the clips now (one-off work at load), not in the middle of the story.
        if (levelLoudness)
            foreach (var cue in cues)
                AudioLevel.Leveled(cue.clip, soundLoudness);
    }

    void OnDestroy()
    {
        if (room != null)
        {
            room.IntroStarted -= Play;
            room.onSolved.RemoveListener(OnSolved);
        }
        if (narrator != null) narrator.Skipped -= OnSkipped;
    }

    void OnDisable()
    {
        StopAll(fade: false);
    }

    // Skipping the narration ends the story part; the atmosphere carries on.
    void OnSkipped()
    {
        if (timeline == null) return; // not this room's story
        StopCoroutine(timeline);
        timeline = null;
        if (pauseNarrationForCues)
        {
            foreach (var p in new List<Playing>(playing)) Remove(p);
            if (narrator != null) narrator.ResumeAfterStorySound(this);
        }
        EndStory();
    }

    void OnSolved()
    {
        StopAll(fade: true);
    }

    // Plays the story from now (also handy for testing: right-click the component in Play mode).
    [ContextMenu("Play Story Sounds Now")]
    public void Play()
    {
        if (!Application.isPlaying) return;
        StopAll(fade: false);
        timeline = StartCoroutine(Timeline());
    }

    [ContextMenu("Stop Story Sounds")]
    public void StopAllNow() => StopAll(fade: false);

    void StopAll(bool fade)
    {
        if (timeline != null) StopCoroutine(timeline);
        if (atmosphereLoop != null) StopCoroutine(atmosphereLoop);
        timeline = atmosphereLoop = null;
        if (narrator != null) narrator.ResumeAfterStorySound(this);
        var all = new List<Playing>(playing);
        if (fade) StartCoroutine(FadeOut(all));
        else foreach (var p in all) Remove(p);
    }

    void Update()
    {
        // Atmosphere repeats step back while someone talks (the descriptions matter more).
        duck = Mathf.MoveTowards(duck, room.IsTalking ? duckWhileTalking : 1f, Time.deltaTime / 0.5f);
        foreach (var p in playing)
            if (p.repeat && p.source != null)
                p.source.volume = p.baseVolume * duck;
    }

    IEnumerator Timeline()
    {
        float start = Time.time;
        // OrderBy is stable: sounds sharing a sentence break must retain their authored story order.
        var order = cues.Where(c => c.clip != null).OrderBy(c => c.time).ToList();

        // Scale the START times so every sound (start + its full length) ends endMargin before the intro does.
        // Only squeezed, never stretched. A clip longer than the whole intro starts at 0 and gets faded at the end.
        var intro = room.ArtifactIntroClip;
        if (pauseNarrationForCues && narrator != null && intro != null)
        {
            yield return PausedNarrationTimeline(order, intro);
            timeline = null;
            EndStory();
            yield break;
        }
        float scale = 1f;
        if (fitToIntro && intro != null && order.Count > 0)
        {
            float available = intro.length - endMargin;
            foreach (var c in order)
            {
                if (c.time <= 0f) continue;
                if (c.time + c.clip.length > available)
                    scale = Mathf.Min(scale, Mathf.Max(0f, available - c.clip.length) / c.time);
            }
        }

        // The narrator starts the intro a frame after IntroStarted, so watch for it to begin, then to end.
        bool introSeen = false;
        int next = 0;
        while (true)
        {
            bool introPlaying = narrator != null && intro != null && narrator.CurrentClip == intro;
            introSeen |= introPlaying;
            if (fadeOutWhenIntroEnds && introSeen && !introPlaying)
                break; // intro over (finished or interrupted)
            if (next >= order.Count && (!fadeOutWhenIntroEnds || !introSeen))
                break; // nothing left to wait for
            if (next < order.Count && Time.time - start >= order[next].time * scale)
            {
                var cue = order[next++];
                Log(cue, Time.time - start, "");
                StartCoroutine(PlayCue(cue, mirror: false, volumeScale: 1f, repeat: false));
            }
            else
            {
                yield return null;
            }
        }
        timeline = null;
        EndStory();
    }

    IEnumerator PausedNarrationTimeline(List<Cue> order, AudioClip intro)
    {
        // PlaySequence starts on the next frame. Never play a cue before its voice begins.
        while (narrator.CurrentClip != intro)
        {
            if (!narrator.IsSpeaking) yield break;
            yield return null;
        }

        int next = 0;
        while (next < order.Count)
        {
            float sentenceBreak = order[next].time;
            while (narrator.CurrentClip == intro && narrator.PlaybackTime < sentenceBreak)
                yield return null;
            if (narrator.CurrentClip != intro) yield break;
            if (!narrator.PauseForStorySound(this, intro)) yield break;

            // Keep the voice paused for the entire group, not briefly resumed between effects.
            do
            {
                var cue = order[next++];
                Log(cue, narrator.PlaybackTime, " (sentence-break sound group)");
                yield return PlayCue(cue, mirror: false, volumeScale: 1f, repeat: false, expectedNarration: intro);
                if (narrator.CurrentClip != intro) break;
            }
            while (next < order.Count && order[next].time == sentenceBreak);

            narrator.ResumeAfterStorySound(this);
            if (narrator.CurrentClip != intro) yield break;
        }

        // Keep atmosphere repeats out of the gaps between the remaining spoken lines.
        while (narrator.CurrentClip == intro)
            yield return null;
    }

    // Story beats fade out; atmosphere sounds play to their end, then the atmosphere loop takes over.
    void EndStory()
    {
        if (fadeOutWhenIntroEnds)
            StartCoroutine(FadeOut(playing.FindAll(p => !p.atmosphere)));
        if (repeatAtmosphere && atmosphereLoop == null && !room.IsSolved && cues.Exists(c => c.atmosphere && c.clip != null))
            atmosphereLoop = StartCoroutine(AtmosphereLoop());
    }

    IEnumerator AtmosphereLoop()
    {
        var pool = cues.FindAll(c => c.atmosphere && c.clip != null);
        Cue last = null;
        while (!room.IsSolved)
        {
            yield return new WaitForSeconds(UnityEngine.Random.Range(atmosphereGap.x, Mathf.Max(atmosphereGap.x, atmosphereGap.y)));
            while (room.IsTalking) // never start over a voice
                yield return null;
            if (room.IsSolved) break;
            Cue cue;
            do cue = pool[UnityEngine.Random.Range(0, pool.Count)];
            while (pool.Count > 1 && cue == last);
            last = cue;
            bool mirror = randomSide && UnityEngine.Random.value < 0.5f;
            Log(cue, -1f, mirror ? " (mirrored)" : "");
            StartCoroutine(PlayCue(cue, mirror, atmosphereVolume, repeat: true));
        }
        atmosphereLoop = null;
    }

    // Custom rolloff (x = distance / maxDistance): full volume up to minDistance, linear down to farVolume at farDistance.
    AnimationCurve RolloffCurve()
    {
        float max = Mathf.Max(maxDistance, 1f);
        float near = Mathf.Clamp01(minDistance / max);
        float far = Mathf.Clamp(farDistance / max, near + 0.001f, 1f);
        return new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(near, 1f), new Keyframe(far, farVolume),
                                  new Keyframe(1f, farVolume));
    }

    IEnumerator PlayCue(Cue cue, bool mirror, float volumeScale, bool repeat, AudioClip expectedNarration = null)
    {
        var listener = Camera.main != null ? Camera.main.transform : null;
        var head = listener != null ? listener.position : transform.position;
        // Capture the listener's orientation once; subsequent head turns still hear a world-space sound.
        var turn = cue.listenerRelative && listener != null
            ? listener.rotation
            : Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        var flip = mirror ? new Vector3(-1f, 1f, 1f) : Vector3.one;
        Vector3 from = head + turn * Vector3.Scale(cue.from, flip);
        Vector3 to = head + turn * Vector3.Scale(cue.to, flip);

        var go = new GameObject("Story sound: " + (string.IsNullOrEmpty(cue.label) ? cue.clip.name : cue.label));
        go.transform.SetParent(transform, true);
        go.transform.position = from;
        var source = go.AddComponent<AudioSource>();
        source.clip = levelLoudness ? AudioLevel.Leveled(cue.clip, soundLoudness) : cue.clip;
        source.spatialBlend = cue.spatialBlend;
        source.spatialize = true; // uses an HRTF plugin if one gets installed
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.rolloffMode = AudioRolloffMode.Custom;
        source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, RolloffCurve());
        source.dopplerLevel = cue.doppler;
        source.playOnAwake = false;
        var p = new Playing { source = source, baseVolume = cue.volume * volume * volumeScale, atmosphere = cue.atmosphere, repeat = repeat };
        source.volume = p.baseVolume * (repeat ? duck : 1f);
        source.Play();
        playing.Add(p);
        SessionLogger.StorySound(room, string.IsNullOrEmpty(cue.label) ? cue.clip.name : cue.label, from, to,
                                 cue.atmosphere, repeat);

        float travel = cue.moveTime > 0f ? cue.moveTime : cue.clip.length;
        float t = 0f;
        while (source != null && source.isPlaying)
        {
            if (expectedNarration != null && (narrator == null || narrator.CurrentClip != expectedNarration))
                break;
            t += Time.deltaTime;
            // Smooth start/end, so a passing sound accelerates and slows naturally.
            go.transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / travel)));
            yield return null;
        }
        Remove(p);
    }

    IEnumerator FadeOut(List<Playing> list)
    {
        foreach (var p in list) p.repeat = false; // the fade owns the volume now
        var startVolumes = list.ConvertAll(p => p.source != null ? p.source.volume : 0f);
        for (float t = 0f; t < fadeOutTime; t += Time.deltaTime)
        {
            float k = 1f - t / fadeOutTime;
            for (int i = 0; i < list.Count; i++)
                if (list[i].source != null) list[i].source.volume = startVolumes[i] * k;
            yield return null;
        }
        foreach (var p in list) Remove(p);
    }

    void Remove(Playing p)
    {
        playing.Remove(p);
        if (p.source != null)
        {
            p.source.Stop();
            Destroy(p.source.gameObject);
        }
    }

    void Log(Cue cue, float time, string extra)
    {
        if (!logCues) return;
        string what = string.IsNullOrEmpty(cue.label) ? cue.clip.name : cue.label;
        Debug.Log(time >= 0f ? $"[Story] {name} {time:F1} s: {what}{extra}" : $"[Story] {name} atmosphere: {what}{extra}", this);
    }

    // Shows each cue around the room's teleport stop (roughly where the player's head is when the intro plays):
    // a sphere at From, a line to To. Atmosphere cues are drawn as wire spheres.
    void OnDrawGizmosSelected()
    {
        var r = room != null ? room : GetComponent<ArtifactRoom>();
        if (r == null) return;
        var head = r.GetTeleportStop(0.3f) + Vector3.up * 1.6f;
        var turn = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(head, 0.15f);
        for (int i = 0; i < cues.Count; i++)
        {
            var c = cues[i];
            Gizmos.color = Color.HSVToRGB(i / (float)Mathf.Max(1, cues.Count), 0.8f, 1f);
            var cueTurn = Application.isPlaying && c.listenerRelative && Camera.main != null ? Camera.main.transform.rotation : turn;
            var cueHead = Application.isPlaying && c.listenerRelative && Camera.main != null ? Camera.main.transform.position : head;
            var a = cueHead + cueTurn * c.from;
            var b = cueHead + cueTurn * c.to;
            if (c.atmosphere) Gizmos.DrawWireSphere(a, 0.15f);
            else Gizmos.DrawSphere(a, 0.12f);
            if ((b - a).sqrMagnitude > 0.0001f)
            {
                Gizmos.DrawLine(a, b);
                Gizmos.DrawWireSphere(b, 0.08f);
            }
        }
    }
}
