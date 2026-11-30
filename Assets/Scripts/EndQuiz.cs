using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// The quiz: ONE true / false question per artifact, to see whether players learned something while playing
// (supervisor feedback 25 Nov; there is no separate final quiz any more). Right after a room is solved (after
// "Det var korrekt") the player gets that artifact's question; the automatic teleport waits for it. After the LAST
// artifact's question the game ends where the player is: the outro ("Tak fordi du hjalp Nationalmuseet...") and the
// score ("Du fik 3000 point...").
// Each artifact has a question ("Sidste spørgsmål slutning") and a statement recorded in a true and a false version
// ("... rigtig / forkert"). Per question: "Quiztid" (`questionIntroClip`), the buttons (`answerReminderClip`,
// "højre = rigtig, venstre = forkert", the ONLY place they are said: once per question, before it, group decision),
// the question, then ONE version (`isTrue`, or random with `randomizeVersions`).
// The player answers with the top-back buttons (trigger): `trueHand` (default RIGHT) = "Sandt", the other = "Falsk".
// Side button (grip, either hand) = hear it again. Answers are accepted once the statement has been read (earlier
// presses = two soft "not yet" taps, like during a story); a replay (question + statement) can be interrupted by answering.
// Points: `pointsPerCorrect` (1000) per correct answer; `scoreClips[n]` = "Du fik n x 1000 point", said after the outro.
//
// Audio: record the clips (script: Docs/Lydfiler feedback 25 nov.md + Docs/Quiz manuskript.md) into
// Assets/Audio/Narration/Quiz and run MED5 > Set Up End Quiz. A missing question clip = a soft bell instead, then
// `readAloudTime` seconds for the facilitator to read the question + answer aloud (the text is in the inspector, the
// Console and the desktop help box). Results go to the SessionLogger (events + a _quiz.csv per session).
public class EndQuiz : MonoBehaviour
{
    // One artifact's question, recorded in two versions (true / false); the player hears one of them.
    [Serializable]
    public class Statement
    {
        [Tooltip("Folder in Assets/Audio/Narration/Quiz (MED5 > Set Up End Quiz finds the clips there). Also " +
                 "matches the room: the ArtifactRoom whose artifact name contains this word asks this question.")]
        public string artifact;
        [TextArea(1, 3)] public string question;
        [Tooltip("What the TRUE version says (for the log + the facilitator; the recording is what counts).")]
        [TextArea(1, 2)] public string trueText;
        [Tooltip("What the FALSE version says.")]
        [TextArea(1, 2)] public string falseText;
        [Tooltip("Which version the player hears: on = the true one (correct answer = Sandt), off = the false one.")]
        public bool isTrue;
        [Tooltip("\"Sidste spørgsmål rigtig\": the true version.")]
        public AudioClip trueClip;
        [Tooltip("\"Sidste spørgsmål forkert\": the false version.")]
        public AudioClip falseClip;
        [Tooltip("\"Sidste spørgsmål slutning\": the question, played BEFORE the true / false statement. Optional.")]
        public AudioClip endingClip;

        public string answer => isTrue ? trueText : falseText;
        public AudioClip VersionClip => isTrue ? trueClip : falseClip;

        public Statement(string artifact, string question, string trueText, string falseText, bool isTrue)
        {
            this.artifact = artifact; this.question = question; this.trueText = trueText; this.falseText = falseText;
            this.isTrue = isTrue;
        }
    }

    [SerializeField] bool runQuiz = true;
    [Tooltip("Before EVERY question (\"Quiztid\": quiz time, a question + a statement, points). " +
             "No buttons here: Answer Reminder Clip says them, in the first Controls Reminder Questions questions only. Optional.")]
    [SerializeField] AudioClip questionIntroClip;
    [Tooltip("\"Husk knapperne\": right after Quiztid, BEFORE the first Controls Reminder Questions questions, e.g. \"Tryk på den øverste knap på højre " +
             "controller hvis påstanden er rigtig, og på venstre hvis den er forkert\". Optional.")]
    [SerializeField] AudioClip answerReminderClip;
    [Tooltip("The Answer Reminder (the buttons) is only played before the first N questions; after that the player " +
             "knows them (like the rooms, which explain the controls in the first two only). 0 = every question.")]
    [SerializeField, Min(0)] int controlsReminderQuestions = 2;
    [Tooltip("\"Outro\": the end of the game, after the last artifact's question (\"Tak fordi du hjalp Nationalmuseet " +
             "...\"). The score clip follows it. Optional.")]
    [SerializeField] AudioClip outroClip;
    [Tooltip("The top button of this controller = \"Sandt\" (true); the other controller's top button = \"Falsk\".")]
    [SerializeField] Hand trueHand = Hand.Right;
    [Tooltip("Pick the true / false version of each question at random every session (logged). Off = the fixed " +
             "Is True setting of each question.")]
    [SerializeField] bool randomizeVersions = false;
    [SerializeField] Statement[] artifactQuestions = DefaultStatements();

