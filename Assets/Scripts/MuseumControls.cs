using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Feedback;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

public enum Hand { Left, Right }

// One vibration: `pulses` buzzes of `amplitude` (0..1) for `duration` seconds, `gap` seconds apart.
[Serializable]
public struct HapticPattern
{
    [Range(0f, 1f)] public float amplitude;
    [Min(0f)] public float duration;
    [Min(1)] public int pulses;
    [Min(0f)] public float gap;

    public HapticPattern(float amplitude, float duration, int pulses = 1, float gap = 0.08f)
    {
        this.amplitude = amplitude;
        this.duration = duration;
        this.pulses = pulses;
        this.gap = gap;
    }
}

// The player's controls and controller feedback, in one place. Put this on the Museum root
// (MED5 > Set Up Controls + Tutorial adds it; it's also added automatically at runtime if missing).
// - Main button: trigger OR grip on either controller. It's the only button the player needs:
//   choose an artifact, confirm the tutorial, hear extra information.
// - Stick: forward / back on either stick (left stick only when guided mode is off). Used by
//   GuidedNavigation to teleport between stops.
// - Reach: each hand's interaction sphere (the XRI near caster; its radius is GuidedNavigation.grabRadius),
//   so "within reach" means the same thing everywhere.
// - Haptic patterns for every kind of event, tunable here during testing.
public class MuseumControls : MonoBehaviour
{
    public enum ArtifactControlScheme
    {
        SideListenTopChoose,        // per hand: side button (grip) = hear that side's artifact, top-back button (trigger) = choose it
        OneButton,                  // reach toward an artifact to hear it; trigger or grip chooses it
        GripToHoldTriggerToChoose,  // old scheme: hold grip = pick up + listen, trigger while holding = choose
    }

    [Tooltip("SideListenTopChoose (default): no reaching. Left controller = left artifact, right controller = right artifact. " +
             "Side button (grip) = hear its description (again, from the start; the other one stops), " +
             "top-back button (trigger) = choose it.\n" +
             "OneButton: reach toward an artifact to hear it, press trigger or grip to choose it.\n" +
             "GripToHoldTriggerToChoose: the previous scheme (hold grip = pick up + listen, trigger while holding = choose).")]
    [SerializeField] ArtifactControlScheme artifactControls = ArtifactControlScheme.SideListenTopChoose;

    [Header("Reach")]
    [Tooltip("A hand stays 'on' an artifact until it is this much further away than the reach radius (stops on/off flicker at the edge).")]
    [SerializeField, Min(0f)] float reachExitMargin = 0.1f;
    [Tooltip("When a hand is in reach of two things, it only switches to the other one if that is this much closer (m).")]
    [SerializeField, Min(0f)] float switchMargin = 0.08f;

    [Header("Input (bindings are added automatically when empty)")]
    [SerializeField] InputAction leftMainButton = new InputAction("Left Main Button", InputActionType.Button);
    [SerializeField] InputAction rightMainButton = new InputAction("Right Main Button", InputActionType.Button);
    [SerializeField] InputAction leftStick = new InputAction("Left Stick", InputActionType.Value, expectedControlType: "Vector2");
    [SerializeField] InputAction rightStick = new InputAction("Right Stick", InputActionType.Value, expectedControlType: "Vector2");
    [Tooltip("SideListenTopChoose: side button (grip) of each controller.")]
    [SerializeField] InputAction leftListenButton = new InputAction("Left Listen (grip)", InputActionType.Button);
    [SerializeField] InputAction rightListenButton = new InputAction("Right Listen (grip)", InputActionType.Button);
    [Tooltip("SideListenTopChoose: top-back button (trigger) of each controller.")]
    [SerializeField] InputAction leftChooseButton = new InputAction("Left Choose (trigger)", InputActionType.Button);
    [SerializeField] InputAction rightChooseButton = new InputAction("Right Choose (trigger)", InputActionType.Button);

    [Header("Feedback when a hand comes within reach of something")]
    [Tooltip("Played where the hand reached. A placeholder click is used if empty.")]
    [SerializeField] AudioClip reachClip;
    [SerializeField, Range(0f, 1f)] float reachVolume = 0.6f;

