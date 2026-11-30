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
    [Tooltip("The game waits (silent, nothing happens) until the RIGHT controller's top button (trigger) is pressed, so " +
             "the facilitator can seat the player and start when ready. Desktop: right click. Off = starts at once.")]
    [SerializeField] bool waitForStartButton = true;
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

    [Tooltip("\"Vælg imellem de to genstande\" (left/right + buttons, short): after the artifact intro in rooms 2 .. " +
             "Controls Intro Rooms; the first room gets the full Room Intro. Also the idle reminder in every room. " +
             "Empty = the full one.")]
    [SerializeField] AudioClip shortRoomIntroClip;
    [Tooltip("\"Vælg nu en af genstandene\" (no controls): after the artifact intro in the rooms after Controls Intro " +
             "Rooms (supervisor: by then the player has heard the controls twice). Empty = the short intro.")]
    [SerializeField] AudioClip choosePromptClip;
    [Tooltip("How many rooms explain the controls (room 1 = full Room Intro, rooms 2..N = Short Room Intro). " +
             "The rooms after that only get the Choose Prompt.")]
    [SerializeField, Min(1)] int controlsIntroRooms = 2;
    int roomIntrosGiven;

    // What a room repeats when the player gets stuck (ArtifactRoom idle reminder): the short line WITH the controls,
    // in every room (a stuck player may have forgotten them).
    public AudioClip ReminderClip => shortRoomIntroClip != null ? shortRoomIntroClip : roomIntroClip;

    // Room 1: the full room intro; rooms 2..controlsIntroRooms: the short one with the controls; after that: only
    // "Vælg nu en af genstandene". Missing clips fall back to the longer one.
    public AudioClip TakeRoomIntro()
    {
        roomIntrosGiven++;
        AudioClip clip = roomIntrosGiven <= 1 ? roomIntroClip
                       : roomIntrosGiven <= controlsIntroRooms ? shortRoomIntroClip
                       : choosePromptClip != null ? choosePromptClip : shortRoomIntroClip;
        return clip != null ? clip : roomIntroClip;
    }
    // True from scene start until the game intro has finished, INCLUDING the wait for the start button, so rooms,
    // tutorial and teleports all wait.
    public bool IsGameIntroPlaying { get; private set; }
    // True until the start button is pressed (MuseumControls swallows every button press meanwhile).
    public bool WaitingForStart { get; private set; }
    // Fired once when the game starts (start button pressed, or at once when Wait For Start Button is off).
    public event Action GameStarted;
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
        AudioLevel.Leveled(choosePromptClip);
        roomIntrosGiven = 0;
        // Set here (not in Start) so nothing else can start the game before the first frame.
        WaitingForStart = waitForStartButton;
        IsGameIntroPlaying = true;
    }

    // The start button (right trigger, MuseumControls) or the context menu. Does nothing once the game has started.
    [ContextMenu("Start Game")]
    public void BeginGame()
    {
        if (!WaitingForStart) return;
        WaitingForStart = false;
        Debug.Log("[MuseumNarrator] Start button pressed: the game starts.");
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
        StartCoroutine(GameIntro());
    }

    IEnumerator GameIntro()
    {
        IsGameIntroPlaying = true;
        var locked = lockMovementDuringIntro ? LockMovement() : null;

        if (WaitingForStart)
            Debug.Log("[MuseumNarrator] Waiting for the start button (right controller trigger / right click).");
        while (WaitingForStart)
            yield return null;
        GameStarted?.Invoke();

        if (gameIntroClip != null)
        {
            PlaySequence(gameIntroClip);
            yield return sequence;
        }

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
