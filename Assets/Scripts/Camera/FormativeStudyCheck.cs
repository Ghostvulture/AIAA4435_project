using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>Opt-in player regression check for the interview gates and all stimulus branches.</summary>
public sealed class FormativeStudyCheck : MonoBehaviour
{
    FormativeStudy interview;
    string failure;

    IEnumerator Start()
    {
        yield return null;
        interview = GetComponent<FormativeStudy>();
        string id = "F" + (DateTime.UtcNow.Ticks % 900000 + 10000);
        if (!interview.BeginInterview(id, "automated playback check", "test", true, false, true))
        { Fail(interview.Error); yield break; }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-formative-ui-check") >= 0)
        {
            int[] scenes = { 0,1,2,3,5,1 };
            int[] options = { 1,1,2,2,2,1 };
            for (int i = 0; i < scenes.Length; i++)
            {
                int scene = scenes[i];
                interview.Data.scenario = scene;
                interview.Data.responses[scene].baselineSeen = true;
                interview.Data.responses[scene].open = "UI regression fixture";
                if (!interview.Play(options[i])) { Fail("Cue version rejected."); yield break; }
                float deadline = Time.realtimeSinceStartup + 30;
                while (!interview.HasCue && Time.realtimeSinceStartup < deadline) yield return null;
                // Last pass checks accepting a cue after the scripted demonstration has ended.
                if (i == scenes.Length-1) while (interview.Playing) yield return null;
                yield return null;
                if (!Cursor.visible || Cursor.lockState != CursorLockMode.None)
                { Fail("Cue cursor is hidden or locked."); yield break; }
                Rect button = interview.CueButtonRect;
                if (button.x < 0 || button.xMax > Screen.width || button.yMax > Screen.height)
                { Fail("Cue hit rectangle exceeds the viewport."); yield break; }
                // Invoke the same action as the IMGUI button, including clicks during its waiting interval.
                if (!interview.AcceptCue() || !interview.RequestedAudioPlaying)
                { Fail("Accepted cue did not start audio."); yield break; }
                if (interview.AcceptCue()) { Fail("Consumed cue accepted twice."); yield break; }
                yield return new WaitForSecondsRealtime(2.2f);
                if (!interview.RequestedAudioPlaying)
                { Fail("Stimulus cleanup interrupted requested audio."); yield break; }
                while (interview.Playing) yield return null;
            }
            Debug.Log("FORMATIVE_UI_CHECK_OK: six cue requests, cursor, button bounds and uninterrupted playback");
            Application.Quit(0);
            yield break;
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-formative-wayfinding-check") >= 0)
        {
            interview.Data.scenario = 4;
            yield return RunClip(-1);
            interview.Data.responses[4].open = "Test direction cue";
            yield return RunClip(1);
            if (failure != null) { Fail(failure); yield break; }
            var route = GameObject.Find("Formative direction cue");
            bool visible = false;
            if (route != null)
                foreach (var renderer in route.GetComponentsInChildren<MeshRenderer>())
                    visible |= GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(Camera.main), renderer.bounds);
            if (!visible) { Fail("Direction arrows are outside the view."); yield break; }
            Debug.Log("FORMATIVE_WAYFINDING_CHECK_OK: neutral junction and visible direction cue");
            Application.Quit(0);
            yield break;
        }
        if (interview.Play(0)) { Fail("Comparison bypassed the open-response gate."); yield break; }
        for (int scene = 0; scene < 6; scene++)
        {
            if (interview.Advance()) { Fail("Scenario advanced without observations."); yield break; }
            yield return RunClip(-1);
            if (failure != null) { Fail(failure); yield break; }
            if (interview.ComparisonsUnlocked) { Fail("A baseline alone unlocked comparisons."); yield break; }
            interview.Data.responses[scene].open = "Test open response with comma, quote \" and\nnew line.";
            foreach (int version in interview.Data.responses[scene].order)
            {
                yield return RunClip(version);
                if (failure != null) { Fail(failure); yield break; }
                if (!interview.Data.responses[scene].shown[version]) { Fail("Version completion not saved."); yield break; }
            }
            interview.Data.responses[scene].preference = "Test reason";
            interview.Data.responses[scene].interpretation = "Test alternative explanation";
            if (!interview.Advance()) { Fail("Completed scenario failed to advance."); yield break; }
        }
        if (interview.Finish()) { Fail("Missing closing answers were accepted."); yield break; }
        for (int i = 0; i < 6; i++) interview.Data.closing[i] = "Test closing answer";
        if (!interview.Finish()) { Fail("Completed interview failed to save."); yield break; }
        var saved = JsonUtility.FromJson<FormativeStudy.Interview>(File.ReadAllText(interview.RecordFile));
        if (saved.status != "complete" || saved.responses[0].open != interview.Data.responses[0].open)
        { Fail("Saved responses did not round trip."); yield break; }
        bool overlap = false, waited = false;
        foreach (string line in File.ReadAllLines(Path.ChangeExtension(interview.RecordFile, ".events.jsonl")))
        {
            var entry = JsonUtility.FromJson<FormativeStudy.EventRecord>(line);
            if (entry.scenario == "F" && entry.action == "guide_started")
            {
                overlap |= entry.value == "overview" && entry.conversationSpeaking;
                waited |= entry.value == "invitation" && !entry.conversationSpeaking;
            }
        }
        if (!overlap || !waited) { Fail("Social interruption and waiting did not differ."); yield break; }
        for (int scene = 2; scene < 6; scene++)
        {
            var counts = new int[3,3];
            for (int participant = 1; participant <= 6; participant++)
            {
                int[] order = FormativeStudy.Order(participant, scene);
                for (int place = 0; place < 3; place++) counts[place, order[place]]++;
            }
            foreach (int count in counts) if (count != 2) { Fail("Unbalanced option order."); yield break; }
        }
        Debug.Log("FORMATIVE_CHECK_OK: 6 baselines, 16 alternatives, response gates, rotated orders, JSON persistence");
        Debug.Log("FORMATIVE_CHECK_RECORD=" + interview.RecordFile);
        Application.Quit(0);
    }

    IEnumerator RunClip(int version)
    {
        if (!interview.Play(version)) { failure = "Playback was rejected."; yield break; }
        yield return null;
        float deadline = Time.realtimeSinceStartup + 50;
        while (interview.Playing && Time.realtimeSinceStartup < deadline) yield return null;
        if (interview.Playing) { failure = "Playback timeout."; yield break; }
        if (interview.Error.Length > 0) { failure = interview.Error; yield break; }
        Capture("formative-" + (char)('A' + interview.Data.scenario) + "-" + version);
        Debug.Log("FORMATIVE_STIMULUS_OK " + interview.Data.scenario + " / " + version);
    }

    void Capture(string name)
    {
        // Explicit rendering works for hidden test windows. IMGUI cues are verified separately.
        Directory.CreateDirectory("Logs");
        var camera = Camera.main;
        var texture = RenderTexture.GetTemporary(960,540,24);
        var previous = camera.targetTexture;
        var active = RenderTexture.active;
        camera.targetTexture = texture;
        camera.Render();
        RenderTexture.active = texture;
        var image = new Texture2D(960,540,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,960,540),0,0);
        image.Apply();
        File.WriteAllBytes("Logs/" + name + ".png",image.EncodeToPNG());
        camera.targetTexture = previous;
        RenderTexture.active = active;
        RenderTexture.ReleaseTemporary(texture);
        Destroy(image);
    }

    void Fail(string message)
    {
        Debug.LogError("FORMATIVE_CHECK_FAILED: " + message);
        Application.Quit(1);
    }
}
