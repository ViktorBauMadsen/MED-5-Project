using System;
using System.Collections;
using UnityEngine;

// End quiz: after the last room is solved (and the player has been moved to the final room), five short TRUE / FALSE
// questions about the artifacts, to see whether players learned something while playing.
// Each artifact has a question ("Sidste spørgsmål slutning") and a statement recorded in a true and a false version
// ("... rigtig / forkert"). The narrator plays the question, then ONE version (`isTrue`, or random with `randomizeVersions`).
// The player says whether it's true or false with the top-back buttons (trigger): `trueHand` (default RIGHT) = "Sandt",
// the other hand = "Falsk". Side button (grip, either hand) = hear it again.
// Answers are accepted only after the answer has been read (earlier presses = two soft "not yet" taps, like during a story).
// A choice gives a tick + buzz in that hand ("registered"); by default no correct / wrong feedback, so the quiz
// measures what was learned in the game, not in the quiz (`revealAnswer`).
//
// Audio: record the clips (script: Docs/Quiz manuskript.md) into Assets/Audio/Narration/Quiz and run
// MED5 > Set Up End Quiz. A missing question clip = a soft bell instead, then `readAloudTime` seconds for the
// facilitator to read the question + answer aloud (the text is in the inspector, the Console and the desktop help box).
// Results go to the SessionLogger (events + a _quiz.csv per session).
public class EndQuiz : MonoBehaviour
{
    // One artifact's question, recorded in two versions (true / false); the player hears one of them.
    [Serializable]
    public class Statement
    {
        [Tooltip("Folder in Assets/Audio/Narration/Final Quiz (MED5 > Set Up End Quiz finds the clips there).")]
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
    [Tooltip("Story ending + explains the buttons (true / false). Text in Docs/Quiz manuskript.md. Optional.")]
    [SerializeField] AudioClip introClip;
    [Tooltip("\"Dine svar er givet videre til museets eksperter... tag headsettet af\". Optional.")]
    [SerializeField] AudioClip outroClip;
    [Tooltip("The top button of this controller = \"Sandt\" (true); the other controller's top button = \"Falsk\".")]
    [SerializeField] Hand trueHand = Hand.Right;
    [Tooltip("Pick the true / false version of each question at random every session (logged). Off = the fixed " +
             "Is True setting of each question.")]
    [SerializeField] bool randomizeVersions = false;
    [SerializeField] Statement[] artifactQuestions =
    {
        // Mix of true and false (T, F, T, F, T): always answering the same scores 2 or 3 of 5.
        new Statement("Uroksen", "Hvordan døde uroksen fra Vig?",
            "Den blev ramt af jægernes pile, flygtede og druknede i en sø.",
            "Den blev gammel og døde på en parkeringsplads.", true),
        new Statement("Hvalfanger", "Hvad var hvalfangerdragten lavet til?",
            "At holde fangeren tør og flydende under hvalfangst på havet.",
            "Det var en regnfrakke.", false),
        new Statement("Egtvedpigen", "Hvad blev Egtvedpigen begravet i?",
            "En kiste lavet af en udhulet egestamme.",
            "En pyramide af sten.", true),
        new Statement("Guldhornene", "Hvad skete der med de ægte guldhorn?",
            "De blev stjålet og smeltet om.",
            "De blev solgt på DBA.", false),
        new Statement("Struensee", "Hvad blev Struensee-øksen brugt til?",
            "At halshugge Struensee.",
            "Den blev brugt som en selfiestang.", true),
    };

    [Header("Timing")]
    [Tooltip("Seconds of quiet after arriving in the final room before the quiz starts.")]
    [SerializeField, Min(0f)] float startDelay = 2f;
    [Tooltip("Seconds between an answer and the next question.")]
    [SerializeField, Min(0f)] float pauseBetweenQuestions = 1.5f;
    [Tooltip("Pause between the question and the answer.")]
    [SerializeField, Min(0f)] float gapBetweenParts = 0.4f;
    [Tooltip("No question clip recorded: seconds for the facilitator to read the question + answer aloud before answers are accepted.")]
    [SerializeField, Min(0f)] float readAloudTime = 6f;

    [Header("Feedback")]
    [Tooltip("Off (default): a choice only gives a neutral tick + buzz. On: correct chime / soft wrong tone.")]
    [SerializeField] bool revealAnswer = false;
    [Tooltip("Narrator says this after a CORRECT answer (Narration/Det var korrekt), even with Reveal Answer off. " +
             "Set by MED5 > Set Up End Quiz. Empty = nothing.")]
    [SerializeField] AudioClip correctAnswerClip;
    [Tooltip("Narrator says this after a WRONG answer (Narration/Incorrect, \"Hov, det er vidst ikke helt rigtigt\"), " +
             "like in the rooms. Set by MED5 > Set Up End Quiz. Empty = nothing.")]
    [SerializeField] AudioClip wrongAnswerClip;

    public bool IsRunning { get; private set; }
    public bool IsFinished { get; private set; }
    // For the desktop help box: the current question and answer (empty when no question is open).
    public string CurrentText { get; private set; } = "";
    public int Score { get; private set; }
    public int QuestionCount => artifactQuestions.Length;
    public Hand TrueHand => trueHand;

