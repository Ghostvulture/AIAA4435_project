using System;
using System.Collections.Generic;
using System.IO;
using TempoGuide;
using UnityEngine;
using UnityEngine.AI;

public sealed class MuseumStudy : MonoBehaviour
{
#if UNITY_EDITOR
    public const string TriggerCheckSessionKey = "TempoGuide.RunStudyTriggerCheck";
#endif
    enum Stage { Walk, Setup, Briefing, Tour, Survey, Saved, Abort }
    enum Policy { Reactive, Fixed, Adaptive }
    // Camera viewing anchors and yaw from Demo/Museum.cs, grouped by exhibit set.
    readonly Vector2[] points = { new Vector2(-40,0), new Vector2(-140,0), new Vector2(-49,-64),
        new Vector2(-150,-122), new Vector2(-261,-56), new Vector2(-171,-107),
        new Vector2(-130,-107), new Vector2(-248,67.5f), new Vector2(-238,-68), new Vector2(-39,60) };
    readonly float[] yaw = { -90,90,180,180,-120,-120,120,0,180,60 };
    readonly string[] titles = { "Mona Lisa","The Last Supper","The Great Wave","The Scream",
        "Guernica","Impression, Sunrise","Wheatfield with Crows","The Birth of Venus","Travelers Among Mountains and Streams","Practice artwork" };
    static readonly int[,] orders = { {0,1,2},{0,2,1},{1,0,2},{1,2,0},{2,0,1},{2,1,0} };
    static readonly int[] firstSets = {2,1,2,1,0,0};
    readonly HashSet<int> visited = new HashSet<int>();
    static readonly int[][] tourOrder = { new[]{0,1,2}, new[]{3,5,4}, new[]{6,7,8}, new[]{9} };
    int set, round, sequence, participantNumber, practiceFor;
    int[] Artworks => tourOrder[practice ? 3 : set];
    int next => NextArtwork();
    int setupTab, testSet, testPolicy;
    bool testing, practice, rehearsal, practicedInRehearsal, tourEnded, ratingsWritten, finishRequestedEarly;
    Stage abortFrom;
    readonly int[] paintingIds = {0,1,13,3,6,5,4,7,9,8};
    readonly Vector3[] centers = new Vector3[10];
    readonly Vector3[] viewingAnchors = new Vector3[10];
    GameObject signs, arrows;
    string formalFolder, completedFile, eventFile, lastSavedLog, verificationFolder;
    string DataFolder => verificationFolder ?? Application.persistentDataPath;
    string recall = "";
    int recommended = -1;
    Vector3 Point(int index) => new Vector3(points[index].x, startPosition.y, points[index].y);
    Vector3 Facing(int index) => Quaternion.Euler(0,yaw[index],0) * Vector3.forward;
    static readonly string[] questions = { "The guide interrupted what I wanted to do.",
        "I could get guidance when I wanted it.", "I could control when to listen and when to look quietly.",
        "I felt at ease viewing the artworks with this guide." };
    readonly int[] answers = new int[questions.Length];
    readonly HashSet<int> introduced = new HashSet<int>();
    DesktopMuseumController visitor;
    AdaptiveTourGuide adaptive;
    GuideInteractionManager baselineNarration;
    StudyEventLog studyEvents;
    Transform visitorView;
    AudioSource voice;
    Stage stage;
    Policy policy;
    string participant = "", path = "", error = "", lastTestLog = "";
    int exhibit = -1;
    int markerCount;
    GuideCommand? panelCommand;
    float entered, contactDwell, nextBaselineSample;
    VisitorSensorManager contactSensors;
    AdaptiveTiming activeTiming;
    string baselineDecision;
    Vector3 startPosition;
    Material markerMaterial;
    Mesh markerMesh;
    float floorHeight;
    const float VisitDwell = 1f;
    const float FixedDelay = 2f;
    const string FormalProtocol = "TempoGuide-formal-v2";

    int NextArtwork()
    {
        foreach (int index in Artworks) if (!visited.Contains(index)) return index;
        return -1;
    }
    bool PlaybackPaused => adaptive?.Paused ?? baselineNarration.Paused;
    bool PlaybackActive => adaptive?.Playing ?? baselineNarration.Playing;
    bool DirectionsVisible => arrows != null;

    void Awake()
    {
        visitor = GetComponent<DesktopMuseumController>();
        visitorView = Camera.main.transform;
        voice = gameObject.AddComponent<AudioSource>();
        baselineNarration = new GuideInteractionManager(voice);
        startPosition = transform.position;
        markerMaterial = new Material(Resources.Load<Shader>("FloorMarker"));
        markerMesh = BuildChevron();
        floorHeight = FindGalleryFloor();
        LocatePaintings();
        for (int i = 0; i < points.Length; i++) viewingAnchors[i] = Point(i);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-formative-check") >= 0)
            Invoke(nameof(OpenFormativeCheck), 1f);
        bool checkTriggers = Array.IndexOf(Environment.GetCommandLineArgs(), "-study-trigger-check") >= 0;
#if UNITY_EDITOR
        checkTriggers |= UnityEditor.SessionState.GetBool(TriggerCheckSessionKey, false);
        UnityEditor.SessionState.EraseBool(TriggerCheckSessionKey);
#endif
        if (checkTriggers) StartCoroutine(CheckTriggers());
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-study-check") >= 0) Invoke(nameof(CheckStudy), 1f);
    }

    // Exercise the packaged assets and baked walkable routes without creating participant data.
    void CheckStudy()
    {
        try
        {
            for (set = 0; set < 3; set++)
            {
                if (!PlaceAtStart()) throw new Exception("No safe start for set " + set);
                visited.Clear();
                signs = new GameObject("Study route");
                foreach (int index in Artworks)
                {
                    DrawRoute();
                    if (arrows.transform.childCount == 0) throw new Exception("Missing route: " + titles[next]);
                    if (next == set*3) CaptureRoute();
                    foreach (string level in new[] { "intro", "detail" })
                    {
                        string key = GuideInteractionManager.ResourceKey(next, level == "detail");
                        var audio = Resources.Load<AudioClip>(key);
                        if (audio == null || audio.length < 1 || Resources.Load<TextAsset>(key + "_script") == null)
                            throw new Exception("Missing narration: " + key);
                    }
                    if (!NavMesh.SamplePosition(Point(next),out var hit,12,NavMesh.AllAreas) ||
                        !GetComponent<NavMeshAgent>().Warp(hit.position)) throw new Exception("Unreachable " + titles[next]);
                    visited.Add(index);
                }
                ClearTourRoute();
                GetComponent<NavMeshAgent>().Warp(startPosition);
            }
            Debug.Log("STUDY_CHECK_OK: nine route legs, three safe starts, eighteen narration pairs");
            Application.Quit(0);
        }
        catch (Exception e) { Debug.LogException(e); Application.Quit(1); }
    }

