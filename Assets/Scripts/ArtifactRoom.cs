using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// One artifact room: two candidate artifacts (one real, one fake). Choosing the real one solves the room, hides the
// display (pedestals blocking the path) and removes the door to the next room. Every outcome gives audio + haptic
// feedback so the choice works without vision.
// While the room is active (previous room solved, this one not yet), both artifacts emit a repeating
// spatial hum pulse so blind players can hear where they are: A, then B shortly after, then a pause.
// B plays at a different pitch than A, so the two are heard as separate objects.
//
// Controls (MuseumControls.artifactControls):
// - OneButton (default): a hand coming within reach of an artifact = click + buzz, and that artifact's real/fake
//   description plays from it (after any narration that is playing). Trigger or grip = choose it.
// - GripToHoldTriggerToChoose: hold grip = pick up + description, release = snaps back, trigger while holding = choose.
public class ArtifactRoom : MonoBehaviour
{
    public enum Choice { A, B, Random }

    [Tooltip("The artifact's name. The two candidates are named \"(Real) <name>\" / \"(Fake) <name>\" automatically.")]
    [SerializeField] string artifactName;
    [SerializeField] XRBaseInteractable artifactA;
    [SerializeField] XRBaseInteractable artifactB;
    [Tooltip("Which artifact is the real one. Random picks one when the scene starts.")]
    [SerializeField] Choice correctArtifact = Choice.A;
    [Tooltip("Door that disappears when the correct artifact is chosen. Leave empty for the last room.")]
    [SerializeField] GameObject door;
    [Tooltip("Pedestals + artifacts standing across the path. Hidden when the correct artifact is chosen, clearing the way forward.")]
    [SerializeField] GameObject display;
    [Tooltip("Seconds after the correct choice before the display disappears.")]
    [SerializeField, Min(0f)] float hideDisplayDelay = 0.5f;
    [Tooltip("Hide the pedestal meshes in Play mode (colliders stay, so the player still bumps into them).")]
    [SerializeField] bool hidePedestals = true;
    [Tooltip("This room becomes active when the previous room is solved. Leave empty for the first artifact room (active from the start).")]
    [SerializeField] ArtifactRoom previousRoom;
    [Tooltip("Optional: where the player stands in this room when teleporting (only x/z are used). " +
             "Empty = automatically just in front of the pedestals.")]
    [SerializeField] Transform teleportStop;

    [Header("Distance to the player (supervisor 25 Nov: the artifacts were too close)")]
    [Tooltip("How far (m, along the path) the NEAREST part of the two 3D models must be in front of the player at " +
             "this room's stop. If the models are closer than that, in Play mode the stop moves back by the difference " +
             "AND the artifacts' hitboxes (box / sphere / capsule colliders) move toward the player by the same amount: " +
             "the hitboxes stay exactly where they were relative to the player (same reach, same haptic side guide), " +
             "while the models (and their voices) stay put and look farther away. The Console says per room how far " +
             "the models were and how much was moved. Live in Play mode: change it and the player (if standing at " +
             "this stop) and the hitboxes move right away; copy the value you like after Play. " +
             "0 = off. Not used when Teleport Stop is set.")]
    [SerializeField, Min(0f)] float artifactViewDistance = 2.5f;
    [Tooltip("Play mode: moves both artifacts' HITBOXES (not the models or voices) this far forward, away from the " +
             "player (m, negative = toward). For rooms where the hitboxes end up level with or behind the player's head " +
             "(Struensee: thin 0.2 m boards that were ~0.1 m behind the head, so players reached behind their back). " +
             "Live-tunable in Play mode.")]
    [SerializeField] float hitboxForward;
    [Tooltip("Play mode: moves each artifact's hitbox this far toward the middle of the path (m), so the two are closer " +
             "together and easier to reach from a chair (negative = further apart). Live-tunable in Play mode.")]
    [SerializeField] float hitboxInward;

    [Header("Narration")]
    [Tooltip("The artifact's intro (e.g. \"Uroksen Intro\"). Plays when the player enters the room, followed by the narrator's Room intro.")]
    [SerializeField] AudioClip artifactIntroClip;
    [Tooltip("Description of the REAL artifact (\"... Korrekt\"), played from the artifact.")]
    [SerializeField] AudioClip realClip;
    [Tooltip("Description of the FAKE artifact (\"... Falsk\"), played from the artifact.")]
    [SerializeField] AudioClip fakeClip;
    [Tooltip("The intros start when the player's head passes this local Z (room space; the room's center is 0).")]
    [SerializeField] float entryLocalZ = -4f;
    [Tooltip("Seconds between arriving in the room and the start of the artifact intro (the room's ambience fades in meanwhile).")]
    [SerializeField, Min(0f)] float introDelay = 1.5f;
    [SerializeField, Range(0f, 1f)] float artifactVoiceVolume = 1f;
    [Tooltip("The artifact descriptions play at full volume within this distance (m) of the artifact; they still come " +
             "from its side. The player stands ~2.5-3 m from the models (Artifact View Distance), where the old 1 m made " +
             "the descriptions ~9 dB quieter than the narrator.")]
    [SerializeField, Min(0.5f)] float artifactVoiceFullVolumeDistance = 5f;

    [Header("Reminder when the player gets stuck")]
    [Tooltip("After the story: if the player presses no button for this many seconds while nobody is talking, the " +
             "narrator repeats what to do. Pressing any button (or a voice playing) restarts the count. 0 = off.")]
    [SerializeField, Min(0f)] float idleReminderDelay = 15f;
    [Tooltip("At most this many reminders per room. 0 = no limit.")]
    [SerializeField, Min(0)] int idleReminderMax = 3;
    [Tooltip("What the narrator says. Empty = the narrator's short room intro (\"Vælg imellem de to genstande\": " +
             "left / right, feel with the controllers, side button = hear, top button = choose).")]
    [SerializeField] AudioClip idleReminderClip;