    [Header("Haptic patterns")]
    [SerializeField] HapticPattern reachHaptic = new HapticPattern(0.25f, 0.06f);
    [Tooltip("Picking an artifact up (grip scheme only).")]
    [SerializeField] HapticPattern pickUpHaptic = new HapticPattern(0.5f, 0.12f);
    [Tooltip("The main button press was registered (before the result is known).")]
    [SerializeField] HapticPattern pressHaptic = new HapticPattern(0.5f, 0.08f);
    [Tooltip("Correct answer: three short, strong pulses.")]
    [SerializeField] HapticPattern correctHaptic = new HapticPattern(0.8f, 0.12f, 3, 0.08f);
    [Tooltip("Wrong answer: one soft pulse (not a punishment).")]
    [SerializeField] HapticPattern wrongHaptic = new HapticPattern(0.3f, 0.2f);
    [Tooltip("Teleported to the next / previous stop.")]
    [SerializeField] HapticPattern teleportHaptic = new HapticPattern(0.35f, 0.1f);
    [Tooltip("A side button started a description (felt in that hand). Strong enough to feel on top of the side guide.")]
    [SerializeField] HapticPattern listenHaptic = new HapticPattern(0.5f, 0.1f);
    [Tooltip("A button was pressed but isn't allowed yet (e.g. during the story): two soft taps.")]
    [SerializeField] HapticPattern notYetHaptic = new HapticPattern(0.15f, 0.04f, 2, 0.07f);

    [Header("Proximity guide: ticks faster + stronger the closer a hand gets to an artifact")]
    [SerializeField] bool proximityGuide = true;
    [Tooltip("The ticking starts this far (m) outside the hand's reach sphere.")]
    [SerializeField, Min(0.05f)] float guideRange = 0.5f;
    [Tooltip("Seconds between ticks at the far edge of the zone.")]
    [SerializeField, Min(0.02f)] float guideSlowInterval = 0.6f;
    [Tooltip("Seconds between ticks right before the hand is in reach.")]
    [SerializeField, Min(0.02f)] float guideFastInterval = 0.08f;
    [SerializeField, Range(0f, 1f)] float guideMinAmplitude = 0.08f;
    [SerializeField, Range(0f, 1f)] float guideMaxAmplitude = 0.45f;
    [SerializeField, Min(0.01f)] float guidePulseDuration = 0.03f;
    [Tooltip("No ticking while the narrator talks (hands resting at the sides would otherwise buzz through the story).")]
    [SerializeField] bool pauseGuideWhileNarrating = true;

    [Header("Side guide (SideListenTopChoose): each controller buzzes toward ITS artifact (left = left, right = right)")]
    [Tooltip("Always on while a room is waiting for a choice: one CONTINUOUS buzz (no pulses) whose strength follows " +
             "the distance: weak when the hand is far away, stronger and stronger the closer it gets.")]
    [SerializeField] bool sideGuide = true;
    [Tooltip("Threshold (m, hand to artifact surface): further away than this there is NO vibration at all. " +
             "Inside it the buzz ramps up from the far strength to full strength at the artifact.")]
    [SerializeField, Min(0.05f)] float sideGuideRange = 0.7f;
    [Tooltip("Buzz strength right at the threshold (0..1). 0 = fades in from nothing.")]
    [SerializeField, Range(0f, 1f)] float sideGuideFarStrength = 0f;
    [Tooltip("Buzzes weaker than this aren't sent at all (the motor would only give a faint rattle).")]
    [SerializeField, Range(0f, 0.2f)] float sideGuideMinFelt = 0.02f;
    [Tooltip("Buzz strength when touching the artifact (0..1).")]
    [SerializeField, Range(0f, 1f)] float sideGuideNearStrength = 1f;
    [Tooltip("How often (s) the buzz is refreshed. Each refresh lasts longer than this, so they overlap into one steady buzz.")]
    [SerializeField, Range(0.02f, 0.2f)] float sideGuideRefresh = 0.05f;
    [Tooltip("Shape of the ramp. 1 = even; higher = stays weak for most of the approach, then shoots up close to the " +
             "artifact (12: almost nothing until ~15 cm away, ~40 % at 5 cm, full when touching).")]
    [SerializeField, Range(0.3f, 16f)] float sideGuideRampCurve = 12f;
    [Tooltip("Pause the side guide while the narrator talks.")]
    [SerializeField] bool pauseSideGuideWhileNarrating = false;

    [Tooltip("Switch off the XRI Starter Assets' own hover/select vibrations on the controllers (they buzz when the " +
             "hand's big grab sphere touches random things and get mixed up with the guide).")]
    [SerializeField] bool muteXriHaptics = true;
    [Tooltip("Write to the Console which way each controller's vibration goes (once), and every time one fails.")]
    [SerializeField] bool logHaptics = true;

