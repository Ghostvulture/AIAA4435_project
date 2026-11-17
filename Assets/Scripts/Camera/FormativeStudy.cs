using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Facilitator-controlled stimuli for Phase 1, with separate records from tour experiments.</summary>
public sealed class FormativeStudy : MonoBehaviour
{
    [Serializable] public sealed class Response
    {
        public bool baselineSeen, completed;
        public bool[] shown = new bool[3];
        public string open = "", preference = "", interpretation = "", repair = "", memo = "";
        public int[] order;
    }

    [Serializable] public sealed class Interview
    {
        public string protocol = "Formative PDF / desktop stimuli v1";
        public string id, createdUtc, status = "in_progress";
        public string background = "", language = "Chinese";
        public bool participationConsent, externalRecordingConsent;
        public int scenario;
        public Response[] responses = new Response[6];
        public string[] closing = new string[6];
    }

    [Serializable] public sealed class EventRecord
    {
        public string utc, scenario, action, value;
        public float elapsedSeconds, audioSeconds;
        public bool guideSpeaking, conversationSpeaking;
    }

    static readonly int[,] permutations = { {0,1,2}, {0,2,1}, {1,0,2}, {1,2,0}, {2,0,1}, {2,1,0} };
    MuseumStudy museum;
    DesktopMuseumController visitor;
    NavMeshAgent agent;
    AudioSource guide, conversation;
    AudioClip overview, detail, wrap, navigation, invitation, visitorLine, companionLine;
    Vector3 viewPoint, arrivalPoint, departurePoint, junction;
    string recordFile, eventFile, message = "", cue = "", subtitle = "", idInput = "F001";
    string backgroundInput = "", languageInput = "Chinese";
    bool consent, recordingConsent, panel = true, dirty;
    float sessionStart, lastSave, playbackRate = 1;
    Vector2 scroll;
    Font uiFont;
    GUISkin interviewSkin;
    bool requestedAudio;
    public bool RequestedAudioPlaying => requestedAudio && guide.isPlaying;
    public Rect CueButtonRect => new Rect(Mathf.Max(12, Screen.width - 380), Screen.height - 154,
        Mathf.Min(360, Screen.width - 24), 68);
    public Interview Data { get; private set; }
    public bool Playing { get; private set; }
    public bool HasCue => cue.Length > 0;
    public string RecordFile => recordFile;
    public string Error => message;
    public bool ComparisonsUnlocked => Data != null && Data.scenario < 6 &&
        Current.baselineSeen && !string.IsNullOrWhiteSpace(Current.open);
    Response Current => Data.responses[Data.scenario];