    System.Collections.IEnumerator CheckTriggers()
    {
        yield return null;
        if (!AdaptivePolicyCheck.Run() || !AuditNarration()) { FinishTriggerCheck(1); yield break; }
        // Verify that Unity's AudioSource reaches a scheduled sentence boundary in the actual clip.
        if (!baselineNarration.Start(3, false)) { FinishTriggerCheck(1); yield break; }
        yield return null;
        voice.timeSamples = Mathf.RoundToInt(voice.clip.frequency * 4f);
        var wrapUp = baselineNarration.BeginWrapUp(2f);
        if (wrapUp.Boundary != "sentence_end" || !voice.isPlaying)
        { Debug.LogError("Departure wrap-up did not schedule the sentence boundary"); FinishTriggerCheck(1); yield break; }
        float wrapDeadline = Time.realtimeSinceStartup + 2.5f;
        yield return new WaitUntil(() => baselineNarration.UpdateWrapUp() || Time.realtimeSinceStartup >= wrapDeadline);
        if (!baselineNarration.UpdateWrapUp())
        { Debug.LogError("Departure wrap-up exceeded the deadline"); FinishTriggerCheck(1); yield break; }
        baselineNarration.Stop();
        Debug.Log("STUDY_WRAP_UP_CHECK_OK: actual clip and scheduled sentence boundary");
        verificationFolder = Path.Combine(Path.GetTempPath(), "TempoGuide-check-" + Guid.NewGuid().ToString("N"));
        participant = "P001";
        rehearsal = true;
        Begin();
        if (!Check(stage == Stage.Tour && practice && studyEvents == null, "practice is independent of formal data")) yield break;
        visitor.enabled = false;
        Vector3 practiceStart = transform.position;
        yield return null;
        HandleTourCommand(GuideCommand.RequestNavigation);
        if (!Check(DirectionsVisible && LookAtArtwork(9), "practice route and artwork are reachable")) yield break;
        float cueDeadline = Time.realtimeSinceStartup + activeTiming.DirectionDwell + 4f;
        yield return new WaitUntil(() => adaptive.Cue == GuideAction.OfferOverview || Time.realtimeSinceStartup >= cueDeadline);
        if (!Check(adaptive.Cue == GuideAction.OfferOverview && !voice.isPlaying, "practice gives a silent overview offer")) yield break;
        HandleTourCommand(GuideCommand.Detail);
        yield return null;
        if (!Check(voice.isPlaying && GetComponent<NavMeshAgent>().Warp(practiceStart), "practice detail plays before departure")) yield break;
        float beforeLeaving = voice.time;
        yield return new WaitForSecondsRealtime(activeTiming.DepartureCandidate + 0.2f);
        if (!Check(voice.isPlaying && voice.time > beforeLeaving && !adaptive.WrappingUp && LookAtArtwork(9),
            "practice keeps playing throughout a brief departure")) yield break;
        yield return null;
        if (!Check(voice.isPlaying && voice.time > beforeLeaving, "returning preserves practice playback position")) yield break;
        HandleTourCommand(GuideCommand.Overview);
        yield return null;
        if (!Check(GetComponent<NavMeshAgent>().Warp(practiceStart), "can leave the practice artwork again")) yield break;
        float departureDeadline = Time.realtimeSinceStartup + activeTiming.ConfirmedDeparture + 1f;
        yield return new WaitUntil(() => adaptive.WrappingUp || Time.realtimeSinceStartup >= departureDeadline);
        if (!Check(adaptive.WrappingUp, "sustained practice departure begins a wrap-up")) yield break;
        float stopDeadline = Time.realtimeSinceStartup + activeTiming.DepartureWrapUpMax + 0.5f;
        yield return new WaitUntil(() => !adaptive.Playing || Time.realtimeSinceStartup >= stopDeadline);
        if (!Check(!adaptive.Playing && !voice.isPlaying && LookAtArtwork(9), "practice completes its wrap-up within the time limit")) yield break;
        yield return null;
        HandleTourCommand(GuideCommand.SkipExhibit);
        RequestTourFinish("F8");
        if (!Check(stage == Stage.Briefing && !practice && round == 0, "practice leads to the first briefing")) yield break;

        StartRoute();
        string aborted = eventFile;
        AbortRound("verification_abort");
        Begin();
        if (!Check(stage == Stage.Briefing && round == 0 && File.Exists(aborted) && !File.Exists(completedFile),
            "an aborted attempt leaves the assigned round available")) yield break;

        foreach (Policy method in new[] { Policy.Reactive, Policy.Fixed, Policy.Adaptive })
        {
            if (!Check(stage == Stage.Briefing && policy == method, "assigned policy " + method)) yield break;
            StartRoute();
            if (!Check(stage == Stage.Tour && !DirectionsVisible, "round starts without arrows")) yield break;
            RequestTourFinish("F8");
            if (!Check(stage == Stage.Tour && finishRequestedEarly && !tourEnded,
                "early F8 stays in the tour and displays what to do")) yield break;
            visitor.enabled = false;
            yield return null;
            MarkObservation();
            HandleTourCommand(GuideCommand.RequestNavigation);
            if (!Check(DirectionsVisible && arrows.transform.childCount > 0, method + " has on-request directions")) yield break;
            int first = Artworks[0];
            int second = Artworks[1];
            int third = Artworks[2];

            // Go to the second artwork first and use the same contact check under every policy.
            if (!Check(LookAtArtwork(second), "can reach an out-of-order artwork")) yield break;
            float timeout = Time.realtimeSinceStartup + 6f;
            yield return new WaitUntil(() => visited.Contains(second) || Time.realtimeSinceStartup >= timeout);
            if (!Check(visited.SetEquals(new[] { second }) && exhibit == second && next == first,
                method + " counts quiet viewing in any order")) yield break;

            if (method == Policy.Adaptive)
            {
                timeout = Time.realtimeSinceStartup + activeTiming.DirectionDwell + 2f;
                yield return new WaitUntil(() => adaptive.Cue == GuideAction.OfferOverview || Time.realtimeSinceStartup >= timeout);
                if (!Check(adaptive.Cue == GuideAction.OfferOverview && !voice.isPlaying,
                    "Adaptive offers a silent overview after settled viewing")) yield break;
                yield return new WaitForSecondsRealtime(activeTiming.FocusedDwell + 1f);
                if (!Check(adaptive.Cue == GuideAction.Silent && !voice.isPlaying,
                    "Overview invitation still hides after focused viewing")) yield break;
            }
            else
            {
                yield return new WaitForSecondsRealtime(FixedDelay + 0.2f);
                if (!Check(voice.isPlaying == (method == Policy.Fixed), method + " has the assigned auto-play behavior")) yield break;
            }

            HandleTourCommand(GuideCommand.Detail);
            yield return null;
            HandleTourCommand(GuideCommand.Pause);
            if (!Check(PlaybackPaused && !voice.isPlaying, method + " pauses a requested detail")) yield break;
            if (method == Policy.Adaptive)
            {
                if (!Check(LookAtArtwork(first), "can briefly enter a different exhibit")) yield break;
                yield return new WaitForSecondsRealtime(0.2f);
                if (!Check(LookAtArtwork(second), "can return before confirmed departure")) yield break;
                yield return null;
                if (!Check(PlaybackPaused, "Adaptive keeps a paused clip during a brief excursion")) yield break;
            }
            HandleTourCommand(GuideCommand.Resume);
            yield return null;
            if (!Check(voice.isPlaying, method + " resumes the requested clip")) yield break;
            if (method == Policy.Adaptive)
            {
                if (!Check(LookAtArtwork(first), "can enter a different viewing zone while the old clip plays")) yield break;
                timeout = Time.realtimeSinceStartup + activeTiming.ConfirmedDeparture + 2f;
                yield return new WaitUntil(() => adaptive.WrappingUp || Time.realtimeSinceStartup >= timeout);
                if (!Check(adaptive.WrappingUp, "Adaptive starts a bounded wrap-up after sustained departure")) yield break;
                HandleTourCommand(GuideCommand.Stop);
            }
            else HandleTourCommand(GuideCommand.Stop);
            if (!Check(!PlaybackActive && !PlaybackPaused, method + " stops playback immediately on request")) yield break;

            if (!Check(LookAtArtwork(first), "can reach the default route target")) yield break;
            yield return null;
            if (!Check(!DirectionsVisible && exhibit == first, method + " hides directions on target arrival")) yield break;
            HandleTourCommand(GuideCommand.SkipExhibit);
            if (!Check(visited.Contains(first) && LookAtArtwork(second), "quiet visit and revisit are available")) yield break;
            yield return null;
            HandleTourCommand(GuideCommand.Overview);
            yield return null;
            if (!Check(voice.isPlaying && exhibit == second && LookAtArtwork(third), "can request an overview on revisit")) yield break;
            yield return null;
            HandleTourCommand(GuideCommand.SkipExhibit);
            RequestTourFinish(method == Policy.Fixed ? "Enter" : "F8");
            if (!Check(stage == Stage.Survey && visited.Count == 3, "three visits unlock the survey")) yield break;
            SaveRound();
            if (!Check(!File.Exists(completedFile), "incomplete survey cannot commit a round")) yield break;
            recall = "A verification response";
            recommended = second;
            for (int i = 0; i < answers.Length - 1; i++) answers[i] = i + 4;
            SaveRound();
            if (!Check(stage == Stage.Survey && !File.Exists(completedFile),
                "leaving only the at-ease question blank prevents submission")) yield break;
            answers[answers.Length - 1] = 7;
            SaveRound();
            if (!Check(stage == Stage.Saved && !File.Exists(eventFile) && CheckStudyEvents(lastSavedLog, method),
                "ratings and study events are committed together for " + method)) yield break;
            if (round < 2) Begin();
        }
        Begin();
        if (!Check(round == 3 && error.Contains("complete"), "three completed logs prevent a duplicate round")) yield break;
        testSet = 0;
        testPolicy = (int)Policy.Adaptive;
        BeginTest();
        visitor.enabled = false;
        if (!Check(stage == Stage.Tour && LookAtArtwork(0), "Test mode reaches the Mona Lisa in set A")) yield break;
        cueDeadline = Time.realtimeSinceStartup + activeTiming.DirectionDwell + 4f;
        yield return new WaitUntil(() => adaptive.Cue == GuideAction.OfferOverview || Time.realtimeSinceStartup >= cueDeadline);
        if (!Check(adaptive.Cue == GuideAction.OfferOverview && !voice.isPlaying, "Test A first artwork shows the silent invitation")) yield break;
        HandleTourCommand(GuideCommand.Overview);
        yield return null;
        if (!Check(voice.isPlaying && voice.clip == Resources.Load<AudioClip>("StudyNarration/0_intro") &&
            LookAtArtwork(1), "Test A first artwork plays its own overview")) yield break;
        beforeLeaving = voice.time;
        yield return new WaitForSecondsRealtime(activeTiming.DepartureCandidate + 0.2f);
        if (!Check(voice.isPlaying && voice.time > beforeLeaving && !adaptive.WrappingUp && LookAtArtwork(0),
            "Test A preserves the overview across a brief visit to another artwork")) yield break;
        yield return null;
        if (!Check(voice.isPlaying && LookAtArtwork(1), "Test A continues from the same playback position on return")) yield break;
        departureDeadline = Time.realtimeSinceStartup + activeTiming.ConfirmedDeparture + 1f;
        yield return new WaitUntil(() => adaptive.WrappingUp || Time.realtimeSinceStartup >= departureDeadline);
        if (!Check(adaptive.WrappingUp, "Test A confirms sustained departure before wrapping up")) yield break;
        stopDeadline = Time.realtimeSinceStartup + activeTiming.DepartureWrapUpMax + 0.5f;
        yield return new WaitUntil(() => !adaptive.Playing || Time.realtimeSinceStartup >= stopDeadline);
        if (!Check(!adaptive.Playing && !voice.isPlaying, "Test A finishes the overview wrap-up")) yield break;
        RequestTourFinish("F8");
        if (!Check(stage == Stage.Setup && setupTab == 1 && lastTestLog == eventFile,
            "F8 returns Test mode to setup and preserves its log")) yield break;
        Debug.Log("TRIGGER_CHECK_OK: practice and Test A silent offers, brief departures and completed wrap-ups, three assigned policies, navigation and surveys");
        Debug.Log("STUDY_VERIFICATION_DATA " + verificationFolder);
        FinishTriggerCheck(0);
    }