    [Header("Optional extra information (not recorded yet)")]
    [Tooltip("Longer, optional story about the artifact. Offered after the room is solved: press the main button to hear it, " +
             "or just move on to skip it. Leave empty to offer nothing.")]
    [SerializeField] AudioClip extendedInfoClip;
    [Tooltip("Short prompt played when the extra information is offered (e.g. \"Tryk på knappen hvis du vil høre mere\").")]
    [SerializeField] AudioClip extendedInfoOfferClip;
    [Tooltip("Seconds the offer stays open after the narrator has finished talking.")]
    [SerializeField, Min(0f)] float extendedInfoWindow = 15f;

    [Header("Testing")]
    [Tooltip("Tint the real artifact green and the fake one red (grey while Random is unresolved). Turn off for real models.")]
    [SerializeField] bool showRealFakeColors = false;

    [Header("Audio beacons (off: the controller's proximity buzz guides the hands instead, see MuseumControls)")]
    [Tooltip("Emit a hum pulse from each artifact while the room is active.")]
    [SerializeField] bool soundBeacons = false;
    [Tooltip("Sound pulse repeatedly emitted from each artifact while the room is active. A placeholder hum is used if empty.")]
    [SerializeField] AudioClip beaconClip;
    [Tooltip("Seconds of silence after both pulses have finished, before the next round.")]
    [SerializeField, Min(0f)] float beaconPulseGap = 1f;
    [Tooltip("Seconds between the start of A's pulse and the start of B's pulse.")]
    [SerializeField, Min(0f)] float beaconOffsetB = 0.2f;
    [Tooltip("Pitch of artifact A's beacon (1 = original).")]
    [SerializeField, Range(0.5f, 2f)] float beaconPitchA = 1f;
    [Tooltip("Pitch of artifact B's beacon. Different from A so the two are heard as separate objects (1.5 = a fifth higher).")]
    [SerializeField, Range(0.5f, 2f)] float beaconPitchB = 1.5f;
    [SerializeField, Range(0f, 1f)] float beaconVolume = 0.5f;
    [Tooltip("Distance (m) at which the beacon starts getting quieter.")]
    [SerializeField] float beaconMinDistance = 1f;
    [Tooltip("Distance (m) beyond which the beacon is silent.")]
    [SerializeField] float beaconMaxDistance = 20f;

    [Header("Room ambience (optional)")]
    [Tooltip("Looping background sound for this artifact's room (e.g. wind / sea / fire). Plays from the display while the player " +
             "is in the room. Empty = none.")]
    [SerializeField] AudioClip ambienceClip;
    [SerializeField, Range(0f, 1f)] float ambienceVolume = 0.3f;
    [Tooltip("The background loops were recorded at very different levels (the Guldhornene wind ~8 dB quieter than the " +
             "Uroksen background). Each loop is brought to this loudness (RMS of the audible parts) before Ambience Volume " +
             "is applied. 0 = loops as recorded.")]
    [SerializeField, Range(0f, 0.3f)] float ambienceLoudness = 0.1f;
    [Tooltip("The ambience plays while the player's head is within this distance (m) of the room's center along the path.")]
    [SerializeField, Min(0f)] float roomHalfLength = 6f;

    [Header("Ducking + fades")]
    [Tooltip("Beacons and ambience are turned down to this fraction while someone is talking (narrator or artifact).")]
    [SerializeField, Range(0f, 1f)] float duckWhileTalking = 0.3f;
    [Tooltip("Seconds for beacons / ambience to fade in or out (also when ducking).")]
    [SerializeField, Min(0.01f)] float fadeTime = 0.6f;

    [Header("Answer feedback")]
    [Tooltip("Played from the door's position, so the player hears where the way forward is. A placeholder chime is used if empty.")]
    [SerializeField] AudioClip correctClip;
    [Tooltip("Played from the chosen artifact; gentle, not punishing. A placeholder tone is used if empty.")]
    [SerializeField] AudioClip wrongClip;
    [SerializeField, Range(0f, 1f)] float wrongVolume = 0.6f;
    [Tooltip("Short tick played the moment a choice is registered (before the result). A placeholder tick is used if empty.")]
    [SerializeField] AudioClip choiceRegisteredClip;
    [Tooltip("Seconds between \"choice registered\" and the result, so the two are heard separately.")]
    [SerializeField, Min(0f)] float resultDelay = 0.2f;
    [Tooltip("Voice line after a correct choice: Narration/Game/Det var korrekt. Set by MED5 > Set Up Feedback Sounds.")]
    [SerializeField] AudioClip encouragementClip;
    [Tooltip("Short, friendly voice line after a wrong choice: Narration/Game/Incorrect (\"Hov, det er vidst ikke helt rigtigt\"). " +
             "Set by MED5 > Set Up Feedback Sounds. No new choice is accepted while it plays.")]
    [SerializeField] AudioClip tryAgainClip;
    [Tooltip("Seconds after a wrong choice before another choice is accepted (prevents double presses).")]
    [SerializeField, Min(0f)] float wrongChoiceCooldown = 1f;

    public UnityEvent onActivated;
    public UnityEvent onSolved;
    public UnityEvent onWrongChoice;

    public bool IsActive { get; private set; }
    public bool IsSolved { get; private set; }
    // Fired when the artifact intro starts (story sound effects in RoomSoundscape are timed from here).
    public event System.Action IntroStarted;
    public AudioClip ArtifactIntroClip => artifactIntroClip;
    public string ArtifactName => artifactName;
    // True once the room's story has been told (choices are ignored before that). Always true without a narrator.
    public bool StoryFinished { get; private set; }
    // The narrator or one of this room's artifact descriptions is speaking.
    public bool IsTalking => IsAnyVoicePlaying() || (narrator != null && narrator.IsSpeaking);

    XRBaseInteractable correct;
    AudioSource beaconA;
    AudioSource beaconB;
    AudioSource voiceA;
    AudioSource voiceB;
    AudioSource ambience;
    Pose homeA;
    Pose homeB;
    MuseumNarrator narrator;
    MuseumControls controls;
    GuidedNavigation navigation;
    bool introPlayed;
    bool arrivalLogged;
    float enteredAt = -1f;