    public void Open(MuseumStudy owner)
    {
        museum = owner;
        visitor = GetComponent<DesktopMuseumController>();
        agent = GetComponent<NavMeshAgent>();
        visitor.enabled = false;
        if (guide == null)
        {
            guide = gameObject.AddComponent<AudioSource>();
            conversation = gameObject.AddComponent<AudioSource>();
            conversation.panStereo = -0.3f;
            uiFont = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 18);
        }
        enabled = true;
        panel = true;
        SetPointer();
        try
        {
            overview = Load("overview");
            detail = Resources.Load<AudioClip>("StudyNarration/2_detail");
            if (detail == null) throw new InvalidOperationException("Missing Great Wave detail audio.");
            wrap = Load("wrap"); navigation = Load("navigation"); invitation = Load("invitation");
            visitorLine = Load("visitor"); companionLine = Load("companion");
            viewPoint = Walkable(museum.FormativeView);
            Vector3 forward = Vector3.ProjectOnPlane(museum.FormativeArtwork - viewPoint, Vector3.up).normalized;
            arrivalPoint = Walkable(viewPoint - forward * 20);
            departurePoint = Walkable(viewPoint - forward * 14 + Vector3.Cross(Vector3.up, forward) * 6);
            junction = Walkable(museum.FormativeJunction);
            ValidatePath(arrivalPoint, viewPoint);
            ValidatePath(viewPoint, departurePoint);
            message = "";
        }
        catch (Exception e) { message = e.Message; Debug.LogException(e); }
    }

    AudioClip Load(string name)
    {
        var clip = Resources.Load<AudioClip>("Formative/" + name);
        if (clip == null) throw new InvalidOperationException("Missing formative audio: " + name);
        return clip;
    }

    Vector3 Walkable(Vector3 position)
    {
        if (!NavMesh.SamplePosition(position, out var hit, 12, NavMesh.AllAreas))
            throw new InvalidOperationException("No walkable stimulus location at " + position);
        return hit.position;
    }

    NavMeshPath ValidatePath(Vector3 from, Vector3 to)
    {
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            throw new InvalidOperationException("Stimulus movement crosses an unreachable location.");
        return path;
    }

    public bool BeginInterview(string id, string background, string language, bool permission, bool recording, bool check = false)
    {
        if (!permission) { message = "开始前请确认参与者同意参与和记录访谈笔记。"; return false; }
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[Ff][0-9]{1,6}\z"))
        { message = "匿名编号格式为 F001。"; return false; }
        if (overview == null || detail == null) { message = "音频尚未准备好。"; return false; }
        int number = int.Parse(id.Substring(1));
        if (number == 0) { message = "编号从 F001 开始。"; return false; }
        string folder = Path.Combine(Application.persistentDataPath, check ? "TempoGuide-Formative-Test" : "TempoGuide-Formative");
        Directory.CreateDirectory(folder);
        recordFile = Path.Combine(folder, id.ToUpperInvariant() + ".json");
        if (File.Exists(recordFile))
        { message = "该编号已有记录，请选择恢复已有访谈，或使用新的编号。"; return false; }
        eventFile = Path.ChangeExtension(recordFile, ".events.jsonl");
        Data = new Interview { id = id.ToUpperInvariant(), createdUtc = DateTime.UtcNow.ToString("o"),
            background = background, language = language, participationConsent = permission, externalRecordingConsent = recording };
        for (int i = 0; i < 6; i++) Data.responses[i] = new Response { order = Order(number, i) };
        for (int i = 0; i < 6; i++) Data.closing[i] = "";
        playbackRate = check ? 3 : 1;
        sessionStart = Time.realtimeSinceStartup;
        panel = true;
        Save();
        Record("session_start", Data.protocol);
        return true;
    }

    public static int[] Order(int number, int scenario)
    {
        if (scenario < 2) return (number + scenario) % 2 == 0 ? new[] {1,0} : new[] {0,1};
        int row = (number - 1 + scenario - 2) % 6;
        return new[] { permutations[row,0], permutations[row,1], permutations[row,2] };
    }

    void ResumeInterview()
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(idInput, @"\A[Ff][0-9]{1,6}\z"))
        { message = "匿名编号格式为 F001。"; return; }
        try
        {
            recordFile = Path.Combine(Application.persistentDataPath, "TempoGuide-Formative", idInput.ToUpperInvariant() + ".json");
            var restored = JsonUtility.FromJson<Interview>(File.ReadAllText(recordFile));
            if (restored.responses == null || restored.responses.Length != 6 || restored.scenario < 0 || restored.scenario > 6)
                throw new InvalidDataException("访谈文件结构无效。");
            Data = restored;
            eventFile = Path.ChangeExtension(recordFile, ".events.jsonl");
            sessionStart = Time.realtimeSinceStartup;
            Record("session_resumed", Data.status);
            message = "已恢复。";
        }
        catch (Exception e) { message = "恢复失败，请检查文件。" + e.Message; }
    }

    public void Save()
    {
        if (Data == null) return;
        try
        {
            string temporary = recordFile + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(Data, true), new UTF8Encoding(false));
            if (File.Exists(recordFile)) File.Replace(temporary, recordFile, recordFile + ".bak");
            else File.Move(temporary, recordFile);
            dirty = false;
            lastSave = Time.realtimeSinceStartup;
        }
        catch (Exception e) { message = "保存失败，请先处理磁盘问题。" + e.Message; Debug.LogException(e); }
    }

    void Record(string action, string value = "")
    {
        if (Data == null) return;
        var entry = new EventRecord { utc = DateTime.UtcNow.ToString("o"),
            scenario = Data.scenario < 6 ? ((char)('A' + Data.scenario)).ToString() : "closing",
            action = action, value = value, elapsedSeconds = Time.realtimeSinceStartup - sessionStart, audioSeconds = guide.time,
            guideSpeaking = guide.isPlaying, conversationSpeaking = conversation.isPlaying };
        try { File.AppendAllText(eventFile, JsonUtility.ToJson(entry) + "\n", new UTF8Encoding(false)); }
        catch (Exception e) { message = "事件记录失败。" + e.Message; Debug.LogException(e); }
    }

    public bool Play(int option)
    {
        if (Data == null || Data.scenario >= 6 || Playing || Data.status == "complete") return false;
        if (option >= 0 && (!ComparisonsUnlocked || Array.IndexOf(Current.order, option) < 0)) return false;
        museum.SetFormativeRoute(false);
        guide.Stop(); conversation.Stop();
        requestedAudio = false;
        message = cue = subtitle = "";
        panel = false;
        Playing = true;
        SetPointer();
        Record("stimulus_started", option < 0 ? "baseline" : FormativeProtocol.Options[Data.scenario][option]);
        StartCoroutine(GuardPlayback(Stimulus(option), option));
        return true;
    }

    IEnumerator GuardPlayback(IEnumerator routine, int option)
    {
        while (true)
        {
            bool more;
            try { more = routine.MoveNext(); }
            catch (Exception e) { message = e.Message; Debug.LogException(e); break; }
            if (!more)
            {
                if (option < 0) Current.baselineSeen = true;
                else Current.shown[option] = true;
                Record("stimulus_finished", option.ToString());
                Save();
                break;
            }
            yield return routine.Current;
        }
        if (!requestedAudio) guide.Stop();
        conversation.Stop();
        Playing = false;
        // Keep a clean frozen frame for the open question; F2 reveals the private notebook.
        SetPointer();
    }

    void Pose(Vector3 point, Vector3 lookAt)
    {
        if (!agent.Warp(point)) throw new InvalidOperationException("Could not position visitor.");
        Camera.main.transform.LookAt(lookAt);
    }

    void StartAudio(AudioSource source, AudioClip clip, float offset = 0)
    {
        source.Stop(); source.clip = clip; source.pitch = playbackRate;
        source.time = offset; source.Play();
        Record(source == guide ? "guide_started" : "conversation_started", clip.name);
    }

    IEnumerator Hold(float seconds)
    {
        float elapsed = 0;
        while (elapsed < seconds) { elapsed += Time.unscaledDeltaTime * playbackRate; yield return null; }
    }

    IEnumerator Move(Vector3 from, Vector3 to, float seconds, Vector3 lookAt)
    {
        var route = ValidatePath(from, to);
        float length = 0;
        for (int i = 1; i < route.corners.Length; i++) length += Vector3.Distance(route.corners[i-1], route.corners[i]);
        float elapsed = 0;
        while (elapsed < seconds)
        {
            float remaining = length * Mathf.Clamp01(elapsed / seconds);
            Vector3 position = to;
            for (int i = 1; i < route.corners.Length; i++)
            {
                float leg = Vector3.Distance(route.corners[i-1], route.corners[i]);
                if (remaining <= leg) { position = Vector3.Lerp(route.corners[i-1], route.corners[i], remaining / Mathf.Max(leg,0.001f)); break; }
                remaining -= leg;
            }
            Pose(position, lookAt);
            elapsed += Time.unscaledDeltaTime * playbackRate;
            yield return null;
        }
        Pose(to, lookAt);
    }

    IEnumerator Observe(Vector3 point, Vector3 lookAt, float seconds, float degrees = 5)
    {
        Pose(point, lookAt);
        Quaternion initial = Camera.main.transform.rotation;
        float elapsed = 0;
        while (elapsed < seconds)
        {
            Camera.main.transform.rotation = initial * Quaternion.Euler(0, Mathf.Sin(elapsed * 0.9f) * degrees, 0);
            elapsed += Time.unscaledDeltaTime * playbackRate;
            yield return null;
        }
    }

    IEnumerator Stimulus(int option)
    {
        int scene = Data.scenario;
        Vector3 artwork = museum.FormativeArtwork;
        Pose(viewPoint, artwork);
        if (scene == 0)
        {
            yield return Move(arrivalPoint, viewPoint, 4, artwork);
        }
        else if (scene == 1)
        {
            StartAudio(guide, overview);
            yield return Hold(overview.length);
            guide.Stop();
        }
        else if (scene == 2)
        {
            yield return Observe(viewPoint, artwork + Vector3.right * 2, 5);
        }
        else if (scene == 3)
        {
            StartAudio(guide, detail);
            yield return Hold(6);
            yield return Move(viewPoint, Vector3.Lerp(viewPoint, departurePoint, 0.08f), 0.6f, departurePoint);
        }
        else if (scene == 4)
        {
            Vector3 side = Walkable(junction + Vector3.right * 6);
            Vector3 ahead = junction + Vector3.right * 25 + Vector3.down * 8;
            yield return Observe(junction, ahead, 3, 30);
            yield return Move(junction, side, 2, side + Vector3.forward * 15);
            yield return Move(side, junction, 2, ahead);
        }
        else
        {
            subtitle = "Visitor: What do you notice about the boats?";
            StartAudio(conversation, visitorLine);
            yield return Hold(visitorLine.length + 0.4f);
            subtitle = "Companion: They look so small beside that wave. I wonder where they are going.";
            StartAudio(conversation, companionLine);
            yield return Hold(0.8f);
        }
        if (option < 0) yield break;
        Record("decision_point", FormativeProtocol.Options[scene][option]);
        if (scene == 0)
        {
            yield return Hold(1.5f);
            if (option == 0) { StartAudio(guide, overview); yield return Hold(overview.length); }
            else { cue = "Would you like a brief introduction?"; yield return Hold(5); }
        }
        else if (scene == 1)
        {
            if (option == 0) { StartAudio(guide, detail); yield return Hold(detail.length); }
            else { cue = "Would you like more detail?"; yield return Hold(5); }
        }
        else if (scene == 2)
        {
            if (option == 0) { StartAudio(guide, detail); yield return Hold(detail.length); }
            else
            {
                if (option == 2) cue = "Details available";
                yield return Observe(viewPoint, artwork + Vector3.right * 2, 6);
            }
        }
        else if (scene == 3)
        {
            if (option == 1) guide.Stop();
            if (option == 2) StartAudio(guide, wrap);
            yield return Move(transform.position, departurePoint, 4, departurePoint + Vector3.forward * 12);
            if (option == 0) yield return Hold(Mathf.Max(0, detail.length - guide.time));
            if (option == 2)
            {
                yield return Hold(Mathf.Max(0, wrap.length - guide.time));
                cue = "Resume the explanation later";
                Record("deferred_audio", "StudyNarration/2_detail @ 6.6 seconds");
            }
        }
        else if (scene == 4)
        {
            if (option == 0) { StartAudio(guide, navigation); yield return Hold(navigation.length); }
            else { if (option == 1) museum.SetFormativeRoute(true); yield return Hold(6); }
        }
        else
        {
            if (option == 0) StartAudio(guide, overview);
            if (option == 2) cue = "Additional information available";
            yield return Hold(Mathf.Max(0, companionLine.length - 0.8f));
            subtitle = "";
            if (option == 0) yield return Hold(Mathf.Max(0, overview.length - guide.time));
            if (option == 1)
            {
                yield return Hold(1.5f);
                StartAudio(guide, invitation);
                yield return Hold(invitation.length);
            }
        }
    }

    public bool Advance()
    {
        if (Data == null || Playing || Data.scenario >= 6) return false;
        if (!ComparisonsUnlocked || string.IsNullOrWhiteSpace(Current.preference) || string.IsNullOrWhiteSpace(Current.interpretation))
        { message = "请记录自由回答、比较后的偏好和理由，以及线索解释。"; return false; }
        foreach (int version in Current.order)
            if (!Current.shown[version]) { message = "请先完整展示该情境的所有比较版本。"; return false; }
        Current.completed = true;
        Record("scenario_completed");
        Data.scenario++;
        cue = subtitle = message = "";
        museum.SetFormativeRoute(false);
        scroll = Vector2.zero;
        Save();
        return true;
    }

    public bool Finish()
    {
        if (Data == null || Data.scenario != 6) return false;
        foreach (string answer in Data.closing)
            if (string.IsNullOrWhiteSpace(answer)) { message = "请记录 X1–X4 和 W1–W2 的回答。"; return false; }
        Data.status = "complete";
        Record("session_completed");
        Save();
        return true;
    }

    void SetPointer()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = panel || cue.Length > 0 || requestedAudio;
    }

    public bool AcceptCue()
    {
        if (cue.Length == 0 || Data == null || Data.scenario >= 6 || panel) return false;
        int scene = Data.scenario;
        Record("cue_accepted", cue);
        cue = "";
        requestedAudio = true;
        StartAudio(guide, scene == 0 ? overview : detail, scene == 3 ? 6.6f : 0);
        SetPointer();
        return true;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F2))
        {
            if (Playing || requestedAudio) CancelPlayback();
            panel = !panel;
            SetPointer();
        }
        if (requestedAudio && !guide.isPlaying)
        {
            requestedAudio = false;
            Record("requested_audio_finished");
        }
        SetPointer();
        if (dirty && Time.realtimeSinceStartup - lastSave > 2) Save();
    }

    void CancelPlayback()
    {
        StopAllCoroutines();
        Record("stimulus_interrupted", "facilitator");
        guide.Stop(); conversation.Stop();
        requestedAudio = false;
        Playing = false;
        cue = subtitle = "";
        museum.SetFormativeRoute(false);
    }

    void Close()
    {
        if (Playing || requestedAudio) CancelPlayback();
        Save();
        enabled = false;
        museum.CloseFormative();
    }

    void OnApplicationQuit() { Save(); }
    void OnApplicationFocus(bool focused) { if (!focused) Save(); }

    string Field(string label, string value, int lines = 2)
    {
        GUILayout.Label(label);
        string result = GUILayout.TextArea(value ?? "", GUILayout.Width(Mathf.Min(1120, Screen.width - 36) - 40),
            GUILayout.MinHeight(lines * 21 + 12));
        if (result != value) dirty = true;
        return result;
    }

    void OnGUI()
    {
        GUISkin previous = GUI.skin;
        if (interviewSkin == null)
        {
            interviewSkin = Instantiate(previous);
            interviewSkin.font = uiFont;
            foreach (var style in new[] { interviewSkin.label, interviewSkin.textArea, interviewSkin.textField,
                interviewSkin.button, interviewSkin.toggle, interviewSkin.box })
            {
                style.fontSize = 14;
                style.wordWrap = true;
                style.fixedWidth = 0;
                style.fixedHeight = 0;
                style.stretchWidth = true;
            }
            interviewSkin.textArea.padding = new RectOffset(8,8,6,6);
            interviewSkin.button.padding = new RectOffset(10,10,7,7);
        }
        GUI.skin = interviewSkin;
        if (!panel)
        {
            if (subtitle.Length > 0) GUI.Box(new Rect(Screen.width * 0.12f, Screen.height - 102, Screen.width * 0.76f, 65), subtitle);
            if (cue.Length > 0)
            {
                var buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 17 };
                if (GUI.Button(CueButtonRect, cue + "\nClick to listen", buttonStyle)) AcceptCue();
            }
            else if (requestedAudio && GUI.Button(CueButtonRect, "Playing explanation\nClick to stop"))
            {
                guide.Stop();
                requestedAudio = false;
                Record("requested_audio_stopped");
            }
            GUI.skin = previous;
            return;
        }
        GUILayout.BeginArea(new Rect(18,18,Mathf.Min(1120,Screen.width-36),Screen.height-36), GUI.skin.box);
        scroll = GUILayout.BeginScrollView(scroll, false, false);
        GUILayout.Label("TempoGuide · 形成性访谈主持面板    F2 隐藏 / 显示");
        GUILayout.Label("桌面第一人称情境演示。播放时请让参与者只看场景；打开此面板前请主持人接回屏幕。");
        if (Data == null)
        {
            GUILayout.Label(FormativeProtocol.Opening);
            idInput = Field("匿名编号", idInput, 1);
            backgroundInput = Field("VR 使用经历 / 博物馆与语音导览习惯", backgroundInput);
            languageInput = Field("访谈语言", languageInput, 1);
            consent = GUILayout.Toggle(consent, "参与者已同意参与并记录访谈笔记");
            recordingConsent = GUILayout.Toggle(recordingConsent, "参与者另行同意外部录音（本程序只记录笔记与播放事件）");
            if (GUILayout.Button("开始新访谈")) BeginInterview(idInput, backgroundInput, languageInput, consent, recordingConsent);
            if (GUILayout.Button("恢复此编号的已有访谈")) ResumeInterview();
        }
        else if (Data.status == "complete")
        {
            GUILayout.Label(FormativeProtocol.Ending);
            GUILayout.Label("访谈已完成。记录文件\n" + recordFile);
            if (GUILayout.Button("准备下一位参与者")) { Data = null; idInput = ""; consent = recordingConsent = false; backgroundInput = ""; }
        }
        else if (Data.scenario < 6)
        {
            int s = Data.scenario;
            GUILayout.Label(Data.id + "  /  " + FormativeProtocol.Titles[s] + "（仅主持人可见）");
            if (GUILayout.Button(Current.baselineSeen ? "重播原始情境" : "播放原始情境，暂停在决策时刻")) Play(-1);
            if (Current.baselineSeen)
            {
                Current.open = Field(FormativeProtocol.Questions[s][0], Current.open, 3);
                GUILayout.Label("自由回答后再比较。按以下轮换顺序展示，记录原因和反例。");
                GUI.enabled = ComparisonsUnlocked;
                for (int i = 0; i < Current.order.Length; i++)
                {
                    int option = Current.order[i];
                    if (GUILayout.Button("展示 " + (i+1) + " · " + FormativeProtocol.Options[s][option] + (Current.shown[option] ? "（已播放）" : "")))
                    { Save(); Play(option); }
                }
                GUI.enabled = true;
                Current.preference = Field(FormativeProtocol.Questions[s][1], Current.preference, 3);
                Current.interpretation = Field(FormativeProtocol.Questions[s][2], Current.interpretation, 3);
                GUILayout.Label("有时间再追问\n" + FormativeProtocol.Probes[s]);
                Current.repair = Field("控制 / 修复建议，注明自发提出或提示后提出", Current.repair);
                Current.memo = Field("研究者备忘，区分原话与推测", Current.memo);
                if (GUILayout.Button("保存并进入下一个情境")) Advance();
            }
        }
        else
        {
            for (int i = 0; i < FormativeProtocol.Closing.Length; i++)
                Data.closing[i] = Field(FormativeProtocol.Closing[i], Data.closing[i], 3);
            GUILayout.Label(FormativeProtocol.Ending);
            if (GUILayout.Button("完成访谈并保存")) Finish();
        }
        GUILayout.Label(message);
        if (Data != null && GUILayout.Button("立即保存")) Save();
        if (GUILayout.Button("保存并返回 F2 设置")) Close();
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        GUI.skin = previous;
    }
}