    public ArtifactControlScheme ArtifactControls => artifactControls;
    public float SwitchMargin => switchMargin;
    public HapticPattern PickUpHaptic => pickUpHaptic;
    public HapticPattern PressHaptic => pressHaptic;
    public HapticPattern CorrectHaptic => correctHaptic;
    public HapticPattern WrongHaptic => wrongHaptic;
    public HapticPattern TeleportHaptic => teleportHaptic;
    public HapticPattern ListenHaptic => listenHaptic;
    public HapticPattern NotYetHaptic => notYetHaptic;
    public bool UsesSideButtons => artifactControls == ArtifactControlScheme.SideListenTopChoose;

    MuseumNarrator narrator;
    readonly float[] nextGuidePulse = new float[2];

    // Fired when trigger or grip is pressed on a controller.
    public event Action<Hand> MainPressed;
    // SideListenTopChoose: side button (grip) / top-back button (trigger) of that hand.
    public event Action<Hand> ListenPressed;
    public event Action<Hand> ChoosePressed;

    readonly NearFarInteractor[] interactors = new NearFarInteractor[2];
    readonly HapticImpulsePlayer[] haptics = new HapticImpulsePlayer[2];
    readonly Coroutine[] hapticRoutines = new Coroutine[2];
    bool rigFound;

    // Finds the scene's controls, adding them to the Museum root if nobody has set them up yet.
    public static MuseumControls Get()
    {
        var controls = FindAnyObjectByType<MuseumControls>();
        if (controls != null)
            return controls;
        GameObject host = null;
        var guided = FindAnyObjectByType<GuidedNavigation>();
        if (guided != null) host = guided.gameObject;
        else
        {
            var narrator = FindAnyObjectByType<MuseumNarrator>();
            host = narrator != null ? narrator.gameObject : new GameObject("Museum Controls");
        }
        return host.AddComponent<MuseumControls>();
    }

    void Awake()
    {
        if (reachClip == null)
            reachClip = PlaceholderAudio.Touch;
    }

    void OnEnable()
    {
        if (leftMainButton.bindings.Count == 0)
        {
            leftMainButton.AddBinding("<XRController>{LeftHand}/triggerPressed");
            leftMainButton.AddBinding("<XRController>{LeftHand}/gripPressed");
            leftMainButton.AddBinding("<Keyboard>/q"); // desktop testing
        }
        if (rightMainButton.bindings.Count == 0)
        {
            rightMainButton.AddBinding("<XRController>{RightHand}/triggerPressed");
            rightMainButton.AddBinding("<XRController>{RightHand}/gripPressed");
            rightMainButton.AddBinding("<Keyboard>/e"); // desktop testing
            rightMainButton.AddBinding("<Keyboard>/enter");
        }
        if (leftStick.bindings.Count == 0)
        {
            leftStick.AddBinding("<XRController>{LeftHand}/primary2DAxis");
            leftStick.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        }
        if (rightStick.bindings.Count == 0)
        {
            rightStick.AddBinding("<XRController>{RightHand}/primary2DAxis");
            rightStick.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        }

        if (leftListenButton.bindings.Count == 0) leftListenButton.AddBinding("<XRController>{LeftHand}/gripPressed");
        if (rightListenButton.bindings.Count == 0) rightListenButton.AddBinding("<XRController>{RightHand}/gripPressed");
        if (leftChooseButton.bindings.Count == 0) leftChooseButton.AddBinding("<XRController>{LeftHand}/triggerPressed");
        if (rightChooseButton.bindings.Count == 0) rightChooseButton.AddBinding("<XRController>{RightHand}/triggerPressed");

        leftMainButton.performed += OnLeftMain;
        rightMainButton.performed += OnRightMain;
        leftListenButton.performed += OnLeftListen;
        rightListenButton.performed += OnRightListen;
        leftChooseButton.performed += OnLeftChoose;
        rightChooseButton.performed += OnRightChoose;
        foreach (var a in AllActions()) a.Enable();
    }

    void OnDisable()
    {
        leftMainButton.performed -= OnLeftMain;
        rightMainButton.performed -= OnRightMain;
        leftListenButton.performed -= OnLeftListen;
        rightListenButton.performed -= OnRightListen;
        leftChooseButton.performed -= OnLeftChoose;
        rightChooseButton.performed -= OnRightChoose;
        foreach (var a in AllActions()) a.Disable();
    }

