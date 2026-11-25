using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

// The voice narrator (non-spatial, "in the player's head"). Put this on the Museum root.
// - Plays the game introduction when the scene starts; while it plays the player can only look around
//   (all locomotion providers on the XR rig are switched off, then restored).
// - Rooms use PlaySequence() for their intros; artifacts call Stop() when picked up.
public class MuseumNarrator : MonoBehaviour
{
    [Tooltip("\"Introduktion til spil\": plays when the game starts.")]
    [SerializeField] AudioClip gameIntroClip;
    [Tooltip("\"Room intro\": plays in every artifact room after that artifact's own intro.")]
    [SerializeField] AudioClip roomIntroClip;
    [Tooltip("Player can't move (only look around) while the game introduction plays.")]
    [SerializeField] bool lockMovementDuringIntro = true;
    [SerializeField, Range(0f, 1f)] float volume = 1f;
    [Tooltip("All voice clips (narration + artifact descriptions) are leveled to this average loudness, so recordings made at different volumes sound the same. 0.1 ≈ -20 dB.")]
    [SerializeField, Range(0.02f, 0.3f)] float targetLoudness = 0.1f;
    [Header("Playtesting")]
    [Tooltip("Skip button (right controller A / keyboard Space) stops the current clip; the next one in the sequence plays.")]
    [SerializeField] bool allowSkip = true;
    [Tooltip("Skipping is a developer tool: off = it only works in the Unity Editor, not in a build given to participants.")]
    [SerializeField] bool skipInBuilds = true; // on for testing builds; turn off for the participant build

    public bool SkipEnabled => allowSkip && (Application.isEditor || skipInBuilds);
    [SerializeField] InputAction skipAction = new InputAction("Skip", InputActionType.Button);

    public AudioClip RoomIntroClip => roomIntroClip;

    [Tooltip("Played after the artifact intro in every room EXCEPT the first (\"Vælg imellem de to genstande\"); the " +
             "first room gets the full Room Intro that explains the controls. Empty = the full one every time.")]
    [SerializeField] AudioClip shortRoomIntroClip;
    bool fullRoomIntroGiven;

    // What a room repeats when the player gets stuck (ArtifactRoom idle reminder): the short "choose" line.
    public AudioClip ReminderClip => shortRoomIntroClip != null ? shortRoomIntroClip : roomIntroClip;

    // The full room intro the first time, the short reminder after that.
    public AudioClip TakeRoomIntro()
    {
        if (!fullRoomIntroGiven || shortRoomIntroClip == null)
        {
            fullRoomIntroGiven = true;
            return roomIntroClip;
        }
        return shortRoomIntroClip;
    }
    public bool IsGameIntroPlaying { get; private set; }
    // True while any narration is playing (or a sequence is between clips).
    public bool IsSpeaking => sequence != null || (source != null && source.isPlaying);
    // Fired when the narrator starts talking, so artifact voices can stop (no two voices at once).
    public event Action SpeechStarted;
    // Fired when the player skips a narration clip (story sound effects stop with it).
    public event Action Skipped;
    // Set while something (e.g. the controller tutorial) must finish before room intros may start.
    public bool HoldRoomIntros { get; set; }
    // The clip being spoken right now (the original asset, not the leveled copy), or null.
    public AudioClip CurrentClip { get; private set; }
    public float PlaybackTime => source != null ? source.time : 0f;

    object pauseOwner;

    // A story sound owns the pause, so an interrupted story cannot resume a different voice.
    public bool PauseForStorySound(object owner, AudioClip expectedClip)
    {
        if (owner == null || pauseOwner != null || CurrentClip != expectedClip || !source.isPlaying)
            return false;
        pauseOwner = owner;
        source.Pause();
        return true;
    }

    public void ResumeAfterStorySound(object owner)
    {
        if (!ReferenceEquals(pauseOwner, owner)) return;
        pauseOwner = null;
        if (CurrentClip != null) source.UnPause();
    }

    AudioSource source;
    Coroutine sequence;

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f; // 2D: a voice, not a sound in the room
        source.volume = volume;
        AudioLevel.TargetRms = targetLoudness;
        AudioLevel.Leveled(gameIntroClip);
        AudioLevel.Leveled(roomIntroClip);
        AudioLevel.Leveled(shortRoomIntroClip);
    }

    void OnEnable()
    {
        if (skipAction.bindings.Count == 0)
        {
            skipAction.AddBinding("<XRController>{RightHand}/primaryButton");
            skipAction.AddBinding("<Keyboard>/space");
        }
        skipAction.performed += OnSkip;
        skipAction.Enable();
    }

    void OnDisable()
    {
        skipAction.performed -= OnSkip;
        skipAction.Disable();
    }

    void OnSkip(InputAction.CallbackContext _)
    {
        if (SkipEnabled) SkipCurrentClip();
    }

    // Ends the clip that is playing now. The sequence continues with its next clip; skipping the
    // game intro ends it and unlocks movement.
    [ContextMenu("Skip Current Clip")]
    public void SkipCurrentClip()
    {
        if (source != null && (source.isPlaying || pauseOwner != null))
        {
            pauseOwner = null;
            source.Stop();
            Skipped?.Invoke();
        }
    }

    void Start()
    {
        if (gameIntroClip != null)
            StartCoroutine(GameIntro());
    }

    IEnumerator GameIntro()
    {
        IsGameIntroPlaying = true;
        var locked = lockMovementDuringIntro ? LockMovement() : null;

        PlaySequence(gameIntroClip);
        yield return sequence;

        if (locked != null)
            foreach (var provider in locked)
                if (provider != null)
                    provider.enabled = true;
        IsGameIntroPlaying = false;
    }

    // Switches off every enabled locomotion provider (move, turn, teleport) and returns them for restoring.
    // Head tracking is not a locomotion provider, so looking around keeps working.
    static List<Behaviour> LockMovement()
    {
        var locked = new List<Behaviour>();
        foreach (var provider in FindObjectsByType<LocomotionProvider>())
        {
            if (!provider.enabled) continue;
            provider.enabled = false;
            locked.Add(provider);
        }
        return locked;
    }

    // Plays the clips one after another, replacing anything the narrator is currently saying.
    public Coroutine PlaySequence(params AudioClip[] clips)
    {
        Stop();
        sequence = StartCoroutine(Sequence(clips));
        SpeechStarted?.Invoke();
        return sequence;
    }

    IEnumerator Sequence(AudioClip[] clips)
    {
        // Always yield once first: if every clip is null the coroutine would otherwise finish before
        // PlaySequence stores it, leaving `sequence` set forever (IsSpeaking stuck at true).
        yield return null;
        foreach (var clip in clips)
        {
            if (clip == null) continue;
            source.clip = AudioLevel.Leveled(clip);
            source.Play();
            CurrentClip = clip;
            while (source.isPlaying || pauseOwner != null)
                yield return null;
            CurrentClip = null;
        }
        sequence = null;
    }

    // Plays the clips after whatever the narrator is saying now (instead of interrupting it).
    public void PlayAfterCurrent(params AudioClip[] clips)
    {
        StartCoroutine(AfterCurrent(clips));
    }

    IEnumerator AfterCurrent(AudioClip[] clips)
    {
        while (IsSpeaking)
            yield return null;
        PlaySequence(clips);
    }

    // Stops the room / artifact intros (the game intro can't be skipped this way).
    public void Stop()
    {
        if (IsGameIntroPlaying && sequence != null)
            return;
        if (sequence != null)
            StopCoroutine(sequence);
        sequence = null;
        CurrentClip = null;
        pauseOwner = null;
        source.Stop();
    }
}
