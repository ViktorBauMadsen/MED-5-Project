using System;
using System.Collections;
using UnityEngine;

// End quiz: after the last room is solved (and the player has been moved to the final room), five short two-choice
// questions about the artifacts, to see whether players learned something while playing. Same buttons as the rooms:
//   side button (grip) = hear that side's answer again, top-back button (trigger) = choose it (left / right).
// Per question: the narrator reads the question, then the LEFT answer plays from the left, the RIGHT answer from the
// right. Answers are accepted only after that (earlier presses = two soft "not yet" taps, like during a story).
// A choice gives a tick + buzz in that hand ("registered"); by default no correct / wrong feedback, so the quiz
// measures what was learned in the game, not in the quiz (`revealAnswer`).
//
// Audio: record the clips (script: Docs/Quiz manuskript.md) into Assets/Audio/Narration/Quiz and run
// MED5 > Set Up End Quiz. A missing question clip = a soft bell instead, then `readAloudTime` seconds for the
// facilitator to read the question + answers aloud (the text is in the inspector, the Console and the desktop help box).
// Results go to the SessionLogger (events + a _quiz.csv per session).
public class EndQuiz : MonoBehaviour
{
    [Serializable]
    public class Question
    {
        [TextArea(1, 3)] public string text;
        [TextArea(1, 2)] public string leftAnswer;
        [TextArea(1, 2)] public string rightAnswer;
        public Hand correctSide;
        [Tooltip("The question, read by the narrator.")]
        public AudioClip questionClip;
        [Tooltip("The left answer (played from the left; side button LEFT replays it).")]
        public AudioClip leftClip;
        [Tooltip("The right answer (played from the right; side button RIGHT replays it).")]
        public AudioClip rightClip;

        public Question(string text, string left, string right, Hand correct)
        {
            this.text = text; leftAnswer = left; rightAnswer = right; correctSide = correct;
        }
    }

    [SerializeField] bool runQuiz = true;
    [Tooltip("\"Til sidst fem korte spørgsmål...\" (explains the buttons). Optional.")]
    [SerializeField] AudioClip introClip;
    [Tooltip("\"Tak fordi du spillede\". Optional.")]
    [SerializeField] AudioClip outroClip;
    [SerializeField] Question[] questions =
    {
        // Correct sides alternate (L, R, R, L, R) so always pressing one side scores 2 or 3 of 5.
        // CHECK every question against what the narration actually says before testing.
        new Question("Hvordan døde uroksen fra Vig?",
            "Den blev ramt af jægernes pile, flygtede og druknede i en sø.",
            "Den blev gammel og døde i en stald.", Hand.Left),
        new Question("Hvad var hvalfangerdragten lavet til?",
            "At holde dansere varme til en fest.",
            "At holde fangeren tør og flydende under hvalfangst på havet.", Hand.Right),
        new Question("Hvad blev Egtvedpigen begravet i?",
            "En pyramide af sten.",
            "En kiste lavet af en udhulet egestamme.", Hand.Right),
        new Question("Hvad skete der med de ægte guldhorn?",
            "De blev stjålet og smeltet om.",
            "De blev sendt til et museum i Rom.", Hand.Left),
        new Question("Hvad blev Struensee-øksen brugt til?",
            "At fælde træer i kongens skov.",
            "At halshugge Struensee.", Hand.Right),
    };

    [Header("Timing")]
    [Tooltip("Seconds of quiet after arriving in the final room before the quiz starts.")]
    [SerializeField, Min(0f)] float startDelay = 2f;
    [Tooltip("Seconds between an answer and the next question.")]
    [SerializeField, Min(0f)] float pauseBetweenQuestions = 1.5f;
    [Tooltip("Pause between the question and the answers, and between the two answers.")]
    [SerializeField, Min(0f)] float gapBetweenParts = 0.4f;
    [Tooltip("No question clip recorded: seconds for the facilitator to read the question + answers aloud before answers are accepted.")]
    [SerializeField, Min(0f)] float readAloudTime = 8f;

    [Header("Feedback")]
    [Tooltip("Off (default): a choice only gives a neutral tick + buzz. On: correct chime / soft wrong tone.")]
    [SerializeField] bool revealAnswer = false;
    [Tooltip("Where the answers come from: this far (m) to the left / right of the player's head.")]
    [SerializeField, Min(0.2f)] float answerDistance = 1f;
    [SerializeField, Range(0f, 1f)] float answerVolume = 1f;

    public bool IsRunning { get; private set; }
    public bool IsFinished { get; private set; }
    // For the desktop help box: the current question and answers (empty when no question is open).
    public string CurrentText { get; private set; } = "";
    public int Score { get; private set; }
    public int QuestionCount => questions.Length;

