using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// Gameplay log for the evaluation (supervisor meeting 18 Nov 2026 + the "Hvilken logdata" list in the test plan).
// Added automatically to the Museum root at Play / app start (or add it yourself to set the participant / group).
// Every session writes CSV files (comma separated, '.' decimals, UTF-8) to Application.persistentDataPath/Logs:
//   <date>_<time>_<session>_events.csv   one row per event, written (and flushed) as it happens: a timeline
//   <date>_<time>_<session>_summary.csv  one row per artifact room + a TOTAL row, rewritten after every solved room
//                                        and when the app pauses / quits
//   <date>_<time>_<session>_motion.csv   head + hand positions, hand -> artifact distances and side-guide buzz,
//                                        `motionRate` rows per second
//   <date>_<time>_<session>_quiz.csv     one row per answered end-quiz question
// PC / Editor: C:\Users\<you>\AppData\LocalLow\Gruppe 6\MED 5 Project\Logs (MED5 > Open Log Folder).
// Quest: /sdcard/Android/data/<package name>/files/Logs (copy with Meta Quest Developer Hub or adb pull).
//
// Events (column "event"):
//   SessionStart (test conditions in "detail"), GameStarted (start button; the clock restarts at 0 here), GameIntroFinished, TutorialStarted/Finished, TeleportTo,
//   Arrived, StoryStarted, StoryFinished, Solved, GameFinished, NarrationStart/End/Skipped (skip = Editor only),
//   ListenPress / ChoosePress, Haptic (every vibration pattern: hand, pattern, Delivered / NotDelivered),
//   GuideFelt / GuideLost (a hand entered / left the side guide's buzz zone), Touch / TouchEnd (hand on its artifact),
//   StorySound + StorySoundResponse (did the head turn toward a sound from the side within `turnWindow` s),
//   Observation (facilitator keys F1-F8, see `observerKeys`), AppPaused / AppResumed, Quiz rows.
// Press outcomes (column "outcome"):
//   Listen: Played | BlockedStory (story still being told) | BlockedNotArrived (room's story hasn't started yet)
//   Choose: Correct | Wrong | BlockedStory | BlockedNotArrived | BlockedWait (result / "try again" line still playing)
//   Presses no room handled: GameIntro | Tutorial | Quiz | BetweenRooms | GameFinished
// Times: "time_s" = seconds since the session started (real time, keeps running while the headset is off;
// AppPaused / AppResumed rows show those gaps). "clock" = wall-clock time, to line up with handwritten observer notes.
public class SessionLogger : MonoBehaviour
{
    // New values go at the END (scenes store the number).
    public enum Group { NotSet, Sighted, BlindLowVision, Blind, LowVision, SightedBlindfolded }
    public enum PressKind { Listen, Choose }

    [SerializeField] bool logging = true;
    [Tooltip("Optional participant ID (e.g. \"P03\"). Empty = only the automatic session number is used; " +
             "note the session number / start time in the protocol to match files to participants.")]
    [SerializeField] string participantId = "";
    [SerializeField] Group group = Group.NotSet;
    [Tooltip("Vision profile in more detail (e.g. \"sees light + contrast, no shapes\").")]
    [SerializeField] string visionProfile = "";
    [Tooltip("Test condition (e.g. \"C: audio + haptics\"). The actual audio / haptic settings are logged automatically.")]
    [SerializeField] string condition = "";
    [Tooltip("Free text written into the SessionStart row (e.g. \"pilot 2\", \"seated, blindfolded\").")]
    [SerializeField] string note = "";
    [Tooltip("Also write every event to the Console.")]
    [SerializeField] bool logToConsole = false;

    [Header("Motion log (_motion.csv)")]
    [SerializeField] bool logMotion = true;
    [Tooltip("Rows per second.")]
    [SerializeField, Range(1f, 30f)] float motionRate = 10f;

    [Header("Hands + head")]
    [Tooltip("A hand counts as touching its artifact within this distance (m) of the artifact's colliders.")]
    [SerializeField, Min(0f)] float touchDistance = 0.03f;
    [Tooltip("A guide zone / touch only counts as left after the hand has been out of it this long (s): no flicker rows.")]
    [SerializeField, Min(0f)] float exitDelay = 0.3f;
    [Tooltip("Head turned more than this (deg) away from path-forward = one 'look-away' (searching for a sound).")]
    [SerializeField, Range(10f, 120f)] float lookAwayAngle = 45f;
    [Tooltip("After a story sound from the side (more than 20 deg off), the head turn within this time is checked.")]
    [SerializeField, Min(0.5f)] float turnWindow = 2f;
    [Tooltip("Smallest head turn (deg) that counts as turning toward / away from a sound.")]
    [SerializeField, Min(1f)] float turnThreshold = 15f;

    [Header("Facilitator keys (keyboard; PC / Editor / Quest Link only)")]
    [Tooltip("F1 help given, F2 asked for help, F3 hesitates, F4 disoriented / lost, F5 frustrated, F6 engaged / positive, " +
             "F7 discomfort / motion sickness, F8 other (note it by clock time).")]
    [SerializeField] bool observerKeys = true;

    public static string LogFolder => Path.Combine(Application.persistentDataPath, "Logs");
    public string SessionName { get; private set; }

    static SessionLogger instance;