    // The texts in Docs/Quiz manuskript.md (= what was recorded). MED5 > Set Up End Quiz copies question / true text /
    // false text from here into the scene's saved questions (matched by Artifact), so edit them here.
    public static Statement[] DefaultStatements() => new[]
    {
        // Mix of true and false (T, F, T, F, T): always answering the same scores 2 or 3 of 5.
        // Realistic false versions (supervisor 25 Nov: "solgt på DBA" was too obviously wrong).
        new Statement("Uroksen", "Hvordan døde uroksen fra Vig?",
            "Den blev ramt af jægernes pile, flygtede og druknede i en sø.",
            "Den blev ramt af jægernes pile og døde på stedet.", true),
        new Statement("Hvalfanger", "Hvad blev hvalfangerdragten brugt til?",
            "At holde fangeren tør og flydende under hvalfangst på havet.",
            "Den blev kun brugt til fest, når fangerne kom hjem med en hval.", false),
        new Statement("Egtvedpigen", "Hvad blev Egtvedpigen begravet i?",
            "En kiste lavet af en udhulet egestamme.",
            "En kiste lavet af en udhulet birkestamme.", true),
        new Statement("Guldhornene", "Hvad skete der med de ægte guldhorn?",
            "De blev stjålet og smeltet om.",
            "De gik tabt, da Christiansborg brændte.", false),
        new Statement("Struensee", "Hvad blev Struensee-øksen brugt til?",
            "At halshugge Struensee.",
            "Den blev båret af kongens livgarde ved parader.", true),
    };

    [Header("Timing")]
    [Tooltip("Seconds of quiet after the last question's feedback before the outro.")]
    [SerializeField, Min(0f)] float pauseBeforeOutro = 1f;
    [Tooltip("Seconds of quiet after the room's \"Det var korrekt\" before its question.")]
    [SerializeField, Min(0f)] float pauseBeforeRoomQuestion = 1f;
    [Tooltip("Seconds after an answer (and its feedback) before the next question / the teleport.")]
    [SerializeField, Min(0f)] float pauseBetweenQuestions = 1.5f;
    [Tooltip("Pause between the question and the answer (and between the answer and the button reminder).")]
    [SerializeField, Min(0f)] float gapBetweenParts = 0.4f;
    [Tooltip("No question clip recorded: seconds for the facilitator to read the question + answer aloud before answers are accepted.")]
    [SerializeField, Min(0f)] float readAloudTime = 6f;

    [Header("Feedback")]
    [Tooltip("Off (default): a choice only gives a neutral tick + buzz. On: correct chime / soft wrong tone.")]
    [SerializeField] bool revealAnswer = false;
    [Tooltip("Narrator says this after a CORRECT answer (Narration/Game/Det var korrekt), even with Reveal Answer off. " +
             "Set by MED5 > Set Up End Quiz. Empty = nothing.")]
    [SerializeField] AudioClip correctAnswerClip;
    [Tooltip("Narrator says this after a WRONG answer (Narration/Game/Incorrect, \"Hov, det er vidst ikke helt rigtigt\"), " +
             "like in the rooms. Set by MED5 > Set Up End Quiz. Empty = nothing.")]
    [SerializeField] AudioClip wrongAnswerClip;

    [Header("Points")]
    [SerializeField, Min(0)] int pointsPerCorrect = 1000;
    [Tooltip("After a correct answer, after Correct Answer Clip: e.g. \"Du får 1000 point!\" (\"Plus point\"). Optional.")]
    [SerializeField] AudioClip pointsGainedClip;
    [Tooltip("Said at the end, after the outro. Element n = n correct answers (\"Point 0\", \"Point 1000\" ... " +
             "\"Point 5000\"). Missing = the Console / desktop help box shows the score for the facilitator.")]
    [SerializeField] AudioClip[] scoreClips = new AudioClip[6];

