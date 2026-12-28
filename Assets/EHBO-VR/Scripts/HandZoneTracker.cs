using System.Collections.Generic;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes the first-aid hand zones (shoulders, chin lift, chest compressions, breathing) work
/// with hand tracking. The zones were built for controllers (colliders tagged "GameController");
/// tracked hands have no such collider, so the zones never started. This script checks every frame
/// whether your real hands are inside an active zone and tells the zone.
/// It also shows a short instruction in front of you when a new zone (and its white hands) appears,
/// so you know what to do next. Created automatically, no setup needed.
/// </summary>
public class HandZoneTracker : MonoBehaviour
{
    IHand _left, _right;

    /// <summary>True while one of your hands is at an active white-hands zone (used to block walking).</summary>
    public static bool HandsNearZone { get; private set; }
    float _nextSearch;
    readonly HashSet<scriptbasisdetectie> _announced = new HashSet<scriptbasisdetectie>();
    readonly List<scriptbasisdetectie> _zones = new List<scriptbasisdetectie>();
    float _nextZoneScan;
    readonly Dictionary<scriptbasisdetectie, float> _lastInside = new Dictionary<scriptbasisdetectie, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<HandZoneTracker>() != null) return;
        var go = new GameObject(nameof(HandZoneTracker));
        DontDestroyOnLoad(go);
        go.AddComponent<HandZoneTracker>();
    }

    // The hands are kept through an interface, so "== null" does not notice that they were destroyed
    // together with the old scene. Look for the new ones after every scene change or restart.
    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _left = _right = null;
        _nextSearch = _nextZoneScan = 0f;
        _zones.Clear();
        _announced.Clear();
        _lastInside.Clear();
        _barZone = null;
        _doneUntil = 0f;
        HandsNearZone = false;
    }

    void Update()
    {
        if ((_left == null || _right == null) && Time.unscaledTime >= _nextSearch)
        {
            _nextSearch = Time.unscaledTime + 2f;
            HandGestureAutoWire.FindHands(out _left, out _right);
        }

        if (Time.unscaledTime >= _nextZoneScan)
        {
            _nextZoneScan = Time.unscaledTime + 0.5f;
            _zones.Clear();
            _zones.AddRange(FindObjectsByType<scriptbasisdetectie>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            _announced.RemoveWhere(z => z == null || !z.isActiveAndEnabled);
        }

        UpdateBar();
        bool near = false;

        foreach (var zone in _zones)
        {
            if (zone == null || !zone.isActiveAndEnabled || zone.isTaskFinished) continue;

            if (_announced.Add(zone)) Announce(zone);

            bool inside = HandInside(_left, zone) || HandInside(_right, zone);
            if (inside || HandInside(_left, zone, 4f) || HandInside(_right, zone, 4f)) near = true;
            if (inside) _lastInside[zone] = Time.time;
            // Short tracking dropouts (< 0.4 s) don't reset the timer.
            bool recentlyInside = _lastInside.TryGetValue(zone, out float t) && Time.time - t < 0.4f;
            if (inside && !zone.handsInsideByTracking) zone.HandsEntered();
            else if (!recentlyInside && zone.handsInsideByTracking) zone.HandsExited();
        }
        HandsNearZone = near;
    }

    // ---------- Progress bar in front of your eyes ----------
    // Fills while your hands are on the white hands, turns green when the step is done.
    Transform _barRoot, _barFill;
    Renderer _fillRenderer;
    MaterialPropertyBlock _mpb;
    scriptbasisdetectie _barZone;
    float _doneUntil;
    static readonly Color FillColor = HudStyle.AccentColor;
    static readonly Color DoneColor = new Color(0.2f, 0.9f, 0.3f);
    const float BarWidth = 0.2f, BarHeight = 0.014f, BarDistance = 0.4f;

    void BuildBar()
    {
        var mat = new Material(Resources.Load<Material>("TeleportMarker")) { renderQueue = 4000 };
        _mpb = new MaterialPropertyBlock();
        _barRoot = new GameObject("HandZoneProgressBar").transform;
        _barRoot.SetParent(transform, false);

        var bg = MakeQuad("Background", mat, HudStyle.PanelColor);
        bg.localScale = new Vector3(BarWidth + 0.008f, BarHeight + 0.008f, 1f);
        bg.localPosition = new Vector3(0f, 0f, 0.001f);

        _barFill = MakeQuad("Fill", mat, FillColor);
        _fillRenderer = _barFill.GetComponent<Renderer>();
        _barRoot.gameObject.SetActive(false);
    }

    Transform MakeQuad(string name, Material mat, Color color)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = name;
        q.transform.SetParent(_barRoot, false);
        var r = q.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        SetColor(r, color);
        return q.transform;
    }

    void SetColor(Renderer r, Color c)
    {
        r.GetPropertyBlock(_mpb);
        _mpb.SetColor("_BaseColor", c);
        r.SetPropertyBlock(_mpb);
    }

    void UpdateBar()
    {
        if (_barRoot == null) BuildBar();

        // The step was just completed (the zone switches itself off when done).
        if (_barZone != null && _barZone.isTaskFinished)
        {
            _doneUntil = Time.time + 1.5f;
            _barZone = null;
            GameSounds.PlayGesture();
            HandGestureControls.ShowMessage("Goed zo! Stap voltooid", 2f);
        }

        // Pick the zone your hands are in.
        if (_barZone == null || !_barZone.isActiveAndEnabled || !_barZone.isCountingActionTime)
        {
            _barZone = null;
            foreach (var z in _zones)
                if (z != null && z.isActiveAndEnabled && z.isCountingActionTime && !z.isTaskFinished) { _barZone = z; break; }
        }

        float progress;
        bool done;

        if (Time.time < _doneUntil) { progress = 1f; done = true; }
        else if (_barZone != null)
        {
            progress = Mathf.Clamp01(_barZone.elapsedActionTime / Mathf.Max(0.01f, _barZone.RequiredDuration));
            done = false;
        }
        else { _barRoot.gameObject.SetActive(false); return; }

        Camera cam = Camera.main;
        if (cam == null) return;
        _barRoot.gameObject.SetActive(true);
        Transform head = cam.transform;
        _barRoot.position = head.position + head.forward * BarDistance - head.up * 0.06f;
        _barRoot.rotation = Quaternion.LookRotation(head.forward, head.up);

        _barFill.localScale = new Vector3(BarWidth * Mathf.Max(0.001f, progress), BarHeight, 1f);
        _barFill.localPosition = new Vector3(-BarWidth * 0.5f + BarWidth * progress * 0.5f, 0f, 0f);
        SetColor(_fillRenderer, done ? DoneColor : FillColor);
    }

    static bool HandInside(IHand hand, scriptbasisdetectie zone, float toleranceScale = 1f)
    {
        if (hand == null || !hand.IsTrackedDataValid) return false;
        if (!hand.GetJointPose(HandJointId.HandWristRoot, out Pose wrist)) return false;
        if (!hand.GetJointPose(HandJointId.HandMiddle1, out Pose palm)) return false;
        hand.GetJointPose(HandJointId.HandIndexTip, out Pose tip);
        hand.GetJointPose(HandJointId.HandMiddleTip, out Pose middleTip);
        float tolerance = Vector3.Distance(wrist.position, palm.position) * 0.5f * toleranceScale;

        foreach (var col in zone.GetComponentsInChildren<Collider>())
        {
            if (!col.enabled) continue;
            if (Near(col, palm.position, tolerance) || Near(col, tip.position, tolerance) || Near(col, middleTip.position, tolerance))
                return true;
        }
        return false;
    }

    static bool Near(Collider col, Vector3 p, float tolerance)
    {
        Bounds b = col.bounds;
        b.Expand(tolerance * 2f);
        if (!b.Contains(p)) return false;
        if (col is MeshCollider mc && !mc.convex) return true; // ClosestPoint not supported: bounds are good enough
        return Vector3.Distance(col.ClosestPoint(p), p) <= tolerance;
    }

    static void Announce(scriptbasisdetectie zone)
    {
        string n = zone.gameObject.name.ToLowerInvariant();
        string text;
        if (n.Contains("schouder")) text = "Controleer het bewustzijn:\nleg je handen op de witte handen bij de schouders";
        else if (n.Contains("kinlift")) text = "Open de luchtweg:\nleg je handen op de witte handen bij het hoofd";
        else if (n.Contains("ronde2")) text = "Herhaal de borstcompressies:\nleg je handen weer op de witte handen op de borst";
        else if (n.Contains("hart")) text = "Start nu de reanimatie (CPR):\nleg je handen op de witte handen midden op de borst en houd ze daar";
        else if (n.Contains("beademing")) text = "Geef 2 beademingen:\nbreng je hand naar de witte hand bij de mond";
        else text = "Leg je handen op de witte handen";
        HandGestureControls.ShowMessage(text, 7f);
    }
}
