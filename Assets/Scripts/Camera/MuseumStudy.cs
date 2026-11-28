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
    enum Stage { Walk, Setup, Tour, Survey, Saved }
    enum Policy { Reactive, Fixed, Adaptive }
    // Camera viewing anchors and yaw from Demo/Museum.cs, grouped by exhibit set.
    readonly Vector2[] points = { new Vector2(-40,0), new Vector2(-140,0), new Vector2(-49,-64),
        new Vector2(-150,-122), new Vector2(-261,-56), new Vector2(-171,-107),
        new Vector2(-130,-107), new Vector2(-248,67.5f), new Vector2(-238,-68) };
    readonly float[] yaw = { -90,90,180,180,-120,-120,120,0,180 };
    readonly string[] titles = { "Mona Lisa","The Last Supper","The Great Wave","The Scream",
        "Guernica","Impression, Sunrise","Wheatfield with Crows","The Birth of Venus","Travelers Among Mountains and Streams" };
    static readonly int[,] orders = { {0,1,2},{0,2,1},{1,0,2},{1,2,0},{2,0,1},{2,1,0} };
    static readonly int[] firstSets = {2,1,2,1,0,0};
    readonly HashSet<int> visited = new HashSet<int>();
    static readonly int[,] tourOrder = { {0,1,2}, {3,5,4}, {6,7,8} };
    int set, round, sequence, stationIndex;
    int next => stationIndex < 3 ? tourOrder[set,stationIndex] : -1;
    int setupTab, testSet, testPolicy;
    bool testing;
    readonly int[] paintingIds = {0,1,13,3,6,5,4,7,9};
    readonly Vector3[] centers = new Vector3[9];
    readonly Vector3[] viewingAnchors = new Vector3[9];
    GameObject signs, arrows;
    string studyFile;
    Vector3 Point(int index) => new Vector3(points[index].x, startPosition.y, points[index].y);
    Vector3 Facing(int index) => Quaternion.Euler(0,yaw[index],0) * Vector3.forward;
    readonly string[] questions = { "The guide interrupted what I wanted to do.",
        "I could get guidance when I wanted it.", "I could control when to listen and when to look quietly." };
    readonly int[] answers = { 0, 0, 0 };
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
    float entered;
    bool tourEnded;
    Vector3 startPosition;
    Material markerMaterial;
    Mesh markerMesh;
    float floorHeight;
    const float TriggerRadius = 12f;
    const float FixedDelay = 2f;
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
                signs = new GameObject("Study route");
                for (stationIndex = 0; stationIndex < 3; stationIndex++)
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
                }
                signs.SetActive(false);
                Destroy(signs);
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
        foreach (int group in new[]{1,2})
        foreach (Policy method in new[]{Policy.Reactive,Policy.Fixed,Policy.Adaptive})
        {
            testSet=group;
            testPolicy=(int)method;
            BeginTest();
            if (stage != Stage.Tour)
            { Debug.LogError("Could not start " + method + " test: " + error); FinishTriggerCheck(1); yield break; }
            Vector3 testStart = transform.position;
            visitor.enabled=false;
            if (DirectionsVisible) { Debug.LogError(method + " started with unsolicited arrows"); FinishTriggerCheck(1); yield break; }
            if (adaptive != null) UpdateAdaptive();
            MarkObservation();
            HandleTourCommand(GuideCommand.RequestNavigation);
            if (!DirectionsVisible || arrows.transform.childCount == 0)
            { Debug.LogError(method + " did not show directions on request"); FinishTriggerCheck(1); yield break; }
            HandleTourCommand(GuideCommand.HideNavigation);
            for (int station=0;station<3;station++)
            {
                int index=tourOrder[group,station];
                if (!NavMesh.SamplePosition(FloorTarget(index),out var hit,12,NavMesh.AllAreas) ||
                    !GetComponent<NavMeshAgent>().Warp(hit.position))
                { Debug.LogError("No walkable test position for " + titles[index]); FinishTriggerCheck(1); yield break; }
                Camera.main.transform.LookAt(centers[index]);
                if (method == Policy.Adaptive && station > 0)
                {
                    if (station == 1)
                    {
                        yield return new WaitForSecondsRealtime(adaptive.Timing.DepartureCandidate * 0.5f);
                        if (!adaptive.Paused)
                        { Debug.LogError("A brief excursion discarded paused narration"); FinishTriggerCheck(1); yield break; }
                    }
                    float expires = Time.realtimeSinceStartup + adaptive.Timing.ConfirmedDeparture + 2f;
                    yield return new WaitUntil(() => adaptive.Exhibit == index || Time.realtimeSinceStartup >= expires);
                    if (adaptive.Paused || adaptive.Playing)
                    { Debug.LogError("Confirmed departure kept the previous narration"); FinishTriggerCheck(1); yield break; }
                }
                yield return new WaitForSeconds(0.5f);
                if (visited.Contains(index) || exhibit!=index) { Debug.LogError("Premature visit or missed entry: "+titles[index]); FinishTriggerCheck(1); yield break; }
                if (method == Policy.Adaptive)
                {
                    float expires = Time.realtimeSinceStartup + adaptive.Timing.DirectionDwell + 4f;
                    yield return new WaitUntil(() => adaptive.Cue == GuideAction.OfferOverview || Time.realtimeSinceStartup >= expires);
                    if (voice.isPlaying || adaptive.Cue != GuideAction.OfferOverview)
                    { Debug.LogError("Expected a silent overview offer for " + titles[index]); FinishTriggerCheck(1); yield break; }
                    if (station == 0)
                    {
                        yield return new WaitForSecondsRealtime(adaptive.Timing.FocusedDwell - adaptive.Timing.DirectionDwell + 0.25f);
                        if (voice.isPlaying || adaptive.Cue != GuideAction.Silent)
                        { Debug.LogError("Focused viewing did not return to silence"); FinishTriggerCheck(1); yield break; }
                    }
                    adaptive.Handle(GuideCommand.Overview);
                    yield return null;
                    adaptive.Handle(GuideCommand.Pause);
                    yield return null;
                    if (!adaptive.Paused || voice.isPlaying)
                    { Debug.LogError("Adaptive pause did not preserve the interaction"); FinishTriggerCheck(1); yield break; }
                    adaptive.Handle(GuideCommand.Resume);
                    yield return null;
                }
                else
                {
                    yield return new WaitForSecondsRealtime(FixedDelay + 0.5f);
                    if (method == Policy.Reactive)
                    {
                        if (voice.isPlaying) { Debug.LogError("Reactive played before a request"); FinishTriggerCheck(1); yield break; }
                        HandleTourCommand(GuideCommand.Overview);
                        yield return null;
                    }
                }
                if (!voice.isPlaying || visited.Contains(index)) { Debug.LogError("Playback failed: "+titles[index]+" "+method); FinishTriggerCheck(1); yield break; }
                voice.time=voice.clip.length-0.25f;
                yield return new WaitForSeconds(1);
                if (!visited.Contains(index) || stationIndex!=station+1) { Debug.LogError("Completion failed: "+titles[index]); FinishTriggerCheck(1); yield break; }
                if (method != Policy.Adaptive) continue;
                if (adaptive.Cue != GuideAction.OfferDetail || voice.isPlaying)
                { Debug.LogError("Overview completion did not leave an optional silent detail offer"); FinishTriggerCheck(1); yield break; }
                adaptive.Handle(GuideCommand.Detail);
                yield return null;
                if (station == 0)
                {
                    adaptive.Handle(GuideCommand.Pause);
                    if (!adaptive.Paused)
                    { Debug.LogError("Could not pause detail before departure"); FinishTriggerCheck(1); yield break; }
                    continue;
                }
                adaptive.Handle(GuideCommand.Stop);
                if (adaptive.Playing || adaptive.Paused || voice.isPlaying)
                { Debug.LogError("Stop left a live narration"); FinishTriggerCheck(1); yield break; }
                if (station == 2)
                {
                    adaptive.Handle(GuideCommand.Snooze);
                    adaptive.Handle(GuideCommand.Overview);
                    if (!adaptive.Playing)
                    { Debug.LogError("A snoozed cue blocked explicitly requested narration"); FinishTriggerCheck(1); yield break; }
                    if (!GetComponent<NavMeshAgent>().Warp(testStart))
                    { Debug.LogError("No walkable position for the departure check"); FinishTriggerCheck(1); yield break; }
                    float departureDeadline = Time.realtimeSinceStartup + adaptive.Timing.ConfirmedDeparture + 2f;
                    yield return new WaitUntil(() => adaptive.Exhibit != index || Time.realtimeSinceStartup >= departureDeadline);
                    if (adaptive.Exhibit == index || adaptive.Timing.DepartureWrapUpMax > 0f && !adaptive.WrappingUp)
                    { Debug.LogError("Confirmed departure did not start wrapping up active narration"); FinishTriggerCheck(1); yield break; }
                    if (adaptive.WrappingUp)
                    {
                        adaptive.Handle(GuideCommand.Stop);
                        if (adaptive.Playing || adaptive.WrappingUp || voice.isPlaying)
                        { Debug.LogError("Stop did not cancel a departure wrap-up"); FinishTriggerCheck(1); yield break; }
                    }
                }
            }
            EndTest();
            if (stage!=Stage.Setup || setupTab!=1 || !CheckStudyEvents(lastTestLog, method))
            { Debug.LogError("Study did not return to test setup"); FinishTriggerCheck(1); yield break; }
        }
        Debug.Log("TRIGGER_CHECK_OK: three conditions, six stations across six sessions, shared navigation and event logs");
        FinishTriggerCheck(0);
    }

    static bool CheckStudyEvents(string file, Policy method)
    {
        bool marker = false, navigation = false, ended = false;
        int ownPlayback = 0, spontaneousPlayback = 0, id = 0;
        double lastTime = 0;
        foreach (string line in File.ReadLines(file))
        {
            var row = JsonUtility.FromJson<StudyEvent>(line);
            if (row.event_id != ++id || row.time_s < lastTime || row.condition != method.ToString()) return false;
            lastTime = row.time_s;
            marker |= row.kind == "observer_marker";
            navigation |= row.kind == "navigation_shown" && row.origin == "request";
            ended |= row.kind == "tour_end";
            if (row.kind != "narration_start") continue;
            if (row.audio_seconds <= 0 || string.IsNullOrEmpty(row.audio_asset)) return false;
            if (row.origin == "automatic") spontaneousPlayback++;
            else if (row.origin == "request") ownPlayback++;
        }
        return marker && navigation && ended && (method == Policy.Fixed ? spontaneousPlayback == 3 && ownPlayback == 0 :
            spontaneousPlayback == 0 && ownPlayback >= 3);
    }

    public static bool AuditNarration()
    {
        for (int group = 0; group < tourOrder.GetLength(0); group++)
        {
            float overview = 0, detail = 0;
            for (int station = 0; station < tourOrder.GetLength(1); station++)
            {
                int index = tourOrder[group, station];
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
            Debug.Log(FormattableString.Invariant($"STUDY_NARRATION_SET {(char)('A' + group)} overview={overview:F2}s detail={detail:F2}s"));
        }
        Debug.Log("STUDY_NARRATION_AUDIT_OK: shared assets for all conditions, nine artworks and eighteen clips");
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
        stage = next;
        visitor.enabled = next == Stage.Tour || next == Stage.Walk;
        Cursor.lockState = visitor.enabled ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !visitor.enabled;
    }

    void Begin()
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(participant, @"\A[Pp]?[0-9]{1,8}\z"))
        { error = "Enter a sequential anonymous code such as P001."; return; }
        if (!int.TryParse(participant.TrimStart('P','p'), out int number) || number < 1)
        { error = "Use a sequential participant code, for example P001."; return; }
        participant = "P" + number.ToString("D3");
        sequence = (number - 1) % 6;
        var folder = Path.Combine(Application.persistentDataPath, "TempoGuide");
        Directory.CreateDirectory(folder);
        studyFile = Path.Combine(folder, participant + "-completed.txt");
        round = File.Exists(studyFile) ? File.ReadAllLines(studyFile).Length : 0;
        if (round >= 3) { error = "All three rounds are complete for this participant."; return; }
        // Rotate sets independently across the six order rows and across blocks.
        set = (round + firstSets[sequence] + (number - 1) / 6) % 3;
        policy = (Policy)orders[sequence,round];
        testing = false;
        StartRoute(folder);
    }

    void BeginTest()
    {
        testing = true;
        set = testSet;
        policy = (Policy)testPolicy;
        round = 0;
        string folder = Path.Combine(Application.persistentDataPath, "TempoGuide-Test");
        Directory.CreateDirectory(folder);
        StartRoute(folder);
    }

    void StartRoute(string folder)
    {
        AdaptiveTiming timing = null;
        if (policy == Policy.Adaptive)
        {
            try
            {
                string timingPath = Path.Combine(Application.streamingAssetsPath, AdaptiveTimingFile.FileName);
                timing = AdaptiveTimingFile.Load(timingPath, visitor.GuideTiming);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException ||
                failure is Newtonsoft.Json.JsonException || failure is OverflowException)
            {
                error = AdaptiveTimingFile.FileName + ": " + failure.Message;
                Debug.LogWarning(error);
                return;
            }
        }

        visited.Clear();
        stationIndex = 0;
        if (!PlaceAtStart()) { error = "The start of this route is unavailable."; return; }
        path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".csv");
        File.WriteAllText(path, "participant,round,set,policy,time_s,event,exhibit,value\n");
        introduced.Clear();
        Array.Clear(answers, 0, answers.Length);
        exhibit = -1;
        markerCount = 0;
        tourEnded = false;
        error = "";

        studyEvents = new StudyEventLog(Path.ChangeExtension(path, ".study.jsonl"), testing ? "TEST" : participant,
            policy.ToString(), ((char)('A' + set)).ToString(), round + 1);
        string configuration = timing != null ? JsonUtility.ToJson(timing) :
            policy == Policy.Fixed ? "{\"fixed_delay_s\":" + FixedDelay.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}" : "{}";
        RecordStudy("tour_start", value: configuration);
        Log("round_start");
        Panel(Stage.Tour);
        signs = new GameObject("Study route");
        if (timing != null)
        {
            adaptive = new AdaptiveTourGuide(voice, transform.position, timing, studyEvents);
            adaptive.VisitCompleted += CompleteStop;
            adaptive.DirectionsRequested += DrawRoute;
            adaptive.DirectionsCleared += ClearRoute;
        }
    }

    void RecordStudy(string kind, string reason = "", string value = "", string origin = "", string channel = "",
        string userAction = "", string audioAsset = "", float audioSeconds = 0f)
    {
        studyEvents?.Write(new StudyEvent
        {
            kind = kind, reason = reason, value = value, origin = origin, channel = channel, user_action = userAction,
            exhibit_id = StudyEventLog.ExhibitId(exhibit), navigation_target_id = StudyEventLog.ExhibitId(next),
            audio_asset = audioAsset, audio_seconds = audioSeconds, position = transform.position,
            head_direction = visitorView != null ? visitorView.forward : Vector3.zero, paused = PlaybackPaused
        });
    }

    void Log(string kind, string value = "")
    {
        File.AppendAllText(path, string.Join(",", testing ? "TEST" : participant, (round+1).ToString(), ((char)(65+set)).ToString(), policy.ToString(),
            Time.realtimeSinceStartup.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
            kind, exhibit.ToString(), value) + "\n");
    }

    void CompleteStop(string reason) => CompleteStop(exhibit, reason);

    void CompleteStop(int index, string reason)
    {
        if (next < 0 || index != next || !visited.Add(index)) return;
        exhibit = index;
        Log("visited", reason);
        RecordStudy("visited", reason);
        if (adaptive == null) HideBaselineDirections("route_advanced");
        stationIndex++;
    }

    void EndTest()
    {
        FinishTour("test_end");
        Log("test_end");
        lastTestLog = Path.ChangeExtension(path, ".study.jsonl");
        Destroy(signs);
        arrows = null;
        setupTab = 1;
        Panel(Stage.Setup);
    }

    void EndGuide(string reason)
    {
        if (adaptive == null) { StopVoice(reason); return; }
        adaptive.Dispose();
        adaptive = null;
    }

    void FinishTour(string reason)
    {
        if (studyEvents == null || tourEnded) return;
        if (adaptive == null) HideBaselineDirections(reason);
        EndGuide(reason);
        RecordStudy("tour_end", reason);
        tourEnded = true;
    }

    void StopVoice(string reason)
    {
        if (!baselineNarration.Playing && !baselineNarration.Paused) return;
        string level = baselineNarration.Detail ? "detail" : "overview";
        baselineNarration.Stop();
        Log("narration_end", reason);
        RecordStudy("narration_end", reason, level);
        if (reason == "finished") RecordStudy("narration_completed", reason, level);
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
        if (stage == Stage.Walk && Input.GetKeyDown(KeyCode.F2)) Panel(Stage.Setup);
        if (stage != Stage.Tour) return;
        if (testing && (Input.GetKeyDown(KeyCode.F2) || Input.GetKeyDown(KeyCode.F8))) { EndTest(); return; }
        if (Input.GetKeyDown(KeyCode.F8) && visited.Count == 3)
        {
            FinishTour("round_end");
            Log("tour_end");
            Destroy(signs);
            Panel(Stage.Survey);
            return;
        }
        if (Input.GetKeyDown(KeyCode.F9)) MarkObservation();
        var command = ReadTourCommand();
        if (adaptive != null)
        {
            UpdateAdaptive(command);
            return;
        }
        UpdateBaseline(command);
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

    void UpdateBaseline(GuideCommand? command)
    {
        var position = new Vector2(transform.position.x, transform.position.z);
        int nearest = -1;
        float distance = TriggerRadius;
        for (int i = set * 3; i < set * 3 + 3; i++)
        {
            if (i != next && i != exhibit) continue;
            float d = Vector2.Distance(position, points[i]);
            if (d < distance) { nearest = i; distance = d; }
        }
        if (nearest != exhibit)
        {
            if (exhibit >= 0 && (baselineNarration.Playing || baselineNarration.Paused)) CompleteStop("left_after_narration_started");
            StopVoice("left_zone");
            if (exhibit >= 0) { Log("exit"); RecordStudy("exhibit_departed", "left_zone"); }
            exhibit = nearest;
            entered = Time.time;
            if (exhibit >= 0)
            {
                Log("enter", titles[exhibit].Replace(",", ""));
                RecordStudy("exhibit_entered");
            }
        }
        if (command.HasValue) HandleTourCommand(command.Value);
        if (exhibit < 0) return;
        if (baselineNarration.Finished)
        {
            StopVoice("finished");
            CompleteStop("narration_finished");
        }
        else if (policy == Policy.Fixed && !introduced.Contains(exhibit) && Time.time - entered >= FixedDelay)
            Speak(false, "automatic");
    }

    void HandleTourCommand(GuideCommand command)
    {
        if (adaptive != null) { adaptive.Handle(command); return; }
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
                if (exhibit < 0 || exhibit != next) break;
                introduced.Add(exhibit);
                Log("silence_requested");
                StopVoice("user_skip");
                CompleteStop("user_skip");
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

    void HideBaselineDirections(string reason)
    {
        if (!DirectionsVisible) return;
        ClearRoute();
        RecordStudy("navigation_hidden", reason);
    }

    void UpdateAdaptive(GuideCommand? command = null)
    {
        int nearby = -1;
        if (adaptive.Exhibit < 0)
        {
            float nearest = float.PositiveInfinity;
            for (int i = set * 3; i < set * 3 + 3; i++)
            {
                float distance = (viewingAnchors[i] - transform.position).sqrMagnitude;
                if (distance >= nearest || !adaptive.IsNear(transform.position, viewingAnchors[i])) continue;
                nearby = i;
                nearest = distance;
            }
        }

        int previous = exhibit;
        adaptive.Tick(visitorView, transform.position, nearby, viewingAnchors, centers, next,
            Time.realtimeSinceStartup, Time.unscaledDeltaTime, command);
        int current = adaptive.Exhibit;
        if (previous != current)
        {
            exhibit = previous;
            if (previous >= 0) Log("exit");
            exhibit = current;
            if (current >= 0) Log("enter", titles[current].Replace(",", ""));
        }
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
        Vector3 tip=start.position+Vector3.ClampMagnitude(direction*0.65f,6f);
        if (NavMesh.Raycast(start.position,tip,out var wall,NavMesh.AllAreas))
            tip=Vector3.MoveTowards(wall.position,start.position,0.6f);
        return tip;
    }

    bool PlaceAtStart()
    {
        int first = tourOrder[set,0];
        if (!NavMesh.SamplePosition(Point(first),out var target,12,NavMesh.AllAreas)) return false;
        var route = new NavMeshPath();
        foreach (float angle in new[] {0f,35f,-35f,70f,-70f,110f,-110f,180f})
        {
            var candidate = target.position - Quaternion.Euler(0,angle,0)*Facing(first)*28f;
            if (!NavMesh.SamplePosition(candidate,out var hit,5,NavMesh.AllAreas)) continue;
            var horizontal = new Vector2(hit.position.x,hit.position.z);
            bool safe = true;
            for (int i=first;i<first+3;i++) safe &= Vector2.Distance(horizontal,points[i]) > TriggerRadius+3;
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

    bool DrawRoute()
    {
        ClearRoute();
        if (next < 0) return false;
        var route = new NavMeshPath();
        if (!NavMesh.SamplePosition(FloorTarget(next),out var end,12,NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(transform.position,end.position,NavMesh.AllAreas,route) ||
            route.status != NavMeshPathStatus.PathComplete)
        {
            if (!string.IsNullOrEmpty(path)) Log("route_unavailable");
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
        var towardArt=Vector3.ProjectOnPlane(centers[next]-end.position,Vector3.up);
        AddArrow(end.position,towardArt.sqrMagnitude>0.01f ? towardArt : Facing(next));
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
        FinishTour("scene_closed");
        Destroy(markerMesh);
        Destroy(markerMaterial);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused) adaptive?.DisableVad("window_unfocused");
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
        if (signs != null) { signs.SetActive(false); Destroy(signs); }
        if (!visible) return;
        set = 0;
        stationIndex = 2;
        signs = new GameObject("Formative direction cue");
        DrawRoute();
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
        return stage == Stage.Tour && GuidePanel.Contains(pointer);
    }

    Rect GuidePanel => new Rect(Screen.width - Mathf.Min(350, Screen.width / 2f) - 12, 80,
        Mathf.Min(350, Screen.width / 2f), Mathf.Min(adaptive == null ? 120 : 320, Screen.height - 92));

    void DrawGuideControls()
    {
        GUILayout.BeginArea(GuidePanel);
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("TempoGuide");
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
        GUI.enabled = adaptive?.CanSkipExhibit ?? (exhibit >= 0 && exhibit == next);
        if (GUILayout.Button("Skip exhibit [K]")) panelCommand = GuideCommand.SkipExhibit;
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        if (adaptive != null) DrawAdaptiveControls();
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    void DrawAdaptiveControls()
    {
        switch (adaptive.Cue)
        {
            case GuideAction.OfferOverview: GUILayout.Label("Would you like a brief introduction?"); break;
            case GuideAction.OfferDetail: GUILayout.Label("Would you like to hear more about this artwork?"); break;
            case GuideAction.OfferNavigation: GUILayout.Label("Would you like directions to the next artwork?"); break;
        }
        if (adaptive.Cue != GuideAction.Silent && GUILayout.Button("Dismiss")) panelCommand = GuideCommand.DismissCue;

        GUILayout.BeginHorizontal();
        GUI.enabled = !adaptive.Brief;
        if (GUILayout.Button(adaptive.Brief ? "Brief mode" : "Less detail")) panelCommand = GuideCommand.LessDetail;
        GUI.enabled = exhibit >= 0 && !adaptive.OptedOut;
        if (GUILayout.Button(adaptive.OptedOut ? "Exhibit reminders off" : "Never for this exhibit"))
            panelCommand = GuideCommand.ExhibitOptOut;
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        string snoozeLabel = adaptive.SnoozeRemaining > 0f
            ? "Snoozed (" + Mathf.CeilToInt(adaptive.SnoozeRemaining) + "s)" :
                "Snooze cues (" + Mathf.CeilToInt(adaptive.Timing.SnoozeDuration) + "s)";
        if (GUILayout.Button(snoozeLabel)) panelCommand = GuideCommand.Snooze;
        if (GUILayout.Button(adaptive.GuideOff ? "Turn guide on" : "Turn guide off")) panelCommand = GuideCommand.ToggleGuide;
        GUILayout.EndHorizontal();

        GUILayout.Label("Optional microphone. Detects local voice activity. Only activity and timing are logged.");
        if (GUILayout.Button(adaptive.VadEnabled ? "Turn microphone off" : "Enable voice activity detection"))
            panelCommand = adaptive.VadEnabled ? GuideCommand.DisableVad : GuideCommand.EnableVad;
        GUILayout.Label(adaptive.MicrophoneStatus);
    }

    void OnGUI()
    {
        if (stage == Stage.Walk) { GUI.Box(new Rect(12, 105, 210, 30), "F2  |  Experiment setup"); return; }
        bool drawGuide = stage == Stage.Tour;
        float panelWidth = drawGuide ? Mathf.Min(570, Mathf.Max(130, GuidePanel.xMin - 24)) : Mathf.Min(570, Screen.width - 24);
        GUILayout.BeginArea(new Rect(12, drawGuide ? 80 : 12, panelWidth, 470));
        GUILayout.BeginVertical(GUI.skin.box);
        if (stage == Stage.Setup)
        {
            GUILayout.Label("TempoGuide   |   Researcher setup");
            setupTab = GUILayout.Toolbar(setupTab,new[]{"Formal experiment","Test mode","Formative interview"});
            if (setupTab == 0)
            {
                GUILayout.Label("Anonymous participant code");
                participant = GUILayout.TextField(participant, 32);
                if (GUILayout.Button("Start next assigned round")) Begin();
            }
            else if (setupTab == 1)
            {
                testSet=GUILayout.Toolbar(testSet,new[]{"Set A","Set B","Set C"});
                testPolicy=GUILayout.Toolbar(testPolicy,new[]{"Reactive","Fixed","Adaptive"});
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
            GUILayout.Label(error);
            if (GUILayout.Button("Return to museum")) Panel(Stage.Walk);
        }
        else if (stage == Stage.Tour)
        {
            if (testing) GUILayout.Label("TEST   " + (char)(65+set) + " / " + policy + "    F2: switch test    F9: mark observation (" + markerCount + ")");
            GUILayout.Label(visited.Count + "/3 visited" + (visited.Count == 3 ? "   F8: finish round" : ""));
            if (next >= 0) GUILayout.Label((DirectionsVisible ? "Follow the blue arrows to " : "Next artwork: ") + titles[next]);
            if (exhibit >= 0) GUILayout.Label(titles[exhibit]);
            if (adaptive?.WrappingUp == true) GUILayout.Label("Finishing narration…");
            else if (PlaybackPaused) GUILayout.Label("Narration paused");
            string caption = adaptive?.Caption ?? baselineNarration.Caption;
            if (caption.Length > 0) GUILayout.Label(caption);
        }
        else if (stage == Stage.Survey)
        {
            GUILayout.Label("Round questionnaire   |   1 = strongly disagree, 7 = strongly agree");
            for (int i = 0; i < questions.Length; i++)
            {
                GUILayout.Label(questions[i]);
                answers[i] = GUILayout.Toolbar(answers[i]-1, new[] {"1","2","3","4","5","6","7"})+1;
            }
            GUI.enabled = Array.TrueForAll(answers, n => n > 0);
            if (GUILayout.Button("Submit"))
            {
                Log("ratings", string.Join("|", answers));
                RecordStudy("ratings", value: string.Join("|", answers));
                File.AppendAllText(studyFile, Path.GetFileName(path) + Environment.NewLine);
                Panel(Stage.Saved);
            }
            GUI.enabled = true;
        }
        else
        {
            GUILayout.Label("Round saved: " + path);
            if (GUILayout.Button("Next round")) Panel(Stage.Setup);
            if (GUILayout.Button("Return to museum")) Panel(Stage.Walk);
        }
        GUILayout.EndVertical();
        GUILayout.EndArea();
        if (drawGuide)
        {
            panelCommand = null;
            DrawGuideControls();
            if (panelCommand.HasValue) HandleTourCommand(panelCommand.Value);
        }
    }
}
