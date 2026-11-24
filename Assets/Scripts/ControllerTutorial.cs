using System.Collections;
using UnityEngine;

// Short learn-by-doing controller tutorial, right after the game introduction. Put this on the Museum root
// (MED5 > Set Up Controls + Tutorial adds it).
// 1. Reach: a practice object appears in front of the player. The controller ticks faster the closer the hand gets
//    (the same proximity buzz that leads to the artifacts), then gives the same click + buzz as reaching an artifact.
// 2. Press: trigger or grip while the hand is on it = the same "choice registered" + success feedback as a correct answer.
// 3. Teleport (TeleportStops mode only): push the stick forward to go to the first artifact.
// Room intros wait until the tutorial is done. Each step can have a short voice prompt; until those are recorded
// the steps work with sounds and vibration only (the game intro should explain the controls in the meantime).
public class ControllerTutorial : MonoBehaviour
{
    [SerializeField] bool runTutorial = true;

    [Header("Voice prompts (not recorded yet; leave empty to use sounds only)")]
    [Tooltip("e.g. \"Ræk hånden frem mod lyden foran dig.\"")]
    [SerializeField] AudioClip reachPrompt;
    [Tooltip("e.g. \"Godt. Tryk nu på knappen under din finger.\"")]
    [SerializeField] AudioClip pressPrompt;
    [Tooltip("e.g. \"Skub pinden frem for at gå hen til den første genstand.\"")]
    [SerializeField] AudioClip teleportPrompt;
    [Tooltip("Optional, after the last step.")]
    [SerializeField] AudioClip donePrompt;
    [Tooltip("Side-button controls: e.g. \"Tryk på knappen på siden af hver controller for at lytte til venstre og højre.\"")]
    [SerializeField] AudioClip listenPrompt;
    [Tooltip("Side-button controls: e.g. \"Tryk nu på knappen bag på controlleren med pegefingeren for at vælge.\"")]
    [SerializeField] AudioClip choosePrompt;
    [Tooltip("Side-button controls: the practice sound played from the left / right when a side button is pressed. " +
             "A placeholder hum is used if empty.")]
    [SerializeField] AudioClip practiceListenClip;
    [Tooltip("Side-button controls: how far (m) to the side of the head the practice sound plays.")]
    [SerializeField] float practiceSideDistance = 0.8f;
    [Tooltip("A step's prompt is repeated after this many seconds without progress.")]
    [SerializeField, Min(3f)] float repeatPromptAfter = 12f;

    [Header("Practice object")]
    [Tooltip("Distance (m) in front of the player's head.")]
    [SerializeField] float distanceInFront = 0.45f;
    [Tooltip("How far (m) below the head (roughly chest height).")]
    [SerializeField] float belowHead = 0.35f;
    [SerializeField] float size = 0.12f;
    [SerializeField] Color color = new Color(0.9f, 0.75f, 0.3f);
    [Tooltip("Pulsing sound from the practice object. A placeholder hum is used if empty.")]
    [SerializeField] AudioClip humClip;
    [Tooltip("Also hum from the practice object (off: only the proximity buzz leads the hand to it, like the artifacts).")]
    [SerializeField] bool humSound = false;
    [SerializeField, Range(0f, 1f)] float humVolume = 0.5f;
    [SerializeField, Min(0f)] float humGap = 0.7f;
    [Tooltip("Played when the practice object is chosen. A placeholder chime is used if empty.")]
    [SerializeField] AudioClip successClip;

    public bool IsRunning { get; private set; }

    MuseumNarrator narrator;
    MuseumControls controls;
    GuidedNavigation navigation;
    GameObject practice;
    Collider[] practiceColliders;
    readonly int[] reach = { -1, -1 };
    bool pressedOnPractice;
    bool teleported;
    bool skipped;

    void Start()
    {
        if (!runTutorial)
            return;
        narrator = FindAnyObjectByType<MuseumNarrator>();
        controls = MuseumControls.Get();
        navigation = FindAnyObjectByType<GuidedNavigation>();
        if (humClip == null) humClip = PlaceholderAudio.Hum;
        if (successClip == null) successClip = PlaceholderAudio.Correct;

        IsRunning = true;
        if (narrator != null) narrator.HoldRoomIntros = true; // set now, before the game intro ends
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        Finish();
    }

