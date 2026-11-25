using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

// Guided mode for blind / visually impaired players. Put this on the museum root; the path is the
// root's local Z axis (x = 0), which runs through every doorway.
// Locomotion (both modes work without seeing a target):
// - TeleportStops (default): stick forward = jump to the next stop, stick back = previous stop. There is one stop in
//   front of each room's artifacts, plus the start position and the final room. The next room's stop is only reachable
//   once the current room is solved (its door is open); otherwise the player hears/feels a bump.
// - WalkAlongPath: continuous movement along the path (the original scheme).
// While guided:
// - pushing the move stick forward always moves along the path, no matter where the head points; no strafing
// - stick turning and teleport are disabled
// - far pointing (ray) is disabled, so artifacts can only be chosen by touching them
// - the player's head is kept inside a narrow lane around the path
// - bumping into a wall/door or the lane edge gives a thud sound + haptic pulse
// Turn guided mode off for free exploration (sighted players).
public class GuidedNavigation : MonoBehaviour
{
    public enum Locomotion { TeleportStops, WalkAlongPath }

    [SerializeField] bool guidedMode = true;
    [Tooltip("TeleportStops: stick forward/back jumps between fixed stops (one per room). WalkAlongPath: continuous walking along the path.")]
    [SerializeField] Locomotion locomotion = Locomotion.TeleportStops;
    [Tooltip("Half the width (m) of the walkable lane, measured from the path's center line.")]
    [SerializeField] float laneHalfWidth = 0.4f;
    [Tooltip("Local Z range of the lane, only used to draw it in the Scene view.")]
    [SerializeField] Vector2 laneGizmoZRange = new Vector2(-4f, 44f);

    [Tooltip("Radius (m) of each hand's grab sphere in guided mode, so artifacts can be picked up without reaching far. XRI default is 0.1.")]
    [SerializeField] float grabRadius = 0.5f;

    [Header("Teleport stops")]
    [Tooltip("Distance (m) between the player's head and the front of the pedestals at a room's stop " +
             "(used when the room has no Teleport Stop transform of its own).")]
    [SerializeField, Min(0f)] float standDistance = 0.3f;
    [Tooltip("Stop in the final (empty) room. Empty = one room-spacing after the last artifact room.")]
    [SerializeField] Transform finalStop;
    [Tooltip("The game moves the player: after the tutorial to the first artifact, and after each correct choice to the next room.")]
    [SerializeField] bool autoTeleport = true;
    [Tooltip("Seconds after a correct choice (and after anything the narrator says then) before the automatic teleport.")]
    [SerializeField, Min(0f)] float autoTeleportDelay = 1.5f;
    [Tooltip("Seconds of quiet after the game intro (and tutorial) before the player is moved to the first artifact, " +
             "so they can take in what they just heard.")]
    [SerializeField, Min(0f)] float pauseBeforeFirstTeleport = 2f;
    [Tooltip("Said by the narrator right before every automatic teleport (\"Voiceover der fører dig til nyt rum\"), " +
             "so the player knows they are being moved. Empty = no voice.")]
    [SerializeField] AudioClip nextRoomClip;
    [Tooltip("Said instead of Next Room Clip before the teleport to the FIRST artifact (\"... den første historie\"). " +
             "Empty = Next Room Clip.")]
    [SerializeField] AudioClip firstRoomClip;
    [Tooltip("After the last artifact room, move the player on to the final (empty) room. Off (default): the game ends " +
             "in the last artifact room, where EndQuiz says the outro + score after the last question.")]
    [SerializeField] bool teleportToFinalRoom = false;
    [Tooltip("Let the player teleport with the stick (W / S on the keyboard) too. Off = only the game moves the player.")]
    [SerializeField] bool manualTeleport = false;
    [Tooltip("How far (0..1) the stick must be pushed to teleport. It must return near the center before the next teleport.")]
    [SerializeField, Range(0.3f, 1f)] float stickThreshold = 0.7f;
    [SerializeField] bool allowTeleportBack = true;
    [Tooltip("Turn the player to face along the path after each teleport.")]
    [SerializeField] bool faceForwardOnTeleport = true;
    [Tooltip("Play a soft sound on arrival after a teleport. Off: the nextRoomClip voiceover before each teleport tells the player they are moving.")]
    [SerializeField] bool teleportSound = false;
    [Tooltip("Played at the new position. A gentle two-note chime (PlaceholderAudio.Arrive) is used if empty.")]
    [SerializeField] AudioClip teleportClip;
    [SerializeField, Range(0f, 1f)] float teleportVolume = 0.25f;
    [Tooltip("Arm length (m) assumed when checking that artifacts can be reached from each stop (warnings in the Console).")]
    [SerializeField] float armReach = 0.6f;