    static bool Check(bool passed, string requirement)
    {
        if (passed) return true;
        Debug.LogError("STUDY_CHECK_FAILED: " + requirement);
        FinishTriggerCheck(1);
        return false;
    }

    bool LookAtArtwork(int index)
    {
        if (!NavMesh.SamplePosition(FloorTarget(index), out var hit, 12, NavMesh.AllAreas) ||
            contactSensors.Distance(hit.position, viewingAnchors[index]) > activeTiming.Proximity ||
            !GetComponent<NavMeshAgent>().Warp(hit.position)) return false;
        visitorView.LookAt(centers[index]);
        return true;
    }

    static bool CheckStudyEvents(string file, Policy method)
    {
        if (!File.Exists(file)) return false;
        bool marker = false, navigation = false, ended = false, ratings = false, heardAudio = false;
        int ownPlayback = 0, spontaneousPlayback = 0, visits = 0, id = 0;
        double lastTime = 0;
        foreach (string line in File.ReadLines(file))
        {
            var row = JsonUtility.FromJson<StudyEvent>(line);
            if (row.event_id != ++id || row.time_s < lastTime || row.condition != method.ToString() || row.run_mode != "rehearsal") return false;
            lastTime = row.time_s;
            marker |= row.kind == "observer_marker";
            navigation |= row.kind == "navigation_shown" && row.origin == "request";
            ended |= row.kind == "tour_end" && row.reason == "round_end";
            if (row.kind == "visited") visits++;
            if (row.kind == "ratings")
                ratings = ended && row.protocol == FormalProtocol && row.ratings.Length == questions.Length &&
                    row.ratings[questions.Length - 1] == 7 && row.recall_detail.Length > 0;
            if (row.kind == "narration_end") heardAudio |= row.played_seconds > 0f;
            if (row.kind != "narration_start") continue;
            if (row.audio_seconds <= 0 || string.IsNullOrEmpty(row.audio_asset)) return false;
            if (row.origin == "automatic") spontaneousPlayback++;
            else if (row.origin == "request") ownPlayback++;
        }
        return marker && navigation && visits == 3 && ratings && heardAudio && ownPlayback >= 2 &&
            spontaneousPlayback == (method == Policy.Fixed ? 1 : 0);
    }

    public static bool AuditNarration()
    {
        for (int group = 0; group < tourOrder.Length; group++)
        {
            float overview = 0, detail = 0;
            foreach (int index in tourOrder[group])
            {
                foreach (bool isDetail in new[] { false, true })
                {
                    string key = GuideInteractionManager.ResourceKey(index, isDetail);
                    var audio = Resources.Load<AudioClip>(key);
                    var script = Resources.Load<TextAsset>(key + "_script");
                    if (audio == null || audio.length <= 0 || script == null || string.IsNullOrWhiteSpace(script.text))
                    {
                        Debug.LogError("Missing study narration or script: " + key);
                        return false;
                    }
                    if (isDetail) detail += audio.length;
                    else overview += audio.length;
                    Debug.Log(FormattableString.Invariant($"STUDY_CLIP {key} {audio.length:F2}s"));
                }
            }
            Debug.Log(FormattableString.Invariant($"STUDY_NARRATION_SET {(group == 3 ? 'P' : (char)('A' + group))} overview={overview:F2}s detail={detail:F2}s"));
        }
        Debug.Log("STUDY_NARRATION_AUDIT_OK: shared assets for all conditions, nine artworks and practice");
        return true;
    }