    [ContextMenu("Skip Tutorial")]
    public void Skip()
    {
        skipped = true;
    }

    IEnumerator Run()
    {
        // After the game introduction (one frame first, so the narrator's Start has begun it).
        yield return null;
        while (narrator != null && (narrator.IsGameIntroPlaying || narrator.IsSpeaking))
            yield return null;
        if (navigation != null) navigation.TeleportBlocked = true;
        var cam = Camera.main;
        while (cam == null) { yield return null; cam = Camera.main; }

        if (controls.UsesSideButtons)
            yield return SideButtonSteps(cam.transform);
        else
            yield return ReachAndPressSteps(cam);

        // Step 3: teleport to the first artifact (only with teleport locomotion).
        if (navigation != null)
        {
            navigation.TeleportBlocked = false;
            if (navigation.AutoTeleport)
            {
                // The game moves the player to the first artifact by itself, after a short quiet moment.
                if (navigation.CurrentStop == 0)
                {
                    navigation.TeleportBlocked = true;
                    yield return new WaitForSeconds(navigation.PauseBeforeFirstTeleport);
                    navigation.TeleportBlocked = false;
                    if (navigation.CurrentStop == 0)
                        navigation.TeleportForward();
                }
            }
            else if (navigation.LocomotionMode == GuidedNavigation.Locomotion.TeleportStops && !skipped)
            {
                navigation.Teleported += OnTeleported;
                float nextPrompt = 0f;
                while (!teleported && !skipped)
                {
                    if (Time.time >= nextPrompt)
                    {
                        Say(teleportPrompt);
                        nextPrompt = Time.time + repeatPromptAfter;
                    }
                    yield return null;
                }
                navigation.Teleported -= OnTeleported;
            }
        }

        if (!skipped && donePrompt != null)
        {
            Say(donePrompt);
            yield return null;
            while (narrator != null && narrator.IsSpeaking)
                yield return null;
        }
        Finish();
    }

    // Side-button controls: 1. press each side button (a practice sound plays from that side),
    // 2. press a top-back button (success). No reaching.
    IEnumerator SideButtonSteps(Transform head)
    {
        if (practiceListenClip == null) practiceListenClip = PlaceholderAudio.Hum;
        var heard = new bool[2];
        bool chose = false;
        void Listen(Hand hand)
        {
            heard[(int)hand] = true;
            var side = navigation != null ? navigation.transform.right : head.right;
            var pos = head.position + side * (hand == Hand.Left ? -practiceSideDistance : practiceSideDistance);
            AudioSource.PlayClipAtPoint(practiceListenClip, pos, 0.8f);
            controls.Haptic(hand, controls.ListenHaptic);
        }
        void Choose(Hand hand)
        {
            if (!heard[0] || !heard[1]) { controls.Haptic(hand, controls.NotYetHaptic); return; }
            chose = true;
            AudioSource.PlayClipAtPoint(PlaceholderAudio.Press, head.position + head.forward * 0.5f, 0.8f);
            controls.Haptic(hand, controls.CorrectHaptic);
        }
        var listen = new System.Action<Hand>(Listen);
        var choose = new System.Action<Hand>(Choose);
        controls.ListenPressed += listen;
        controls.ChoosePressed += choose;
        sideHandlers = (listen, choose);

        float nextPrompt = 0f;
        while (!(heard[0] && heard[1]) && !skipped)
        {
            if (Time.time >= nextPrompt) { Say(listenPrompt); nextPrompt = Time.time + repeatPromptAfter; }
            yield return null;
        }
        nextPrompt = 0f;
        while (!chose && !skipped)
        {
            if (Time.time >= nextPrompt) { Say(choosePrompt); nextPrompt = Time.time + repeatPromptAfter; }
            yield return null;
        }
        RemoveSideHandlers();
        if (!skipped)
        {
            AudioSource.PlayClipAtPoint(successClip, head.position + head.forward * 0.5f);
            yield return new WaitForSeconds(successClip != null ? successClip.length : 0.5f);
        }
    }

    (System.Action<Hand> listen, System.Action<Hand> choose)? sideHandlers;

    void RemoveSideHandlers()
    {
        if (sideHandlers == null || controls == null) return;
        controls.ListenPressed -= sideHandlers.Value.listen;
        controls.ChoosePressed -= sideHandlers.Value.choose;
        sideHandlers = null;
    }