    [Header("Recentering")]
    [Tooltip("When tracking starts (and when the headset's own recenter is used), move the rig so the player's head is on the path.")]
    [SerializeField] bool recenterOnStart = true;
    [Tooltip("Also turn the rig so the player's current facing direction looks along the path.")]
    [SerializeField] bool alignFacingOnRecenter = true;

    [Header("Seated play: eye height")]
    [Tooltip("Players sit (supervisor meeting 18 Nov). When tracking starts and on every headset recenter, the rig's " +
             "Camera Offset is moved so the player's eyes are at Target Eye Height, whatever their real (seated) height. " +
             "Hands move with it, so the artifacts are where a standing player would have them. Headset only " +
             "(DesktopPlaytest sets its own height). Keyboard H recalibrates (e.g. in the Editor with Link).")]
    [SerializeField] bool calibrateEyeHeight = true;
    [SerializeField, Range(1f, 2f)] float targetEyeHeight = 1.6f;

    [Header("Bump feedback")]
    [Tooltip("Played when the player bumps into something. A placeholder thud is used if empty.")]
    [SerializeField] AudioClip bumpClip;
    [SerializeField, Range(0f, 1f)] float bumpVolume = 0.8f;
    [SerializeField] float bumpHapticAmplitude = 0.6f;
    [SerializeField] float bumpHapticDuration = 0.15f;
    [Tooltip("Minimum seconds between two bump feedbacks.")]
    [SerializeField] float bumpCooldown = 0.5f;

    public bool GuidedMode
    {
        get => guidedMode;
        set { guidedMode = value; Apply(); }
    }

    public Locomotion LocomotionMode => locomotion;
    // Set by e.g. the tutorial to hold the player in place until a step is done.
    public bool TeleportBlocked { get; set; }
    public int CurrentStop { get; private set; }
    // Number of stops (start, one per room, final room). The last one is the final room.
    public int StopCount => stops.Count;
    // Fired after every teleport.
    public event Action Teleported;

    // Stop 0 = start position, then one per artifact room (in path order), then the final room.
    readonly List<(Vector3 position, ArtifactRoom room)> stops = new List<(Vector3, ArtifactRoom)>();
    MuseumControls controls;
    MuseumNarrator narrator;
    bool stickArmed = true;
    bool moveDisabledByTeleport;

    XROrigin xrOrigin;
    CharacterController body;
    ContinuousMoveProvider moveProvider;
    HapticImpulsePlayer[] hapticPlayers;
    NearFarInteractor[] nearFarInteractors;
    readonly List<Behaviour> turnAndTeleportProviders = new List<Behaviour>();
    JumpProvider[] jumpProviders;
    float lockedRigX; // rig's sideways position on the path; only the lane clamp / recenter may change it
    readonly List<XRInputSubsystem> inputSubsystems = new List<XRInputSubsystem>();

    // Free-mode settings, captured once and restored when guided mode is switched off.
    readonly Dictionary<SphereInteractionCaster, float> freeGrabRadii = new Dictionary<SphereInteractionCaster, float>();
    readonly Dictionary<Behaviour, bool> freeEnabledStates = new Dictionary<Behaviour, bool>();
    Transform freeHeadTransform;
    Transform freeForwardSource;
    DynamicMoveProvider.MovementDirection freeLeftDirection;
    DynamicMoveProvider.MovementDirection freeRightDirection;
    bool freeStrafe;

