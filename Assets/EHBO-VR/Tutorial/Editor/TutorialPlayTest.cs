using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays the whole training area automatically, without a headset, up to the arrival in the park.
/// Batch: Unity.exe -batchmode -projectPath [path] -executeMethod TutorialPlayTest.Run   (no -quit; exit code 0 = good)
/// RunFumble: a player who does many things wrong.
/// TUTORIAL_STATS = 1: also measure the draw calls.
/// RunIdle: a player who does nothing at all must still get to the park.
/// Environment: TUTORIAL_SHOTS = folder for pictures of every step.
/// </summary>
public static class TutorialPlayTest
{
    const string Active = "TutorialPlayTest.Active", IdleKey = "TutorialPlayTest.Idle", FumbleKey = "TutorialPlayTest.Fumble", BackupKey = "EHBO_TeleportMode_TestBackup";
    const string ScenePath = "Assets/EHBO-VR/Scenes/Tutorial scene.unity";
    static bool _created;

    [MenuItem("Tools/EHBO Tutorial/Play test (automatic player)")]
    public static void Run() => Begin(false);

    [MenuItem("Tools/EHBO Tutorial/Play test (player does nothing)")]
    public static void RunIdle() => Begin(true);

    [MenuItem("Tools/EHBO Tutorial/Play test (clumsy player)")]
    public static void RunFumble() => Begin(false, true);

    /// <summary>Skip the tutorial and play the whole scenario in the park with the 112 call. CALL_FAST=1: a player who is far ahead of the call.</summary>
    [MenuItem("Tools/EHBO Tutorial/Play test (skip, 112 call in the park)")]
    public static void RunSkip() => Begin(false, false, true);

    static void Begin(bool idle, bool fumble = false, bool skip = false)
    {
        SessionState.SetBool("TutorialPlayTest.Skip", skip);
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(Active, true);
        SessionState.SetBool(IdleKey, idle);
        SessionState.SetBool(FumbleKey, fumble);
        // The choice of the player is kept in PlayerPrefs, so it is also put back after a test that was broken off.
        if (!PlayerPrefs.HasKey(BackupKey)) PlayerPrefs.SetInt(BackupKey, PlayerPrefs.GetInt("EHBO_TeleportMode", 0));
        PlayerPrefs.SetInt("EHBO_TeleportMode", Environment.GetEnvironmentVariable("TUTORIAL_TELEPORT") == "1" ? 1 : 0);
        NoHeadset();
        EditorApplication.EnterPlaymode();
    }

    // No headset in the test: do not let the XR plugin start (only in memory, nothing is saved).
    static void NoHeadset()
    {
        var settings = UnityEngine.XR.Management.XRGeneralSettings.Instance;
        if (settings != null) settings.InitManagerOnStart = false;
    }

    [InitializeOnLoadMethod]
    static void AfterReload()
    {
        if (!SessionState.GetBool(Active, false)) return;
        NoHeadset();
        EditorApplication.update += WaitForPlay;
    }

    static void WaitForPlay()
    {
        if (!EditorApplication.isPlaying || _created) return;
        _created = true;
        EditorApplication.update -= WaitForPlay;
        bool idle = SessionState.GetBool(IdleKey, false);
        TutorialTestDriver.Idle = idle;
        TutorialTestDriver.Fumble = SessionState.GetBool(FumbleKey, false);
        TutorialTestDriver.SkipRun = SessionState.GetBool("TutorialPlayTest.Skip", false);
        TutorialTestDriver.ShotFolder = Environment.GetEnvironmentVariable("TUTORIAL_SHOTS");
        TutorialTestDriver.Finished = Done;
        TutorialManager.TestHelpAfter = idle ? 12f : 120f;
        // Small fixed time steps, as fast as the computer can.
        Time.captureDeltaTime = 1f / 45f;
        Application.targetFrameRate = -1;
        QualitySettings.vSyncCount = 0;
        AudioListener.volume = 0f;
        new GameObject("TutorialTestDriver").AddComponent<TutorialTestDriver>();
    }

    static void Done(bool ok, string report)
    {
        SessionState.SetBool(Active, false);
        PlayerPrefs.SetInt("EHBO_TeleportMode", PlayerPrefs.GetInt(BackupKey, 0));
        PlayerPrefs.DeleteKey(BackupKey);
        PlayerPrefs.Save();
        Debug.Log("[TutorialPlayTest] " + (ok ? "GESLAAGD" : "MISLUKT") + "\n" + report);
        File.WriteAllText("Logs/TutorialPlayTest.txt", (ok ? "GESLAAGD\n" : "MISLUKT\n") + report);
        if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
