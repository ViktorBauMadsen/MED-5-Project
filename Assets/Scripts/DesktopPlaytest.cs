using UnityEngine;
using UnityEngine.InputSystem;

// Playtesting on the PC without a VR headset. Added automatically when Play mode starts and no headset is active
// (or add it to the Museum root yourself and set Mode = On to force it).
//   Left click  = choose the LEFT artifact (A)    Right click = choose the RIGHT artifact (B)
//   1 / 2       = hear the left / right artifact's description
//   W / S (or arrow up / down) = teleport forward / back     Space = skip narration
//   Hold middle mouse + move = look around (to hear the 3D sounds turn)
// The controller tutorial's practice orb is "pressed" with a click.
public class DesktopPlaytest : MonoBehaviour
{
    public enum Mode { Auto, On, Off }

    [Tooltip("Auto = only when no VR headset is active.")]
    [SerializeField] Mode mode = Mode.Auto;
    [Tooltip("Head height (m) used when there is no headset to track.")]
    [SerializeField] float eyeHeight = 1.6f;
    [SerializeField] float lookSensitivity = 0.15f;
    [SerializeField] bool showHelp = true;

    bool active;
    float yaw, pitch;
    Transform cam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        if (FindAnyObjectByType<DesktopPlaytest>() != null) return;
        var narrator = FindAnyObjectByType<MuseumNarrator>();
        if (narrator == null) return; // not the museum scene
        narrator.gameObject.AddComponent<DesktopPlaytest>();
    }

    void Start()
    {
        active = mode == Mode.On || (mode == Mode.Auto && !UnityEngine.XR.XRSettings.isDeviceActive);
        if (!active)
        {
            enabled = false;
            return;
        }
        var origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if (origin != null && origin.Camera != null)
        {
            cam = origin.Camera.transform;
            // Same as with a headset (floor tracking): the Camera Offset sits on the rig's floor (y = 0) and the head is
            // eyeHeight above it. Without a headset XR Origin leaves its default offset (1.36 m) in place instead.
            if (origin.CameraFloorOffsetObject != null)
            {
                var offset = origin.CameraFloorOffsetObject.transform;
                offset.localPosition = new Vector3(offset.localPosition.x, 0f, offset.localPosition.z);
            }
            cam.localPosition = new Vector3(0f, eyeHeight, 0f);
            yaw = cam.localEulerAngles.y;
            Physics.SyncTransforms();
        }
        else if (Camera.main != null)
        {
            cam = Camera.main.transform;
        }
        Debug.Log("[Desktop Playtest] No VR headset: left click = choose left, right click = choose right, " +
                  "1 / 2 = hear left / right, W / S = teleport, Space = skip narration, middle mouse = look.");
    }

    void Update()
    {
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        if (mouse == null) return;

        if (mouse.leftButton.wasPressedThisFrame) Choose(0);
        if (mouse.rightButton.wasPressedThisFrame) Choose(1);
        if (keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) Describe(0);
            if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) Describe(1);
        }

        if (cam != null && mouse.middleButton.isPressed)
        {
            var delta = mouse.delta.ReadValue() * lookSensitivity;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -80f, 80f);
            cam.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }
    }

    // Tutorial first (a click presses the practice orb), otherwise the active room's left / right artifact.
    void Choose(int index)
    {
        var controls = MuseumControls.Get();
        if (controls.UsesSideButtons)
        {
            // Same as the controller's top-back button (trigger) on that side.
            var room0 = ActiveRoom();
            var narrator0 = FindAnyObjectByType<MuseumNarrator>();
            if (narrator0 != null && narrator0.WaitingForStart)
                Status(index == 1 ? "Game started" : "Waiting for start: RIGHT click starts the game");
            else Status(room0 != null && !room0.StoryFinished
                ? "Wait: the story is still being told"
                : $"Top button {(index == 0 ? "LEFT" : "RIGHT")}: choose");
            controls.SimulateChoose(index == 0 ? Hand.Left : Hand.Right);
            return;
        }
        var tutorial = FindAnyObjectByType<ControllerTutorial>();
        if (tutorial != null && tutorial.IsRunning)
        {
            Status(tutorial.PressPracticeFromDesktop(index == 0 ? Hand.Left : Hand.Right)
                ? "Tutorial: practice object pressed"
                : "Tutorial: wait for the practice object (after the game intro)");
            return; // no artifact choices until the tutorial is done
        }
        var room = ActiveRoom();
        if (room == null) { Status("No active room (all solved?)"); return; }
        if (!room.StoryFinished) { Status("Wait: the story is still being told"); return; }
        room.ChooseFromDesktop(index);
        Status($"{room.name}: chose the {(index == 0 ? "LEFT" : "RIGHT")} artifact");
    }

    void Describe(int index)
    {
        var controls = MuseumControls.Get();
        if (controls.UsesSideButtons)
        {
            // Same as the controller's side button (grip) on that side.
            var room0 = ActiveRoom();
            Status(room0 != null && !room0.StoryFinished
                ? "Wait: the story is still being told"
                : $"Side button {(index == 0 ? "LEFT" : "RIGHT")}: listen");
            controls.SimulateListen(index == 0 ? Hand.Left : Hand.Right);
            return;
        }
        var room = ActiveRoom();
        Status(room != null ? room.DescribeFromDesktop(index) : "No active room (all solved?)");
    }

    string status = "";
    EndQuiz quiz;

    void Status(string text)
    {
        status = text;
        Debug.Log("[Desktop Playtest] " + text);
    }

    static ArtifactRoom ActiveRoom()
    {
        foreach (var room in FindObjectsByType<ArtifactRoom>())
            if (room.IsActive && !room.IsSolved)
                return room;
        return null;
    }

    void OnGUI()
    {
        if (!showHelp) return;
        if (quiz == null) quiz = FindAnyObjectByType<EndQuiz>();
        if (quiz != null && !string.IsNullOrEmpty(quiz.CurrentText))
            GUI.Box(new Rect(10, 144, 620, 70),
                $"QUIZ (1 / 2 = hear again, {(quiz.TrueHand == Hand.Right ? "right click = SANDT, left click = FALSK" : "left click = SANDT, right click = FALSK")})\n" +
                quiz.CurrentText);
        GUI.Box(new Rect(10, 10, 420, 128),
            "DESKTOP PLAYTEST (no headset)\n" +
            "1 / 2: side button L / R = hear left / right description\n" +
            "Left / right click: top button L / R = choose left / right\n" +
            "Space: skip narration    Hold middle mouse: look around\n" +
            "(The game teleports you; W / S only if Manual Teleport is on)\n\n" +
            status);
    }
}