    bool initialized;
    bool guidedApplied;
    float lastBumpTime = float.NegativeInfinity;

    void Start()
    {
        xrOrigin = FindAnyObjectByType<XROrigin>();
        if (xrOrigin == null)
        {
            Debug.LogWarning($"{nameof(GuidedNavigation)}: no XR Origin found in the scene.", this);
            enabled = false;
            return;
        }

        if (bumpClip == null)
            bumpClip = PlaceholderAudio.Thud;
        if (teleportClip == null)
            teleportClip = PlaceholderAudio.Arrive;
        controls = MuseumControls.Get();
        narrator = FindAnyObjectByType<MuseumNarrator>();

        body = xrOrigin.Origin.GetComponent<CharacterController>();
        moveProvider = xrOrigin.GetComponentInChildren<ContinuousMoveProvider>(true);
        hapticPlayers = xrOrigin.GetComponentsInChildren<HapticImpulsePlayer>(true);
        nearFarInteractors = xrOrigin.GetComponentsInChildren<NearFarInteractor>(true);
        turnAndTeleportProviders.AddRange(xrOrigin.GetComponentsInChildren<SnapTurnProvider>(true));
        turnAndTeleportProviders.AddRange(xrOrigin.GetComponentsInChildren<ContinuousTurnProvider>(true));
        turnAndTeleportProviders.AddRange(xrOrigin.GetComponentsInChildren<TeleportationProvider>(true));
        // Jumping is never allowed (guided or free).
        jumpProviders = xrOrigin.GetComponentsInChildren<JumpProvider>(true);
        DisableJump();
        lockedRigX = RigX();

        initialized = true;
        Apply();
        BuildStops();
        StartCoroutine(AutoTeleportToFirstRoom());

        if (recenterOnStart)
        {
            StartCoroutine(RecenterWhenTracked());
            SubsystemManager.GetSubsystems(inputSubsystems);
            foreach (var subsystem in inputSubsystems)
                subsystem.trackingOriginUpdated += OnTrackingOriginUpdated;
        }
    }

    void OnDestroy()
    {
        foreach (var subsystem in inputSubsystems)
            subsystem.trackingOriginUpdated -= OnTrackingOriginUpdated;
        foreach (var stop in stops)
            if (stop.room != null)
                stop.room.onSolved.RemoveListener(OnRoomSolved);
    }

    // Fired when the player uses the headset's own recenter (e.g. holding the Meta button on Quest).
    void OnTrackingOriginUpdated(XRInputSubsystem subsystem)
    {
        StartCoroutine(RecenterWhenTracked());
    }

    IEnumerator RecenterWhenTracked()
    {
        // The headset pose is not valid on the first frames; wait until the camera has a real height (or give up after 2 s).
        float timeout = Time.time + 2f;
        yield return null;
        while (xrOrigin.Camera.transform.localPosition.sqrMagnitude < 0.01f && Time.time < timeout)
            yield return null;
        Recenter();
        CalibrateEyeHeight();
    }

    float appliedOffsetY = float.NaN; // Camera Offset height set by CalibrateEyeHeight (NaN = not calibrated)

    // Moves the Camera Offset up / down so the head ends up `targetEyeHeight` above the rig's floor.
    public void CalibrateEyeHeight()
    {
        if (!calibrateEyeHeight || xrOrigin == null || xrOrigin.CameraFloorOffsetObject == null
            || !XRSettings.isDeviceActive)
            return;
        var offset = xrOrigin.CameraFloorOffsetObject.transform;
        float eye = xrOrigin.CameraInOriginSpaceHeight; // includes the current offset
        var p = offset.localPosition;
        float before = p.y;
        p.y = Mathf.Clamp(p.y + targetEyeHeight - eye, -1f, 1.5f);
        offset.localPosition = p;
        appliedOffsetY = p.y;
        Physics.SyncTransforms();
        float real = eye - before; // the player's tracked head height above the real floor
        Debug.Log($"[GuidedNavigation] Eye height calibrated: real head height {real:F2} m -> offset {p.y:+0.00;-0.00} m " +
                  $"(eyes at {targetEyeHeight:F2} m)");
        SessionLogger.Info("HeightCalibrated", $"real head height {real:F2} m; offset {p.y:F2} m; target {targetEyeHeight:F2} m");
    }

