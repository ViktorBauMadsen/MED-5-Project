using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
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
    [SerializeField] HapticPattern pressHaptic = new HapticPattern(0.4f, 0.05f);
    [Tooltip("Correct answer: three short, strong pulses.")]
    [SerializeField] HapticPattern correctHaptic = new HapticPattern(0.8f, 0.12f, 3, 0.08f);
    [Tooltip("Wrong answer: one soft pulse (not a punishment).")]
    [SerializeField] HapticPattern wrongHaptic = new HapticPattern(0.3f, 0.2f);
    [Tooltip("Teleported to the next / previous stop.")]
    [SerializeField] HapticPattern teleportHaptic = new HapticPattern(0.35f, 0.1f);
    [Tooltip("A side button started a description (felt in that hand).")]
    [SerializeField] HapticPattern listenHaptic = new HapticPattern(0.2f, 0.05f);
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

    void OnLeftMain(InputAction.CallbackContext _) => MainPressed?.Invoke(Hand.Left);
    void OnRightMain(InputAction.CallbackContext _) => MainPressed?.Invoke(Hand.Right);
    void OnLeftListen(InputAction.CallbackContext _) => ListenPressed?.Invoke(Hand.Left);
    void OnRightListen(InputAction.CallbackContext _) => ListenPressed?.Invoke(Hand.Right);
    void OnLeftChoose(InputAction.CallbackContext _) => ChoosePressed?.Invoke(Hand.Left);
    void OnRightChoose(InputAction.CallbackContext _) => ChoosePressed?.Invoke(Hand.Right);

    // Desktop playtest: act as if that button was pressed.
    public void SimulateListen(Hand hand) => ListenPressed?.Invoke(hand);
    public void SimulateChoose(Hand hand) => ChoosePressed?.Invoke(hand);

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
            haptics[i] = interactor.GetComponentInParent<HapticImpulsePlayer>();
        }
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
        var player = haptics[i];
        if (player == null || pattern.amplitude <= 0f || pattern.duration <= 0f)
            return;
        if (hapticRoutines[i] != null)
            StopCoroutine(hapticRoutines[i]);
        hapticRoutines[i] = StartCoroutine(PlayPattern(i, player, pattern));
    }

    public void HapticBoth(HapticPattern pattern)
    {
        Haptic(Hand.Left, pattern);
        Haptic(Hand.Right, pattern);
    }

    IEnumerator PlayPattern(int hand, HapticImpulsePlayer player, HapticPattern pattern)
    {
        for (int n = 0; n < Mathf.Max(1, pattern.pulses); n++)
        {
            if (player == null) break;
            player.SendHapticImpulse(pattern.amplitude, pattern.duration);
            yield return new WaitForSeconds(pattern.duration + pattern.gap);
        }
        hapticRoutines[hand] = null; // free for the proximity guide again
    }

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
        if (Time.time < nextGuidePulse[i] || hapticRoutines[i] != null || haptics[i] == null)
            return;

        float closeness = 1f - beyond / guideRange; // 0 = edge of the zone, 1 = almost in reach
        haptics[i].SendHapticImpulse(Mathf.Lerp(guideMinAmplitude, guideMaxAmplitude, closeness), guidePulseDuration);
        nextGuidePulse[i] = Time.time + Mathf.Lerp(guideSlowInterval, guideFastInterval, closeness);
    }

    bool IsNarrationBlockingGuide()
    {
        if (!pauseGuideWhileNarrating)
            return false;
        if (narrator == null)
            narrator = FindAnyObjectByType<MuseumNarrator>();
        return narrator != null && narrator.IsSpeaking;
    }
}