    // Reach controls: 1. reach the practice object, 2. press while on it.
    IEnumerator ReachAndPressSteps(Camera cam)
    {
        SpawnPractice(cam.transform);
        controls.MainPressed += OnMainPressed;
        float nextPrompt = 0f;
        bool reachedOnce = false;
        while (!pressedOnPractice && !skipped)
        {
            bool inReach = UpdateReach();
            if (inReach && !reachedOnce)
            {
                reachedOnce = true;
                Say(pressPrompt);
                nextPrompt = Time.time + repeatPromptAfter;
            }
            if (Time.time >= nextPrompt)
            {
                Say(reachedOnce ? pressPrompt : reachPrompt);
                nextPrompt = Time.time + repeatPromptAfter;
            }
            yield return null;
        }
        controls.MainPressed -= OnMainPressed;
        if (practice != null)
        {
            AudioSource.PlayClipAtPoint(successClip, practice.transform.position);
            Destroy(practice, 0.3f);
        }
        if (!skipped)
            yield return new WaitForSeconds(successClip != null ? successClip.length : 0.5f);
    }

    void Finish()
    {
        if (!IsRunning)
            return;
        IsRunning = false;
        if (narrator != null) narrator.HoldRoomIntros = false; // the room intro now plays (after donePrompt)
        if (navigation != null) navigation.TeleportBlocked = false;
        if (controls != null) controls.MainPressed -= OnMainPressed;
        RemoveSideHandlers();
        if (practice != null) Destroy(practice);
    }

    void Say(AudioClip clip)
    {
        if (clip != null && narrator != null)
            narrator.PlaySequence(clip);
    }

    void SpawnPractice(Transform head)
    {
        var forward = navigation != null ? navigation.transform.forward : Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        practice = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        practice.name = "Tutorial Practice Object";
        practice.transform.position = head.position + forward * distanceInFront - Vector3.up * belowHead;
        practice.transform.localScale = Vector3.one * size;
        var col = practice.GetComponent<Collider>();
        col.isTrigger = true; // never blocks the player's body
        practiceColliders = new[] { col };

        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        practice.GetComponent<Renderer>().SetPropertyBlock(block);

        var hum = practice.AddComponent<AudioSource>();
        hum.clip = humClip;
        hum.volume = humVolume;
        hum.spatialBlend = 1f;
        hum.spatialize = true;
        hum.minDistance = 0.5f;
        hum.maxDistance = 10f;
        hum.dopplerLevel = 0f;
        if (humSound)
            StartCoroutine(Hum(hum));
    }

    IEnumerator Hum(AudioSource hum)
    {
        while (hum != null)
        {
            hum.Play();
            yield return new WaitForSeconds(humClip.length + humGap);
        }
    }

    // True while either hand is on the practice object; a new touch gives the usual click + buzz.
    bool UpdateReach()
    {
        bool any = false;
        var targets = new System.Collections.Generic.IList<Collider>[] { practiceColliders };
        for (int h = 0; h < 2; h++)
        {
            int now = controls.UpdateReach((Hand)h, targets, reach[h]);
            if (now < 0)
                controls.Guide((Hand)h, controls.DistanceTo((Hand)h, practiceColliders));
            if (now >= 0 && reach[h] < 0)
                controls.ReachFeedback((Hand)h, practice.transform.position);
            reach[h] = now;
            any |= now >= 0;
        }
        return any;
    }

    void OnMainPressed(Hand hand)
    {
        if (practice == null || reach[(int)hand] < 0)
            return;
        PressPractice(hand);
    }

    // Desktop playtest: a mouse click counts as reaching + pressing the practice object. False if it isn't out.
    public bool PressPracticeFromDesktop(Hand hand)
    {
        if (!IsRunning || practice == null || pressedOnPractice)
            return false;
        PressPractice(hand);
        return true;
    }

    void PressPractice(Hand hand)
    {
        pressedOnPractice = true;
        AudioSource.PlayClipAtPoint(PlaceholderAudio.Press, practice.transform.position, 0.8f);
        controls.Haptic(hand, controls.CorrectHaptic);
    }

    void OnTeleported()
    {
        teleported = true;
    }
}