    // Domain reload is off: clear the static between Play sessions.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        if (FindAnyObjectByType<SessionLogger>() != null) return;
        var narrator = FindAnyObjectByType<MuseumNarrator>();
        if (narrator == null) return; // not the museum scene
        narrator.gameObject.AddComponent<SessionLogger>();
    }

    static readonly string[] ObservationNames =
        { "HelpGiven", "AskedForHelp", "Hesitates", "Disoriented", "Frustrated", "Engaged", "Discomfort", "Other" };

    class RoomStats
    {
        public ArtifactRoom room;
        public double arrived = -1, storyStarted = -1, storyFinished = -1, solved = -1;
        public int listens, listensReal, listensFake, listensBlocked, repeatAfterNotYet;
        public int correct, wrong, choicesBlocked, skips;
        public bool firstChoiceMade, firstChoiceCorrect;
        public double firstPressAfterStory = -1;
        public string firstListen = "";
        public int haptics;
        public readonly int[] guideEntries = new int[2], touches = new int[2];
        public readonly double[] firstGuide = { -1, -1 }, firstTouch = { -1, -1 };
        public double guideToChoice = -1, touchToChoice = -1;
        public double headTurn;
        public float maxYaw;
        public int lookAways;
        public int sideSounds, turnedToward, turnedAway;
        public readonly int[] observations = new int[ObservationNames.Length];
    }

    // Side-guide / touch state of one hand in the current room.
    class HandState
    {
        public ArtifactRoom room;
        public bool inGuide, touching;
        public double guideStart, touchStart, lastInGuide, lastTouching;
        public double lastGuideEnter = -1, lastTouch = -1;
        public float peak, closest;
        public float distance = float.PositiveInfinity, strength;
        public int frame = -10;
    }

    class SoundCheck { public ArtifactRoom room; public string label; public float bearing; public Vector3 startForward; public double due; }

    struct PendingPress { public PressKind kind; public Hand hand; }

    readonly Dictionary<ArtifactRoom, RoomStats> rooms = new Dictionary<ArtifactRoom, RoomStats>();
    readonly List<PendingPress> pending = new List<PendingPress>();
    readonly List<PendingPress> claimed = new List<PendingPress>();
    readonly HandState[] hands = { new HandState(), new HandState() };
    readonly double[] lastNotYet = { -100, -100 }, prevNotYet = { -100, -100 };
    readonly List<SoundCheck> soundChecks = new List<SoundCheck>();
    readonly int[] observationsOutside = new int[ObservationNames.Length];
    StreamWriter events, motion;
    string summaryPath;
    string quizPath;
    EndQuiz quiz;
    double startTime;
    double finishedAt = -1;
    double nextMotion;
    int unhandledPresses, hapticsOutside;

    MuseumControls controls;
    MuseumNarrator narrator;
    ControllerTutorial tutorial;
    Transform pathRoot;
    AudioClip lastClip;
    double clipStarted;
    bool skippedThisClip;
    bool gameIntroSeen, tutorialSeen;
    ArtifactRoom yawRoom;
    float lastYaw;
    bool lookingAway;

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            enabled = false; // only one logger per scene
            return;
        }
        instance = this;
        startTime = Now();
        if (!logging) return;
        try
        {
            Directory.CreateDirectory(LogFolder);
            int number = PlayerPrefs.GetInt("MED5_SessionNumber", 0) + 1;
            PlayerPrefs.SetInt("MED5_SessionNumber", number);
            PlayerPrefs.Save();
            string device = SystemInfo.deviceUniqueIdentifier;
            device = string.IsNullOrEmpty(device) || device == SystemInfo.unsupportedIdentifier
                ? "dev" : device.Substring(0, Mathf.Min(4, device.Length));
            string id = string.IsNullOrWhiteSpace(participantId) ? "" : "_" + Safe(participantId.Trim());
            SessionName = $"S{number:000}-{device}{id}";
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", Inv);
            string basePath = Path.Combine(LogFolder, $"{stamp}_{SessionName}");
            summaryPath = basePath + "_summary.csv";
            quizPath = basePath + "_quiz.csv";
            events = new StreamWriter(basePath + "_events.csv", false, new UTF8Encoding(false));
            events.WriteLine("time_s,clock,session,participant,group,room,artifact,event,hand,target,outcome,detail");
            events.Flush();
            if (logMotion)
            {
                motion = new StreamWriter(basePath + "_motion.csv", false, new UTF8Encoding(false));
                // Positions in the museum's path frame: x = right of the path, y = up, z = along the path (forward).
                // yaw = head direction relative to path-forward (negative = looking left).
                motion.WriteLine("time_s,room,phase,head_x,head_y,head_z,head_yaw,head_pitch," +
                                 "left_x,left_y,left_z,right_x,right_y,right_z," +
                                 "left_dist,right_dist,left_buzz,right_buzz,narration");
            }
            Debug.Log($"[SessionLogger] Logging session {SessionName} to {basePath}_events.csv");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SessionLogger] Could not create the log files: " + e.Message);
            events = null;
            motion = null;
        }
    }

    void Start()
    {
        controls = MuseumControls.Get();
        narrator = FindAnyObjectByType<MuseumNarrator>();
        tutorial = FindAnyObjectByType<ControllerTutorial>();
        var navigation = FindAnyObjectByType<GuidedNavigation>();
        pathRoot = navigation != null ? navigation.transform : null;
        controls.ListenPressed += OnListenPressed;
        controls.ChoosePressed += OnChoosePressed;
        if (narrator != null) narrator.Skipped += OnSkipped;
        if (narrator != null) narrator.GameStarted += OnGameStarted;
        var allRooms = FindObjectsByType<ArtifactRoom>();
        foreach (var room in allRooms)
            Stats(room);

        bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
        var soundscapes = FindObjectsByType<RoomSoundscape>();
        Write(null, "SessionStart", null, null, null,
            $"participant={participantId}; group={group}; vision={visionProfile}; condition={condition}; " +
            $"controls={controls.ArtifactControls}; {controls.ConditionSummary}; " +
            $"storySoundRooms={soundscapes.Count(s => s.isActiveAndEnabled && s.Cues.Count > 0)}; " +
            $"ambienceRooms={allRooms.Count(r => r.HasAmbience)}; beaconRooms={allRooms.Count(r => r.SoundBeacons)}; " +
            $"autoTeleport={(navigation != null && navigation.AutoTeleport)}; " +
            $"skip={(narrator != null && narrator.SkipEnabled)}; " +
            $"input={(headset ? "headset " + UnityEngine.XR.XRSettings.loadedDeviceName : "desktop playtest")}; " +
            $"device={SystemInfo.deviceModel}; version={Application.version}; editor={Application.isEditor}; " +
            $"date={DateTime.Now:yyyy-MM-dd}; note={note}");
    }

    // The facilitator pressed the start button (MuseumNarrator waits for it). The clock restarts here, so every time in
    // the logs counts from the moment the game started (0). The few rows written while waiting (SessionStart, height
    // calibration) keep their times since the app opened, so the time column jumps back to 0 at the GameStarted row.
    void OnGameStarted()
    {
        double waited = Elapsed();
        startTime = Now();
        nextMotion = 0; // the clock went back to 0: keep the motion log running
        Write(null, "GameStarted", null, null, null,
              $"start button pressed after {waited.ToString("F1", Inv)} s of waiting; times count from here");
    }

    void OnDestroy()
    {
        if (controls != null)
        {
            controls.ListenPressed -= OnListenPressed;
            controls.ChoosePressed -= OnChoosePressed;
        }
        if (narrator != null) narrator.Skipped -= OnSkipped;
        if (narrator != null) narrator.GameStarted -= OnGameStarted;
        Close("SessionEnd");
        if (instance == this) instance = null;
    }

    void OnApplicationPause(bool paused)
    {
        // Quest: taking the headset off / pressing the Meta button pauses the app (and it may be killed later).
        Write(null, paused ? "AppPaused" : "AppResumed", null, null, null, "");
        if (paused) WriteSummary();
    }

    void OnApplicationQuit() => Close("AppQuit");

    void Close(string reason)
    {
        if (events == null) return;
        Write(null, reason, null, null, null, "");
        WriteSummary();
        events.Dispose();
        events = null;
        motion?.Dispose();
        motion = null;
    }

    // ---- Called by the game ----

    // A listen / choose press that an artifact room handled.
    public static void Press(ArtifactRoom room, PressKind kind, Hand hand, string target, string outcome)
    {
        if (instance == null) return;
        var me = instance;
        me.claimed.Add(new PendingPress { kind = kind, hand = hand });
        var s = me.Stats(room);
        double t = me.Elapsed();
        int h = (int)hand;
        bool blocked = outcome.StartsWith("Blocked", StringComparison.Ordinal);
        if (s.storyFinished >= 0 && s.firstPressAfterStory < 0)
            s.firstPressAfterStory = t - s.storyFinished;
        // Pressed again within 3 s of the "not yet" taps: the taps probably weren't understood (missed feedback).
        if (blocked && t - me.prevNotYet[h] < 3.0)
            s.repeatAfterNotYet++;

        string detail = "";
        if (kind == PressKind.Listen)
        {
            if (outcome == "Played")
            {
                s.listens++;
                if (target == "Real") s.listensReal++; else s.listensFake++;
                if (s.firstListen == "") s.firstListen = $"{hand}/{target}";
            }
            else s.listensBlocked++;
        }
        else
        {
            if (outcome == "Correct" || outcome == "Wrong")
            {
                if (outcome == "Correct") s.correct++; else s.wrong++;
                if (!s.firstChoiceMade) { s.firstChoiceMade = true; s.firstChoiceCorrect = outcome == "Correct"; }
                // Feedback -> action: time since this hand last felt the side guide start / touched its artifact.
                var hs = me.hands[h];
                bool sameRoom = hs.room == room;
                double sinceGuide = sameRoom && hs.lastGuideEnter >= 0 ? t - hs.lastGuideEnter : -1;
                double sinceTouch = sameRoom && hs.lastTouch >= 0 ? t - hs.lastTouch : -1;
                bool tracked = sameRoom && hs.frame >= Time.frameCount - 1 && !float.IsInfinity(hs.distance);
                var parts = new List<string>();
                if (sinceGuide >= 0) parts.Add($"since guide felt {Num(sinceGuide)} s");
                if (sinceTouch >= 0) parts.Add($"since touch {Num(sinceTouch)} s");
                parts.Add(tracked ? $"hand distance {hs.distance.ToString("F2", Inv)} m" : "hand not tracked");
                detail = string.Join("; ", parts);
                if (outcome == "Correct") { s.guideToChoice = sinceGuide; s.touchToChoice = sinceTouch; }
            }
            else s.choicesBlocked++;
        }
        me.Write(room, kind == PressKind.Listen ? "ListenPress" : "ChoosePress", hand.ToString(), target, outcome, detail);
    }

    // Room milestones: Arrived, StoryStarted, StoryFinished (choosing possible), Solved.
    public static void RoomEvent(ArtifactRoom room, string name, string detail = "")
    {
        if (instance == null) return;
        var s = instance.Stats(room);
        double t = instance.Elapsed();
        switch (name)
        {
            case "Arrived": if (s.arrived < 0) s.arrived = t; break;
            case "StoryStarted": if (s.storyStarted < 0) s.storyStarted = t; break;
            case "StoryFinished": if (s.storyFinished < 0) s.storyFinished = t; break;
            case "Solved": if (s.solved < 0) s.solved = t; break;
        }
        instance.Write(room, name, null, null, null, detail);
        if (name == "Solved")
        {
            instance.CloseHands(room, "room solved");
            if (instance.rooms.Values.All(r => r.room == null || r.room.IsSolved) && instance.finishedAt < 0)
            {
                instance.finishedAt = t;
                instance.Write(null, "GameFinished", null, null, null, $"total {t.ToString("F1", Inv)} s");
            }
            instance.WriteSummary();
        }
    }

    // Every vibration pattern (MuseumControls.Haptic). The continuous side guide is logged as GuideFelt / GuideLost.
    public static void Haptic(Hand hand, string pattern, float amplitude, bool delivered)
    {
        if (instance == null) return;
        var me = instance;
        int h = (int)hand;
        if (pattern == "NotYet") { me.prevNotYet[h] = me.lastNotYet[h]; me.lastNotYet[h] = me.Elapsed(); }
        // The press / correct pulses of the winning choice fire just after the room counts as solved: keep them in it.
        var room = me.ActiveRoom() ?? me.rooms.Values
            .Where(r => r.room != null && r.room.IsSolved && (r.solved < 0 || me.Elapsed() - r.solved < 1.5))
            .Select(r => r.room).FirstOrDefault();
        if (room != null) me.Stats(room).haptics++; else me.hapticsOutside++;
        me.Write(room, "Haptic", hand.ToString(), pattern, delivered ? "Delivered" : "NotDelivered",
                 $"amplitude {amplitude.ToString("F2", Inv)}; {me.Phase(room)}");
    }

    // Called every frame by an artifact room (side-button scheme) with this hand's distance to ITS artifact and the
    // side guide's buzz strength there.
    public static void HandDistance(ArtifactRoom room, Hand hand, string target, float distance, float strength)
    {
        if (instance == null || room == null) return;
        var me = instance;
        var hs = me.hands[(int)hand];
        if (hs.room != room) { me.CloseHands(hs.room, "room changed"); hs.room = room; hs.lastGuideEnter = hs.lastTouch = -1; }
        hs.distance = distance;
        hs.strength = strength;
        hs.frame = Time.frameCount;
        var s = me.Stats(room);
        double t = me.Elapsed();
        int h = (int)hand;
        string phase = me.Phase(room);

        if (strength > 0f)
        {
            hs.lastInGuide = t;
            if (!hs.inGuide)
            {
                hs.inGuide = true;
                hs.guideStart = hs.lastGuideEnter = t;
                hs.peak = strength;
                hs.closest = distance;
                s.guideEntries[h]++;
                if (s.firstGuide[h] < 0) s.firstGuide[h] = t;
                me.Write(room, "GuideFelt", hand.ToString(), target, null,
                         $"distance {distance.ToString("F2", Inv)} m; {phase}");
            }
            hs.peak = Mathf.Max(hs.peak, strength);
            hs.closest = Mathf.Min(hs.closest, distance);
        }
        else if (hs.inGuide && t - hs.lastInGuide >= me.exitDelay)
            me.EndGuide(room, hand, target, "");

        if (distance <= me.touchDistance)
        {
            hs.lastTouching = t;
            if (!hs.touching)
            {
                hs.touching = true;
                hs.touchStart = hs.lastTouch = t;
                s.touches[h]++;
                if (s.firstTouch[h] < 0) s.firstTouch[h] = t;
                me.Write(room, "Touch", hand.ToString(), target, null, phase);
            }
        }
        else if (hs.touching && t - hs.lastTouching >= me.exitDelay)
            me.EndTouch(room, hand, target);
    }

    // A story / atmosphere sound started at `from` (moving to `to`).
    public static void StorySound(ArtifactRoom room, string label, Vector3 from, Vector3 to, bool atmosphere, bool repeat)
    {
        if (instance == null) return;
        var me = instance;
        var cam = Camera.main;
        string kind = atmosphere ? (repeat ? "atmosphere (repeat)" : "atmosphere") : "story";
        if (cam == null)
        {
            me.Write(room, "StorySound", null, "", null, $"{label}; {kind}");
            return;
        }
        Vector3 forward = Flat(cam.transform.forward);
        Vector3 dir = Flat(from - cam.transform.position);
        float bearing = dir.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(forward, dir, Vector3.up) : 0f;
        string side = Mathf.Abs(bearing) <= 20f ? "Front" : Mathf.Abs(bearing) >= 160f ? "Behind" : bearing < 0 ? "Left" : "Right";
        me.Write(room, "StorySound", null, side, null,
                 $"{label}; {kind}; bearing {bearing.ToString("F0", Inv)} deg; distance " +
                 $"{Vector3.Distance(from, cam.transform.position).ToString("F1", Inv)} m; moves {Vector3.Distance(from, to).ToString("F1", Inv)} m");
        if (side == "Left" || side == "Right")
        {
            if (room != null) me.Stats(room).sideSounds++;
            me.soundChecks.Add(new SoundCheck
            {
                room = room, label = label, bearing = bearing, startForward = forward, due = me.Elapsed() + me.turnWindow,
            });
        }
    }

    // A listen / choose press the end quiz handled (room column = "Quiz", detail = question number).
    public static void QuizPress(PressKind kind, Hand hand, int question, string outcome)
    {
        if (instance == null) return;
        instance.claimed.Add(new PendingPress { kind = kind, hand = hand });
        instance.WriteRow("Quiz", "", kind == PressKind.Listen ? "ListenPress" : "ChoosePress", hand.ToString(), "",
                          outcome, $"Q{question}");
    }

    // One answered quiz question: an event row + a row in <session>_quiz.csv.
    // True / false quiz: the player heard one answer (`answerTrue` = it was true) and said true or false.
    public static void QuizAnswer(int question, string text, string answerText, bool answerTrue, bool answeredTrue,
                                  Hand chosen, bool correct, float answerTime, int replays)
    {
        if (instance == null) return;
        var s = instance;
        string Word(bool b) => b ? "True" : "False";
        s.WriteRow("Quiz", "", "QuizAnswer", chosen.ToString(), "answer is " + Word(answerTrue), correct ? "Correct" : "Wrong",
                   $"Q{question}: {text} / {answerText}; answered {Word(answeredTrue)}; {answerTime.ToString("F1", Inv)} s; " +
                   $"replays {replays}");
        if (s.quizPath == null) return;
        try
        {
            if (!File.Exists(s.quizPath))
                File.WriteAllText(s.quizPath, "session,participant,group,question,question_text,answer_text,answer_is_true," +
                                              "answered_true,hand,correct,answer_time_s,replays\n", new UTF8Encoding(false));
            File.AppendAllText(s.quizPath, string.Join(",", new[]
            {
                s.SessionName, s.participantId, s.group.ToString(), question.ToString(Inv), text, answerText,
                answerTrue ? "1" : "0", answeredTrue ? "1" : "0", chosen.ToString(), correct ? "1" : "0",
                answerTime.ToString("F1", Inv), replays.ToString(Inv),
            }.Select(Csv)) + "\n", new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SessionLogger] Quiz file failed: " + e.Message);
        }
        s.WriteSummary(); // keeps the "# quiz score" line current
    }

    // Anything else worth a row (e.g. HeightCalibrated).
    public static void Info(string name, string detail = "")
    {
        if (instance == null) return;
        instance.Write(null, name, null, null, null, detail);
    }

    // ---- Raw input, narration, head + hands ----

    void OnListenPressed(Hand hand) => pending.Add(new PendingPress { kind = PressKind.Listen, hand = hand });
    void OnChoosePressed(Hand hand) => pending.Add(new PendingPress { kind = PressKind.Choose, hand = hand });

    void LateUpdate()
    {
        // Presses no room reported this frame (intro, tutorial, between rooms, ...) are logged with that context.
        // Only in the side-button scheme: in the other schemes grip / trigger also mean other things.
        if (controls != null && controls.UsesSideButtons)
        {
            foreach (var p in pending)
            {
                int i = claimed.FindIndex(c => c.kind == p.kind && c.hand == p.hand);
                if (i >= 0) { claimed.RemoveAt(i); continue; }
                unhandledPresses++;
                Write(ActiveRoom(), p.kind == PressKind.Listen ? "ListenPress" : "ChoosePress", p.hand.ToString(), null,
                      Context(), "");
            }
        }
        pending.Clear();
        claimed.Clear();

        TrackNarration();
        TrackPhases();
        TrackHead();
        TrackObserverKeys();
        WriteMotion();
    }

    string Context()
    {
        if (narrator != null && narrator.IsGameIntroPlaying) return "GameIntro";
        if (tutorial != null && tutorial.IsRunning) return "Tutorial";
        if (quiz == null) quiz = FindAnyObjectByType<EndQuiz>();
        if (quiz != null && quiz.IsRunning) return "Quiz";
        if (rooms.Count > 0 && rooms.Values.All(r => r.room == null || r.room.IsSolved)) return "GameFinished";
        return "BetweenRooms";
    }

    // Where the player is: Story / Choosing inside a room, otherwise the Context().
    string Phase(ArtifactRoom room)
    {
        if (room == null) return Context();
        var s = Stats(room);
        if (s.arrived < 0) return "BeforeArrival";
        if (s.storyFinished < 0) return s.storyStarted < 0 ? "Arriving" : "Story";
        return room.IsSolved ? "Solved" : "Choosing";
    }

    ArtifactRoom ActiveRoom()
    {
        foreach (var s in rooms.Values)
            if (s.room != null && s.room.IsActive && !s.room.IsSolved)
                return s.room;
        return null;
    }

    void TrackNarration()
    {
        if (narrator == null) return;
        var clip = narrator.CurrentClip;
        if (clip == lastClip) return;
        if (lastClip != null)
        {
            double played = Elapsed() - clipStarted;
            Write(ActiveRoom(), skippedThisClip ? "NarrationSkipped" : "NarrationEnd", null, null, null,
                  $"{lastClip.name}; played {played.ToString("F1", Inv)} of {lastClip.length.ToString("F1", Inv)} s");
        }
        lastClip = clip;
        skippedThisClip = false;
        if (clip != null)
        {
            clipStarted = Elapsed();
            Write(ActiveRoom(), "NarrationStart", null, null, null, clip.name);
        }
    }

    void TrackPhases()
    {
        if (narrator != null && narrator.IsGameIntroPlaying) gameIntroSeen = true;
        else if (gameIntroSeen) { gameIntroSeen = false; Write(null, "GameIntroFinished", null, null, null, ""); }

        if (tutorial != null && tutorial.IsRunning)
        {
            if (!tutorialSeen) Write(null, "TutorialStarted", null, null, null, "");
            tutorialSeen = true;
        }
        else if (tutorialSeen) { tutorialSeen = false; Write(null, "TutorialFinished", null, null, null, ""); }
    }

    // Head turning per room (searching for sounds) + did the head turn toward a sound from the side.
    void TrackHead()
    {
        var cam = Camera.main;
        if (cam == null) return;
        float yaw = HeadYaw(cam.transform);
        var room = ActiveRoom();
        if (room != null && Stats(room).arrived >= 0)
        {
            var s = Stats(room);
            if (yawRoom == room) s.headTurn += Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
            s.maxYaw = Mathf.Max(s.maxYaw, Mathf.Abs(yaw));
            bool away = Mathf.Abs(yaw) > lookAwayAngle;
            if (away && !lookingAway && yawRoom == room) s.lookAways++;
            lookingAway = away;
            yawRoom = room;
        }
        else yawRoom = null;
        lastYaw = yaw;

        double t = Elapsed();
        for (int i = soundChecks.Count - 1; i >= 0; i--)
        {
            var c = soundChecks[i];
            if (t < c.due) continue;
            soundChecks.RemoveAt(i);
            float turned = Vector3.SignedAngle(c.startForward, Flat(cam.transform.forward), Vector3.up);
            string result = Mathf.Abs(turned) < turnThreshold ? "NoTurn"
                          : Mathf.Sign(turned) == Mathf.Sign(c.bearing) ? "TurnedToward" : "TurnedAway";
            if (c.room != null)
            {
                if (result == "TurnedToward") Stats(c.room).turnedToward++;
                else if (result == "TurnedAway") Stats(c.room).turnedAway++;
            }
            Write(c.room, "StorySoundResponse", null, c.bearing < 0 ? "Left" : "Right", result,
                  $"{c.label}; bearing {c.bearing.ToString("F0", Inv)} deg; head turned {turned.ToString("F0", Inv)} deg " +
                  $"in {turnWindow.ToString("F1", Inv)} s");
        }
    }

    void TrackObserverKeys()
    {
        if (!observerKeys) return;
        var kb = Keyboard.current;
        if (kb == null) return;
        Key[] keys = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8 };
        for (int i = 0; i < keys.Length; i++)
        {
            if (!kb[keys[i]].wasPressedThisFrame) continue;
            var room = ActiveRoom();
            if (room != null) Stats(room).observations[i]++; else observationsOutside[i]++;
            Write(room, "Observation", null, ObservationNames[i], null, Phase(room));
            Debug.Log($"[SessionLogger] Observation logged: {ObservationNames[i]} ({(room != null ? room.name : Context())})");
        }
    }

    void WriteMotion()
    {
        if (motion == null) return;
        double t = Elapsed();
        if (t < nextMotion) return;
        nextMotion = t + 1.0 / motionRate;
        var cam = Camera.main;
        if (cam == null) return;
        var room = ActiveRoom();
        var head = Local(cam.transform.position);
        Vector3 fwdLocal = pathRoot != null ? pathRoot.InverseTransformDirection(cam.transform.forward) : cam.transform.forward;
        float pitch = -Mathf.Asin(Mathf.Clamp(fwdLocal.y, -1f, 1f)) * Mathf.Rad2Deg; // positive = looking down
        var row = new List<string>
        {
            t.ToString("F2", Inv), room != null ? RoomLabel(room) : "", Phase(room),
            F(head.x), F(head.y), F(head.z), HeadYaw(cam.transform).ToString("F0", Inv), pitch.ToString("F0", Inv),
        };
        for (int h = 0; h < 2; h++)
        {
            if (controls != null && controls.TryGetHandPosition((Hand)h, out var p))
            {
                var l = Local(p);
                row.Add(F(l.x)); row.Add(F(l.y)); row.Add(F(l.z));
            }
            else { row.Add(""); row.Add(""); row.Add(""); }
        }
        for (int h = 0; h < 2; h++)
        {
            var hs = hands[h];
            bool fresh = hs.frame >= Time.frameCount - 1 && !float.IsInfinity(hs.distance);
            row.Add(fresh ? F(hs.distance) : "");
        }
        for (int h = 0; h < 2; h++)
        {
            var hs = hands[h];
            row.Add(hs.frame >= Time.frameCount - 1 ? hs.strength.ToString("F2", Inv) : "");
        }
        row.Add(narrator != null && narrator.CurrentClip != null ? narrator.CurrentClip.name : "");
        try
        {
            motion.WriteLine(string.Join(",", row.Select(Csv)));
            motion.Flush();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SessionLogger] Motion write failed: " + e.Message);
            motion = null;
        }
    }

    void EndGuide(ArtifactRoom room, Hand hand, string target, string why)
    {
        var hs = hands[(int)hand];
        hs.inGuide = false;
        Write(room, "GuideLost", hand.ToString(), target, null,
              $"felt {(Elapsed() - hs.guideStart).ToString("F1", Inv)} s; peak {hs.peak.ToString("F2", Inv)}; " +
              $"closest {hs.closest.ToString("F2", Inv)} m{(why != "" ? "; " + why : "")}");
    }

    void EndTouch(ArtifactRoom room, Hand hand, string target)
    {
        var hs = hands[(int)hand];
        hs.touching = false;
        Write(room, "TouchEnd", hand.ToString(), target, null, $"touched {(Elapsed() - hs.touchStart).ToString("F1", Inv)} s");
    }

    // Room solved / left: close open guide + touch spans so every GuideFelt / Touch has an end row.
    void CloseHands(ArtifactRoom room, string why)
    {
        if (room == null) return;
        for (int h = 0; h < 2; h++)
        {
            var hs = hands[h];
            if (hs.room != room) continue;
            if (hs.inGuide) EndGuide(room, (Hand)h, "", why);
            if (hs.touching) EndTouch(room, (Hand)h, "");
        }
    }

    void OnSkipped()
    {
        skippedThisClip = true;
        var room = ActiveRoom();
        if (room != null) Stats(room).skips++;
    }

    float HeadYaw(Transform head)
    {
        Vector3 forward = pathRoot != null ? Flat(pathRoot.forward) : Vector3.forward;
        return Vector3.SignedAngle(forward, Flat(head.forward), Vector3.up);
    }

    Vector3 Local(Vector3 world) => pathRoot != null ? pathRoot.InverseTransformPoint(world) : world;
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }
    static string F(float v) => v.ToString("F3", Inv);

    // ---- Files ----

    RoomStats Stats(ArtifactRoom room)
    {
        if (room == null) return new RoomStats();
        if (!rooms.TryGetValue(room, out var s))
            rooms[room] = s = new RoomStats { room = room };
        return s;
    }

    static double Now() => Time.realtimeSinceStartupAsDouble;
    double Elapsed() => Now() - startTime;

    void Write(ArtifactRoom room, string evt, string hand, string target, string outcome, string detail) =>
        WriteRow(RoomLabel(room), room != null ? room.ArtifactName : "", evt, hand, target, outcome, detail);

    void WriteRow(string roomLabel, string artifact, string evt, string hand, string target, string outcome, string detail)
    {
        if (logToConsole)
            Debug.Log($"[Log] {Elapsed().ToString("F2", Inv)} s {roomLabel} {evt} {hand} {target} {outcome} {detail}");
        if (events == null) return;
        try
        {
            events.WriteLine(string.Join(",", new[]
            {
                Elapsed().ToString("F3", Inv), DateTime.Now.ToString("HH:mm:ss.fff", Inv), SessionName, participantId,
                group.ToString(), roomLabel, artifact, evt, hand, target, outcome, detail,
            }.Select(Csv)));
            events.Flush(); // the Quest app can be killed at any time: keep every row
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SessionLogger] Write failed: " + e.Message);
        }
    }

    void WriteSummary()
    {
        if (summaryPath == null) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("session,participant,group,room,artifact,arrived_s,story_s,choice_time_s,room_total_s," +
                          "first_press_after_story_s,first_listen,listens,listens_real,listens_fake,listens_blocked," +
                          "repeat_after_notyet,attempts,wrong_choices,choices_blocked,first_choice_correct,haptic_cues," +
                          "guide_felt_left_s,guide_felt_right_s,first_touch_left_s,first_touch_right_s," +
                          "guide_entries,touches,guide_to_choice_s,touch_to_choice_s,head_turn_deg,max_head_yaw_deg," +
                          "look_aways,side_sounds,turned_toward,turned_away,help_given,asked_for_help,observations_other");
            var ordered = rooms.Values.Where(r => r.room != null).OrderBy(r => RoomNumber(r.room)).ToList();
            foreach (var r in ordered)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    SessionName, participantId, group.ToString(), RoomLabel(r.room), r.room.ArtifactName,
                    Num(r.arrived),
                    Span(r.storyStarted, r.storyFinished),  // how long the story took
                    Span(r.storyFinished, r.solved),        // ACTIVE time: choosing possible -> correct answer
                    Span(r.arrived, r.solved),              // whole room: arrival -> correct answer
                    Num(r.firstPressAfterStory), r.firstListen,
                    r.listens.ToString(Inv), r.listensReal.ToString(Inv), r.listensFake.ToString(Inv),
                    r.listensBlocked.ToString(Inv), r.repeatAfterNotYet.ToString(Inv),
                    (r.correct + r.wrong).ToString(Inv), r.wrong.ToString(Inv), r.choicesBlocked.ToString(Inv),
                    r.firstChoiceMade ? (r.firstChoiceCorrect ? "yes" : "no") : "",
                    r.haptics.ToString(Inv),
                    Span(r.arrived, r.firstGuide[0]), Span(r.arrived, r.firstGuide[1]),
                    Span(r.arrived, r.firstTouch[0]), Span(r.arrived, r.firstTouch[1]),
                    (r.guideEntries[0] + r.guideEntries[1]).ToString(Inv), (r.touches[0] + r.touches[1]).ToString(Inv),
                    Num(r.guideToChoice), Num(r.touchToChoice),
                    r.headTurn.ToString("F0", Inv), r.maxYaw.ToString("F0", Inv), r.lookAways.ToString(Inv),
                    r.sideSounds.ToString(Inv), r.turnedToward.ToString(Inv), r.turnedAway.ToString(Inv),
                    r.observations[0].ToString(Inv), r.observations[1].ToString(Inv),
                    r.observations.Skip(2).Sum().ToString(Inv),
                }.Select(Csv)));
            }
            double end = finishedAt >= 0 ? finishedAt : Elapsed();
            var first = ordered.Where(r => r.arrived >= 0).Select(r => r.arrived).DefaultIfEmpty(-1).Min();
            int solved = ordered.Count(r => r.solved >= 0);
            sb.AppendLine(string.Join(",", new[]
            {
                SessionName, participantId, group.ToString(), "TOTAL",
                finishedAt >= 0 ? "finished" : $"not finished ({solved}/{ordered.Count} rooms)",
                Num(first),
                Num(ordered.Sum(r => Math.Max(0, Diff(r.storyStarted, r.storyFinished)))),
                Num(ordered.Sum(r => Math.Max(0, Diff(r.storyFinished, r.solved)))),
                Num(end), // whole session: start button -> last room solved (or now)
                "", "",
                ordered.Sum(r => r.listens).ToString(Inv), ordered.Sum(r => r.listensReal).ToString(Inv),
                ordered.Sum(r => r.listensFake).ToString(Inv), ordered.Sum(r => r.listensBlocked).ToString(Inv),
                ordered.Sum(r => r.repeatAfterNotYet).ToString(Inv),
                ordered.Sum(r => r.correct + r.wrong).ToString(Inv), ordered.Sum(r => r.wrong).ToString(Inv),
                ordered.Sum(r => r.choicesBlocked).ToString(Inv),
                ordered.Count(r => r.firstChoiceMade && r.firstChoiceCorrect).ToString(Inv) + "/" + ordered.Count(r => r.firstChoiceMade).ToString(Inv),
                (ordered.Sum(r => r.haptics) + hapticsOutside).ToString(Inv),
                "", "", "", "",
                ordered.Sum(r => r.guideEntries[0] + r.guideEntries[1]).ToString(Inv),
                ordered.Sum(r => r.touches[0] + r.touches[1]).ToString(Inv),
                "", "",
                ordered.Sum(r => r.headTurn).ToString("F0", Inv), "", ordered.Sum(r => r.lookAways).ToString(Inv),
                ordered.Sum(r => r.sideSounds).ToString(Inv), ordered.Sum(r => r.turnedToward).ToString(Inv),
                ordered.Sum(r => r.turnedAway).ToString(Inv),
                (ordered.Sum(r => r.observations[0]) + observationsOutside[0]).ToString(Inv),
                (ordered.Sum(r => r.observations[1]) + observationsOutside[1]).ToString(Inv),
                (ordered.Sum(r => r.observations.Skip(2).Sum()) + observationsOutside.Skip(2).Sum()).ToString(Inv),
            }.Select(Csv)));
            sb.AppendLine($"# presses outside a room (intro / tutorial / between rooms): {unhandledPresses}");
            sb.AppendLine("# observations (facilitator keys, all rooms + outside): " + string.Join("; ",
                ObservationNames.Select((n, i) => $"{n} {ordered.Sum(r => r.observations[i]) + observationsOutside[i]}")));
            if (quiz == null) quiz = FindAnyObjectByType<EndQuiz>();
            if (quiz != null && (quiz.IsRunning || quiz.IsFinished || quiz.Asked > 0))
                sb.AppendLine($"# quiz score: {quiz.Score}/{quiz.Asked} asked of {quiz.QuestionCount} = {quiz.Points} points" +
                              $"{(quiz.IsFinished ? "" : " (not finished)")} (details: _quiz.csv)");
            sb.AppendLine("# room_total_s = arrival -> correct answer; story_s = story start -> choosing possible; " +
                          "choice_time_s = choosing possible -> correct answer (active time). TOTAL room_total_s = whole session.");
            sb.AppendLine("# guide_felt_* / first_touch_* = seconds after arrival that hand first felt the side guide / touched its " +
                          "artifact. guide_to_choice_s / touch_to_choice_s = from that hand's latest guide start / touch to the " +
                          "correct choice. repeat_after_notyet = blocked press within 3 s of the 'not yet' taps (taps not understood?).");
            sb.AppendLine("# head_turn_deg = total head rotation in the room; look_aways = times the head turned more than " +
                          $"{lookAwayAngle:F0} deg from path-forward; side_sounds = story sounds from left/right, turned_toward/away = " +
                          $"head turned >= {turnThreshold:F0} deg toward / away from it within {turnWindow:F1} s.");
            File.WriteAllText(summaryPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SessionLogger] Summary failed: " + e.Message);
        }
    }

    static double Diff(double from, double to) => from >= 0 && to >= 0 ? to - from : -1;
    static string Span(double from, double to) { double d = Diff(from, to); return d >= 0 ? Num(d) : ""; }
    static string Num(double v) => v >= 0 ? v.ToString("F1", Inv) : "";

    static int RoomNumber(ArtifactRoom room)
    {
        var digits = new string(room.name.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out int n) ? n : 99;
    }

    static string RoomLabel(ArtifactRoom room)
    {
        if (room == null) return "";
        int n = RoomNumber(room);
        return n == 99 ? room.name : n.ToString(Inv);
    }

    static string Csv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    static string Safe(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
}
