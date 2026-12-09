using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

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

    [MenuItem("Museum/Build macOS Formal Study")]
    public static void BuildFormalMac()
    {
        string platform = BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX);
        string previous = EditorUserBuildSettings.GetPlatformSettings(platform, "Architecture");
        var excluded = new System.Collections.Generic.List<PluginImporter>();
        try
        {
            foreach (var plugin in PluginImporter.GetAllImporters())
                if (plugin.assetPath.StartsWith("Assets/Oculus/LipSync/Plugins/", StringComparison.Ordinal))
                {
                    plugin.SetIncludeInBuildDelegate(_ => false);
                    excluded.Add(plugin);
                }
            EditorUserBuildSettings.SetPlatformSettings(platform, "Architecture", "x64ARM64");
            BuildAt("Builds/FormalStudy-macOS/TempoGuide.app", BuildOptions.None, BuildTarget.StandaloneOSX);
        }
        finally
        {
            foreach (var plugin in excluded) plugin.SetIncludeInBuildDelegate(null);
            EditorUserBuildSettings.SetPlatformSettings(platform, "Architecture", previous);
        }
    }

    static void BuildAt(string path, BuildOptions options, BuildTarget target = BuildTarget.StandaloneWindows64)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            throw new Exception("Install the Unity build support module for " + target + " first.");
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
            target = target,
            options = options
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Desktop build failed: " + report.summary.result);
        Debug.Log("DESKTOP_MUSEUM_BUILD_OK");
    }
}

// Strip unused avatar lipsync only from the built desktop Mac scene, not the source scene.
public sealed class MacStudySceneProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.StandaloneOSX || scene.name != "DesktopMuseum") return;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (component != null && component.GetType().Name.StartsWith("OVRLipSync", StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(component);
    }
}
