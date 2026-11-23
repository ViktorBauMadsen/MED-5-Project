using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

// Gameplay log for the evaluation (supervisor meeting 18 Nov 2026: button presses + time per room and in total).
// Added automatically to the Museum root at Play / app start (or add it yourself to set the participant / group).
// Every session writes two CSV files (comma separated, '.' decimals, UTF-8) to Application.persistentDataPath/Logs:
//   <date>_<time>_<session>_events.csv   one row per event, written (and flushed) as it happens: a timeline
//   <date>_<time>_<session>_summary.csv  one row per artifact room + a TOTAL row, rewritten after every solved room
//                                        and when the app pauses / quits
// Quest: /sdcard/Android/data/<package name>/files/Logs (copy with Meta Quest Developer Hub or adb pull).
// Editor / PC: MED5 > Open Log Folder.
//
// Press outcomes (column "outcome"):
//   Listen: Played | BlockedStory (story still being told) | BlockedNotArrived (room's story hasn't started yet)
//   Choose: Correct | Wrong | BlockedStory | BlockedNotArrived | BlockedWait (result / "try again" line still playing)
//   Presses no room handled: GameIntro | Tutorial | Quiz | BetweenRooms | GameFinished
// End quiz (EndQuiz): room column "Quiz", QuizAnswer rows, plus <...>_quiz.csv (one row per answered question)
// and a "# quiz score" line in the summary.
// Times: "time_s" = seconds since the session started (real time, keeps running while the headset is off;
// AppPaused / AppResumed rows show those gaps).
public class SessionLogger : MonoBehaviour
{
    public enum Group { NotSet, Sighted, BlindLowVision }
    public enum PressKind { Listen, Choose }

    [SerializeField] bool logging = true;
    [Tooltip("Optional participant ID (e.g. \"P03\"). Empty = only the automatic session number is used; " +
             "note the session number / start time in the protocol to match files to participants.")]
    [SerializeField] string participantId = "";
    [SerializeField] Group group = Group.NotSet;
    [Tooltip("Free text written into the SessionStart row (e.g. \"pilot 2\", \"seated, blindfolded\").")]
    [SerializeField] string note = "";
    [Tooltip("Also write every event to the Console.")]
    [SerializeField] bool logToConsole = false;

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

    class RoomStats
    {
        public ArtifactRoom room;
        public double arrived = -1, storyStarted = -1, storyFinished = -1, solved = -1;
        public int listens, listensReal, listensFake, listensBlocked;
        public int correct, wrong, choicesBlocked, skips;
        public bool firstChoiceMade, firstChoiceCorrect;
    }

    struct PendingPress { public PressKind kind; public Hand hand; }

    readonly Dictionary<ArtifactRoom, RoomStats> rooms = new Dictionary<ArtifactRoom, RoomStats>();
    readonly List<PendingPress> pending = new List<PendingPress>();
    readonly List<PendingPress> claimed = new List<PendingPress>();
    StreamWriter events;
    string summaryPath;
    string quizPath;
    EndQuiz quiz;
    double startTime;
    double finishedAt = -1;
    int unhandledPresses;