    static void FinishTriggerCheck(int exitCode)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(exitCode);
#endif
    }

    void Panel(Stage next)
    {
        Debug.Log("STUDY_UI_PANEL " + next + " platform=" + Application.platform + " screen=" + Screen.width + "x" + Screen.height);
        stage = next;
        visitor.enabled = next == Stage.Tour || next == Stage.Walk;
        Cursor.lockState = visitor.enabled ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !visitor.enabled;
    }

    System.Collections.IEnumerator Start()
    {
        // The visitor's Start initially captures the cursor; open setup after it completes.
        yield return null;
        if (Application.platform == RuntimePlatform.OSXPlayer && stage == Stage.Walk &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-study-trigger-check") < 0)
            Panel(Stage.Setup);
    }

    static bool IsFileError(Exception error) => error is IOException || error is UnauthorizedAccessException;

    void Begin()
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(participant, @"\A[Pp]?[0-9]{1,8}\z") ||
            !int.TryParse(participant.TrimStart('P','p'), out int number) || number < 1)
        { error = "Enter a sequential anonymous code such as P001."; return; }
        participant = "P" + number.ToString("D3");
        participantNumber = number;
        sequence = (number - 1) % 6;
        formalFolder = Path.Combine(DataFolder, rehearsal ? "TempoGuide-Test" : "TempoGuide", "Formal-v1");
        testing = false;
        practice = false;
        try
        {
            Directory.CreateDirectory(formalFolder);
            for (round = 0; round < 3; round++)
            {
                completedFile = Path.Combine(formalFolder, $"{participant}-round-{round + 1}.study.jsonl");
                if (!File.Exists(completedFile)) break;
            }
            if (round >= 3) { error = "All three rounds are complete for this participant."; return; }
            // Each six-participant block balances both the condition orders and artwork sets.
            set = (round + firstSets[sequence] + (number - 1) / 6) % 3;
            policy = (Policy)orders[sequence, round];
            error = "";
            if (round == 0 && (practiceFor != number || practicedInRehearsal != rehearsal))
            {
                practice = true;
                StartRoute();
            }
            else Panel(Stage.Briefing);
        }
        catch (Exception failure) when (IsFileError(failure)) { error = failure.Message; }
    }

    void BeginTest()
    {
        testing = true;
        practice = false;
        set = testSet;
        policy = (Policy)testPolicy;
        round = 0;
        StartRoute();
    }

    static AdaptiveTiming LoadFormalTiming() =>
        AdaptiveTimingFile.Apply(Resources.Load<TextAsset>("TempoGuideFormalTiming")?.text ??
            throw new IOException("The packaged formal timing configuration is missing."), new AdaptiveTiming());

    void StartRoute()
    {
        try
        {
            activeTiming = testing
                ? AdaptiveTimingFile.Load(Path.Combine(Application.streamingAssetsPath, AdaptiveTimingFile.FileName), visitor.GuideTiming)
                : LoadFormalTiming();
            visited.Clear();
            if (!PlaceAtStart()) { error = "The start of this route is unavailable."; return; }

            studyEvents = null;
            path = "";
            eventFile = "";
            if (!practice)
            {
                string folder = testing ? Path.Combine(DataFolder, "TempoGuide-Test") : formalFolder;
                Directory.CreateDirectory(folder);
                string id = Guid.NewGuid().ToString("N");
                eventFile = Path.Combine(folder, testing ? id + ".study.jsonl" : $"{participant}-round-{round + 1}-{id}.partial.study.jsonl");
                studyEvents = new StudyEventLog(eventFile, testing ? "TEST" : participant, policy.ToString(),
                    ((char)('A' + set)).ToString(), round + 1, testing ? "test" : rehearsal ? "rehearsal" : "formal",
                    testing ? "" : FormalProtocol);
                if (testing)
                {
                    path = Path.Combine(folder, id + ".csv");
                    File.WriteAllText(path, "participant,round,set,policy,time_s,event,exhibit,value\n");
                }
            }

            introduced.Clear();
            Array.Clear(answers, 0, answers.Length);
            exhibit = -1;
            recommended = -1;
            recall = "";
            contactDwell = 0f;
            nextBaselineSample = 0;
            baselineDecision = null;
            contactSensors = new VisitorSensorManager(activeTiming, transform.position);
            markerCount = 0;
            tourEnded = ratingsWritten = finishRequestedEarly = false;
            error = "";

            string timing = JsonUtility.ToJson(activeTiming);
            string configuration = testing && policy == Policy.Adaptive ? timing :
                FormattableString.Invariant($@"{{""timing"":{timing},""fixed_delay_s"":{FixedDelay},
                    ""visit_dwell_s"":{VisitDwell},""proactive_navigation"":{(testing ? "true" : "false")},
                    ""vad_available"":{(testing && policy == Policy.Adaptive ? "true" : "false")}}}");
            RecordStudy("tour_start", value: configuration);
            if (studyEvents?.Failed == true) { error = "The study log could not be created."; return; }
            Log("round_start");
            signs = new GameObject("Study route");
            if (practice || policy == Policy.Adaptive)
            {
                adaptive = new AdaptiveTourGuide(voice, transform.position, activeTiming, studyEvents, testing);
                adaptive.DirectionsRequested += DrawRoute;
                adaptive.DirectionsCleared += ClearRoute;
            }
            Panel(Stage.Tour);
        }
        catch (Exception failure) when (IsFileError(failure) || failure is Newtonsoft.Json.JsonException || failure is OverflowException)
        {
            error = failure.Message;
            Debug.LogWarning(error);
        }
    }

    void RecordStudy(string kind, string reason = "", string value = "", string origin = "", string channel = "",
        string userAction = "", string audioAsset = "", float audioSeconds = 0f, float playedSeconds = 0f,
        int? exhibitOverride = null, int? targetOverride = null)
    {
        studyEvents?.Write(new StudyEvent
        {
            kind = kind, reason = reason, value = value, origin = origin, channel = channel, user_action = userAction,
            exhibit_id = StudyEventLog.ExhibitId(exhibitOverride ?? exhibit),
            navigation_target_id = StudyEventLog.ExhibitId(targetOverride ?? next),
            audio_asset = audioAsset, audio_seconds = audioSeconds, played_seconds = playedSeconds, position = transform.position,
            head_direction = visitorView != null ? visitorView.forward : Vector3.zero, paused = PlaybackPaused
        });
    }

    void Log(string kind, string value = "")
    {
        if (path.Length == 0) return;
        try
        {
            File.AppendAllText(path, string.Join(",", "TEST", (round + 1).ToString(), ((char)('A' + set)).ToString(), policy.ToString(),
                Time.realtimeSinceStartup.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                kind, exhibit.ToString(), value) + "\n");
        }
        catch (Exception failure) when (IsFileError(failure))
        {
            Debug.LogWarning(failure.Message);
            path = "";
        }
    }

    void CompleteStop(string reason)
    {
        int previousTarget = next;
        if (exhibit < 0 || !visited.Add(exhibit)) return;
        if (previousTarget == exhibit && adaptive == null) HideBaselineDirections("target_reached", previousTarget);
        Log("visited", reason);
        RecordStudy("visited", reason);
    }

    void EndTest()
    {
        FinishTour("test_end");
        Log("test_end");
        lastTestLog = eventFile;
        ClearTourRoute();
        setupTab = 1;
        Panel(Stage.Setup);
    }

    void ClearTourRoute()
    {
        ClearRoute();
        if (signs == null) return;
        signs.SetActive(false);
        Destroy(signs);
        signs = null;
    }

    void EndGuide(string reason)
    {
        if (adaptive == null) { StopVoice(reason); return; }
        adaptive.Dispose();
        adaptive = null;
    }

    void FinishTour(string reason)
    {
        if (tourEnded) return;
        if (adaptive == null) HideBaselineDirections(reason);
        EndGuide(reason);
        RecordStudy("tour_end", reason);
        tourEnded = true;
    }

    bool CanFinishRound => !testing && visited.Count == Artworks.Length;

    void RequestTourFinish(string control)
    {
        if (stage != Stage.Tour) return;
        if (!testing && !CanFinishRound) { finishRequestedEarly = true; return; }
        RecordStudy("user_action", userAction: "FinishRound", value: control);
        if (testing) { EndTest(); return; }
        FinishTour(practice ? "practice_end" : "round_end");
        ClearTourRoute();
        if (practice)
        {
            practiceFor = participantNumber;
            practicedInRehearsal = rehearsal;
            practice = false;
            Panel(Stage.Briefing);
        }
        else Panel(Stage.Survey);
    }

    bool SurveyComplete => recommended >= 0 && !string.IsNullOrWhiteSpace(recall) && Array.TrueForAll(answers, n => n > 0);

    void SaveRound()
    {
        if (!SurveyComplete) return;
        if (studyEvents == null || studyEvents.Failed)
        { error = "A log write failed. Use Ctrl+F2 to end this attempt and restart the assigned round."; return; }
        if (!ratingsWritten)
        {
            ratingsWritten = studyEvents.Write(new StudyEvent
            {
                kind = "ratings", value = string.Join("|", answers), ratings = answers,
                recommended_exhibit_id = StudyEventLog.ExhibitId(recommended), recall_detail = recall.Trim()
            });
            if (!ratingsWritten) { error = "Could not write the ratings to this attempt."; return; }
        }
        try
        {
            File.Move(eventFile, completedFile);
            lastSavedLog = completedFile;
            error = "";
            Panel(Stage.Saved);
        }
        catch (Exception failure) when (IsFileError(failure)) { error = "The round could not be committed: " + failure.Message; }
    }

    void AbortRound(string reason)
    {
        AudioListener.pause = false;
        if (tourEnded) RecordStudy("round_aborted", reason);
        else FinishTour(reason);
        ClearTourRoute();
        practice = false;
        error = "The attempt ended. The same assigned round is available from setup.";
        Panel(Stage.Setup);
    }

    void StopVoice(string reason)
    {
        if (!baselineNarration.Playing && !baselineNarration.Paused) return;
        string level = baselineNarration.Detail ? "detail" : "overview";
        Log("narration_end", reason);
        RecordStudy("narration_end", reason, level, audioAsset: baselineNarration.Asset,
            playedSeconds: baselineNarration.PlayedSeconds);
        if (reason == "finished") RecordStudy("narration_completed", reason, level);
        baselineNarration.Stop();
    }

    void Speak(bool detail, string origin)
    {
        StopVoice("replaced");
        introduced.Add(exhibit);
        string level = detail ? "detail" : "overview";
        Log(detail ? "detail" : "intro", origin);
        if (baselineNarration.Start(exhibit, detail))
            RecordStudy("narration_start", origin == "automatic" ? "fixed_dwell" : "user_request", level,
                origin, "speech", audioAsset: baselineNarration.Asset, audioSeconds: baselineNarration.Duration);
        else
        {
            Log("missing_audio", level);
            RecordStudy("narration_unavailable", value: level, origin: origin, audioAsset: baselineNarration.Asset);
        }
    }

    void Update()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-input-diagnostics") >= 0 && Input.GetMouseButtonDown(0))
            Debug.Log("STUDY_UI_CLICK stage=" + stage + " mouse=" + Input.mousePosition + " cursor=" + Cursor.lockState + " ui=" + PointerOverRequests());
        if (stage == Stage.Walk && Input.GetKeyDown(KeyCode.F2)) Panel(Stage.Setup);
        if (!testing && (stage == Stage.Tour || stage == Stage.Survey) &&
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.F2))
        {
            abortFrom = stage;
            AudioListener.pause = stage == Stage.Tour;
            Panel(Stage.Abort);
            return;
        }
        if (stage != Stage.Tour) return;
        if (studyEvents?.Failed == true) { AbortRound("logging_failed"); return; }
        if (!practice && Input.GetKeyDown(KeyCode.F9)) MarkObservation();
        UpdateExhibit();
        var command = ReadTourCommand();
        if (adaptive != null) UpdateAdaptive(command);
        else UpdateBaseline(command);
        if (Input.GetKeyDown(KeyCode.F8)) RequestTourFinish("F8");
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) RequestTourFinish("Enter");
        else if (testing && Input.GetKeyDown(KeyCode.F2)) RequestTourFinish("F2");
    }

    void MarkObservation()
    {
        markerCount++;
        RecordStudy("observer_marker", value: markerCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    GuideCommand? ReadTourCommand()
    {
        if (Input.GetKeyDown(KeyCode.X)) return GuideCommand.Stop;
        if (Input.GetKeyDown(KeyCode.P)) return PlaybackPaused ? GuideCommand.Resume : GuideCommand.Pause;
        if (Input.GetKeyDown(KeyCode.E)) return GuideCommand.Overview;
        if (Input.GetKeyDown(KeyCode.R)) return GuideCommand.Detail;
        if (Input.GetKeyDown(KeyCode.N)) return DirectionsVisible ? GuideCommand.HideNavigation : GuideCommand.RequestNavigation;
        if (Input.GetKeyDown(KeyCode.K)) return GuideCommand.SkipExhibit;
        return null;
    }

    void UpdateExhibit()
    {
        int nearest = -1;
        float distance = activeTiming.Proximity;
        foreach (int index in Artworks)
        {
            float d = contactSensors.Distance(transform.position, viewingAnchors[index]);
            if (d > distance || (nearest >= 0 && d == distance)) continue;
            nearest = index;
            distance = d;
        }
        if (nearest != exhibit)
        {
            if (exhibit >= 0)
            {
                if (adaptive == null) StopVoice("left_zone");
                Log("exit");
                RecordStudy("viewing_zone_exit");
                if (adaptive == null) RecordStudy("exhibit_departed", "left_zone");
            }
            exhibit = nearest;
            entered = Time.realtimeSinceStartup;
            contactDwell = 0f;
            if (exhibit >= 0)
            {
                Log("enter", titles[exhibit].Replace(",", ""));
                RecordStudy("viewing_zone_enter");
                if (adaptive == null) RecordStudy("exhibit_entered", "entered_viewing_area");
                if (exhibit == next && DirectionsVisible)
                {
                    if (adaptive == null) HideBaselineDirections("target_reached");
                    else adaptive.HideDirections("target_reached");
                }
            }
        }

        var signals = contactSensors.Sample(visitorView, transform.position, exhibit < 0 ? (Vector3?)null : viewingAnchors[exhibit],
            exhibit < 0 ? Vector3.zero : centers[exhibit], null, false, Mathf.Max(Time.unscaledDeltaTime, 0.0001f));
        contactDwell = signals.FacingExhibit && signals.Speed <= activeTiming.SettledSpeed ? contactDwell + Time.unscaledDeltaTime : 0f;
        if (contactDwell >= VisitDwell) CompleteStop("viewing_contact");
    }

    void UpdateBaseline(GuideCommand? command)
    {
        if (command.HasValue) HandleTourCommand(command.Value);
        if (baselineNarration.Finished) StopVoice("finished");
        float now = Time.realtimeSinceStartup;
        string decision = "available_on_request";
        if (exhibit >= 0 && !practice && policy == Policy.Fixed && !introduced.Contains(exhibit))
        {
            decision = "waiting_for_fixed_dwell";
            if (now - entered >= FixedDelay)
            {
                decision = "fixed_dwell";
                Speak(false, "automatic");
            }
        }
        if (now >= nextBaselineSample || baselineDecision != decision)
        {
            RecordStudy(baselineDecision == decision ? "context_sample" : "decision_changed", reason: decision);
            baselineDecision = decision;
            nextBaselineSample = now + 1f;
        }
    }

    void HandleTourCommand(GuideCommand command)
    {
        if (adaptive != null) adaptive.Handle(command);
        else
        {
            RecordStudy("user_action", userAction: command.ToString());
            switch (command)
            {
                case GuideCommand.Overview:
                case GuideCommand.Detail:
                    if (exhibit >= 0) Speak(command == GuideCommand.Detail, "request");
                    break;
                case GuideCommand.Pause:
                    if (baselineNarration.Pause()) RecordStudy("narration_pause", "user_pause");
                    break;
                case GuideCommand.Resume:
                    if (baselineNarration.Resume()) RecordStudy("narration_resume", "user_resume");
                    break;
                case GuideCommand.Stop:
                    if (exhibit >= 0) introduced.Add(exhibit);
                    StopVoice("user_stop");
                    break;
                case GuideCommand.SkipExhibit:
                    if (exhibit < 0) break;
                    introduced.Add(exhibit);
                    StopVoice("user_skip");
                    break;
                case GuideCommand.RequestNavigation:
                    if (next < 0) break;
                    bool shown = DrawRoute();
                    RecordStudy(shown ? "navigation_shown" : "navigation_unavailable", "user_request",
                        "navigation", "request", shown ? "visual" : "");
                    break;
                case GuideCommand.HideNavigation:
                    HideBaselineDirections("user_request");
                    break;
            }
        }
        if (command == GuideCommand.SkipExhibit) CompleteStop("user_skip");
    }

    void HideBaselineDirections(string reason, int? target = null)
    {
        if (!DirectionsVisible) return;
        ClearRoute();
        RecordStudy("navigation_hidden", reason, targetOverride: target);
    }

    void UpdateAdaptive(GuideCommand? command = null)
    {
        adaptive.Tick(visitorView, transform.position, exhibit, viewingAnchors, centers, next,
            Time.realtimeSinceStartup, Time.unscaledDeltaTime, command);
        if (command == GuideCommand.SkipExhibit) CompleteStop("user_skip");
    }

    void LocatePaintings()
    {
        for (int i=0;i<points.Length;i++) centers[i]=Point(i)+Facing(i)*14f;
        foreach (var renderer in FindObjectsOfType<MeshRenderer>())
        {
            var materials=renderer.sharedMaterials;
            for (int slot=0;slot<materials.Length;slot++)
            {
                var material=materials[slot];
                if (material == null || !material.name.StartsWith("painting ")) continue;
                if (!int.TryParse(material.name.Substring(9),out int id)) continue;
                int index=Array.IndexOf(paintingIds,id);
                if (index<0) continue;
                var filter=renderer.GetComponent<MeshFilter>();
                if (filter==null || filter.sharedMesh==null || slot>=filter.sharedMesh.subMeshCount) continue;
                centers[index]=renderer.transform.TransformPoint(filter.sharedMesh.GetSubMesh(slot).bounds.center);
                Debug.Log("Study artwork " + titles[index] + " at " + centers[index]);
            }
        }
    }

    Vector3 FloorTarget(int index)
    {
        Vector3 anchor=Point(index);
        Vector3 direction=Vector3.ProjectOnPlane(centers[index]-anchor,Vector3.up);
        if (!NavMesh.SamplePosition(anchor,out var start,12,NavMesh.AllAreas)) return anchor;
        float maxOffset = activeTiming == null ? 6f : Mathf.Min(6f, activeTiming.Proximity * activeTiming.UnitsPerMetre * 0.7f);
        Vector3 tip=start.position+Vector3.ClampMagnitude(direction*0.65f,maxOffset);
        if (NavMesh.Raycast(start.position,tip,out var wall,NavMesh.AllAreas))
            tip=Vector3.MoveTowards(wall.position,start.position,0.6f);
        return tip;
    }

    bool PlaceAtStart()
    {
        int first = Artworks[0];
        if (!NavMesh.SamplePosition(Point(first),out var target,12,NavMesh.AllAreas)) return false;
        var route = new NavMeshPath();
        foreach (float angle in new[] {0f,35f,-35f,70f,-70f,110f,-110f,180f})
        {
            var candidate = target.position - Quaternion.Euler(0,angle,0)*Facing(first)*28f;
            if (!NavMesh.SamplePosition(candidate,out var hit,5,NavMesh.AllAreas)) continue;
            var horizontal = new Vector2(hit.position.x,hit.position.z);
            bool safe = true;
            foreach (int index in Artworks)
                safe &= Vector2.Distance(horizontal,points[index]) > (activeTiming?.Proximity ?? 2f) * (activeTiming?.UnitsPerMetre ?? 6f) + 3f;
            if (!safe || !NavMesh.CalculatePath(hit.position,target.position,NavMesh.AllAreas,route) ||
                route.status != NavMeshPathStatus.PathComplete || route.corners.Length < 2) continue;
            if (!GetComponent<NavMeshAgent>().Warp(hit.position)) continue;
            visitor.FaceRoute(route.corners[1]-route.corners[0]);
            Debug.Log("Study start " + (char)('A'+set) + " at distance " + Vector2.Distance(horizontal,points[first]));
            return true;
        }
        return false;
    }

    float FindGalleryFloor()
    {
        foreach (var renderer in FindObjectsOfType<MeshRenderer>())
        {
            var materials = renderer.sharedMaterials;
            for (int i=0; i<materials.Length; i++)
            {
                if (materials[i] == null || !materials[i].name.StartsWith("floor",StringComparison.OrdinalIgnoreCase)) continue;
                var filter=renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || i >= filter.sharedMesh.subMeshCount) continue;
                var bounds=filter.sharedMesh.GetSubMesh(i).bounds;
                var t = renderer.transform;
                float y = t.TransformPoint(bounds.center).y
                    + Mathf.Abs(t.TransformVector(Vector3.right * bounds.extents.x).y)
                    + Mathf.Abs(t.TransformVector(Vector3.up * bounds.extents.y).y)
                    + Mathf.Abs(t.TransformVector(Vector3.forward * bounds.extents.z).y);
                Debug.Log("Gallery floor " + renderer.name + " at " + y);
                return y;
            }
        }
        Debug.LogWarning("Using gallery ground plane for floor markers");
        return 0f;
    }

    Mesh BuildChevron()
    {
        // Border and inset share a mesh, so the white edge stays visible under the gallery lights.
        var outline = new[] { new Vector3(0,0,1.8f),new Vector3(2.6f,0,-1.1f),
            new Vector3(2.2f,0,-1.25f),new Vector3(0,0,-0.28f),
            new Vector3(-2.2f,0,-1.25f),new Vector3(-2.6f,0,-1.1f) };
        var vertices = new Vector3[12];
        var colors = new Color32[12];
        var indices = new List<int>();
        for (int i=0;i<6;i++)
        {
            vertices[i]=outline[i];
            vertices[i+6]=outline[i]*0.88f;
            colors[i]=Color.white;
            colors[i+6]=Color.white;
            int j=(i+1)%6;
            indices.AddRange(new[]{i,j,j+6,i,j+6,i+6});
        }
        // Separate inset vertices keep the border white instead of interpolating into blue.
        var verts = new List<Vector3>(vertices);
        var tint = new List<Color32>(colors);
        for (int i=6;i<12;i++) { verts.Add(vertices[i]); tint.Add(new Color32(12,139,255,255)); }
        indices.AddRange(new[]{12,13,14,12,14,15,12,15,16,12,16,17});
        var mesh=new Mesh {name="Blue floor chevron"};
        mesh.SetVertices(verts); mesh.SetColors(tint); mesh.SetTriangles(indices,0);
        return mesh;
    }
    void ClearRoute()
    {
        if (arrows == null) return;
        arrows.SetActive(false);
        Destroy(arrows);
        arrows = null;
    }

    bool DrawRoute() => DrawRouteTo(next);

    bool DrawRouteTo(int target)
    {
        ClearRoute();
        if (target < 0) return false;
        var route = new NavMeshPath();
        if (!NavMesh.SamplePosition(FloorTarget(target),out var end,12,NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(transform.position,end.position,NavMesh.AllAreas,route) ||
            route.status != NavMeshPathStatus.PathComplete)
        {
            Log("route_unavailable");
            return false;
        }
        arrows = new GameObject("Floor directions");
        arrows.transform.SetParent(signs.transform);
        var corners = route.corners;
        for (int i=1; i<corners.Length; i++)
        {
            Vector3 delta = corners[i]-corners[i-1];
            if (delta.sqrMagnitude < 1) continue;
            Vector3 forward = Vector3.ProjectOnPlane(delta,Vector3.up).normalized;
            for (float step=Mathf.Min(4f,delta.magnitude/2); step<delta.magnitude; step+=8f)
            {
                Vector3 floor = corners[i-1]+delta.normalized*step;
                if (Vector3.Distance(floor,end.position)>3f) AddArrow(floor,forward);
            }
        }
        var towardArt=Vector3.ProjectOnPlane(centers[target]-end.position,Vector3.up);
        AddArrow(end.position,towardArt.sqrMagnitude>0.01f ? towardArt : Facing(target));
        return true;
    }

    void AddArrow(Vector3 floor,Vector3 forward)
    {
        var mark=new GameObject("Floor arrow");
        mark.transform.SetParent(arrows.transform,false);
        floor.y=floorHeight+0.12f;
        mark.transform.position=floor;
        mark.transform.rotation=Quaternion.LookRotation(forward);
        mark.AddComponent<MeshFilter>().sharedMesh=markerMesh;
        mark.AddComponent<MeshRenderer>().sharedMaterial=markerMaterial;
    }

    void CaptureRoute()
    {
        var cam=Camera.main;
        var target=RenderTexture.GetTemporary(960,540,24);
        var old=RenderTexture.active;
        var previous=cam.targetTexture;
        cam.targetTexture=target;
        cam.Render();
        RenderTexture.active=target;
        var image=new Texture2D(960,540,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,960,540),0,0);
        image.Apply();
        File.WriteAllBytes("Logs/route-"+(char)('A'+set)+".png",image.EncodeToPNG());
        cam.targetTexture=previous;
        RenderTexture.active=old;
        RenderTexture.ReleaseTemporary(target);
        Destroy(image);
    }

    void OnDestroy()
    {
        if (stage == Stage.Abort) AudioListener.pause = false;
        if (stage == Stage.Tour || stage == Stage.Abort) FinishTour("scene_closed");
        Destroy(markerMesh);
        Destroy(markerMaterial);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused) adaptive?.DisableVad("window_unfocused");
        if (stage == Stage.Tour && !practice) RecordStudy(focused ? "window_focused" : "window_unfocused");
    }

    void OnApplicationPause(bool paused)
    {
        if (paused) adaptive?.DisableVad("application_paused");
    }

    public Vector3 FormativeArtwork => centers[2];
    public Vector3 FormativeView => FloorTarget(2);
    public Vector3 FormativeJunction => Point(3) + Vector3.forward * 32;

    public void SetFormativeRoute(bool visible)
    {
        ClearTourRoute();
        if (!visible) return;
        signs = new GameObject("Formative direction cue");
        DrawRouteTo(2);
    }

    void OpenFormative()
    {
        var interview = GetComponent<FormativeStudy>();
        if (interview == null) interview = gameObject.AddComponent<FormativeStudy>();
        Panel(Stage.Setup);
        enabled = false;
        interview.Open(this);
    }

    void OpenFormativeCheck()
    {
        OpenFormative();
        gameObject.AddComponent<FormativeStudyCheck>();
    }

    public void CloseFormative()
    {
        SetFormativeRoute(false);
        setupTab = 2;
        enabled = true;
        Panel(Stage.Setup);
    }
    public bool PointerOverRequests()
    {
        var mouse = Input.mousePosition;
        var pointer = new Vector2(mouse.x, Screen.height - mouse.y);
        return stage == Stage.Walk ? SetupButton.Contains(pointer) : stage == Stage.Tour && GuidePanel.Contains(pointer);
    }

    static Rect SetupButton => new Rect(12, 105, 270, 44);

    Rect GuidePanel => new Rect(Screen.width - Mathf.Min(440, Screen.width / 2f) - 12, 80,
        Mathf.Min(440, Screen.width / 2f), Mathf.Min(adaptive == null ? 145 : 465, Screen.height - 92));

    bool DrawGuideControls()
    {
        GUILayout.BeginArea(GuidePanel);
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("TempoGuide");
        if (adaptive != null) DrawAdaptiveCue();
        GUILayout.BeginHorizontal();
        GUI.enabled = adaptive?.CanRequestExhibit ?? exhibit >= 0;
        if (GUILayout.Button("Overview [E]")) panelCommand = GuideCommand.Overview;
        if (GUILayout.Button(adaptive?.Brief == true ? "Brief recap [R]" : "Detail [R]")) panelCommand = GuideCommand.Detail;
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUI.enabled = PlaybackActive || PlaybackPaused;
        if (GUILayout.Button(PlaybackPaused ? "Resume [P]" : "Pause [P]"))
            panelCommand = PlaybackPaused ? GuideCommand.Resume : GuideCommand.Pause;
        if (GUILayout.Button("Stop [X]")) panelCommand = GuideCommand.Stop;
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUI.enabled = next >= 0 && adaptive?.GuideOff != true;
        if (GUILayout.Button(DirectionsVisible ? "Hide directions [N]" : "Directions [N]"))
            panelCommand = DirectionsVisible ? GuideCommand.HideNavigation : GuideCommand.RequestNavigation;
        GUI.enabled = exhibit >= 0;
        if (GUILayout.Button("Mark visited quietly [K]")) panelCommand = GuideCommand.SkipExhibit;
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        string finishLabel = testing ? "End test" : practice ? "Continue to Round 1" : "Finish and answer questions";
        bool finishClicked = GUILayout.Button(finishLabel);
        if (adaptive != null) DrawAdaptiveControls();
        GUILayout.EndVertical();
        GUILayout.EndArea();
        return finishClicked;
    }

    void DrawAdaptiveCue()
    {
        var invitationStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 23,
            wordWrap = true,
            alignment = TextAnchor.MiddleCenter
        };
        Color oldBackground = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.25f, 0.8f, 1f);
        invitationStyle.normal.textColor = Color.white;
        invitationStyle.hover.textColor = Color.white;
        invitationStyle.active.textColor = Color.white;
        switch (adaptive.Cue)
        {
            case GuideAction.OfferOverview:
                if (GUILayout.Button("Would you like a brief introduction?\nListen [E]", invitationStyle, GUILayout.MinHeight(104)))
                    panelCommand = GuideCommand.Overview;
                break;
            case GuideAction.OfferDetail:
                if (GUILayout.Button("Would you like more detail?\nListen [R]", invitationStyle, GUILayout.MinHeight(104)))
                    panelCommand = GuideCommand.Detail;
                break;
            case GuideAction.OfferNavigation:
                if (GUILayout.Button("Would you like directions?\nShow directions [N]", invitationStyle, GUILayout.MinHeight(104)))
                    panelCommand = GuideCommand.RequestNavigation;
                break;
        }
        GUI.backgroundColor = oldBackground;
        if (adaptive.Cue != GuideAction.Silent && GUILayout.Button("Dismiss")) panelCommand = GuideCommand.DismissCue;
    }

    void DrawAdaptiveControls()
    {
        GUILayout.BeginHorizontal();
        if (testing)
        {
            GUI.enabled = !adaptive.Brief;
            if (GUILayout.Button(adaptive.Brief ? "Brief mode" : "Less detail")) panelCommand = GuideCommand.LessDetail;
        }
        GUI.enabled = exhibit >= 0 && !adaptive.OptedOut;
        if (GUILayout.Button(adaptive.OptedOut ? "Exhibit reminders off" : "Mute exhibit reminders"))
            panelCommand = GuideCommand.ExhibitOptOut;
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        string snoozeLabel = adaptive.SnoozeRemaining > 0f
            ? "Snoozed (" + Mathf.CeilToInt(adaptive.SnoozeRemaining) + "s)" :
                "Snooze cues (" + Mathf.CeilToInt(adaptive.Timing.SnoozeDuration) + "s)";
        if (GUILayout.Button(snoozeLabel)) panelCommand = GuideCommand.Snooze;
        if (testing && GUILayout.Button(adaptive.GuideOff ? "Turn guide on" : "Turn guide off")) panelCommand = GuideCommand.ToggleGuide;
        GUILayout.EndHorizontal();

        if (!testing) return;
        GUILayout.Label("Optional microphone. Detects local voice activity. Only activity and timing are logged.");
        if (GUILayout.Button(adaptive.VadEnabled ? "Turn microphone off" : "Enable voice activity detection"))
            panelCommand = adaptive.VadEnabled ? GuideCommand.DisableVad : GuideCommand.EnableVad;
        GUILayout.Label(adaptive.MicrophoneStatus);
    }

    void DrawSetup()
    {
        GUILayout.Label("TempoGuide   |   Researcher setup");
        setupTab = GUILayout.Toolbar(setupTab,new[]{"Formal experiment","Test mode","Formative interview"});
        if (setupTab == 0)
        {
            GUILayout.Label("Anonymous participant code");
            participant = GUILayout.TextField(participant, 10);
            rehearsal = GUILayout.Toggle(rehearsal, "Rehearse all three rounds with test data");
            if (GUILayout.Button("Start or resume assigned session")) Begin();
        }
        else if (setupTab == 1)
        {
            testSet = GUILayout.Toolbar(testSet,new[]{"Set A","Set B","Set C"});
            testPolicy = GUILayout.Toolbar(testPolicy,new[]{"Reactive","Fixed","Adaptive"});
            if (GUILayout.Button("Start test")) BeginTest();
            if (lastTestLog.Length > 0)
            {
                GUILayout.Label("Last test log: " + Path.GetFileName(lastTestLog));
                if (GUILayout.Button("Copy log path")) GUIUtility.systemCopyBuffer = lastTestLog;
            }
        }
        else
        {
            GUILayout.Label("Six first-person scenarios and an interviewer notebook.\nOpen response first, then compare guide reactions.");
            if (GUILayout.Button("Open formative interview")) OpenFormative();
        }
        if (GUILayout.Button("Return to museum")) Panel(Stage.Walk);
    }

    void DrawSurvey()
    {
        GUI.enabled = !ratingsWritten;
        GUILayout.Label($"Round {round + 1} of 3   |   1 = strongly disagree, 7 = strongly agree");
        for (int i = 0; i < questions.Length; i++)
        {
            GUILayout.Label(questions[i]);
            answers[i] = GUILayout.Toolbar(answers[i] - 1, new[] {"1","2","3","4","5","6","7"}) + 1;
        }
        GUILayout.Space(10);
        GUILayout.Label("Which artwork would you recommend to a friend?");
        foreach (int index in Artworks)
            if (GUILayout.Toggle(recommended == index, titles[index])) recommended = index;
        GUILayout.Label("What detail made you choose it? You can say you do not remember.");
        recall = GUILayout.TextArea(recall, 1000, GUILayout.Height(65));
        GUI.enabled = SurveyComplete;
        if (GUILayout.Button(ratingsWritten ? "Retry saving round" : "Submit responses")) SaveRound();
        GUI.enabled = true;
    }

    void DrawTour()
    {
        if (testing) GUILayout.Label("TEST   " + (char)('A' + set) + " / " + policy + "    F2/F8/Enter: exit    F9: mark (" + markerCount + ")");
        else if (practice)
            GUILayout.Label((rehearsal ? "Practice | Adaptive. " : "Practice | ") +
                "Press N for directions. Stop and face the artwork for a moment. Press E to listen, P to pause or X to stop.");
        else GUILayout.Label(RoundHeading);
        GUILayout.Label($"{visited.Count}/{Artworks.Length} visited");
        if (CanFinishRound) GUILayout.Label("Press F8 or Enter to continue, or press Esc to click the button.");
        else if (finishRequestedEarly && !testing)
        {
            int remaining = Artworks.Length - visited.Count;
            GUILayout.Label($"Still to visit: {remaining}. Stop and face each artwork, or press K when near it.");
        }
        if (DirectionsVisible && next >= 0) GUILayout.Label("Follow the blue arrows to " + titles[next]);
        foreach (int index in Artworks)
            GUILayout.Label((visited.Contains(index) ? "[Visited] " : "") + titles[index]);
        if (exhibit >= 0) GUILayout.Label("Viewing: " + titles[exhibit]);
        if (adaptive?.WrappingUp == true) GUILayout.Label("Finishing narration…");
        else if (PlaybackPaused) GUILayout.Label("Narration paused");
        string caption = adaptive?.Caption ?? baselineNarration.Caption;
        if (caption.Length > 0) GUILayout.Label(caption);
    }

    string RoundHeading => $"Round {round + 1} of 3" + (rehearsal ? $" | Rehearsal: {policy}" : "");

    void OnGUI()
    {
        if (stage == Stage.Walk)
        {
            if (GUI.Button(SetupButton, "Open experiment setup [F2]")) Panel(Stage.Setup);
            return;
        }
        bool drawGuide = stage == Stage.Tour;
        float panelWidth = drawGuide ? Mathf.Min(570, Mathf.Max(130, GuidePanel.xMin - 24)) : Mathf.Min(570, Screen.width - 24);
        GUILayout.BeginArea(new Rect(12, drawGuide ? 80 : 12, panelWidth, Mathf.Max(180, Screen.height - (drawGuide ? 88 : 24))));
        GUILayout.BeginVertical(GUI.skin.box);
        switch (stage)
        {
            case Stage.Setup:
                DrawSetup();
                break;
            case Stage.Briefing:
                GUILayout.Label(RoundHeading);
                GUILayout.Label("Visit all three artworks in any order. Look as long as you like and decide whether to listen. When you finish, choose one artwork to recommend to a friend and describe a detail that made you choose it.");
                foreach (int index in Artworks) GUILayout.Label(titles[index]);
                GUILayout.Label("WASD: move   Mouse: look   N: directions   E: overview   R: detail\nP: pause or resume   X: stop   K: mark visited quietly   Esc: release mouse");
                if (GUILayout.Button("Start round")) StartRoute();
                if (GUILayout.Button("Back to setup")) Panel(Stage.Setup);
                break;
            case Stage.Tour:
                DrawTour();
                break;
            case Stage.Survey:
                DrawSurvey();
                break;
            case Stage.Saved:
                GUILayout.Label(round == 2 ? "All three rounds saved." : $"Round {round + 1} saved.");
                if (round < 2 && GUILayout.Button("Continue to next round")) Begin();
                if (GUILayout.Button("Copy saved log path")) GUIUtility.systemCopyBuffer = lastSavedLog;
                if (GUILayout.Button("Return to researcher setup")) Panel(Stage.Setup);
                break;
            case Stage.Abort:
                GUILayout.Label("End this attempt? The assigned round can be started again.");
                if (GUILayout.Button("End attempt")) AbortRound("researcher_abort");
                if (GUILayout.Button("Continue attempt")) { AudioListener.pause = false; Panel(abortFrom); }
                break;
        }
        if (error.Length > 0) GUILayout.Label(error);
        GUILayout.EndVertical();
        GUILayout.EndArea();
        if (drawGuide)
        {
            panelCommand = null;
            if (DrawGuideControls()) RequestTourFinish("button");
            else if (panelCommand.HasValue) HandleTourCommand(panelCommand.Value);
        }
    }
}
