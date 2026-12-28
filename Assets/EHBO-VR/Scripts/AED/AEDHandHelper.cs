using System.Reflection;
using Oculus.Interaction.Input;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes the AED work with hand tracking (it was built for controllers):
///  1. Touch the AED with your hand  -> it opens, clothes go off, you get the electrode pads.
///  2. The pads follow your real hands. Put each pad on the blue ring on the chest.
///  3. Touch the AED again            -> shock.
/// A small screen above the AED tells you what to do, like a real AED.
/// Created automatically, no setup needed.
/// </summary>
public class AEDHandHelper : MonoBehaviour
{
    AEDInteraction _aed;
    IHand _left, _right;
    float _nextSearch, _nextTouchAllowed;
    Transform _head;

    GameObject _padLeftHand, _padRightHand, _padLeftChest, _padRightChest;
    bool _padsReparented;
    LineRenderer _ringLeft, _ringRight;
    TextMeshPro _screen;
    string _lastScreenText;

    static readonly BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<AEDHandHelper>() != null) return;
        var go = new GameObject(nameof(AEDHandHelper));
        DontDestroyOnLoad(go);
        go.AddComponent<AEDHandHelper>();
    }

    /// <summary>Set by the tutorial: the AED may be used although there is no EHBOStappenChecker in the scene.</summary>
    public static bool AllowWithoutChecker;

    void OnEnable()
    {
        Application.onBeforeRender += FollowHands;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        Application.onBeforeRender -= FollowHands;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // Hands (interface references) and pads of the previous scene are no longer valid.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_padsReparented)
        {
            if (_padLeftHand != null) Destroy(_padLeftHand);
            if (_padRightHand != null) Destroy(_padRightHand);
        }
        _padsReparented = false;
        _padLeftHand = _padRightHand = _padLeftChest = _padRightChest = null;
        _aed = null;
        _left = _right = null;
        _nextSearch = 0f;
    }

    T Get<T>(string field) => _aed != null ? (T)typeof(AEDInteraction).GetField(field, F)?.GetValue(_aed) : default;
    bool Opened => Get<bool>("aedGeactiveerd");
    bool LeftPlaced => Get<bool>("linksGeplakt");
    bool RightPlaced => Get<bool>("rechtsGeplakt");
    bool Finished => Get<bool>("scenarioAfgerond");

    void Update()
    {
        if (Time.unscaledTime >= _nextSearch && (_aed == null || _left == null || _right == null || _head == null))
        {
            _nextSearch = Time.unscaledTime + 2f;
            if (_aed == null)
            {
                _aed = FindFirstObjectByType<AEDInteraction>(FindObjectsInactive.Include);
                if (_aed != null)
                {
                    _padLeftHand = Get<GameObject>("elektrodeLinksInHand");
                    _padRightHand = Get<GameObject>("elektrodeRechtsInHand");
                    _padLeftChest = Get<GameObject>("elektrodeLinksOpBorst");
                    _padRightChest = Get<GameObject>("elektrodeRechtsOpBorst");
                    _padsReparented = false;
                }
            }
            HandGestureAutoWire.FindHands(out _left, out _right);
            if (Camera.main != null) _head = Camera.main.transform;
        }
        if (_aed == null || _head == null) { HideAll(); return; }
        if (!_aed.gameObject.activeInHierarchy || Finished) { HideAll(); return; }
        // The AED step comes after the rescue breaths (the bystander then brings the AED).
        string step = EHBOStappenChecker.Instance != null ? EHBOStappenChecker.Instance.GetCurrentStep() : "";
        bool allowed = EHBOStappenChecker.Instance == null ? AllowWithoutChecker
            : step != null && step.Contains("mond-op-mond");
        if (!Opened && !allowed) { HideAll(); return; }

        EnsureVisuals();
        float reach = HandReach();

        // 1 + 3: touch the AED (open it, or give the shock when both pads are on).
        bool canShock = Opened && LeftPlaced && RightPlaced;
        if ((!Opened || canShock) && Time.time >= _nextTouchAllowed && HandTouches(_aed.gameObject, reach))
        {
            _nextTouchAllowed = Time.time + 2f;
            _aed.OnAEDClicked();
            GameSounds.PlayGesture();
        }

        // 2: put the pads on the chest.
        if (Opened && !(LeftPlaced && RightPlaced))
        {
            if (!_padsReparented) ReparentPadsToHelper();
            TryPlacePad(true, reach);
            TryPlacePad(false, reach);
        }

        UpdateRings();
        UpdateScreen();
    }

    float HandReach()
    {
        // Relative to the hand size, because the camera rig is scaled.
        IHand h = _right != null && _right.IsTrackedDataValid ? _right : _left;
        if (h != null && h.GetJointPose(HandJointId.HandWristRoot, out Pose w) && h.GetJointPose(HandJointId.HandMiddle1, out Pose m))
            return Mathf.Max(0.08f, Vector3.Distance(w.position, m.position) * 1.2f);
        return 0.15f;
    }

    bool HandTouches(GameObject target, float reach)
    {
        Bounds b = default;
        bool has = false;
        foreach (var r in target.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r.gameObject == _padLeftHand || r.gameObject == _padRightHand) continue;
            if (has) b.Encapsulate(r.bounds); else { b = r.bounds; has = true; }
        }
        if (!has) b = new Bounds(target.transform.position, Vector3.one * 0.3f);
        b.Expand(reach * 2f);
        return HandIn(_left, b) || HandIn(_right, b);
    }

    static bool HandIn(IHand hand, Bounds b)
    {
        if (hand == null || !hand.IsTrackedDataValid) return false;
        if (hand.GetJointPose(HandJointId.HandMiddle1, out Pose palm) && b.Contains(palm.position)) return true;
        return hand.GetJointPose(HandJointId.HandIndexTip, out Pose tip) && b.Contains(tip.position);
    }

    void TryPlacePad(bool left, float reach)
    {
        if (left ? LeftPlaced : RightPlaced) return;
        GameObject target = left ? _padLeftChest : _padRightChest;
        if (target == null) return;
        Vector3 p = target.transform.position;
        if (HandNear(_left, p, reach * 1.5f) || HandNear(_right, p, reach * 1.5f))
        {
            _aed.PlakElektrode(left);
            GameSounds.PlayGesture();
        }
    }

    static bool HandNear(IHand hand, Vector3 p, float dist)
    {
        if (hand == null || !hand.IsTrackedDataValid) return false;
        return hand.GetJointPose(HandJointId.HandMiddle1, out Pose palm) && Vector3.Distance(palm.position, p) < dist;
    }

    // The pads were children of the controllers, which are hidden when you use your hands.
    void ReparentPadsToHelper()
    {
        _padsReparented = true;
        if (_padLeftHand != null) _padLeftHand.transform.SetParent(transform, true);
        if (_padRightHand != null) _padRightHand.transform.SetParent(transform, true);
    }

    void FollowHands()
    {
        if (!_padsReparented) return;
        Follow(_padLeftHand, _left);
        Follow(_padRightHand, _right);
    }

    static void Follow(GameObject pad, IHand hand)
    {
        if (pad == null || !pad.activeSelf || hand == null || !hand.IsTrackedDataValid) return;
        if (!hand.GetJointPose(HandJointId.HandMiddle1, out Pose palm)) return;
        pad.transform.SetPositionAndRotation(palm.position, palm.rotation);
    }

    // ---------- visuals: blue rings on the chest + AED screen ----------
    void EnsureVisuals()
    {
        if (_screen != null) return;
        var mat = Resources.Load<Material>("TeleportMarker");
        _ringLeft = MakeRing("PadTargetLeft", mat);
        _ringRight = MakeRing("PadTargetRight", mat);

        // Looks like a small device display: dark panel, green text.
        _screen = HudStyle.CreateLabel("AED Screen", transform, 0.4f, new Vector2(0.9f, 0.35f));
        _screen.color = new Color(0.55f, 1f, 0.6f);
        _screen.gameObject.SetActive(false);
    }

    LineRenderer MakeRing(string name, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.widthMultiplier = 0.015f;
        lr.loop = true;
        lr.positionCount = 24;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.enabled = false;
        return lr;
    }

    void UpdateRings()
    {
        bool show = Opened && !(LeftPlaced && RightPlaced);
        SetRing(_ringLeft, _padLeftChest, show && !LeftPlaced);
        SetRing(_ringRight, _padRightChest, show && !RightPlaced);
    }

    void SetRing(LineRenderer ring, GameObject target, bool show)
    {
        if (ring == null) return;
        ring.enabled = show && target != null;
        if (!ring.enabled) return;
        Vector3 c = target.transform.position;
        float radius = 0.09f * Mathf.Max(0.5f, Mathf.Pow(1f + 0.05f * Mathf.Sin(Time.time * 5f), 1f));
        for (int i = 0; i < ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, c + new Vector3(Mathf.Cos(a), 0.02f, Mathf.Sin(a)) * radius);
        }
    }

    void UpdateScreen()
    {
        string text;
        if (!Opened) text = "AED\nRaak de AED aan om hem te openen";
        else if (!(LeftPlaced && RightPlaced)) text = "Plak de elektroden\nLeg je handen op de blauwe ringen op de borst";
        else text = "Schok geadviseerd!\nIedereen loslaten.\nRaak de AED aan voor de schok";

        if (text != _lastScreenText)
        {
            _lastScreenText = text;
            _screen.text = text;
            HudStyle.FitPanel(_screen, 0.04f);
            HandGestureControls.ShowMessage(text.Replace("\n", ": ").Replace("AED: ", ""), 5f);
        }
        _screen.gameObject.SetActive(false); // instruction screen turned off on request

        // Float the screen just above the AED, turned towards you.
        Bounds b = new Bounds(_aed.transform.position, Vector3.zero);
        foreach (var r in _aed.GetComponentsInChildren<Renderer>())
            if (r.enabled && r.gameObject != _padLeftHand && r.gameObject != _padRightHand) b.Encapsulate(r.bounds);
        Vector3 pos = new Vector3(b.center.x, b.max.y + 0.35f, b.center.z);
        Vector3 toHead = _head.position - pos;
        toHead.y = 0f;
        _screen.transform.position = pos;
        if (toHead.sqrMagnitude > 0.001f) _screen.transform.rotation = Quaternion.LookRotation(-toHead.normalized, Vector3.up);
    }

    void HideAll()
    {
        if (_screen != null) _screen.gameObject.SetActive(false);
        if (_ringLeft != null) _ringLeft.enabled = false;
        if (_ringRight != null) _ringRight.enabled = false;
    }
}