    IEnumerable<InputAction> AllActions() => new[]
    {
        leftMainButton, rightMainButton, leftStick, rightStick,
        leftListenButton, rightListenButton, leftChooseButton, rightChooseButton,
    };

    void OnLeftMain(InputAction.CallbackContext _) { if (!WaitingForStart()) MainPressed?.Invoke(Hand.Left); }
    void OnRightMain(InputAction.CallbackContext _) { if (!WaitingForStart()) MainPressed?.Invoke(Hand.Right); }
    void OnLeftListen(InputAction.CallbackContext _) { if (!WaitingForStart()) ListenPressed?.Invoke(Hand.Left); }
    void OnRightListen(InputAction.CallbackContext _) { if (!WaitingForStart()) ListenPressed?.Invoke(Hand.Right); }
    void OnLeftChoose(InputAction.CallbackContext _) => SimulateChoose(Hand.Left);
    void OnRightChoose(InputAction.CallbackContext _) => SimulateChoose(Hand.Right);

    // Desktop playtest: act as if that button was pressed.
    public void SimulateListen(Hand hand) { if (!WaitingForStart()) ListenPressed?.Invoke(hand); }
    public void SimulateChoose(Hand hand)
    {
        if (WaitingForStart())
        {
            // Before the game starts only the RIGHT top button does anything: it starts the game. The press is not
            // passed on, so no room / quiz / logger sees it as a choice.
            if (hand == Hand.Right)
            {
                startFrame = Time.frameCount;
                narrator.BeginGame();
                Haptic(Hand.Right, pressHaptic);
            }
            return;
        }
        ChoosePressed?.Invoke(hand);
    }

    // True while the narrator waits for the start button: every button press is swallowed meanwhile. Also true in the
    // frame of the start press itself, so the same trigger press can't reach the "main button" action as well.
    int startFrame = -1;
    bool WaitingForStart()
    {
        if (narrator == null)
            narrator = FindAnyObjectByType<MuseumNarrator>();
        return (narrator != null && narrator.WaitingForStart) || Time.frameCount == startFrame;
    }

    public Vector2 Stick(Hand hand) => (hand == Hand.Left ? leftStick : rightStick).ReadValue<Vector2>();

    void FindRig()
    {
        if (rigFound && interactors[0] != null && interactors[1] != null)
            return;
        var origin = FindAnyObjectByType<XROrigin>();
        if (origin == null)
            return;
        foreach (var interactor in origin.GetComponentsInChildren<NearFarInteractor>(true))
        {
            int i = interactor.handedness == InteractorHandedness.Left ? 0
                  : interactor.handedness == InteractorHandedness.Right ? 1 : -1;
            if (i < 0) continue;
            interactors[i] = interactor;
            // includeInactive: the controllers start switched OFF (XRInputModalityManager turns them on once tracked),
            // and a plain GetComponentInParent skips inactive objects, so no haptics were ever found.
            haptics[i] = interactor.GetComponentInParent<HapticImpulsePlayer>(true);
            if (haptics[i] == null)
                haptics[i] = interactor.GetComponentInChildren<HapticImpulsePlayer>(true);
            if (haptics[i] == null)
                Debug.LogWarning($"[MuseumControls] No HapticImpulsePlayer found for the {(Hand)i} controller: " +
                                 "using the XR device directly for vibration.");
        }
        if (muteXriHaptics)
            foreach (var feedback in origin.GetComponentsInChildren<SimpleHapticFeedback>(true))
                feedback.enabled = false;
        rigFound = true;
    }

    NearFarInteractor Interactor(Hand hand)
    {
        FindRig();
        return interactors[(int)hand];
    }

    // The center of the hand's reach sphere (or null if that controller isn't there / tracked).
    public bool TryGetHandPosition(Hand hand, out Vector3 position)
    {
        var interactor = Interactor(hand);
        position = default;
        if (interactor == null || !interactor.isActiveAndEnabled)
            return false;
        var caster = interactor.nearInteractionCaster;
        var origin = caster != null && caster.effectiveCastOrigin != null ? caster.effectiveCastOrigin : interactor.transform;
        position = origin.position;
        return true;
    }

    // Radius of the hand's reach sphere (GuidedNavigation.grabRadius in guided mode).
    public float ReachRadius(Hand hand)
    {
        var interactor = Interactor(hand);
        if (interactor != null && interactor.nearInteractionCaster is SphereInteractionCaster sphere)
            return sphere.castRadius;
        return 0.1f;
    }