    // XR Origin resets the Camera Offset when tracking (re)initialises; calibrate again if that happened.
    // Keyboard H = recalibrate by hand.
    void KeepEyeHeight()
    {
        if (!calibrateEyeHeight || float.IsNaN(appliedOffsetY) || xrOrigin.CameraFloorOffsetObject == null)
            return;
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        bool manual = keyboard != null && keyboard.hKey.wasPressedThisFrame;
        if (manual || Mathf.Abs(xrOrigin.CameraFloorOffsetObject.transform.localPosition.y - appliedOffsetY) > 0.001f)
            CalibrateEyeHeight();
    }

    // Moves (and optionally turns) the rig so the head is on the path's center line, facing along the path.
    // The player's position along the path and their height are kept.
    public void Recenter()
    {
        if (xrOrigin == null)
            return;

        var rig = xrOrigin.Origin.transform;
        var head = xrOrigin.Camera.transform;

        if (alignFacingOnRecenter)
        {
            var headForward = Vector3.ProjectOnPlane(head.forward, transform.up);
            if (headForward.sqrMagnitude > 0.001f)
            {
                float angle = Vector3.SignedAngle(headForward, transform.forward, transform.up);
                rig.RotateAround(head.position, transform.up, angle);
            }
        }

        float offset = transform.InverseTransformPoint(head.position).x;
        rig.position -= transform.right * offset;

        // The CharacterController keeps its own copy of the position; sync it with the moved transform.
        Physics.SyncTransforms();
        lockedRigX = RigX();
    }

    float RigX() => transform.InverseTransformPoint(xrOrigin.Origin.transform.position).x;

    void DisableJump()
    {
        foreach (var jump in jumpProviders)
            if (jump != null && jump.enabled)
                jump.enabled = false;
    }

    void OnValidate()
    {
        // Lets the checkbox be toggled live in Play mode.
        if (initialized)
            Apply();
    }

    void Apply()
    {
        if (!initialized || guidedMode == guidedApplied)
            return;

        if (guidedMode)
            ApplyGuided();
        else
            RestoreFree();
        guidedApplied = guidedMode;
    }

    void ApplyGuided()
    {
        if (moveProvider != null)
        {
            freeStrafe = moveProvider.enableStrafe;
            moveProvider.enableStrafe = false;

            // The Starter Assets rig uses DynamicMoveProvider, which moves relative to its "head" transform.
            // Pointing that at this object makes stick-forward always mean path-forward.
            if (moveProvider is DynamicMoveProvider dynamicMove)
            {
                freeHeadTransform = dynamicMove.headTransform;
                freeLeftDirection = dynamicMove.leftHandMovementDirection;
                freeRightDirection = dynamicMove.rightHandMovementDirection;
                dynamicMove.headTransform = transform;
                dynamicMove.leftHandMovementDirection = DynamicMoveProvider.MovementDirection.HeadRelative;
                dynamicMove.rightHandMovementDirection = DynamicMoveProvider.MovementDirection.HeadRelative;
            }
            else
            {
                freeForwardSource = moveProvider.forwardSource;
                moveProvider.forwardSource = transform;
            }
        }

        foreach (var provider in turnAndTeleportProviders)
        {
            freeEnabledStates[provider] = provider.enabled;
            provider.enabled = false;
        }

        foreach (var interactor in nearFarInteractors)
        {
            interactor.enableFarCasting = false;
            if (interactor.nearInteractionCaster is SphereInteractionCaster sphere)
            {
                freeGrabRadii[sphere] = sphere.castRadius;
                sphere.castRadius = grabRadius;
            }
        }

        lockedRigX = RigX();
    }

