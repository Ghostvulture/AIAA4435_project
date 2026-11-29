using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public static class DesktopMuseumBuild
{
    [MenuItem("Museum/Audit Study Narration", false, 21)]
    public static void AuditStudyNarration() => MuseumStudy.AuditNarration();

    [MenuItem("Museum/Run Study Trigger Check", false, 20)]
    public static void RunStudyTriggerCheck()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Scenes/DesktopMuseum.unity");
        SessionState.SetBool(MuseumStudy.TriggerCheckSessionKey, true);
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Museum/Build Windows Desktop")]
    public static void Build() => BuildAt("Builds/Windows/AIAA4435_project.exe", BuildOptions.Development);

    [MenuItem("Museum/Build Windows Formal Study")]
    public static void BuildFormal() => BuildAt("Builds/FormalStudy-v2/AIAA4435_project.exe", BuildOptions.None);

    static void BuildAt(string path, BuildOptions options)
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/DesktopMuseum.unity");
        if (Camera.main == null || UnityEngine.Object.FindObjectOfType<DesktopMuseumController>() == null)
            throw new Exception("Desktop camera/controller is missing.");
        int missing = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
        if (missing != 0) throw new Exception("Missing scripts: " + missing);
        var triangulation = NavMesh.CalculateTriangulation();
        Debug.Log("Museum validation: roots=" + scene.rootCount + ", navmesh vertices=" + triangulation.vertices.Length);
        if (triangulation.vertices.Length == 0) throw new Exception("Museum NavMesh is missing.");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/DesktopMuseum.unity" },
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            options = options
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Desktop build failed: " + report.summary.result);
        Debug.Log("DESKTOP_MUSEUM_BUILD_OK");
    }
}