    MuseumControls controls;
    MuseumNarrator narrator;
    GuidedNavigation navigation;
    AudioSource leftVoice, rightVoice;
    int current = -1;
    bool accepting;
    Hand? answer;
    float askedAt;
    readonly int[] replays = new int[2];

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
        leftVoice = CreateVoice("Quiz Answer Left");
        rightVoice = CreateVoice("Quiz Answer Right");
        controls.ListenPressed += OnListen;
        controls.ChoosePressed += OnChoose;
        if (narrator != null) narrator.Skipped += StopAnswers;
        foreach (var q in questions)
        {
            AudioLevel.Leveled(q.questionClip);
            AudioLevel.Leveled(q.leftClip);
            AudioLevel.Leveled(q.rightClip);
        }
        if (runQuiz && questions.Length > 0)
            StartCoroutine(Run());
    }

    void OnDestroy()
    {
        if (controls != null)
        {
            controls.ListenPressed -= OnListen;
            controls.ChoosePressed -= OnChoose;
        }
        if (narrator != null) narrator.Skipped -= StopAnswers;
    }

    AudioSource CreateVoice(string objectName)
    {
        var host = new GameObject(objectName);
        host.transform.SetParent(transform, false);
        var source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f; // heard from that side
        source.spatialize = true;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 2f;  // full volume at answerDistance
        source.maxDistance = 15f;
        source.dopplerLevel = 0f;
        return source;
    }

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
        SessionLogger.Info("QuizStarted", $"{questions.Length} questions; reveal answer = {revealAnswer}");
        if (narrator != null && introClip != null)
            yield return WaitForNarrator(narrator.PlaySequence(introClip));

        for (current = 0; current < questions.Length; current++)
        {
            var q = questions[current];
            CurrentText = $"Spørgsmål {current + 1}/{questions.Length}: {q.text}\n" +
                          $"VENSTRE: {q.leftAnswer}\nHØJRE: {q.rightAnswer}";
            Debug.Log("[EndQuiz] " + CurrentText.Replace("\n", "   "));
            answer = null;
            accepting = false;
            replays[0] = replays[1] = 0;

            bool recorded = q.questionClip != null && narrator != null;
            if (recorded)
            {
                yield return WaitForNarrator(narrator.PlaySequence(q.questionClip));
                yield return new WaitForSeconds(gapBetweenParts);
                yield return PlayAnswerAndWait(Hand.Left);
                yield return new WaitForSeconds(gapBetweenParts);
                yield return PlayAnswerAndWait(Hand.Right);
            }
            else
            {
                // Not recorded yet: a soft bell, then the facilitator reads the question + answers aloud.
                AudioSource.PlayClipAtPoint(PlaceholderAudio.Arrive, Head().position, 0.4f);
                yield return new WaitForSeconds(readAloudTime);
            }

            accepting = true;
            askedAt = Time.time;
            SessionLogger.Info("QuizQuestionOpen", $"Q{current + 1}");
            while (answer == null)
                yield return null;
            accepting = false;
            StopAnswers();

            var chosen = answer.Value;
            bool correct = chosen == q.correctSide;
            if (correct) Score++;
            SessionLogger.QuizAnswer(current + 1, q.text, q.correctSide, chosen, correct, Time.time - askedAt, replays[0], replays[1]);

            AudioSource.PlayClipAtPoint(PlaceholderAudio.Press, AnswerPosition(chosen), 0.8f);
            if (controls != null) controls.Haptic(chosen, controls.PressHaptic);
            if (revealAnswer)
            {
                yield return new WaitForSeconds(0.2f);
                AudioSource.PlayClipAtPoint(correct ? PlaceholderAudio.Correct : PlaceholderAudio.Wrong, AnswerPosition(chosen), 0.6f);
                if (controls != null) controls.Haptic(chosen, correct ? controls.CorrectHaptic : controls.WrongHaptic);
            }
            CurrentText = "";
            yield return new WaitForSeconds(pauseBetweenQuestions);
        }

        current = -1;
        IsRunning = false;
        IsFinished = true;
        SessionLogger.Info("QuizFinished", $"score {Score}/{questions.Length}");
        Debug.Log($"[EndQuiz] Finished: {Score}/{questions.Length} correct.");
        if (narrator != null && outroClip != null)
            narrator.PlaySequence(outroClip);
    }

    IEnumerator WaitForNarrator(Coroutine sequence)
    {
        yield return null;
        while (narrator != null && narrator.IsSpeaking)
            yield return null;
    }

    IEnumerator PlayAnswerAndWait(Hand side)
    {
        var source = PlayAnswer(side);
        if (source == null) yield break;
        yield return null;
        while (source.isPlaying && !accepting)
            yield return null;
    }

    AudioSource PlayAnswer(Hand side)
    {
        if (current < 0 || current >= questions.Length) return null;
        var q = questions[current];
        var clip = side == Hand.Left ? q.leftClip : q.rightClip;
        if (clip == null) return null;
        StopAnswers();
        if (narrator != null && narrator.IsSpeaking) narrator.Stop();
        var source = side == Hand.Left ? leftVoice : rightVoice;
        source.transform.position = AnswerPosition(side);
        source.clip = AudioLevel.Leveled(clip);
        source.volume = answerVolume;
        source.Play();
        return source;
    }

    void StopAnswers()
    {
        if (leftVoice != null) leftVoice.Stop();
        if (rightVoice != null) rightVoice.Stop();
    }

    Transform Head() => Camera.main != null ? Camera.main.transform : transform;

    Vector3 AnswerPosition(Hand side)
    {
        var head = Head();
        var right = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
        if (right.sqrMagnitude < 0.01f) right = transform.right;
        return head.position + right * (side == Hand.Left ? -answerDistance : answerDistance);
    }

    // Side button: hear that answer again (only once both answers have been heard).
    void OnListen(Hand hand)
    {
        if (!IsRunning || current < 0) return;
        if (!accepting)
        {
            controls.Haptic(hand, controls.NotYetHaptic);
            SessionLogger.QuizPress(SessionLogger.PressKind.Listen, hand, current + 1, "BlockedNotYet");
            return;
        }
        replays[(int)hand]++;
        bool played = PlayAnswer(hand) != null;
        controls.Haptic(hand, controls.ListenHaptic);
        SessionLogger.QuizPress(SessionLogger.PressKind.Listen, hand, current + 1, played ? "Played" : "NoClip");
    }

    // Top-back button: answer with that side.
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
        SessionLogger.QuizPress(SessionLogger.PressKind.Choose, hand, current + 1,
            hand == questions[current].correctSide ? "Correct" : "Wrong");
    }
}