    void RestoreFree()
    {
        if (moveProvider != null)
        {
            moveProvider.enableStrafe = freeStrafe;
            if (moveProvider is DynamicMoveProvider dynamicMove)
            {
                dynamicMove.headTransform = freeHeadTransform;
                dynamicMove.leftHandMovementDirection = freeLeftDirection;
                dynamicMove.rightHandMovementDirection = freeRightDirection;
            }
            else
            {
                moveProvider.forwardSource = freeForwardSource;
            }
        }

        foreach (var provider in turnAndTeleportProviders)
            provider.enabled = freeEnabledStates.TryGetValue(provider, out var wasEnabled) && wasEnabled;

        foreach (var interactor in nearFarInteractors)
            interactor.enableFarCasting = true;
        foreach (var pair in freeGrabRadii)
            if (pair.Key != null)
                pair.Key.castRadius = pair.Value;
    }

    // Runs after locomotion has moved the rig this frame.
    void LateUpdate()
    {
        if (xrOrigin == null)
            return;

        KeepEyeHeight();
        // Other scripts (e.g. the narrator unlocking movement after the intro) may switch providers back on.
        DisableJump();
        ApplyLocomotionMode();
        if (!guidedMode)
            return;
        foreach (var provider in turnAndTeleportProviders)
            if (provider != null && provider.enabled)
                provider.enabled = false;

        // Never let collisions slide the rig sideways (e.g. walking into a round artifact or pedestal edge):
        // undo any sideways shift locomotion caused this frame. Physically leaning/walking moves the head,
        // not the rig, so that still works and is handled by the lane clamp below.
        float drift = RigX() - lockedRigX;
        if (Mathf.Abs(drift) > 0.0001f)
        {
            xrOrigin.Origin.transform.position -= transform.right * drift;
            Physics.SyncTransforms();
        }

        var head = xrOrigin.Camera.transform.position;
        float offset = transform.InverseTransformPoint(head).x;
        float excess = Mathf.Abs(offset) - laneHalfWidth;

        if (excess > 0f)
        {
            // Push the rig back so the head is on the lane edge again (also catches physical walking).
            var side = Mathf.Sign(offset) * transform.right;
            MoveRig(-side * excess);
            lockedRigX = RigX();
            Bump(head + side * 0.5f);
        }
        else if (body != null && moveProvider != null && moveProvider.isLocomotionActive
                 && (body.collisionFlags & CollisionFlags.Sides) != 0)
        {
            Bump(head);
        }
    }

    // TeleportStops: the stick doesn't walk. Switching back to WalkAlongPath (live) gives walking back.
    void ApplyLocomotionMode()
    {
        if (moveProvider == null)
            return;
        if (locomotion == Locomotion.TeleportStops)
        {
            if (moveProvider.enabled)
            {
                moveProvider.enabled = false;
                moveDisabledByTeleport = true;
            }
        }
        else if (moveDisabledByTeleport)
        {
            moveDisabledByTeleport = false;
            if (narrator == null || !narrator.IsGameIntroPlaying)
                moveProvider.enabled = true;
        }
    }

    void Update()
    {
        if (!initialized || locomotion != Locomotion.TeleportStops || controls == null || !manualTeleport)
            return;

        // Either stick in guided mode; only the left one in free mode (the right one turns / aims the normal teleport there).
        float y = controls.Stick(Hand.Left).y;
        if (guidedMode)
        {
            float right = controls.Stick(Hand.Right).y;
            if (Mathf.Abs(right) > Mathf.Abs(y)) y = right;
        }

        if (!stickArmed)
        {
            if (Mathf.Abs(y) < stickThreshold * 0.5f)
                stickArmed = true;
            return;
        }
        if (y > stickThreshold) { stickArmed = false; TryStep(+1); }
        else if (y < -stickThreshold) { stickArmed = false; if (allowTeleportBack) TryStep(-1); }
    }