    MuseumControls controls;
    MuseumNarrator narrator;
    ControllerTutorial tutorial;
    AudioClip lastClip;
    double clipStarted;
    bool skippedThisClip;
    bool gameIntroSeen, tutorialSeen;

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
            Debug.Log($"[SessionLogger] Logging session {SessionName} to {basePath}_events.csv");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SessionLogger] Could not create the log files: " + e.Message);
            events = null;
        }
    }

    void Start()
    {
        controls = MuseumControls.Get();
        narrator = FindAnyObjectByType<MuseumNarrator>();
        tutorial = FindAnyObjectByType<ControllerTutorial>();
        controls.ListenPressed += OnListenPressed;
        controls.ChoosePressed += OnChoosePressed;
        if (narrator != null) narrator.Skipped += OnSkipped;
        foreach (var room in FindObjectsByType<ArtifactRoom>())
            Stats(room);

        bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
        Write(null, "SessionStart", null, null, null,
            $"participant={participantId}; group={group}; controls={controls.ArtifactControls}; " +
            $"input={(headset ? "headset " + UnityEngine.XR.XRSettings.loadedDeviceName : "desktop playtest")}; " +
            $"device={SystemInfo.deviceModel}; version={Application.version}; date={DateTime.Now:yyyy-MM-dd}; note={note}");
    }

    void OnDestroy()
    {
        if (controls != null)
        {
            controls.ListenPressed -= OnListenPressed;
            controls.ChoosePressed -= OnChoosePressed;
        }
        if (narrator != null) narrator.Skipped -= OnSkipped;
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
    }

    // ---- Called by the game ----

    // A listen / choose press that an artifact room handled.
    public static void Press(ArtifactRoom room, PressKind kind, Hand hand, string target, string outcome)
    {
        if (instance == null) return;
        instance.claimed.Add(new PendingPress { kind = kind, hand = hand });
        var s = instance.Stats(room);
        if (kind == PressKind.Listen)
        {
            if (outcome == "Played")
            {
                s.listens++;
                if (target == "Real") s.listensReal++; else s.listensFake++;
            }
            else s.listensBlocked++;
        }
        else
        {
            if (outcome == "Correct" || outcome == "Wrong")
            {
                if (outcome == "Correct") s.correct++; else s.wrong++;
                if (!s.firstChoiceMade) { s.firstChoiceMade = true; s.firstChoiceCorrect = outcome == "Correct"; }
            }
            else s.choicesBlocked++;
        }
        instance.Write(room, kind == PressKind.Listen ? "ListenPress" : "ChoosePress", hand.ToString(), target, outcome, "");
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
            if (instance.rooms.Values.All(r => r.room == null || r.room.IsSolved) && instance.finishedAt < 0)
            {
                instance.finishedAt = t;
                instance.Write(null, "GameFinished", null, null, null, $"total {t.ToString("F1", Inv)} s");
            }
            instance.WriteSummary();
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
    public static void QuizAnswer(int question, string text, Hand correctSide, Hand chosen, bool correct,
                                  float answerTime, int replaysLeft, int replaysRight)
    {
        if (instance == null) return;
        var s = instance;
        s.WriteRow("Quiz", "", "QuizAnswer", chosen.ToString(), correctSide.ToString(), correct ? "Correct" : "Wrong",
                   $"Q{question}: {text}");
        if (s.quizPath == null) return;
        try
        {
            if (!File.Exists(s.quizPath))
                File.WriteAllText(s.quizPath, "session,participant,group,question,question_text,correct_side,chosen_side," +
                                              "correct,answer_time_s,replays_left,replays_right\n", new UTF8Encoding(false));
            File.AppendAllText(s.quizPath, string.Join(",", new[]
            {
                s.SessionName, s.participantId, s.group.ToString(), question.ToString(Inv), text, correctSide.ToString(),
                chosen.ToString(), correct ? "1" : "0", answerTime.ToString("F1", Inv), replaysLeft.ToString(Inv),
                replaysRight.ToString(Inv),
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

    // ---- Raw input + narration tracking ----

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

    void OnSkipped()
    {
        skippedThisClip = true;
        var room = ActiveRoom();
        if (room != null) Stats(room).skips++;
    }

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
                          "listens,listens_real,listens_fake,listens_blocked,wrong_choices,choices_blocked,first_choice_correct,skips");
            var ordered = rooms.Values.Where(r => r.room != null).OrderBy(r => RoomNumber(r.room)).ToList();
            foreach (var r in ordered)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    SessionName, participantId, group.ToString(), RoomLabel(r.room), r.room.ArtifactName,
                    Num(r.arrived),
                    Span(r.storyStarted, r.storyFinished),  // how long the story took (incl. skips)
                    Span(r.storyFinished, r.solved),        // ACTIVE time: choosing possible -> correct answer
                    Span(r.arrived, r.solved),              // whole room: arrival -> correct answer
                    r.listens.ToString(Inv), r.listensReal.ToString(Inv), r.listensFake.ToString(Inv),
                    r.listensBlocked.ToString(Inv), r.wrong.ToString(Inv), r.choicesBlocked.ToString(Inv),
                    r.firstChoiceMade ? (r.firstChoiceCorrect ? "yes" : "no") : "",
                    r.skips.ToString(Inv),
                }.Select(Csv)));
            }
            double end = finishedAt >= 0 ? finishedAt : Elapsed();
            var first = ordered.Where(r => r.arrived >= 0).Select(r => r.arrived).DefaultIfEmpty(-1).Min();
            sb.AppendLine(string.Join(",", new[]
            {
                SessionName, participantId, group.ToString(), "TOTAL", finishedAt >= 0 ? "finished" : "not finished",
                Num(first),
                Num(ordered.Sum(r => Math.Max(0, Diff(r.storyStarted, r.storyFinished)))),
                Num(ordered.Sum(r => Math.Max(0, Diff(r.storyFinished, r.solved)))),
                Num(end), // whole session: start of the app -> last room solved (or now)
                ordered.Sum(r => r.listens).ToString(Inv), ordered.Sum(r => r.listensReal).ToString(Inv),
                ordered.Sum(r => r.listensFake).ToString(Inv),
                (ordered.Sum(r => r.listensBlocked)).ToString(Inv), ordered.Sum(r => r.wrong).ToString(Inv),
                ordered.Sum(r => r.choicesBlocked).ToString(Inv),
                ordered.Count(r => r.firstChoiceMade && r.firstChoiceCorrect).ToString(Inv) + "/" + ordered.Count(r => r.firstChoiceMade).ToString(Inv),
                ordered.Sum(r => r.skips).ToString(Inv),
            }.Select(Csv)));
            sb.AppendLine($"# presses outside a room (intro / tutorial / between rooms): {unhandledPresses}");
            if (quiz == null) quiz = FindAnyObjectByType<EndQuiz>();
            if (quiz != null && (quiz.IsRunning || quiz.IsFinished))
                sb.AppendLine($"# quiz score: {quiz.Score}/{quiz.QuestionCount}{(quiz.IsFinished ? "" : " (not finished)")} (details: _quiz.csv)");
            sb.AppendLine("# room_total_s = arrival -> correct answer; story_s = story start -> choosing possible; " +
                          "choice_time_s = choosing possible -> correct answer (active time). TOTAL room_total_s = whole session.");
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