    readonly int[] reach = { -1, -1 }; // per hand: 0 = A, 1 = B, -1 = nothing in reach
    XRBaseInteractable describing;     // artifact whose description should play next (OneButton)
    bool descriptionPending;
    bool choosing;
    float nextChoiceTime;
    bool offerOpen;
    float offerExpires = -1f;
    float duck = 1f, beaconFade, ambienceFade;
    readonly XRSelectFilterDelegate noGrabbing = new XRSelectFilterDelegate((_, _) => false);
    bool grabBlocked;
    float lastActivity = -1f;
    int idleReminders;

    void Awake()
    {
        if (hidePedestals && display != null)
            foreach (var r in display.GetComponentsInChildren<Renderer>(true))
                if (r.name.StartsWith("Pedestal") || r.name.StartsWith("Divider"))
                    r.enabled = false;

        if (artifactA != null) homeA = new Pose(artifactA.transform.localPosition, artifactA.transform.localRotation);
        if (artifactB != null) homeB = new Pose(artifactB.transform.localPosition, artifactB.transform.localRotation);
        voiceA = CreateVoiceSource(artifactA);
        voiceB = CreateVoiceSource(artifactB);
        hitboxesShifted = false; // colliders are back at their saved centers at every Play start
        appliedExtra = 0f;
        appliedModelDistance = -1f;

        var choice = correctArtifact;
        if (choice == Choice.Random)
            choice = Random.value < 0.5f ? Choice.A : Choice.B;
        correct = choice == Choice.A ? artifactA : artifactB;
        RefreshArtifactLabels(choice);

        if (correctClip == null) correctClip = PlaceholderAudio.Correct;
        if (wrongClip == null) wrongClip = PlaceholderAudio.Wrong;
        if (choiceRegisteredClip == null) choiceRegisteredClip = PlaceholderAudio.Press;
        if (beaconClip == null) beaconClip = PlaceholderAudio.Hum;

        beaconA = CreateBeaconSource(artifactA, beaconPitchA);
        beaconB = CreateBeaconSource(artifactB, beaconPitchB);
        ambience = CreateAmbienceSource();
    }

    void Start()
    {
        narrator = FindAnyObjectByType<MuseumNarrator>();
        controls = MuseumControls.Get();
        navigation = FindAnyObjectByType<GuidedNavigation>();
        controls.MainPressed += OnMainPressed;
        controls.ListenPressed += OnListenPressed;
        controls.ChoosePressed += OnChoosePressed;
        if (narrator != null) narrator.SpeechStarted += OnNarratorSpeaks;
        if (navigation != null) navigation.Teleported += OnPlayerTeleported;
        ApplyControlScheme();

        if (previousRoom == null)
            Activate();
        else
            previousRoom.onSolved.AddListener(Activate);
    }

    void OnDestroy()
    {
        if (previousRoom != null)
            previousRoom.onSolved.RemoveListener(Activate);
        if (controls != null)
        {
            controls.MainPressed -= OnMainPressed;
            controls.ListenPressed -= OnListenPressed;
            controls.ChoosePressed -= OnChoosePressed;
        }
        if (narrator != null) narrator.SpeechStarted -= OnNarratorSpeaks;
        if (navigation != null) navigation.Teleported -= OnPlayerTeleported;
    }

    void OnValidate()
    {
        RefreshArtifactLabels(correctArtifact);

        // Live tuning of the beacons in Play mode (volume is set every frame in UpdateBackgroundAudio).
        if (beaconA != null) beaconA.pitch = beaconPitchA;
        if (beaconB != null) beaconB.pitch = beaconPitchB;
    }

    public void SetArtifactName(string newName)
    {
        artifactName = newName;
        RefreshArtifactLabels(correctArtifact);
    }

    public void Activate()
    {
        if (IsActive || IsSolved)
            return;
        // Level this room's voice clips now, so it doesn't cause a hitch when they first play.
        AudioLevel.Leveled(artifactIntroClip);
        AudioLevel.Leveled(realClip);
        AudioLevel.Leveled(fakeClip);
        IsActive = true;
        StartCoroutine(BeaconLoop());
        onActivated.Invoke();
    }

    // Where the player should stand in this room when teleporting (world space; y = the room's floor level).
    // The teleport stop if set, otherwise `standDistance` in front of the pedestals' front edge, on the path, moved
    // further back if the 3D models would be closer than `artifactViewDistance` (see ExtraDistance).
    public Vector3 GetTeleportStop(float standDistance)
    {
        if (teleportStop != null)
            return teleportStop.position;
        float baseZ = BaseStopZ(standDistance);
        return transform.TransformPoint(new Vector3(0f, 0f, baseZ - ExtraDistance(baseZ, out _)));
    }

