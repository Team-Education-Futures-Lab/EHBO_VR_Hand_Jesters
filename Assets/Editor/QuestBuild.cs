using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Command-line Quest build: Unity.exe -batchmode -quit -projectPath <path> -executeMethod QuestBuild.BuildAndroid
public static class QuestBuild
{
    [MenuItem("Build/Build Quest APK")]
    public static void BuildAndroid()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        // The game starts in the training area (Tutorial scene); the bus then drives to the park.
        string[] first = { "Assets/EHBO-VR/Scenes/Tutorial scene.unity", "Assets/EHBO-VR/Scenes/New Park Scene.unity" };
        var scenes = first.Concat(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)).Distinct().ToArray();
        Directory.CreateDirectory("Builds/Android");
        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = "Builds/Android/EHBO-VR.apk",
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"QuestBuild result: {report.summary.result}, size {report.summary.totalSize}, errors {report.summary.totalErrors}");
        if (Application.isBatchMode)
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