    // Which hand an XRI interactor belongs to.
    public static Hand HandOf(IXRInteractor interactor)
    {
        var handedness = interactor is XRBaseInteractor b ? b.handedness : InteractorHandedness.None;
        return handedness == InteractorHandedness.Left ? Hand.Left : Hand.Right;
    }

    // Distance from the hand to the closest point of any of the colliders (infinity if none / no hand).
    public float DistanceTo(Hand hand, IList<Collider> colliders)
    {
        if (colliders == null || !TryGetHandPosition(hand, out var p))
            return float.PositiveInfinity;
        float best = float.PositiveInfinity;
        foreach (var c in colliders)
        {
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
            var closest = c is MeshCollider mc && !mc.convex ? c.ClosestPointOnBounds(p) : c.ClosestPoint(p);
            best = Mathf.Min(best, Vector3.Distance(p, closest));
        }
        return best;
    }

    // Which of the targets the hand is "on": the closest one within reach, with hysteresis so it doesn't
    // flicker at the edge of the reach sphere or between two targets. current = the previous result (-1 = none).
    public int UpdateReach(Hand hand, IList<Collider>[] targets, int current)
    {
        float radius = ReachRadius(hand);
        int best = -1;
        float bestDistance = float.PositiveInfinity;
        float currentDistance = float.PositiveInfinity;
        for (int i = 0; i < targets.Length; i++)
        {
            float d = DistanceTo(hand, targets[i]);
            if (i == current) currentDistance = d;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }

        bool currentStillInReach = current >= 0 && currentDistance <= radius + reachExitMargin;
        if (best < 0 || bestDistance > radius)
            return currentStillInReach ? current : -1;
        if (currentStillInReach && best != current && bestDistance > currentDistance - switchMargin)
            return current;
        return best;
    }

    // Click + short buzz: "your hand is on something you can use".
    public void ReachFeedback(Hand hand, Vector3 soundPosition)
    {
        if (reachClip != null)
            AudioSource.PlayClipAtPoint(reachClip, soundPosition, reachVolume);
        Haptic(hand, reachHaptic);
    }

    public void Haptic(Hand hand, HapticPattern pattern)
    {
        FindRig();
        int i = (int)hand;
        if (pattern.amplitude <= 0f || pattern.duration <= 0f)
            return;
        if (hapticRoutines[i] != null)
            StopCoroutine(hapticRoutines[i]);
        hapticRoutines[i] = StartCoroutine(PlayPattern(i, pattern));
    }

    public void HapticBoth(HapticPattern pattern)
    {
        Haptic(Hand.Left, pattern);
        Haptic(Hand.Right, pattern);
    }

    // Name of a pattern for the session log ("Correct", "NotYet", ...), found by comparing with the configured ones.
    public string PatternName(HapticPattern p)
    {
        if (p.Equals(listenHaptic)) return "Listen";
        if (p.Equals(notYetHaptic)) return "NotYet";
        if (p.Equals(pressHaptic)) return "Press";
        if (p.Equals(correctHaptic)) return "Correct";
        if (p.Equals(wrongHaptic)) return "Wrong";
        if (p.Equals(teleportHaptic)) return "Teleport";
        if (p.Equals(reachHaptic)) return "Reach";
        if (p.Equals(pickUpHaptic)) return "PickUp";
        return "Custom";
    }

    IEnumerator PlayPattern(int hand, HapticPattern pattern)
    {
        for (int n = 0; n < Mathf.Max(1, pattern.pulses); n++)
        {
            bool delivered = SendImpulse(hand, pattern.amplitude, pattern.duration);
            if (n == 0)
                SessionLogger.Haptic((Hand)hand, PatternName(pattern), pattern.amplitude, delivered);
            yield return new WaitForSeconds(pattern.duration + pattern.gap);
        }
        hapticRoutines[hand] = null; // free for the proximity guide again
    }

    readonly string[] loggedHapticPath = new string[2];

