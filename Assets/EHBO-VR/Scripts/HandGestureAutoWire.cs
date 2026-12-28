using Oculus.Interaction;
using Oculus.Interaction.Input;
using Oculus.Interaction.PoseDetection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Connects the hand-sign pose detectors ("Hand sign detection" prefab) to the real
/// tracked hands of the camera rig when a scene loads. Prefabs cannot keep references
/// to scene objects, so without this the HandRef components have no Hand and the
/// gestures never fire. Poses whose name contains "right" or "(1)" use the right hand,
/// all others use the left hand.
/// Runs after Awake/OnEnable and before Start, so the Meta asserts in Start pass.
/// </summary>
public static class HandGestureAutoWire
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Wire();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Wire();

#if UNITY_EDITOR
    /// <summary>Simulated hands for the automatic play test (no headset).</summary>
    public static IHand TestLeft, TestRight;
#endif

    /// <summary>Finds the tracked left and right hand of the camera rig.</summary>
    public static void FindHands(out IHand leftHand, out IHand rightHand)
    {
#if UNITY_EDITOR
        if (TestLeft != null && TestRight != null) { leftHand = TestLeft; rightHand = TestRight; return; }
#endif
        FindHands(out leftHand, out rightHand, out _, out _);
    }

    static void Wire()
    {
        FindHands(out IHand leftHand, out IHand rightHand,
            out FingerFeatureStateProvider leftProvider, out FingerFeatureStateProvider rightProvider);

        int wired = 0;
        foreach (var rec in Object.FindObjectsByType<ShapeRecognizerActiveState>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = rec.gameObject.name.ToLowerInvariant();
            bool right = n.Contains("right") || n.Contains("(1)");
            IHand hand = right ? rightHand : leftHand;
            var provider = right ? rightProvider : leftProvider;
            if (hand == null) continue;

            foreach (var handRef in rec.GetComponents<HandRef>())
                if (handRef.Hand == null) handRef.InjectHand(hand);
            if (provider != null) rec.InjectFingerFeatureStateProvider(provider);
            wired++;
        }

        if (wired > 0)
            Debug.Log($"[HandGestureAutoWire] Connected {wired} hand gestures (left hand: {leftHand != null}, right hand: {rightHand != null}).");
    }

    static void FindHands(out IHand leftHand, out IHand rightHand,
        out FingerFeatureStateProvider leftProvider, out FingerFeatureStateProvider rightProvider)
    {
        leftProvider = null; rightProvider = null;
        foreach (var p in Object.FindObjectsByType<FingerFeatureStateProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            switch (SideOf(p.transform))
            {
                case Handedness.Left when leftProvider == null: leftProvider = p; break;
                case Handedness.Right when rightProvider == null: rightProvider = p; break;
            }
        }

        leftHand = leftProvider != null ? leftProvider.Hand : null;
        rightHand = rightProvider != null ? rightProvider.Hand : null;
        if (leftHand == null || rightHand == null)
        {
            foreach (var h in Object.FindObjectsByType<Hand>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var side = SideOf(h.transform);
                if (side == Handedness.Left && leftHand == null) leftHand = h;
                if (side == Handedness.Right && rightHand == null) rightHand = h;
            }
        }
    }

    static Handedness SideOf(Transform t)
    {
        for (; t != null; t = t.parent)
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("left")) return Handedness.Left;
            if (n.Contains("right")) return Handedness.Right;
        }
        return (Handedness)(-1);
    }
}
