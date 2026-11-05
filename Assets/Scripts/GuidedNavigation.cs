using System.Collections;
using System.Collections.Generic;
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
// While guided:
// - pushing the move stick forward always moves along the path, no matter where the head points; no strafing
// - stick turning and teleport are disabled
// - far pointing (ray) is disabled, so artifacts can only be chosen by touching them
// - the player's head is kept inside a narrow lane around the path
// - bumping into a wall/door or the lane edge gives a thud sound + haptic pulse
// Turn guided mode off for free exploration (sighted players).
public class GuidedNavigation : MonoBehaviour
{
    [SerializeField] bool guidedMode = true;
    [Tooltip("Half the width (m) of the walkable lane, measured from the path's center line.")]
    [SerializeField] float laneHalfWidth = 0.4f;
    [Tooltip("Local Z range of the lane, only used to draw it in the Scene view.")]
    [SerializeField] Vector2 laneGizmoZRange = new Vector2(-4f, 44f);

    [Tooltip("Radius (m) of each hand's grab sphere in guided mode, so artifacts can be picked up without reaching far. XRI default is 0.1.")]
    [SerializeField] float grabRadius = 0.5f;

    [Header("Recentering")]
    [Tooltip("When tracking starts (and when the headset's own recenter is used), move the rig so the player's head is on the path.")]
    [SerializeField] bool recenterOnStart = true;
    [Tooltip("Also turn the rig so the player's current facing direction looks along the path.")]
    [SerializeField] bool alignFacingOnRecenter = true;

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

        // Other scripts (e.g. the narrator unlocking movement after the intro) may switch providers back on.
        DisableJump();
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

    void OnDrawGizmos()
    {
        Gizmos.color = guidedMode ? Color.cyan : Color.grey;
        Gizmos.matrix = transform.localToWorldMatrix;
        float length = laneGizmoZRange.y - laneGizmoZRange.x;
        var center = new Vector3(0f, 0.01f, (laneGizmoZRange.x + laneGizmoZRange.y) / 2f);
        Gizmos.DrawWireCube(center, new Vector3(laneHalfWidth * 2f, 0.02f, length));
    }
}