    // Every vibration goes through here, sent two ways so it reaches the controller whatever the rig setup:
    // the rig's HapticImpulsePlayer (XRI input action) AND the XR device of that hand directly.
    // (The same impulse arriving twice just restarts it, so it doesn't feel doubled.)
    bool SendImpulse(int hand, float amplitude, float duration)
    {
        FindRig();
        amplitude = Mathf.Clamp01(amplitude);

        var player = haptics[hand];
        bool viaXri = player != null && player.isActiveAndEnabled && player.SendHapticImpulse(amplitude, duration);

        var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(
            hand == 0 ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
        bool viaDevice = device.isValid && device.SendHapticImpulse(0u, amplitude, duration);

        if (logHaptics)
        {
            string path = viaXri && viaDevice ? $"XRI + XR device '{device.name}'"
                        : viaXri ? "XRI HapticImpulsePlayer only"
                        : viaDevice ? $"XR device '{device.name}' only"
                        : "FAILED: no controller reachable (not tracked / not connected?)";
            if (path != loggedHapticPath[hand]) // only when it changes, no spam
            {
                Debug.Log($"[MuseumControls] {(Hand)hand} controller vibration: {path}");
                loggedHapticPath[hand] = path;
            }
        }
        return viaXri || viaDevice;
    }

    // Right-click the component header in Play mode: one strong buzz on both controllers.
    [ContextMenu("Test Vibration (both controllers)")]
    void TestVibration() => HapticBoth(new HapticPattern(1f, 0.5f));

    // Proximity guide ("Geiger counter"): call every frame with the hand's distance (m) to the nearest thing it should
    // find. Within `guideRange` outside the reach sphere the controller ticks, slowly and softly far away, faster and
    // stronger closer in. Inside the reach sphere it stays quiet (the reach buzz takes over). Other haptic patterns
    // (correct, wrong, ...) always win; the guide waits until they're done.
    public void Guide(Hand hand, float distance)
    {
        int i = (int)hand;
        float beyond = distance - ReachRadius(hand);
        if (!proximityGuide || beyond <= 0f || beyond > guideRange || IsNarrationBlockingGuide())
        {
            nextGuidePulse[i] = 0f; // next time the hand enters the zone, tick right away
            return;
        }
        if (Time.time < nextGuidePulse[i] || hapticRoutines[i] != null)
            return;

        float closeness = 1f - beyond / guideRange; // 0 = edge of the zone, 1 = almost in reach
        SendImpulse(i,Mathf.Lerp(guideMinAmplitude, guideMaxAmplitude, closeness), guidePulseDuration);
        nextGuidePulse[i] = Time.time + Mathf.Lerp(guideSlowInterval, guideFastInterval, closeness);
    }

    // Side guide (SideListenTopChoose): call every frame with the distance (m) from this hand to ITS artifact.
    // One continuous buzz whose STRENGTH follows the distance (weak far away, stronger closer, full when touching).
    // Short impulses are re-sent every `sideGuideRefresh` s, each lasting twice that, so they overlap without gaps.
    // Other haptic patterns (listen, correct, wrong, ...) win; the buzz resumes when they're done.
    // The side guide's buzz strength (0..1) at this hand -> artifact distance; 0 = not felt / not sent.
    public float SideGuideStrength(float distance)
    {
        if (!sideGuide || float.IsInfinity(distance) || distance >= sideGuideRange)
            return 0f;
        float closeness = Mathf.Pow(1f - distance / sideGuideRange, sideGuideRampCurve); // 0 = threshold, 1 = touching
        float strength = Mathf.Lerp(sideGuideFarStrength, sideGuideNearStrength, closeness);
        return strength < sideGuideMinFelt ? 0f : strength;
    }

    public bool SideGuideOn => sideGuide;

    // Haptic settings for the session log's SessionStart row (test conditions).
    public string ConditionSummary =>
        $"sideGuide={sideGuide} (range {sideGuideRange:F2} m, curve {sideGuideRampCurve:F0}); proximityGuide={proximityGuide}; " +
        $"muteXriHaptics={muteXriHaptics}";

    public void SideGuide(Hand hand, float distance)
    {
        int i = (int)hand;
        if (!sideGuide || float.IsInfinity(distance) || (pauseSideGuideWhileNarrating && IsNarrationBlockingGuide(true)))
        {
            nextGuidePulse[i] = 0f;
            return; // the last impulse runs out on its own within a fraction of a second
        }
        if (Time.unscaledTime < nextGuidePulse[i] || hapticRoutines[i] != null)
            return;
        float strength = SideGuideStrength(distance);
        if (strength <= 0f)
            return; // beyond the threshold / too faint: completely still (the last impulse runs out within 0.1 s)
        SendImpulse(i, strength, sideGuideRefresh * 2f);
        nextGuidePulse[i] = Time.unscaledTime + sideGuideRefresh;
    }

    bool IsNarrationBlockingGuide(bool force = false)
    {
        if (!pauseGuideWhileNarrating && !force)
            return false;
        if (narrator == null)
            narrator = FindAnyObjectByType<MuseumNarrator>();
        return narrator != null && narrator.IsSpeaking;
    }
}