    MuseumControls controls;
    MuseumNarrator narrator;
    GuidedNavigation navigation;
    int current = -1;
    bool accepting;
    Hand? answer;
    float askedAt;
    int replays;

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
        navigation = FindAnyObjectByType<GuidedNavigation>();
        controls.ListenPressed += OnListen;
        controls.ChoosePressed += OnChoose;
        foreach (var s in artifactQuestions)
        {
            if (randomizeVersions) s.isTrue = UnityEngine.Random.value < 0.5f; // runtime copy only, not saved
            AudioLevel.Leveled(s.VersionClip);
            AudioLevel.Leveled(s.endingClip);
        }
        AudioLevel.Leveled(correctAnswerClip);
        AudioLevel.Leveled(wrongAnswerClip);
        if (runQuiz && artifactQuestions.Length > 0)
            StartCoroutine(Run());
    }

    void OnDestroy()
    {
        if (controls != null)
        {
            controls.ListenPressed -= OnListen;
            controls.ChoosePressed -= OnChoose;
        }
    }

    static string Word(bool isTrue) => isTrue ? "Sandt" : "Falsk";
    Hand FalseHand => trueHand == Hand.Left ? Hand.Right : Hand.Left;

    IEnumerator Run()
    {
        // Wait for the whole game: every room solved, the automatic teleport to the final room, quiet narrator.
        ArtifactRoom[] rooms;
        do
        {
            yield return null;
            rooms = FindObjectsByType<ArtifactRoom>();
        } while (rooms.Length == 0 || Array.Exists(rooms, r => !r.IsSolved));

        float timeout = Time.time + 15f;
        while (Time.time < timeout && ((narrator != null && narrator.IsSpeaking)
               || (navigation != null && navigation.AutoTeleport && navigation.CurrentStop < navigation.StopCount - 1)))
            yield return null;
        while (narrator != null && narrator.IsSpeaking)
            yield return null;
        yield return new WaitForSeconds(startDelay);

        IsRunning = true;
        SessionLogger.Info("QuizStarted", $"{artifactQuestions.Length} true/false questions; true = {trueHand} top button; " +
                                          $"versions = {string.Join(" ", Array.ConvertAll(artifactQuestions, q => Word(q.isTrue)))}" +
                                          $"{(randomizeVersions ? " (random)" : "")}; reveal answer = {revealAnswer}; " +
                                          $"correct voice = {(correctAnswerClip != null ? correctAnswerClip.name : "none")}; " +
                                          $"wrong voice = {(wrongAnswerClip != null ? wrongAnswerClip.name : "none")}");
        if (narrator != null && introClip != null)
        {
            narrator.PlaySequence(introClip);
            yield return WaitForNarrator();
        }

        for (current = 0; current < artifactQuestions.Length; current++)
        {
            var s = artifactQuestions[current];
            CurrentText = $"Spørgsmål {current + 1}/{artifactQuestions.Length}: {s.question}\n" +
                          $"SVAR: {s.answer}   (facit: {Word(s.isTrue)})";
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
            SessionLogger.Info("QuizQuestionOpen", $"Q{current + 1}");
            while (answer == null)
                yield return null;
            accepting = false;
            if (narrator != null && narrator.IsSpeaking) narrator.Stop(); // answered during a replay

            var chosen = answer.Value;
            bool answeredTrue = chosen == trueHand;
            bool correct = answeredTrue == s.isTrue;
            if (correct) Score++;
            SessionLogger.QuizAnswer(current + 1, s.question, s.answer, s.isTrue, answeredTrue, chosen, correct,
                                     Time.time - askedAt, replays);

            AudioSource.PlayClipAtPoint(PlaceholderAudio.Press, SidePosition(chosen), 0.8f);
            if (controls != null) controls.Haptic(chosen, controls.PressHaptic);
            if (revealAnswer)
            {
                yield return new WaitForSeconds(0.2f);
                AudioSource.PlayClipAtPoint(correct ? PlaceholderAudio.Correct : PlaceholderAudio.Wrong, SidePosition(chosen), 0.6f);
                if (controls != null) controls.Haptic(chosen, correct ? controls.CorrectHaptic : controls.WrongHaptic);
            }
            var resultClip = correct ? correctAnswerClip : wrongAnswerClip;
            if (resultClip != null && narrator != null)
            {
                yield return new WaitForSeconds(0.3f); // after the click
                narrator.PlaySequence(resultClip);
                yield return WaitForNarrator();
            }
            CurrentText = "";
            yield return new WaitForSeconds(pauseBetweenQuestions);
        }

        current = -1;
        IsRunning = false;
        IsFinished = true;
        SessionLogger.Info("QuizFinished", $"score {Score}/{artifactQuestions.Length}");
        Debug.Log($"[EndQuiz] Finished: {Score}/{artifactQuestions.Length} correct.");
        if (narrator != null && outroClip != null)
            narrator.PlaySequence(outroClip);

        IEnumerator WaitForNarrator()
        {
            yield return null; // the narrator starts on the next frame
            while (narrator != null && narrator.IsSpeaking)
                yield return null;
        }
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

    // Side button (either hand): hear the question + answer again (once it has been read).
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
            if (s.endingClip != null) narrator.PlaySequence(s.endingClip, s.VersionClip);
            else narrator.PlaySequence(s.VersionClip);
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
        answer = hand; // logged as QuizAnswer by Run()
        bool answeredTrue = hand == trueHand;
        SessionLogger.QuizPress(SessionLogger.PressKind.Choose, hand, current + 1,
            (answeredTrue == artifactQuestions[current].isTrue ? "Correct" : "Wrong") + "/" + Word(answeredTrue));
    }
}