    // Stop 0 = where the player starts; then each artifact room's stop, in path order; then the final room.
    void BuildStops()
    {
        stops.Clear();
        var start = transform.InverseTransformPoint(xrOrigin.Origin.transform.position);
        stops.Add((transform.TransformPoint(new Vector3(0f, start.y, start.z)), null));

        var rooms = FindObjectsByType<ArtifactRoom>()
            .Select(r => { r.ApplyModelDistance(standDistance); return r; })   // hitboxes toward the player (once)
            .Select(r => (room: r, pos: r.GetTeleportStop(standDistance)))
            .OrderBy(r => transform.InverseTransformPoint(r.pos).z)
            .ToList();
        foreach (var r in rooms)
        {
            // Keep the stop on the path (x = 0); the room's stop decides how far along it is.
            var local = transform.InverseTransformPoint(r.pos);
            stops.Add((transform.TransformPoint(new Vector3(0f, local.y, local.z)), r.room));
            WarnIfOutOfReach(r.room, stops[stops.Count - 1].position);
        }

        if (finalStop != null)
            stops.Add((finalStop.position, null));
        else if (rooms.Count >= 2)
        {
            var last = rooms[rooms.Count - 1].room.transform.position;
            var previous = rooms[rooms.Count - 2].room.transform.position;
            var local = transform.InverseTransformPoint(last + (last - previous));
            stops.Add((transform.TransformPoint(new Vector3(0f, local.y, local.z)), null));
        }
        CurrentStop = 0;

        foreach (var r in rooms)
        {
            r.room.onSolved.RemoveListener(OnRoomSolved);
            r.room.onSolved.AddListener(OnRoomSolved);
            r.room.StopMoved -= OnRoomStopMoved;
            r.room.StopMoved += OnRoomStopMoved;
        }
    }