    public bool IsRunning { get; private set; }   // a question is open (being asked or waiting for the answer)
    public bool IsFinished { get; private set; }
    // For the desktop help box: the current question and answer (empty when no question is open).
    public string CurrentText { get; private set; } = "";
    public int Score { get; private set; }
    public int Points => Score * pointsPerCorrect;
    public int QuestionCount => artifactQuestions.Length;
    public int Asked => asked;
    public Hand TrueHand => trueHand;
    // A solved room's question is still to come / being asked; the automatic teleport waits for it.
    public bool HoldsTeleport => runQuiz && (roomQueue.Count > 0 || roomBusy);

    MuseumControls controls;
    MuseumNarrator narrator;
    int current = -1;
    bool accepting;
    Hand? answer;
    float askedAt;
    int replays;
    int asked;
    bool setupLogged;
    readonly Queue<ArtifactRoom> roomQueue = new Queue<ArtifactRoom>();
    bool roomBusy;
    readonly HashSet<ArtifactRoom> handledRooms = new HashSet<ArtifactRoom>();
    readonly List<(ArtifactRoom room, UnityAction action)> solvedListeners = new List<(ArtifactRoom, UnityAction)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        if (FindAnyObjectByType<EndQuiz>(FindObjectsInactive.Include) != null) return;
        var narrator = FindAnyObjectByType<MuseumNarrator>();
        if (narrator == null) return; // not the museum scene
        narrator.gameObject.AddComponent<EndQuiz>();
    }

    void Start()
    {
        controls = MuseumControls.Get();
        narrator = FindAnyObjectByType<MuseumNarrator>();
        controls.ListenPressed += OnListen;
        controls.ChoosePressed += OnChoose;
        foreach (var s in artifactQuestions)
        {
            if (randomizeVersions) s.isTrue = UnityEngine.Random.value < 0.5f; // runtime copy only, not saved
            AudioLevel.Leveled(s.VersionClip);
            AudioLevel.Leveled(s.endingClip);
        }
        foreach (var clip in new[] { correctAnswerClip, wrongAnswerClip, answerReminderClip, questionIntroClip,
                                     pointsGainedClip, outroClip })
            AudioLevel.Leveled(clip);
        if (scoreClips != null)
            foreach (var clip in scoreClips) AudioLevel.Leveled(clip);

        if (!runQuiz || artifactQuestions.Length == 0)
            return;
        foreach (var room in FindObjectsByType<ArtifactRoom>())
        {
            var r = room;
            UnityAction action = () => OnRoomSolved(r);
            room.onSolved.AddListener(action);
            solvedListeners.Add((room, action));
        }
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        if (controls != null)
        {
            controls.ListenPressed -= OnListen;
            controls.ChoosePressed -= OnChoose;
        }
        foreach (var (room, action) in solvedListeners)
            if (room != null) room.onSolved.RemoveListener(action);
    }

    static string Word(bool isTrue) => isTrue ? "Sandt" : "Falsk";

    // The question for a room: the statement whose `artifact` word is in the room's artifact name
    // ("Uroksen" -> "Uroksen fra Vig", "Struensee" -> "Struensee øksen").
    int QuestionIndexFor(ArtifactRoom room)
    {
        string name = (string.IsNullOrEmpty(room.ArtifactName) ? room.name : room.ArtifactName).ToLowerInvariant();
        for (int i = 0; i < artifactQuestions.Length; i++)
        {
            var key = artifactQuestions[i].artifact;
            if (!string.IsNullOrWhiteSpace(key) && name.Contains(key.Trim().ToLowerInvariant()))
                return i;
        }
        return -1;
    }

    void OnRoomSolved(ArtifactRoom room)
    {
        if (!runQuiz) return;
        if (QuestionIndexFor(room) < 0)
        {
            Debug.LogWarning($"[EndQuiz] No question for {room.name} ('{room.ArtifactName}'): no statement's Artifact word matches.", room);
            return;
        }
        roomQueue.Enqueue(room); // HoldsTeleport is true from now on
    }

    IEnumerator Run()
    {
        yield return null;
        // One question per solved room, as they come.
        while (true)
        {
            if (roomQueue.Count > 0)
            {
                roomBusy = true;
                var room = roomQueue.Dequeue();
                handledRooms.Add(room);
                if (narrator != null) narrator.HoldRoomIntros = true; // the next room's story waits too
                yield return WaitForRoomFeedback();
                LogSetup();
                int index = QuestionIndexFor(room);
                // "Quiztid", then the buttons, BEFORE the question (group decision): the player is ready when it comes.
                // The buttons only in the first `controlsReminderQuestions` questions (handledRooms counts this one).
                var reminder = controlsReminderQuestions <= 0 || handledRooms.Count <= controlsReminderQuestions
                    ? answerReminderClip : null;
                if ((questionIntroClip != null || reminder != null) && narrator != null)
                {
                    narrator.PlaySequence(questionIntroClip, reminder); // null clips are skipped
                    yield return WaitForNarrator();
                    yield return new WaitForSeconds(gapBetweenParts);
                }
                yield return Ask(index);
                if (narrator != null) narrator.HoldRoomIntros = false;
                if (AllRoomQuestionsAsked())
                    break; // the last one: the game ends here (roomBusy stays on, so no teleport sneaks in)
                roomBusy = false;
                continue;
            }
            if (AllRoomQuestionsAsked()) break;
            yield return null;
        }

        // The end, where the player is: outro + score.
        while (narrator != null && narrator.IsSpeaking)
            yield return null;
        yield return new WaitForSeconds(pauseBeforeOutro);
        Finish(); // roomBusy stays on: the game is over, nothing teleports the player any more
    }

    // The room's own feedback first: the chime, then "Det var korrekt" (starts after the chime).
    IEnumerator WaitForRoomFeedback()
    {
        float until = Time.time + 2.5f;
        while (Time.time < until && (narrator == null || !narrator.IsSpeaking))
            yield return null;
        while (narrator != null && narrator.IsSpeaking)
            yield return null;
        yield return new WaitForSeconds(pauseBeforeRoomQuestion);
    }

    // Every room solved AND its question asked. (A room is IsSolved ~0.2 s before onSolved fires, so "all solved"
    // alone would end the quiz before the last room's question.)
    bool AllRoomQuestionsAsked()
    {
        var rooms = FindObjectsByType<ArtifactRoom>();
        if (rooms.Length == 0) return false;
        foreach (var r in rooms)
            if (!r.IsSolved || (QuestionIndexFor(r) >= 0 && !handledRooms.Contains(r)))
                return false;
        return true;
    }

    void LogSetup()
    {
        if (setupLogged) return;
        setupLogged = true;
        SessionLogger.Info("QuizStarted", $"{artifactQuestions.Length} true/false questions, one after each room; true = {trueHand} top button; " +
                                          $"versions = {string.Join(" ", Array.ConvertAll(artifactQuestions, q => Word(q.isTrue)))}" +
                                          $"{(randomizeVersions ? " (random)" : "")}; reveal answer = {revealAnswer}; " +
                                          $"reminder = {(answerReminderClip != null ? answerReminderClip.name : "none")}; " +
                                          $"{pointsPerCorrect} points per correct answer; " +
                                          $"correct voice = {(correctAnswerClip != null ? correctAnswerClip.name : "none")}; " +
                                          $"wrong voice = {(wrongAnswerClip != null ? wrongAnswerClip.name : "none")}");
    }

    // One question: question -> statement -> (answers accepted) button reminder -> answer -> feedback.
    IEnumerator Ask(int index)
    {
        var s = artifactQuestions[index];
        current = index;
        IsRunning = true;
        asked++;
        CurrentText = $"Spørgsmål {index + 1}/{artifactQuestions.Length}: {s.question}\n" +
                      $"SVAR: {s.answer}   (facit: {Word(s.isTrue)})   point: {Points}";
        Debug.Log("[EndQuiz] " + CurrentText.Replace("\n", "   "));
        answer = null;
        accepting = false;
        replays = 0;

        if (s.VersionClip != null && narrator != null)
        {
            // The question ("... slutning") first, then the statement (true or false version).
            if (s.endingClip != null)
            {
                narrator.PlaySequence(s.endingClip);
                yield return WaitForNarrator();
                yield return new WaitForSeconds(gapBetweenParts);
            }
            narrator.PlaySequence(s.VersionClip);
            yield return WaitForNarrator();
        }
        else
        {
            // Not recorded yet: a soft bell, then the facilitator reads the question + answer aloud.
            AudioSource.PlayClipAtPoint(PlaceholderAudio.Arrive, Head().position, 0.4f);
            yield return new WaitForSeconds(readAloudTime);
        }

        accepting = true;
        askedAt = Time.time;
        SessionLogger.Info("QuizQuestionOpen", $"Q{index + 1}");
        while (answer == null)
            yield return null;
        accepting = false;
        if (narrator != null && narrator.IsSpeaking) narrator.Stop(); // answered during the reminder / a replay

        var chosen = answer.Value;
        bool answeredTrue = chosen == trueHand;
        bool correct = answeredTrue == s.isTrue;
        if (correct) Score++;
        SessionLogger.QuizAnswer(index + 1, s.question, s.answer, s.isTrue, answeredTrue, chosen, correct,
                                 Time.time - askedAt, replays);

        AudioSource.PlayClipAtPoint(PlaceholderAudio.Press, SidePosition(chosen), 0.8f);
        if (controls != null) controls.Haptic(chosen, controls.PressHaptic);
        if (revealAnswer)
        {
            yield return new WaitForSeconds(0.2f);
            AudioSource.PlayClipAtPoint(correct ? PlaceholderAudio.Correct : PlaceholderAudio.Wrong, SidePosition(chosen), 0.6f);
            if (controls != null) controls.Haptic(chosen, correct ? controls.CorrectHaptic : controls.WrongHaptic);
        }
        var lines = new List<AudioClip>();
        if (correct ? correctAnswerClip != null : wrongAnswerClip != null) lines.Add(correct ? correctAnswerClip : wrongAnswerClip);
        if (correct && pointsGainedClip != null) lines.Add(pointsGainedClip);
        if (lines.Count > 0 && narrator != null)
        {
            yield return new WaitForSeconds(0.3f); // after the click
            narrator.PlaySequence(lines.ToArray());
            yield return WaitForNarrator();
        }
        CurrentText = "";
        yield return new WaitForSeconds(pauseBetweenQuestions);
        current = -1;
        IsRunning = false;
    }

    void Finish()
    {
        IsFinished = true;
        SessionLogger.Info("QuizFinished", $"score {Score}/{artifactQuestions.Length}; {Points} points");
        Debug.Log($"[EndQuiz] Finished: {Score}/{artifactQuestions.Length} correct = {Points} point.");
        var scoreClip = scoreClips != null && Score < scoreClips.Length ? scoreClips[Score] : null;
        if (scoreClip == null)
        {
            CurrentText = $"SLUT: {Points} point ({Score}/{artifactQuestions.Length} rigtige). " +
                          "Optagelsen mangler: sig pointene højt.";
            Debug.Log($"[EndQuiz] No score clip for {Score} correct (\"Point {Points}\"): the facilitator says the score.");
        }
        if (narrator != null && (scoreClip != null || outroClip != null))
            narrator.PlaySequence(outroClip, scoreClip); // "Tak fordi du hjalp..." then "Du fik ... point"
    }

    IEnumerator WaitForNarrator()
    {
        yield return null; // the narrator starts on the next frame
        while (narrator != null && narrator.IsSpeaking)
            yield return null;
    }

    Transform Head() => Camera.main != null ? Camera.main.transform : transform;

    // The click after an answer comes from that hand's side.
    Vector3 SidePosition(Hand side)
    {
        var head = Head();
        var right = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
        if (right.sqrMagnitude < 0.01f) right = transform.right;
        return head.position + right * (side == Hand.Left ? -0.5f : 0.5f);
    }

    // Side button (either hand): hear the question + answer (+ the button reminder) again, once it has been read.
    void OnListen(Hand hand)
    {
        if (!IsRunning || current < 0) return;
        if (!accepting)
        {
            controls.Haptic(hand, controls.NotYetHaptic);
            SessionLogger.QuizPress(SessionLogger.PressKind.Listen, hand, current + 1, "BlockedNotYet");
            return;
        }
        var s = artifactQuestions[current];
        bool played = narrator != null && s.VersionClip != null;
        if (played)
        {
            replays++;
            narrator.PlaySequence(s.endingClip, s.VersionClip); // null clips are skipped
        }
        controls.Haptic(hand, controls.ListenHaptic);
        SessionLogger.QuizPress(SessionLogger.PressKind.Listen, hand, current + 1, played ? "Played" : "NoClip");
    }

    // Top-back button: trueHand = "Sandt", the other hand = "Falsk".
    void OnChoose(Hand hand)
    {
        if (!IsRunning || current < 0) return;
        if (!accepting || answer != null)
        {
            controls.Haptic(hand, controls.NotYetHaptic);
            SessionLogger.QuizPress(SessionLogger.PressKind.Choose, hand, current + 1, "BlockedNotYet");
            return;
        }
        answer = hand; // logged as QuizAnswer by Ask()
        bool answeredTrue = hand == trueHand;
        SessionLogger.QuizPress(SessionLogger.PressKind.Choose, hand, current + 1,
            (answeredTrue == artifactQuestions[current].isTrue ? "Correct" : "Wrong") + "/" + Word(answeredTrue));
    }
}
