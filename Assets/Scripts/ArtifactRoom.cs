using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// One artifact room: two candidate artifacts (one real, one fake). Choosing the real one (trigger while holding it)
// solves the room, hides the display (pedestals blocking the path) and removes the door to the next room. Every outcome gives audio + haptic
// feedback so the choice works without vision.
// While the room is active (previous room solved, this one not yet), both artifacts emit a repeating
// spatial hum pulse so blind players can hear where they are: A, then B shortly after, then a pause.
// B plays at a different pitch than A, so the two are heard as separate objects.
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

    [Header("Narration")]
    [Tooltip("The artifact's intro (e.g. \"Uroksen Intro\"). Plays when the player enters the room, followed by the narrator's Room intro.")]
    [SerializeField] AudioClip artifactIntroClip;
    [Tooltip("Plays while the player holds the REAL artifact (\"... Korrekt\").")]
    [SerializeField] AudioClip realClip;
    [Tooltip("Plays while the player holds the FAKE artifact (\"... Falsk\").")]
    [SerializeField] AudioClip fakeClip;
    [Tooltip("The intros start when the player's head passes this local Z (room space; the room's center is 0).")]
    [SerializeField] float entryLocalZ = -4f;
    [SerializeField, Range(0f, 1f)] float artifactVoiceVolume = 1f;

    [Header("Testing")]
    [Tooltip("Tint the real artifact green and the fake one red (grey while Random is unresolved). Turn off for real models.")]
    [SerializeField] bool showRealFakeColors = true;

    [Header("Audio beacons")]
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

    [Header("Feedback")]
    [Tooltip("Played from the door's position, so the player hears where the way forward is. A placeholder tone is used if empty.")]
    [SerializeField] AudioClip correctClip;
    [Tooltip("Played from the chosen artifact. A placeholder tone is used if empty.")]
    [SerializeField] AudioClip wrongClip;
    [Tooltip("Played from an artifact when a hand touches (hovers) it. A placeholder click is used if empty.")]
    [SerializeField] AudioClip touchClip;
    [SerializeField] float correctHapticAmplitude = 0.8f;
    [SerializeField] float correctHapticDuration = 0.5f;
    [SerializeField] float wrongHapticAmplitude = 0.3f;
    [SerializeField] float wrongHapticDuration = 0.1f;
    [SerializeField] float touchHapticAmplitude = 0.25f;
    [SerializeField] float touchHapticDuration = 0.05f;

    public UnityEvent onActivated;
    public UnityEvent onSolved;
    public UnityEvent onWrongChoice;

    public bool IsActive { get; private set; }
    public bool IsSolved { get; private set; }

    XRBaseInteractable correct;
    AudioSource beaconA;
    AudioSource beaconB;
    AudioSource voiceA;
    AudioSource voiceB;
    Pose homeA;
    Pose homeB;
    MuseumNarrator narrator;
    bool introPlayed;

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

        var choice = correctArtifact;
        if (choice == Choice.Random)
            choice = Random.value < 0.5f ? Choice.A : Choice.B;
        correct = choice == Choice.A ? artifactA : artifactB;
        RefreshArtifactLabels(choice);

        if (correctClip == null) correctClip = PlaceholderAudio.Correct;
        if (wrongClip == null) wrongClip = PlaceholderAudio.Wrong;
        if (touchClip == null) touchClip = PlaceholderAudio.Touch;
        if (beaconClip == null) beaconClip = PlaceholderAudio.Hum;

        beaconA = CreateBeaconSource(artifactA, beaconPitchA);
        beaconB = CreateBeaconSource(artifactB, beaconPitchB);
    }

    void Start()
    {
        narrator = FindAnyObjectByType<MuseumNarrator>();

        if (previousRoom == null)
            Activate();
        else
            previousRoom.onSolved.AddListener(Activate);
    }

    void OnDestroy()
    {
        if (previousRoom != null)
            previousRoom.onSolved.RemoveListener(Activate);
    }

    void OnValidate()
    {
        RefreshArtifactLabels(correctArtifact);

        // Live tuning of the beacons in Play mode.
        if (beaconA != null) { beaconA.pitch = beaconPitchA; beaconA.volume = beaconVolume; }
        if (beaconB != null) { beaconB.pitch = beaconPitchB; beaconB.volume = beaconVolume; }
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

    // Round: A pulses, B pulses beaconOffsetB later, then silence for beaconPulseGap after both finish.
    // Values are read every round so they can be tuned live in Play mode.
    IEnumerator BeaconLoop()
    {
        while (IsActive)
        {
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

    void StopBeacons()
    {
        if (beaconA != null) beaconA.Stop();
        if (beaconB != null) beaconB.Stop();
    }

    // Artifact intro + Room intro, once, when the player walks into the active room.
    void Update()
    {
        if (introPlayed || !IsActive || narrator == null || narrator.IsGameIntroPlaying)
            return;
        var cam = Camera.main;
        if (cam == null || transform.InverseTransformPoint(cam.transform.position).z < entryLocalZ)
            return;
        introPlayed = true;
        narrator.PlaySequence(artifactIntroClip, narrator.RoomIntroClip);
    }

    // The real / fake description plays from the artifact itself while it's held.
    AudioSource CreateVoiceSource(XRBaseInteractable artifact)
    {
        if (artifact == null)
            return null;
        var source = artifact.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.minDistance = 1f;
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
        source.volume = beaconVolume;
        source.playOnAwake = false;
        source.spatialBlend = 1f; // fully 3D
        source.spatialize = true; // uses an HRTF spatializer plugin if one is installed
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = beaconMinDistance;
        source.maxDistance = beaconMaxDistance;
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

    // Interaction:
    // - touch (hover) = click + tick haptic
    // - grab (grip) = pick the artifact up; its real/fake description plays from the start
    // - release = the artifact snaps back onto its pedestal and its description stops
    // - trigger while holding = choose this artifact as the real one
    void OnEnable()
    {
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            artifact.hoverEntered.AddListener(OnArtifactTouched);
            artifact.selectEntered.AddListener(OnArtifactGrabbed);
            artifact.selectExited.AddListener(OnArtifactReleased);
            artifact.activated.AddListener(OnArtifactChosen);
        }
    }

    void OnDisable()
    {
        foreach (var artifact in new[] { artifactA, artifactB })
        {
            if (artifact == null) continue;
            artifact.hoverEntered.RemoveListener(OnArtifactTouched);
            artifact.selectEntered.RemoveListener(OnArtifactGrabbed);
            artifact.selectExited.RemoveListener(OnArtifactReleased);
            artifact.activated.RemoveListener(OnArtifactChosen);
        }
    }

    // Confirms "your hand is on an artifact".
    void OnArtifactTouched(HoverEnterEventArgs args)
    {
        var touched = args.interactableObject.transform;
        AudioSource.PlayClipAtPoint(touchClip, touched.position);
        var haptics = args.interactorObject.transform.GetComponentInParent<HapticImpulsePlayer>();
        if (haptics != null)
            haptics.SendHapticImpulse(touchHapticAmplitude, touchHapticDuration);
    }

    void OnArtifactGrabbed(SelectEnterEventArgs args)
    {
        var grabbed = args.interactableObject as XRBaseInteractable;
        if (narrator != null)
            narrator.Stop();
        StopVoices();
        var voice = grabbed == artifactA ? voiceA : voiceB;
        if (voice == null)
            return;
        voice.clip = AudioLevel.Leveled(grabbed == correct ? realClip : fakeClip);
        voice.volume = artifactVoiceVolume;
        if (voice.clip != null)
            voice.Play(); // always from the start
    }

    void OnArtifactReleased(SelectExitEventArgs args)
    {
        var released = args.interactableObject as XRBaseInteractable;
        (released == artifactA ? voiceA : voiceB)?.Stop();
        // Wait a frame: the grab interactable restores its parent / physics state on release.
        StartCoroutine(SnapHomeNextFrame(released));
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
    }

    void OnArtifactChosen(ActivateEventArgs args)
    {
        if (IsSolved)
            return;

        var chosen = args.interactableObject as XRBaseInteractable;
        var haptics = args.interactorObject.transform.GetComponentInParent<HapticImpulsePlayer>();

        if (chosen == correct)
        {
            IsSolved = true;
            IsActive = false;
            StopBeacons();
            StopVoices();
            // Let go of the artifact so it is back on the pedestal before the display hides.
            if (chosen.isSelected && chosen.interactionManager != null)
                chosen.interactionManager.CancelInteractableSelection((IXRSelectInteractable)chosen);
            SnapHome(chosen);

            var soundPosition = door != null ? door.transform.position : chosen.transform.position;
            AudioSource.PlayClipAtPoint(correctClip, soundPosition);
            if (haptics != null)
                haptics.SendHapticImpulse(correctHapticAmplitude, correctHapticDuration);
            if (door != null)
                door.SetActive(false);
            if (display != null)
                StartCoroutine(HideDisplayAfterDelay());
            onSolved.Invoke();
        }
        else
        {
            AudioSource.PlayClipAtPoint(wrongClip, chosen.transform.position);
            if (haptics != null)
                haptics.SendHapticImpulse(wrongHapticAmplitude, wrongHapticDuration);
            onWrongChoice.Invoke();
        }
    }
}