    // ArtifactRoom.artifactViewDistance changed in Play mode: recompute that room's stop; move the player along if they stand there.
    void OnRoomStopMoved(ArtifactRoom room)
    {
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].room != room) continue;
            var local = transform.InverseTransformPoint(room.GetTeleportStop(standDistance));
            stops[i] = (transform.TransformPoint(new Vector3(0f, local.y, local.z)), room);
            if (CurrentStop == i)
                PlaceHeadAt(stops[i].position);
        }
    }

    // Automatic teleport: when a room is solved, move on to the stop after that room's stop.
    void OnRoomSolved()
    {
        if (!autoTeleport || locomotion != Locomotion.TeleportStops)
            return;
        // The room that was just solved = the solved room with the highest stop that we haven't left yet.
        for (int i = stops.Count - 1; i >= 0; i--)
        {
            var room = stops[i].room;
            if (room != null && room.IsSolved && i >= CurrentStop)
            {
                bool nextIsFinalRoom = i + 1 >= stops.Count || stops[i + 1].room == null;
                if (nextIsFinalRoom && !teleportToFinalRoom)
                    return; // the game ends here (outro + score from EndQuiz)
                StartCoroutine(AutoTeleportAfterSolve(i + 1));
                return;
            }
        }
    }

    IEnumerator AutoTeleportAfterSolve(int target)
    {
        yield return new WaitForSeconds(autoTeleportDelay);
        // "Det var korrekt", then (EndQuiz AfterEachRoom) this artifact's quiz question + its feedback.
        var quiz = FindAnyObjectByType<EndQuiz>();
        while ((narrator != null && narrator.IsSpeaking) || (quiz != null && quiz.HoldsTeleport))
            yield return null;
        if (CurrentStop >= target)
            yield break;
        yield return SayNextRoom(target);
        if (CurrentStop < target)
            TeleportTo(target);
    }

    // "Du bliver nu ført videre..." before an automatic teleport (own version for the first story).
    IEnumerator SayNextRoom(int target)
    {
        var clip = target == 1 && firstRoomClip != null ? firstRoomClip : nextRoomClip;
        if (narrator == null || clip == null)
            yield break;
        narrator.PlaySequence(clip);
        yield return null; // the narrator starts on the next frame
        while (narrator.IsSpeaking)
            yield return null;
    }

    // After the game intro (and the tutorial, which normally does this itself), move to the first artifact.
    IEnumerator AutoTeleportToFirstRoom()
    {
        yield return null; // let the narrator and tutorial start first
        var tutorial = FindAnyObjectByType<ControllerTutorial>();
        while ((narrator != null && narrator.IsGameIntroPlaying) || (tutorial != null && tutorial.IsRunning))
            yield return null;
        if (CurrentStop == 0)
            yield return new WaitForSeconds(pauseBeforeFirstTeleport);
        if (AutoTeleport && CurrentStop == 0 && stops.Count > 1)
        {
            yield return SayNextRoom(1);
            if (CurrentStop == 0)
                TeleportTo(1);
        }
    }

    public float PauseBeforeFirstTeleport => pauseBeforeFirstTeleport;
    // The game hasn't moved the player to the first artifact yet (room intros wait for it).
    public bool WaitingForFirstTeleport => initialized && AutoTeleport && CurrentStop == 0 && stops.Count > 1;

    public bool AutoTeleport => autoTeleport && locomotion == Locomotion.TeleportStops;

    // Teleports to the next stop (used by the tutorial's automatic step).
    public void TeleportForward() => TeleportTo(CurrentStop + 1);

    void WarnIfOutOfReach(ArtifactRoom room, Vector3 stop)
    {
        float grab = 0.1f;
        foreach (var interactor in nearFarInteractors)
            if (interactor.nearInteractionCaster is SphereInteractionCaster sphere)
                grab = Mathf.Max(grab, sphere.castRadius);
        var chest = stop + transform.up * 1.1f;
        foreach (var (name, colliders) in room.Artifacts())
        {
            float best = float.PositiveInfinity;
            foreach (var c in colliders)
                if (c != null)
                    best = Mathf.Min(best, Vector3.Distance(chest, c.ClosestPointOnBounds(chest)));
            if (best > armReach + grab)
                Debug.LogWarning($"[GuidedNavigation] '{name}' in {room.name} is {best:F2} m from the player's chest at the teleport stop " +
                                 $"(reach about {armReach + grab:F2} m). Move it closer, or give the room a Teleport Stop transform.", room);
        }
    }

    bool CanLeave(int index, out Vector3 blockedAt)
    {
        blockedAt = default;
        var room = stops[index].room;
        if (room == null || room.IsSolved)
            return true;
        blockedAt = stops[index].position + transform.forward * 0.8f + transform.up * 1.2f;
        return false;
    }

    // Teleports one stop forward (+1) or back (-1), if allowed.
    public void TryStep(int direction)
    {
        if (stops.Count == 0)
            return;
        if (TeleportBlocked || (narrator != null && narrator.IsGameIntroPlaying))
            return; // waiting for the intro / tutorial; the stick does nothing yet
        int target = CurrentStop + direction;
        if (target < 0 || target >= stops.Count)
        {
            BlockedFeedback(xrOrigin.Camera.transform.position + transform.forward * direction * 0.8f);
            return;
        }
        if (direction > 0 && !CanLeave(CurrentStop, out var blockedAt))
        {
            BlockedFeedback(blockedAt); // this room isn't solved yet: its door is still closed
            return;
        }
        TeleportTo(target);
    }

    public void TeleportTo(int index)
    {
        if (index < 0 || index >= stops.Count)
            return;
        var rig = xrOrigin.Origin.transform;
        var head = xrOrigin.Camera.transform;
        var target = stops[index].position;

        if (faceForwardOnTeleport)
        {
            var headForward = Vector3.ProjectOnPlane(head.forward, transform.up);
            if (headForward.sqrMagnitude > 0.001f)
                rig.RotateAround(head.position, transform.up, Vector3.SignedAngle(headForward, transform.forward, transform.up));
        }

        PlaceHeadAt(target);
        CurrentStop = index;
        SessionLogger.Info("TeleportTo", $"stop {index}{(stops[index].room != null ? " (" + stops[index].room.name + ")" : "")}");

        if (teleportSound)
            AudioSource.PlayClipAtPoint(teleportClip, head.position, teleportVolume);
        if (controls != null)
            controls.HapticBoth(controls.TeleportHaptic);
        Teleported?.Invoke();
    }

    // The head (not the rig origin) ends up above the stop; the rig's feet go to the floor there.
    void PlaceHeadAt(Vector3 target)
    {
        var rig = xrOrigin.Origin.transform;
        var head = xrOrigin.Camera.transform;
        rig.position += Vector3.ProjectOnPlane(target - head.position, transform.up);
        rig.position += transform.up * (FloorHeightAt(target) - Vector3.Dot(rig.position, transform.up));
        Physics.SyncTransforms(); // the CharacterController keeps its own copy of the position
        lockedRigX = RigX();
    }

    // Height of the floor under a stop (along the museum's up axis); falls back to the stop's own height.
    float FloorHeightAt(Vector3 point)
    {
        float fallback = Vector3.Dot(point, transform.up);
        var hits = Physics.RaycastAll(point + transform.up * 1.5f, -transform.up, 3f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(xrOrigin.transform)) continue; // the player's own body
            if (hit.collider.attachedRigidbody != null) continue;              // artifacts, not floor
            best = Mathf.Max(best, Vector3.Dot(hit.point, transform.up));
        }
        return float.IsNegativeInfinity(best) ? fallback : best;
    }

    void BlockedFeedback(Vector3 soundPosition)
    {
        if (Time.time - lastBumpTime < bumpCooldown)
            return;
        lastBumpTime = Time.time;
        AudioSource.PlayClipAtPoint(bumpClip, soundPosition, bumpVolume);
        foreach (var haptics in hapticPlayers)
            haptics.SendHapticImpulse(bumpHapticAmplitude, bumpHapticDuration);
    }

    void MoveRig(Vector3 delta)
    {
        if (body != null && body.enabled)
            body.Move(delta);
        else
            xrOrigin.Origin.transform.position += delta;
    }

    void Bump(Vector3 soundPosition)
    {
        // Skip the first second: the rig may be corrected into the lane on spawn.
        if (Time.timeSinceLevelLoad < 1f || Time.time - lastBumpTime < bumpCooldown)
            return;
        lastBumpTime = Time.time;

        AudioSource.PlayClipAtPoint(bumpClip, soundPosition, bumpVolume);
        foreach (var haptics in hapticPlayers)
            haptics.SendHapticImpulse(bumpHapticAmplitude, bumpHapticDuration);
    }

    void OnDrawGizmosSelected()
    {
        // Teleport stops (in Play mode the real list; in Edit mode a preview from the rooms).
        Gizmos.matrix = Matrix4x4.identity;
        Gizmos.color = Color.yellow;
        if (stops.Count > 0)
            foreach (var s in stops) Gizmos.DrawWireSphere(s.position + Vector3.up * 0.05f, 0.2f);
        else
            foreach (var room in FindObjectsByType<ArtifactRoom>())
                Gizmos.DrawWireSphere(room.GetTeleportStop(standDistance) + Vector3.up * 0.05f, 0.2f);
    }

    void OnDrawGizmos()
    {
        Gizmos.color = guidedMode ? Color.cyan : Color.grey;
        Gizmos.matrix = transform.localToWorldMatrix;
        float length = laneGizmoZRange.y - laneGizmoZRange.x;
        var center = new Vector3(0f, 0.01f, (laneGizmoZRange.x + laneGizmoZRange.y) / 2f);
        Gizmos.DrawWireCube(center, new Vector3(laneHalfWidth * 2f, 0.02f, length));
    }
}