    // Room-local z of the stop before the model distance is applied.
    float BaseStopZ(float standDistance)
    {
        float frontZ = float.PositiveInfinity;
        if (display != null)
        {
            foreach (var box in display.GetComponentsInChildren<BoxCollider>(true))
            {
                if (!box.name.StartsWith("Pedestal") && !box.name.StartsWith("Divider")) continue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.size * 0.5f,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    frontZ = Mathf.Min(frontZ, transform.InverseTransformPoint(box.transform.TransformPoint(corner)).z);
                }
            }
            if (float.IsPositiveInfinity(frontZ))
                frontZ = transform.InverseTransformPoint(display.transform.position).z - 1f;
        }
        else
        {
            frontZ = 0f;
        }
        return frontZ - standDistance;
    }

    // How much further back (m) the stop at room-local z `stopZ` must go so the nearest part of the 3D models is at
    // least `artifactViewDistance` in front of it (along the path). `modelFrontZ` = room-local z of that nearest part
    // (+infinity if no model renderer was found). The models don't move, so this is the same every time it's asked.
    float ExtraDistance(float stopZ, out float modelFrontZ)
    {
        modelFrontZ = float.PositiveInfinity;
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            // The 3D model = renderers below the artifact object; the artifact's own renderer (the old placeholder
            // orb) only counts if there is no model.
            var renderers = artifact.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer))
                .ToList();
            var models = renderers.Where(r => r.gameObject != artifact.gameObject).ToList();
            foreach (var r in models.Count > 0 ? models : renderers)
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    modelFrontZ = Mathf.Min(modelFrontZ, transform.InverseTransformPoint(corner).z);
                }
            }
        }
        if (artifactViewDistance <= 0f || float.IsPositiveInfinity(modelFrontZ))
            return 0f;
        return Mathf.Max(0f, artifactViewDistance - (modelFrontZ - stopZ));
    }

    // Play mode, called by GuidedNavigation when it builds the teleport stops (the stop itself is already moved back by
    // ExtraDistance) and again whenever Artifact View Distance is changed in the inspector: moves every collider of both
    // artifacts the same amount toward the player (along the path) by shifting the collider's center. The artifact
    // object itself (model + voice) doesn't move, so the hitboxes keep their place relative to the player while the
    // models look farther away. Safe to call again: only the difference to what was already shifted is applied.
    public void ApplyModelDistance(float standDistance)
    {
        if (teleportStop != null) return;
        hitboxesShifted = true;
        appliedStandDistance = standDistance;
        appliedModelDistance = artifactViewDistance;
        ApplyHitboxNudge(); // independent of the view distance below
        float baseZ = BaseStopZ(standDistance);
        float extra = ExtraDistance(baseZ, out float modelFrontZ);
        if (float.IsPositiveInfinity(modelFrontZ))
        {
            Debug.LogWarning($"[ArtifactRoom] {name}: no 3D model renderer found under the artifacts, so the model " +
                             "distance can't be measured; stop and hitboxes are left as they are.", this);
            return;
        }
        Debug.Log($"[ArtifactRoom] {name}: models are {modelFrontZ - baseZ:0.00} m in front of the original stop; " +
                  (extra > 0f
                      ? $"stop {extra:0.00} m back and hitboxes {extra:0.00} m toward the player -> models now " +
                        $"{modelFrontZ - baseZ + extra:0.00} m away (Artifact View Distance {artifactViewDistance:0.00} m)."
                      : $"already at least Artifact View Distance {artifactViewDistance:0.00} m, nothing moved."), this);
        float delta = extra - appliedExtra;
        if (Mathf.Abs(delta) > 0.0001f)
            ShiftHitboxes(-transform.forward * delta);
        appliedExtra = extra;
    }
    bool hitboxesShifted;
    float appliedExtra, appliedStandDistance, appliedModelDistance = -1f;
    float appliedForward, appliedInward;

    // hitboxForward / hitboxInward: only the difference to what was already applied is moved, so it can be tuned live.
    void ApplyHitboxNudge()
    {
        float dForward = hitboxForward - appliedForward, dInward = hitboxInward - appliedInward;
        if (Mathf.Abs(dForward) < 0.0001f && Mathf.Abs(dInward) < 0.0001f) return;
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            // Inward = toward the path's center line (room-local x = 0), whichever side the artifact stands on.
            float side = Mathf.Sign(transform.InverseTransformPoint(artifact.transform.position).x);
            ShiftHitboxes(artifact, transform.forward * dForward - transform.right * (side * dInward));
        }
        appliedForward = hitboxForward;
        appliedInward = hitboxInward;
        Debug.Log($"[ArtifactRoom] {name}: hitboxes moved {hitboxForward:0.00} m forward and {hitboxInward:0.00} m inward " +
                  "(models and voices stay).", this);
    }
    // Fired when Artifact View Distance was changed in Play mode and this room's stop moved (GuidedNavigation moves the stop,
    // and the player if they are standing at it).
    public event System.Action<ArtifactRoom> StopMoved;

    void ShiftHitboxes(Vector3 worldShift)
    {
        foreach (var artifact in new[] { artifactA, artifactB })
            if (artifact != null) ShiftHitboxes(artifact, worldShift, false);
        Physics.SyncTransforms();
    }

    void ShiftHitboxes(XRBaseInteractable artifact, Vector3 worldShift, bool sync = true)
    {
        foreach (var c in artifact.GetComponentsInChildren<Collider>(true))
        {
            var local = c.transform.InverseTransformVector(worldShift);
            switch (c)
            {
                case BoxCollider box: box.center += local; break;
                case SphereCollider sphere: sphere.center += local; break;
                case CapsuleCollider capsule: capsule.center += local; break;
                default:
                    Debug.LogWarning($"[ArtifactRoom] {name}: can't move the {c.GetType().Name} on {c.name} " +
                                     "(only box / sphere / capsule colliders); that hitbox stays where it was.", c);
                    break;
            }
        }
        if (sync) Physics.SyncTransforms();
    }

    // Colliders of both artifacts (for checking they can be reached from the teleport stop).
    public IEnumerable<(string name, IList<Collider> colliders)> Artifacts()
    {
        if (artifactA != null) yield return (artifactA.name, artifactA.colliders);
        if (artifactB != null) yield return (artifactB.name, artifactB.colliders);
    }

    // Round: A pulses, B pulses beaconOffsetB later, then silence for beaconPulseGap after both finish.
    // Values are read every round so they can be tuned live in Play mode.
    IEnumerator BeaconLoop()
    {
        while (IsActive)
        {
            if (!soundBeacons) { yield return null; continue; } // can be switched on live in Play mode
            if (beaconA != null) beaconA.Play();
            yield return new WaitForSeconds(beaconOffsetB);
            if (!IsActive) yield break;
            if (beaconB != null) beaconB.Play();

            float endA = beaconClip.length / beaconPitchA;
            float endB = beaconOffsetB + beaconClip.length / beaconPitchB;
            yield return new WaitForSeconds(Mathf.Max(endA, endB) - beaconOffsetB + beaconPulseGap);
        }
    }

    IEnumerator HideDisplayAfterDelay()
    {
        yield return new WaitForSeconds(hideDisplayDelay);
        display.SetActive(false);
    }

    void Update()
    {
        // Artifact View Distance changed in the inspector during Play: move the hitboxes + the stop (and the player) live.
        if (hitboxesShifted && teleportStop == null && !Mathf.Approximately(artifactViewDistance, appliedModelDistance))
        {
            ApplyModelDistance(appliedStandDistance);
            StopMoved?.Invoke(this);
        }
        // Hitbox Forward / Inward changed in the inspector during Play: move the hitboxes right away.
        if (hitboxesShifted && (!Mathf.Approximately(hitboxForward, appliedForward) || !Mathf.Approximately(hitboxInward, appliedInward)))
            ApplyHitboxNudge();
        if (controls != null && grabBlocked != (controls.ArtifactControls != MuseumControls.ArtifactControlScheme.GripToHoldTriggerToChoose))
            ApplyControlScheme();

        UpdateEntryIntro();
        if (controls == null || !controls.UsesSideButtons)
            UpdateReach(); // side-button scheme: no reaching, the buttons pick the artifact
        else
            UpdateSideGuide();
        UpdatePendingDescription();
        UpdateIdleReminder();
        UpdateExtendedInfoOffer();
        UpdateBackgroundAudio();
    }

    // Artifact intro + Room intro, once, when the player enters the active room.
    void UpdateEntryIntro()
    {
        if (introPlayed || !IsActive || narrator == null || narrator.IsGameIntroPlaying || narrator.HoldRoomIntros)
            return;
        var cam = Camera.main;
        if (cam == null || transform.InverseTransformPoint(cam.transform.position).z < entryLocalZ
            || (navigation != null && navigation.WaitingForFirstTeleport))
        {
            enteredAt = -1f;
            return;
        }
        if (enteredAt < 0f)
        {
            enteredAt = Time.time;
            if (!arrivalLogged) { arrivalLogged = true; SessionLogger.RoomEvent(this, "Arrived"); }
        }
        if (Time.time < enteredAt + introDelay)
            return; // a short quiet moment after arriving
        introPlayed = true;
        narrator.PlaySequence(artifactIntroClip, narrator.TakeRoomIntro());
        SessionLogger.RoomEvent(this, "StoryStarted");
        IntroStarted?.Invoke();
        StartCoroutine(WaitForStoryToEnd());
    }

    // Choosing is locked until the story (artifact intro + room intro) is over, or skipped.
    IEnumerator WaitForStoryToEnd()
    {
        yield return null; // the narrator starts on the next frame
        while (narrator != null && narrator.IsSpeaking)
            yield return null;
        StoryFinished = true;
        SessionLogger.RoomEvent(this, "StoryFinished", "choosing possible");
    }

    // The player has done nothing for `idleReminderDelay` s since the story (no press, nobody talking): the narrator
    // repeats what to do. Any press, voice or choice result restarts the count.
    void UpdateIdleReminder()
    {
        if (idleReminderDelay <= 0f || !IsActive || IsSolved || !StoryFinished || narrator == null)
        {
            // Count only from the end of the story. Presses before it (e.g. answering the previous room's quiz
            // question, which this room also sees) left an old time here, so the reminder fired the moment the story
            // ended and the controls were repeated in every room.
            lastActivity = -1f;
            return;
        }
        if (lastActivity < 0f || IsTalking || choosing || Time.time < nextChoiceTime)
        {
            lastActivity = Time.time;
            return;
        }
        if ((idleReminderMax > 0 && idleReminders >= idleReminderMax) || Time.time - lastActivity < idleReminderDelay)
            return;
        var clip = idleReminderClip != null ? idleReminderClip : narrator.ReminderClip;
        if (clip == null)
            return;
        idleReminders++;
        lastActivity = Time.time;
        narrator.PlaySequence(clip);
        SessionLogger.RoomEvent(this, "IdleReminder", $"#{idleReminders}: no press for {idleReminderDelay:F0} s; {clip.name}");
    }

    // A button press in this room (handled or not): the player isn't stuck.
    void MarkActivity() => lastActivity = Time.time;

    // For the session log's test conditions.
    public bool SoundBeacons => soundBeacons;
    public bool HasAmbience => ambienceClip != null;

    // For the session log: "Real" / "Fake".
    string Target(XRBaseInteractable artifact) => artifact == null ? "" : artifact == correct ? "Real" : "Fake";

    // Why a press is ignored before the story is over (for the session log).
    string NotYetReason => introPlayed ? "BlockedStory" : "BlockedNotArrived";

    // Tracks which artifact each hand is within reach of; a new one = click + buzz (+ its description in OneButton).
    void UpdateReach()
    {
        if (controls == null)
            return;
        var targets = new IList<Collider>[]
        {
            artifactA != null ? artifactA.colliders : null,
            artifactB != null ? artifactB.colliders : null,
        };
        for (int h = 0; h < 2; h++)
        {
            int now = IsActive ? controls.UpdateReach((Hand)h, targets, reach[h]) : -1;
            // Not on an artifact yet: the controller ticks faster the closer it gets to the nearest one.
            if (IsActive && now < 0)
                controls.Guide((Hand)h, Mathf.Min(controls.DistanceTo((Hand)h, targets[0]), controls.DistanceTo((Hand)h, targets[1])));
            if (now == reach[h])
                continue;
            reach[h] = now;
            if (now < 0)
                continue;
            var artifact = now == 0 ? artifactA : artifactB;
            controls.ReachFeedback((Hand)h, artifact.transform.position);
            if (controls.ArtifactControls == MuseumControls.ArtifactControlScheme.OneButton)
                RequestDescription(artifact);
        }
    }

    // SideListenTopChoose: each controller vibrates more the closer that hand is to its own side's artifact.
    void UpdateSideGuide()
    {
        // Only once the player has actually arrived here (the room's story has started), not already at the
        // game intro / start stop while this first room is "active" but still far away.
        if (!IsActive || IsSolved || !introPlayed)
            return;
        for (int h = 0; h < 2; h++)
        {
            var artifact = SideArtifact((Hand)h);
            if (artifact == null) continue;
            float distance = controls.DistanceTo((Hand)h, artifact.colliders);
            controls.SideGuide((Hand)h, distance);
            SessionLogger.HandDistance(this, (Hand)h, Target(artifact), distance, controls.SideGuideStrength(distance));
        }
    }

    void RequestDescription(XRBaseInteractable artifact)
    {
        if (describing == artifact && VoiceOf(artifact) != null && VoiceOf(artifact).isPlaying)
            return; // already telling this one
        describing = artifact;
        descriptionPending = true;
    }

    // Descriptions wait for the narrator to finish (never talk over the story), and only start if a hand is
    // still on that artifact by then.
    void UpdatePendingDescription()
    {
        if (!descriptionPending || !IsActive)
            return;
        if (narrator != null && (narrator.IsSpeaking || !StoryFinished))
            return; // descriptions only after the room's story has been told
        descriptionPending = false;
        int index = describing == artifactA ? 0 : 1;
        if (reach[0] == index || reach[1] == index)
            PlayDescription(describing);
    }

    void PlayDescription(XRBaseInteractable artifact)
    {
        StopVoices();
        var voice = VoiceOf(artifact);
        if (voice == null)
            return;
        voice.clip = AudioLevel.Leveled(artifact == correct ? realClip : fakeClip);
        voice.volume = artifactVoiceVolume;
        if (voice.clip != null)
            voice.Play(); // always from the start
        describing = artifact;
    }

    // The artifact on the player's left / right (looking along the path), whatever A and B are called.
    public XRBaseInteractable SideArtifact(Hand hand)
    {
        if (artifactA == null || artifactB == null)
            return artifactA != null ? artifactA : artifactB;
        bool aIsLeft = transform.InverseTransformPoint(artifactA.transform.position).x
                     <= transform.InverseTransformPoint(artifactB.transform.position).x;
        return (hand == Hand.Left) == aIsLeft ? artifactA : artifactB;
    }

    // SideListenTopChoose: side button = hear that side's artifact (from the start; the other one stops).
    void OnListenPressed(Hand hand)
    {
        if (controls == null || !controls.UsesSideButtons || !IsActive || IsSolved)
            return;
        MarkActivity();
        if (!StoryFinished && narrator != null)
        {
            controls.Haptic(hand, controls.NotYetHaptic); // still telling the story
            SessionLogger.Press(this, SessionLogger.PressKind.Listen, hand, Target(SideArtifact(hand)), NotYetReason);
            return;
        }
        if (narrator != null && narrator.IsSpeaking)
            narrator.Stop(); // e.g. "try again" / encouragement: the player wants to listen now
        var artifact = SideArtifact(hand);
        PlayDescription(artifact);
        controls.Haptic(hand, controls.ListenHaptic);
        SessionLogger.Press(this, SessionLogger.PressKind.Listen, hand, Target(artifact), "Played");
    }

    // SideListenTopChoose: top-back button = choose that side's artifact.
    void OnChoosePressed(Hand hand)
    {
        if (controls == null || !controls.UsesSideButtons || !IsActive || IsSolved)
            return;
        MarkActivity();
        if (!StoryFinished && narrator != null)
        {
            controls.Haptic(hand, controls.NotYetHaptic);
            SessionLogger.Press(this, SessionLogger.PressKind.Choose, hand, Target(SideArtifact(hand)), NotYetReason);
            return;
        }
        Choose(SideArtifact(hand), hand);
    }

    // Desktop playtest (DesktopPlaytest): 0 = left artifact, 1 = right artifact.
    // Returns what happened, for the desktop help box.
    public string DescribeFromDesktop(int index)
    {
        if (!IsActive) return $"{name} is not active";
        if (!StoryFinished && narrator != null) return "Wait: the story is still being told";
        var artifact = SideArtifact(index == 0 ? Hand.Left : Hand.Right);
        if (artifact == null) return $"{name}: no {(index == 0 ? "left" : "right")} artifact";
        var clip = artifact == correct ? realClip : fakeClip;
        if (clip == null) return $"{name}: no {(artifact == correct ? "Korrekt" : "Falsk")} clip assigned";
        if (narrator != null) narrator.Stop(); // like picking it up: the description interrupts the room narration
        PlayDescription(artifact);
        var voice = VoiceOf(artifact);
        return voice != null && voice.isPlaying
            ? $"Playing {artifact.name} ({clip.name})"
            : $"{artifact.name}: description didn't start (narrator still talking?)";
    }

    public void ChooseFromDesktop(int index)
    {
        var hand = index == 0 ? Hand.Left : Hand.Right;
        Choose(SideArtifact(hand), hand);
    }

    AudioSource VoiceOf(XRBaseInteractable artifact) => artifact == artifactA ? voiceA : artifact == artifactB ? voiceB : null;

    // Narrator and artifact voices never overlap: whoever starts last wins.
    void OnNarratorSpeaks()
    {
        StopVoices();
    }

    bool IsAnyVoicePlaying() => (voiceA != null && voiceA.isPlaying) || (voiceB != null && voiceB.isPlaying);

    // Beacons + ambience: fade in/out and duck while someone is talking.
    void UpdateBackgroundAudio()
    {
        bool talking = IsAnyVoicePlaying() || (narrator != null && narrator.IsSpeaking);
        float step = Time.deltaTime / fadeTime;
        duck = Mathf.MoveTowards(duck, talking ? duckWhileTalking : 1f, step);
        beaconFade = Mathf.MoveTowards(beaconFade, IsActive && soundBeacons ? 1f : 0f, step);

        float beaconVol = beaconVolume * duck * beaconFade;
        if (beaconA != null) beaconA.volume = beaconVol;
        if (beaconB != null) beaconB.volume = beaconVol;
        if (beaconFade <= 0f) StopBeacons();

        if (ambience != null)
        {
            bool inRoom = false;
            var cam = Camera.main;
            // Silent until the facilitator starts the game (MuseumNarrator.WaitingForStart).
            if (cam != null && (IsActive || IsSolved) && (narrator == null || !narrator.WaitingForStart))
                inRoom = Mathf.Abs(transform.InverseTransformPoint(cam.transform.position).z) <= roomHalfLength;
            ambienceFade = Mathf.MoveTowards(ambienceFade, inRoom ? 1f : 0f, step);
            ambience.volume = ambienceVolume * duck * ambienceFade;
            if (ambienceFade > 0f && !ambience.isPlaying && ambience.isActiveAndEnabled) ambience.Play();
            else if (ambienceFade <= 0f && ambience.isPlaying) ambience.Stop();
        }
    }

    void StopBeacons()
    {
        if (beaconA != null && beaconA.isPlaying) beaconA.Stop();
        if (beaconB != null && beaconB.isPlaying) beaconB.Stop();
    }

    AudioSource CreateVoiceSource(XRBaseInteractable artifact)
    {
        if (artifact == null)
            return null;
        var source = artifact.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;      // comes from the artifact itself
        source.spatialize = true;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = artifactVoiceFullVolumeDistance; // full volume where the player stands
        source.maxDistance = Mathf.Max(15f, artifactVoiceFullVolumeDistance * 3f);
        source.dopplerLevel = 0f;
        source.volume = artifactVoiceVolume;
        return source;
    }

    AudioSource CreateBeaconSource(XRBaseInteractable artifact, float pitch)
    {
        if (artifact == null)
            return null;
        var source = artifact.gameObject.AddComponent<AudioSource>();
        source.clip = beaconClip;
        source.pitch = pitch;
        source.volume = 0f; // faded in by UpdateBackgroundAudio
        source.playOnAwake = false;
        source.spatialBlend = 1f; // fully 3D
        source.spatialize = true; // uses an HRTF spatializer plugin if one is installed
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = beaconMinDistance;
        source.maxDistance = beaconMaxDistance;
        source.dopplerLevel = 0f;
        return source;
    }

    AudioSource CreateAmbienceSource()
    {
        if (ambienceClip == null)
            return null;
        // On its own child at the display's position: the display is hidden after solving (a disabled source can't play),
        // but the ambience keeps playing while the player is still in the room.
        var host = new GameObject("Ambience");
        host.transform.SetParent(transform, false);
        if (display != null) host.transform.position = display.transform.position;
        var source = host.AddComponent<AudioSource>();
        source.clip = ambienceLoudness > 0f ? AudioLevel.Leveled(ambienceClip, ambienceLoudness) : ambienceClip;
        source.loop = true;
        source.volume = 0f;
        source.playOnAwake = false;
        source.spatialBlend = 0.7f; // mostly from the display, but still audible across the room
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = roomHalfLength * 2f;
        source.dopplerLevel = 0f;
        return source;
    }

    // Names and (optionally) tints both candidates. With Random, they show "(?)" / grey until play mode resolves it.
    void RefreshArtifactLabels(Choice realOne)
    {
        RefreshArtifact(artifactA, realOne, Choice.A);
        RefreshArtifact(artifactB, realOne, Choice.B);
    }

    void RefreshArtifact(XRBaseInteractable artifact, Choice realOne, Choice candidate)
    {
        if (artifact == null)
            return;

        string label = realOne == Choice.Random ? "(?)" : realOne == candidate ? "(Real)" : "(Fake)";
        if (!string.IsNullOrEmpty(artifactName))
            artifact.gameObject.name = $"{label} {artifactName}";

        // Property blocks tint the renderers without creating or modifying material assets.
        Color tint = realOne == Choice.Random ? Color.grey : realOne == candidate ? Color.green : Color.red;
        // Orbs: real = green, fake = red. 3D models (children of the orb): only the fake is tinted red,
        // the real one keeps its own colors.
        bool isFake = realOne != Choice.Random && realOne != candidate;
        foreach (var r in artifact.GetComponentsInChildren<Renderer>(true))
        {
            bool isModel = r.gameObject != artifact.gameObject;
            if (showRealFakeColors && (!isModel || isFake))
            {
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint); // URP shaders
                block.SetColor("_Color", tint);     // built-in / legacy shaders
                block.SetColor("baseColorFactor", tint); // glTFast (.glb models, e.g. the Struensee axe)
                r.SetPropertyBlock(block);
            }
            else
            {
                r.SetPropertyBlock(null);
            }
        }
    }

    // OneButton / SideListenTopChoose: artifacts can't be grabbed (grip is a button with its own meaning).
    // Grip scheme: normal XRI grabbing.
    void ApplyControlScheme()
    {
        bool block = controls != null && controls.ArtifactControls != MuseumControls.ArtifactControlScheme.GripToHoldTriggerToChoose;
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            if (block)
            {
                if (artifact.isSelected && artifact.interactionManager != null)
                    artifact.interactionManager.CancelInteractableSelection((IXRSelectInteractable)artifact);
                artifact.selectFilters.Add(noGrabbing);
            }
            else
            {
                artifact.selectFilters.Remove(noGrabbing);
            }
        }
        grabBlocked = block;
    }

    // XRI events, used by the grip scheme:
    // - grab (grip) = pick the artifact up; its description plays from the start
    // - release = the artifact snaps back onto its pedestal and its description stops
    // - trigger while holding = choose this artifact
    void OnEnable()
    {
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            artifact.selectEntered.AddListener(OnArtifactGrabbed);
            artifact.selectExited.AddListener(OnArtifactReleased);
            artifact.activated.AddListener(OnArtifactActivated);
        }
    }

    void OnDisable()
    {
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            artifact.selectEntered.RemoveListener(OnArtifactGrabbed);
            artifact.selectExited.RemoveListener(OnArtifactReleased);
            artifact.activated.RemoveListener(OnArtifactActivated);
        }
    }

    void OnArtifactGrabbed(SelectEnterEventArgs args)
    {
        var grabbed = args.interactableObject as XRBaseInteractable;
        if (controls != null)
            controls.Haptic(MuseumControls.HandOf(args.interactorObject), controls.PickUpHaptic);
        if (narrator != null)
            narrator.Stop();
        PlayDescription(grabbed);
    }

    void OnArtifactReleased(SelectExitEventArgs args)
    {
        var released = args.interactableObject as XRBaseInteractable;
        VoiceOf(released)?.Stop();
        // Wait a frame: the grab interactable restores its parent / physics state on release.
        StartCoroutine(SnapHomeNextFrame(released));
    }

    void OnArtifactActivated(ActivateEventArgs args)
    {
        if (controls != null && controls.ArtifactControls == MuseumControls.ArtifactControlScheme.OneButton)
            return; // OneButton handles the trigger itself
        Choose(args.interactableObject as XRBaseInteractable, MuseumControls.HandOf(args.interactorObject));
    }

    // OneButton: trigger / grip chooses the artifact that hand is on. After solving, it accepts the extra information offer.
    void OnMainPressed(Hand hand)
    {
        if (offerOpen)
        {
            offerOpen = false;
            if (narrator != null)
            {
                narrator.PlaySequence(extendedInfoClip);
                if (controls != null) controls.Haptic(hand, controls.PressHaptic);
            }
            return;
        }
        if (controls == null || controls.ArtifactControls != MuseumControls.ArtifactControlScheme.OneButton)
            return;
        int index = reach[(int)hand];
        if (index < 0)
            return; // this hand isn't on one of our artifacts
        Choose(index == 0 ? artifactA : artifactB, hand);
    }

    IEnumerator SnapHomeNextFrame(XRBaseInteractable artifact)
    {
        yield return null;
        SnapHome(artifact);
    }

    void SnapHome(XRBaseInteractable artifact)
    {
        if (artifact == null)
            return;
        var home = artifact == artifactA ? homeA : homeB;
        artifact.transform.SetLocalPositionAndRotation(home.position, home.rotation);
        var body = artifact.GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }

    void StopVoices()
    {
        if (voiceA != null) voiceA.Stop();
        if (voiceB != null) voiceB.Stop();
        descriptionPending = false;
    }

    void Choose(XRBaseInteractable chosen, Hand hand)
    {
        if (chosen == null || IsSolved || !IsActive)
            return;
        MarkActivity();
        if (choosing || Time.time < nextChoiceTime)
        {
            // The previous result / "Hov, det er vidst ikke helt rigtigt" is still playing: "not yet" taps, so the
            // press is never silent.
            if (controls != null) controls.Haptic(hand, controls.NotYetHaptic);
            SessionLogger.Press(this, SessionLogger.PressKind.Choose, hand, Target(chosen), "BlockedWait");
            return;
        }
        if (!StoryFinished && narrator != null)
        {
            SessionLogger.Press(this, SessionLogger.PressKind.Choose, hand, Target(chosen), NotYetReason);
            return; // still telling the story: listen first
        }
        SessionLogger.Press(this, SessionLogger.PressKind.Choose, hand, Target(chosen), chosen == correct ? "Correct" : "Wrong");
        StartCoroutine(ChooseRoutine(chosen, hand));
    }

    // 1. "Your choice was registered": tick + short buzz.  2. The result, a moment later so the two are heard apart.
    IEnumerator ChooseRoutine(XRBaseInteractable chosen, Hand hand)
    {
        choosing = true;
        bool isCorrect = chosen == correct;
        if (isCorrect)
            IsSolved = true; // no second choice while the result is on its way

        AudioSource.PlayClipAtPoint(choiceRegisteredClip, chosen.transform.position, 0.8f);
        if (controls != null) controls.Haptic(hand, controls.PressHaptic);
        yield return new WaitForSeconds(resultDelay);

        if (isCorrect)
            Solve(chosen, hand);
        else
            WrongChoice(chosen, hand);
        choosing = false;
    }

    void Solve(XRBaseInteractable chosen, Hand hand)
    {
        IsActive = false; // beacons fade out
        StopVoices();
        // Let go of the artifact so it is back on the pedestal before the display hides.
        if (chosen.isSelected && chosen.interactionManager != null)
            chosen.interactionManager.CancelInteractableSelection((IXRSelectInteractable)chosen);
        SnapHome(chosen);

        var soundPosition = door != null ? door.transform.position : chosen.transform.position;
        AudioSource.PlayClipAtPoint(correctClip, soundPosition);
        if (controls != null) controls.Haptic(hand, controls.CorrectHaptic);
        if (door != null)
            door.SetActive(false);
        if (display != null)
            StartCoroutine(HideDisplayAfterDelay());
        SessionLogger.RoomEvent(this, "Solved");
        onSolved.Invoke();

        // Short encouragement, then the optional extra information offer. Waits for the chime to finish.
        if (narrator != null)
        {
            var lines = new List<AudioClip>();
            if (encouragementClip != null) lines.Add(encouragementClip);
            if (extendedInfoClip != null && extendedInfoOfferClip != null) lines.Add(extendedInfoOfferClip);
            if (lines.Count > 0)
                StartCoroutine(SpeakAfter(correctClip != null ? correctClip.length : 0.5f, lines.ToArray()));
        }
        if (extendedInfoClip != null)
        {
            offerOpen = true;
            offerExpires = -1f;
        }
    }

    void WrongChoice(XRBaseInteractable chosen, Hand hand)
    {
        nextChoiceTime = Time.time + wrongChoiceCooldown;
        AudioSource.PlayClipAtPoint(wrongClip, chosen.transform.position, wrongVolume);
        if (controls != null) controls.Haptic(hand, controls.WrongHaptic);
        if (tryAgainClip != null && narrator != null)
        {
            float delay = wrongClip != null ? wrongClip.length : 0.5f;
            StartCoroutine(SpeakAfter(delay, tryAgainClip));
            // Don't accept the next choice while the narrator is still saying "Hov, det er vidst ikke helt rigtigt".
            nextChoiceTime = Mathf.Max(nextChoiceTime, Time.time + delay + tryAgainClip.length);
        }
        onWrongChoice.Invoke();
    }

    IEnumerator SpeakAfter(float delay, params AudioClip[] clips)
    {
        yield return new WaitForSeconds(delay);
        narrator.PlaySequence(clips);
    }

    // The extra information offer closes `extendedInfoWindow` seconds after the narrator goes quiet.
    void UpdateExtendedInfoOffer()
    {
        if (!offerOpen || narrator == null)
            return;
        var cam = Camera.main;
        if (cam != null && transform.InverseTransformPoint(cam.transform.position).z > roomHalfLength)
        {
            offerOpen = false; // walked on into the next room
            return;
        }
        if (narrator.IsSpeaking)
        {
            offerExpires = -1f;
            return;
        }
        if (offerExpires < 0f)
            offerExpires = Time.time + extendedInfoWindow;
        else if (Time.time > offerExpires)
            offerOpen = false;
    }

    // Moving on = "no thanks" to the extra information.
    void OnPlayerTeleported()
    {
        offerOpen = false;
    }
}
