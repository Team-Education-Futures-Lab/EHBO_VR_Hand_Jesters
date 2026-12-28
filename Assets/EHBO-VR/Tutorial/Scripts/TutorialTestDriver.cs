#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>A hand without a headset: joint positions for every gesture, read by the normal gesture code.</summary>
public class FakeHand : IHand
{
    public enum Shape { Relaxed, ThumbUp, ThumbDown, Point, Peace, Open }

    const float Size = 0.2f; // wrist to knuckles, in the 2.1x world
    readonly Dictionary<HandJointId, Vector3> _joints = new Dictionary<HandJointId, Vector3>();
    Quaternion _rotation = Quaternion.identity;

    public FakeHand(Handedness side) { Handedness = side; }

    /// <param name="fingers">Direction from the wrist to the fingers.</param>
    /// <param name="thumb">Direction of the thumb side.</param>
    public void Set(Shape shape, Vector3 wrist, Vector3 fingers, Vector3 thumb)
    {
        Vector3 f = fingers.normalized, t = Vector3.ProjectOnPlane(thumb, f).normalized, n = Vector3.Cross(f, t);
        _rotation = Quaternion.LookRotation(f, n);
        _joints.Clear();
        _joints[HandJointId.HandWristRoot] = wrist;
        bool point = shape == Shape.Point, peace = shape == Shape.Peace, open = shape == Shape.Open, relaxed = shape == Shape.Relaxed;
        Finger(HandJointId.HandIndex1, HandJointId.HandIndexTip, wrist + (f + t * 0.25f) * Size, f, n, point || peace || open, relaxed);
        Finger(HandJointId.HandMiddle1, HandJointId.HandMiddleTip, wrist + f * Size, f, n, peace || open, relaxed);
        Finger(HandJointId.HandRing1, HandJointId.HandRingTip, wrist + (f * 0.97f - t * 0.25f) * Size, f, n, open, relaxed);
        Finger(HandJointId.HandPinky1, HandJointId.HandPinkyTip, wrist + (f * 0.9f - t * 0.45f) * Size, f, n, open, relaxed);
        Vector3 thumb2 = wrist + (f * 0.4f + t * 0.35f) * Size;
        bool thumbOut = shape == Shape.ThumbUp || shape == Shape.ThumbDown || open;
        _joints[HandJointId.HandThumb2] = thumb2;
        _joints[HandJointId.HandThumbTip] = thumbOut ? thumb2 + t * Size : wrist + (f * 0.8f + t * 0.1f + n * 0.2f) * Size;
    }

    void Finger(HandJointId knuckle, HandJointId tip, Vector3 k, Vector3 f, Vector3 n, bool straight, bool half)
    {
        _joints[knuckle] = k;
        _joints[tip] = straight ? k + f * 0.95f * Size : half ? k + f * 0.42f * Size : k + (n * 0.35f - f * 0.25f) * Size;
    }

    public Handedness Handedness { get; }
    public bool IsConnected => true;
    public bool IsHighConfidence => true;
    public bool IsDominantHand => Handedness == Handedness.Right;
    public float Scale => 1f;
    public bool IsPointerPoseValid => false;
    public bool IsTrackedDataValid => _joints.Count > 0;
    public int CurrentDataVersion => Time.frameCount;
    public event Action WhenHandUpdated { add { } remove { } }
    public bool GetFingerIsPinching(HandFinger finger) => false;
    public bool GetIndexFingerIsPinching() => false;
    public bool GetFingerIsHighConfidence(HandFinger finger) => true;
    public float GetFingerPinchStrength(HandFinger finger) => 0f;
    public bool GetPointerPose(out Pose pose) { pose = Pose.identity; return false; }
    public bool GetJointPose(HandJointId id, out Pose pose)
    {
        if (!_joints.TryGetValue(id, out Vector3 p)) p = _joints[HandJointId.HandWristRoot];
        pose = new Pose(p, _rotation);
        return true;
    }
    public bool GetRootPose(out Pose pose) => GetJointPose(HandJointId.HandWristRoot, out pose);
    public bool GetJointPoseLocal(HandJointId id, out Pose pose) { pose = Pose.identity; return false; }
    public bool GetJointPosesLocal(out ReadOnlyHandJointPoses poses) { poses = ReadOnlyHandJointPoses.Empty; return false; }
    public bool GetJointPoseFromWrist(HandJointId id, out Pose pose) { pose = Pose.identity; return false; }
    public bool GetJointPosesFromWrist(out ReadOnlyHandJointPoses poses) { poses = ReadOnlyHandJointPoses.Empty; return false; }
    public bool GetPalmPoseLocal(out Pose pose) { pose = Pose.identity; return false; }
}

/// <summary>
/// Plays the whole training area without a headset (editor only, started by TutorialPlayTest): moves a
/// simulated head and two simulated hands. All gestures go through the real recognition code.
/// </summary>
[DefaultExecutionOrder(-10000)]
public partial class TutorialTestDriver : MonoBehaviour
{
    /// <summary>Do nothing at all: tests that nobody gets stuck.</summary>
    public static bool Idle;
    public static string ShotFolder;
    /// <summary>Called when the test is over: ok, report.</summary>
    public static Action<bool, string> Finished;

    const float EyeHeight = 1.62f;
    static readonly BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

    readonly FakeHand _left = new FakeHand(Handedness.Left), _right = new FakeHand(Handedness.Right);
    readonly List<string> _log = new List<string>();
    readonly List<string> _errors = new List<string>();
    readonly List<string> _notes = new List<string>();
    PlayerRig _rig;
    TutorialManager _manager;
    float _yaw, _pitch, _stepStart, _stuck;
    Vector3 _stuckFrom;
    string _step = "";
    bool _parkTest, _endOfFrameWorks;
    int _helped, _stepsDone;
    float _avoidUntil, _avoidSide = 1f;

    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        HandGestureAutoWire.TestLeft = _left;
        HandGestureAutoWire.TestRight = _right;
        // Some scripts already found the real (untracked) hands in the first frame: let them search again.
        foreach (Type type in new[] { typeof(HandZoneTracker), typeof(AEDHandHelper), typeof(HandGestureControls) })
            foreach (var script in FindObjectsByType(type, FindObjectsSortMode.None))
            {
                type.GetField("_left", F).SetValue(script, null);
                type.GetField("_right", F).SetValue(script, null);
                type.GetField("_nextSearch", F)?.SetValue(script, 0f);
            }
        gameObject.AddComponent<TutorialTestEndOfFrame>().Driver = this;
        Application.logMessageReceived += OnLog;
        StartCoroutine(Whole());
        StartCoroutine(CheckEndOfFrame());
    }

    void OnDestroy() => Application.logMessageReceived -= OnLog;

    IEnumerator CheckEndOfFrame()
    {
        yield return new WaitForEndOfFrame();
        _endOfFrameWorks = true;
    }

    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
        {
            if (message.StartsWith("Not allowed to access")) { _outlineErrors++; return; } // QuickOutline on meshes of the park
            string line = type + ": " + message.Split('\n')[0];
            if (!_errors.Contains(line)) _errors.Add(line + (type == LogType.Exception ? " @ " + stack.Split('\n')[0] : ""));
        }
    }

    void Note(string text)
    {
        string line = $"{Time.time,7:0.0}s  {text}";
        _log.Add(line);
        Debug.Log("[TutorialTest] " + line);
    }

    // ---------- Simulated head and hands ----------
    void Update()
    {
        if (_rig == null || _rig.Origin == null) { _rig = PlayerRig.Find(); if (_rig == null) return; }
        ApplyHead();
        RestHands();
        if (_parkHands.HasValue) { LookAt(_parkHands.Value); Touch(_left, _parkHands.Value); Touch(_right, _parkHands.Value); return; }
        if (_parkTest) { if (_parkWalk) Thumb(true); else if (_parkSit) Thumb(false); return; }
        if (_manager == null)
        {
            _manager = TutorialManager.Instance;
            if (_manager == null) return;
            _manager.StepFinished += OnStepFinished;
        }
        if (_manager.CurrentStep != _step)
        {
            _step = _manager.CurrentStep;
            _stepStart = Time.time;
            _shotDone = false;
            if (_step == "Airway")
            {
                Transform phone = Emergency112.Current != null ? Emergency112.Current.FloorPhone : null;
                Check(phone != null, "telefoon ligt op de grond in het oefengebied" + (phone != null ? $", hoogte {phone.position.y:0.00} m, {PlayerRig.FlatDistance(phone.position, _manager.Victim.GetBoneTransform(HumanBodyBones.Head).position) / 2.1f:0.00} m van het hoofd" : ""));
                if (phone != null) Shot("tut_phone", phone.position, 60f);
            }
            FumbleNewStep();
        }
        float inStep = Time.time - _stepStart;
        if (SkipRun) { SkipAct(); return; }
        if (!_shotDone && inStep > 0.6f) { _shotDone = true; Shot("step_" + _step); ShotSign("sign_" + _step); }
        if (_wander.HasValue) { LookAt(new Vector3(_wander.Value.x, Eye.y, _wander.Value.z)); Thumb(true); return; }
        if (inStep > (_step.StartsWith("Aed") ? 0.35f : 1.9f) && _acted != _step) { _acted = _step; Shot("act_" + _step); }
        if (inStep > 0.6f && !_measured.Contains(_step) && System.Environment.GetEnvironmentVariable("TUTORIAL_STATS") == "1")
        {
            _measured.Add(_step);
            if (_step == "Welcome" || _step == "ClipOpen" || _step == "Bystander" || _step == "Shake" || _step == "LookBoth" || _step == "WaitBus")
                StartCoroutine(Measure(_step, _rig.Head.position, _rig.Head.rotation));
        }
        if (Idle || inStep < 0.4f) return; // hands down between two steps
        if (Fumble && !_backAgain && FumbleAct()) return;
        Act(inStep);
    }
    bool _shotDone;
    string _acted = "";
    readonly HashSet<string> _measured = new HashSet<string>();
    bool _wasSuspended;
    int _stuckNotes, _outlineErrors;

    void OnStepFinished(string key, bool self)
    {
        _stepsDone++;
        var victim = _manager.Victim;
        float ground = victim.transform.position.y, lowest = 99f, highest = -99f;
        foreach (HumanBodyBones b in new[] { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
        {
            float y = victim.GetBoneTransform(b).position.y;
            lowest = Mathf.Min(lowest, y);
            highest = Mathf.Max(highest, y);
        }
        if (highest > 1f || lowest < -0.2f) Note($"FOUT  slachtoffer ligt niet op de grond: {lowest:0.00} tot {highest:0.00} m, root {ground:0.00}");
        if (highest > 1f || lowest < -0.2f) _failed++;
        if (key == "Kneel") ReportPopup("oefengebied");
        if (!self) _helped++;
        Note($"{key,-12} {(self ? "zelf gedaan" : "geholpen")} in {Time.time - _stepStart:0.0} s");
    }

    void ApplyHead()
    {
        float localYaw = Mathf.DeltaAngle(_rig.Origin.eulerAngles.y, _yaw);
        if (_wasSuspended && !HandGestureControls.Suspended && (_parkTest || !string.IsNullOrEmpty(_step)))
        {
            // The game turned the player: go on from there.
            Note($"besturing terug: hoofd {_rig.Head.eulerAngles.y:0}, rig {_rig.Origin.eulerAngles.y:0}, hoofd in rig {_rig.Head.localEulerAngles.y:0}");
            _yaw = _rig.Head.eulerAngles.y;
            localYaw = Mathf.DeltaAngle(_rig.Origin.eulerAngles.y, _yaw);
        }
        // In the bus, and before the first step, the head only follows the game.
        _wasSuspended = HandGestureControls.Suspended || (!_parkTest && string.IsNullOrEmpty(_step));
        if (_wasSuspended) { localYaw = _headTurn; _yaw = _rig.Origin.eulerAngles.y + _headTurn; _pitch = 0f; }
        var position = new Vector3(0.05f, EyeHeight, 0.03f) + _headShift; // not exactly in the middle of the play area
        if (OVRManager.instance != null)
        {
            OVRManager.instance.headPoseRelativeOffsetRotation = new Vector3(-_pitch, -localYaw, 0f);
            OVRManager.instance.headPoseRelativeOffsetTranslation = position;
        }
        _rig.Head.localPosition = position;
        _rig.Head.localRotation = Quaternion.Euler(_pitch, localYaw, 0f);
    }

    Vector3 Flat => Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
    Vector3 Side => Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
    Vector3 Eye => _rig.Head.position;

    void RestHands()
    {
        _left.Set(FakeHand.Shape.Relaxed, Eye - Side * 0.5f - Vector3.up * 1f + Flat * 0.3f, Vector3.down, Flat);
        _right.Set(FakeHand.Shape.Relaxed, Eye + Side * 0.5f - Vector3.up * 1f + Flat * 0.3f, Vector3.down, Flat);
    }

    void Thumb(bool up)
        => _right.Set(up ? FakeHand.Shape.ThumbUp : FakeHand.Shape.ThumbDown, Eye + Side * 0.4f + Flat * 0.9f - Vector3.up * 0.5f, -Side, up ? Vector3.up : Vector3.down);

    void Peace(FakeHand hand)
        => hand.Set(FakeHand.Shape.Peace, Eye + Side * (hand == _left ? -0.4f : 0.4f) + Flat * 0.9f - Vector3.up * 0.4f, Vector3.up, hand == _left ? Side : -Side);

    void Touch(FakeHand hand, Vector3 palm)
    {
        Vector3 dir = palm - Eye;
        hand.Set(FakeHand.Shape.Open, palm - dir.normalized * 0.2f, dir, hand == _left ? Side : -Side);
    }

    void LookAt(Vector3 p)
    {
        Vector3 d = p - Eye;
        _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 240f * Time.deltaTime);
        d.y = 0f;
        _pitch = Mathf.Clamp(Mathf.Atan2(Eye.y - p.y, d.magnitude) * Mathf.Rad2Deg, -20f, 60f);
    }

    /// <summary>Walks to a place; true when it is reached.</summary>
    bool Walk(Vector3 goal, float reach)
    {
        Vector3 me = _rig.Ground;
        if (PlayerRig.FlatDistance(me, goal) < reach) return true;
        // From the hall to the outside: through the front door at (0, 0, 0).
        if (me.z > 1.5f && goal.z < 0f) goal = Mathf.Abs(me.x) > 0.8f || me.z > 5f ? new Vector3(0f, 0f, 4f) : new Vector3(0f, 0f, -4f);
        else if (me.z > -3f && me.z <= 4f && goal.z < -4f && Mathf.Abs(me.x) < 2f) goal = new Vector3(0f, 0f, -4.5f);

        _stuck += Time.deltaTime;
        if (_stuck > 1.5f)
        {
            if (PlayerRig.FlatDistance(me, _stuckFrom) < 0.5f && Time.time > _avoidUntil)
            {
                if (++_stuckNotes < 25) Note($"loopt vast bij {me:0.0} op weg naar {goal:0.0} ({_step})");
                _avoidUntil = Time.time + 1.2f;
                _avoidSide = -_avoidSide;
            }
            _stuck = 0f;
            _stuckFrom = me;
        }
        Vector3 look = goal;
        if (Time.time < _avoidUntil) look = me + Quaternion.Euler(0f, 70f * _avoidSide, 0f) * (goal - me);
        look.y = Eye.y - 0.3f;
        LookAt(look);
        if (HandGestureControls.TeleportMode) TeleportTo(look);
        else Thumb(true);
        return false;
    }

    /// <summary>Points at the floor, at most 5.5 m away.</summary>
    void TeleportTo(Vector3 goal)
    {
        goal.y = _rig.Ground.y;
        LookAt(goal);
        Vector3 flat = goal - _rig.Ground, aim = goal;
        if (flat.magnitude > 5.5f) aim = _rig.Ground + flat.normalized * 5.5f;
        Vector3 from = Eye + Flat * 0.7f - Side * 0.3f - Vector3.up * 0.4f;
        _left.Set(FakeHand.Shape.Point, from, aim - from, Side);
    }

    /// <summary>Sits or stands with a thumb down; true when that is the case.</summary>
    bool Crouch(bool wanted)
    {
        if (HandGestureControls.IsCrouching == wanted) return true;
        if (Mathf.Repeat(Time.time - _stepStart, 2f) < 1.5f) Thumb(false);
        return false;
    }

    static T Field<T>(object target, string name) where T : class => target.GetType().GetField(name, F)?.GetValue(target) as T;

    void Act(float inStep)
    {
        Vector3 goal = _manager.CurrentTarget;
        switch (_step)
        {
            case "WalkThumb": Walk(goal, 0.8f); break;
            case "StopWalk": _right.Set(FakeHand.Shape.Open, Eye + Flat * 0.9f, Vector3.up, -Side); break;
            case "TeleportOn":
            case "TeleportOff": Peace(_left); break;
            case "Teleport":
            {
                TeleportTo(goal);
                break;
            }
            case "ClipOpen":
            case "ClipClose": Peace(_right); break;
            case "StepBack":
            {
                if (!Walk(goal, 1.5f)) break;
                Vector3 middle = Vector3.zero;
                foreach (var c in _manager.Crowd) middle += c.transform.position / _manager.Crowd.Length;
                LookAt(middle + Vector3.up * 2.2f);
                if (inStep % 2f < 1.5f)
                    _left.Set(FakeHand.Shape.Open, Eye + Flat * 1.1f - Vector3.up * 0.3f, Vector3.up, Side);
                break;
            }
            case "Bystander":
            case "Call112":
            {
                if (!Crouch(false)) break;
                Vector3 shoulder = _manager.Bystander.ShoulderPosition;
                if (!Walk(_manager.Bystander.transform.position, 1.6f)) break;
                LookAt(shoulder);
                Touch(_right, shoulder);
                break;
            }
            case "Kneel":
                if (Walk(goal, 0.8f)) Crouch(true);
                break;
            case "Shake": case "Airway": case "Compress": case "Breaths":
            {
                if (!Crouch(true)) break;
                foreach (var zone in FindObjectsByType<scriptbasisdetectie>(FindObjectsSortMode.None))
                {
                    Vector3 c = zone.GetComponent<Collider>().bounds.center;
                    if (!Walk(TutorialManager.KneelSpot(_manager.Victim, TutorialManager.FindMarker("BystanderSpot")), 1.2f) && !HandZoneTracker.HandsNearZone) break;
                    LookAt(c);
                    Touch(_left, c - Side * 0.1f);
                    Touch(_right, c + Side * 0.1f);
                    if (inStep < 2f) Reach(zone.name, c);
                    break;
                }
                break;
            }
            case "AedOpen":
            case "AedShock":
            {
                if (!Crouch(true)) break;
                Vector3 p = _manager.Aed.transform.position;
                LookAt(p);
                Touch(_right, p);
                Reach("AED", p);
                break;
            }
            case "AedPads":
            {
                if (!Crouch(true)) break;
                Vector3 l = Field<GameObject>(_manager.Aed, "elektrodeLinksOpBorst").transform.position;
                Vector3 r = Field<GameObject>(_manager.Aed, "elektrodeRechtsOpBorst").transform.position;
                LookAt((l + r) * 0.5f);
                Touch(_left, l);
                if (inStep > 1.5f) Touch(_right, r);
                Reach("elektroden", (l + r) * 0.5f);
                break;
            }
            case "KneelMove":
                if (Crouch(true)) Walk(goal, 0.5f);
                break;
            case "Stand": Crouch(false); break;
            case "LookBoth":
            {
                if (!Walk(goal, 1f)) break;
                Vector3 across = TutorialManager.FindMarker("KerbSouth").position - goal;
                float ahead = Mathf.Atan2(across.x, across.z) * Mathf.Rad2Deg;
                _pitch = 0f;
                _yaw = Mathf.MoveTowardsAngle(_yaw, ahead + (Mathf.Repeat(Time.time, 4f) < 2f ? -75f : 75f), 150f * Time.deltaTime);
                break;
            }
            case "Cross": Walk(goal, 1f); break;
            case "BoardBus": Walk(goal, 1f); break;
        }
    }

    // Can a real arm (about 0.75 m, times 2.1) with some leaning reach it?
    readonly HashSet<string> _reached = new HashSet<string>();
    void Reach(string what, Vector3 p)
    {
        if (!_reached.Add(what)) return;
        float d = Vector3.Distance(Eye, p) / 2.1f;
        Note($"   afstand oog tot {what}: {d:0.00} m (echte maat)");
        if (d > 1.15f) _notes.Add($"{what} ligt ver weg: {d:0.00} m");
    }

    // ---------- The locomotor in batch mode ----------
    /// <summary>WaitForEndOfFrame does not run in batch mode, but the locomotor needs it.</summary>
    public void LateStep()
    {
        if (!_endOfFrameWorks && _rig != null && _rig.Locomotor != null && _rig.Locomotor.isActiveAndEnabled)
            typeof(Oculus.Interaction.Locomotion.FirstPersonLocomotor).GetMethod("LastUpdate", F).Invoke(_rig.Locomotor, null);
        MeasureRide();
    }

    BusVehicle _bus;
    Vector3 _lastPos, _lastVelocity, _lastLocal;
    float _lastYaw, _maxAccel, _maxTurn, _maxSlip, _rideTime;
    int _rideFrames;

    void MeasureRide()
    {
        if (_rig == null || _rig.Origin == null) return;
        if (_bus == null || !HandGestureControls.Suspended)
        {
            _rideFrames = 0;
            if (HandGestureControls.Suspended)
                foreach (var b in FindObjectsByType<BusVehicle>(FindObjectsSortMode.None)) _bus = b;
            return;
        }
        float dt = Time.deltaTime;
        Vector3 p = _bus.transform.position, v = (p - _lastPos) / dt;
        float yaw = _bus.transform.eulerAngles.y;
        Vector3 local = Quaternion.Inverse(_bus.transform.rotation) * (_rig.Origin.position - p);
        if (_rideFrames > 3 && VrFade.Alpha < 0.99f) // what the player can see
        {
            _rideTime += dt;
            float accel = Mathf.Abs(v.magnitude - _lastVelocity.magnitude) / dt;
            if (Mathf.Max(v.magnitude, _lastVelocity.magnitude) > 0.2f) // the last centimetres are not noticeable
                _maxAccel = Mathf.Max(_maxAccel, accel);
            _maxTurn = Mathf.Max(_maxTurn, Mathf.Abs(Mathf.DeltaAngle(_lastYaw, yaw)) / dt);
            _maxSlip = Mathf.Max(_maxSlip, Vector3.Distance(local, _lastLocal));
        }
        _lastPos = p; _lastVelocity = v; _lastYaw = yaw; _lastLocal = local;
        _rideFrames++;
    }

    // ---------- Whole test ----------
    IEnumerator Whole()
    {
        float limit = Idle ? 1200f : 900f;
        bool preferBefore = HandGestureControls.PreferredTeleportMode;
        bool rideStarted = false;
        while (SceneManager.GetActiveScene().name != BusRide.ParkScene)
        {
            if (_step == "Ride" && !rideStarted)
            {
                rideStarted = true;
                if (Fumble) StartCoroutine(FumbleRide("tutorial"));
                if (_measured.Count > 0) StartCoroutine(MeasureLater("busstoel (oefengebied)", 2f));
            }
            if (Time.time > limit) { End("te lang bezig met stap " + _step + ", speler op " + _rig?.Ground); yield break; }
            yield return null;
        }
        Note("park geladen");
        if (SkipRun) { yield return CallInPark(); yield break; }
        ReportRide("tutorial");
        _parkTest = true;
        _rig = null;
        float t0 = Time.time;
        float nextShot = Time.time + 3f;
        int shot = 0;
        if (Fumble) StartCoroutine(FumbleRide("park"));
        if (_measured.Count > 0) StartCoroutine(MeasureLater("busstoel (park)", 10f));
        while (!ParkArrival.Finished)
        {
            if (Time.time > t0 + 120f) { End("aankomst in het park duurt te lang"); yield break; }
            if (Time.time > nextShot) { nextShot += 6f; Shot("park_ride" + shot++); }
            yield return null;
        }
        Note($"speler staat in het park na {Time.time - t0:0.0} s");
        ReportRide("park");
        Shot("park_arrived");
        for (int i = 0; i < 30; i++) yield return null;

        Check(PlayerRig.FlatDistance(_rig.Ground, new Vector3(29.26f, 0f, 174.89f)) < 0.4f, "speler op startplek park, is " + _rig.Ground);
        Check(Mathf.Abs(Mathf.DeltaAngle(_rig.Head.eulerAngles.y, 90f)) < 5f, "speler kijkt naar +X, is " + _rig.Head.eulerAngles.y);
        if (_measured.Count > 0) yield return Measure("park startplek", _rig.Head.position, _rig.Head.rotation);
        Check(_rig.Locomotor.isActiveAndEnabled && !HandGestureControls.Suspended, "besturing weer aan");
        Check(_rig.Locomotor.SpeedFactor > 1f, "loopsnelheid hersteld");
        Check(EHBOStappenChecker.Instance != null && EHBOStappenChecker.Instance.GetCurrentStep() == "Start Incident", "scenario gestart");
        var start = FindFirstObjectByType<StartschermManager>(FindObjectsInactive.Include);
        Check(start != null && !start.gameObject.activeInHierarchy, "startscherm weg");
        Check(FindObjectsByType<CarAudio>(FindObjectsSortMode.None).Length >= 5, "verkeer in het park weer aan");
        Check(FindObjectsByType<BusVehicle>(FindObjectsSortMode.None).Length == 0, "ritbus weg");
        Check(HandGestureControls.RememberMode && HandGestureControls.PreferredTeleportMode == preferBefore
              && HandGestureControls.TeleportMode == preferBefore, "loopstand is de voorkeur van de speler");
        Check(!AEDHandHelper.AllowWithoutChecker, "AED alleen via de stappen");

        // Walk in the park with the real gesture.
        if (!preferBefore)
        {
            Vector3 from = _rig.Ground;
            _yaw = 180f;
            _pitch = 0f;
            _parkWalk = true;
            for (float t = 0f; t < 2f; t += Time.deltaTime) yield return null;
            _parkWalk = false;
            Check(PlayerRig.FlatDistance(from, _rig.Ground) > 3f, "lopen in het park, " + PlayerRig.FlatDistance(from, _rig.Ground).ToString("0.0") + " m");
        }

        _parkSit = true;
        for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
        _parkSit = false;
        ReportPopup("park");
        if (Fumble) { yield return FumblePark(); End(null); yield break; }
        Check(HandGestureControls.IsCrouching, "knielen in het park");
        Shot("park_sit");
        for (float t = 0f; t < 6f; t += Time.deltaTime) yield return null;
        string afterBus = TimerState();

        // Without the simulated hands: do the scripts hold the hands of THIS scene, also after a restart?
        HandGestureAutoWire.TestLeft = HandGestureAutoWire.TestRight = null;
        SceneManager.LoadScene(BusRide.ParkScene);
        yield return null;
        yield return null;
        for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup < t + 4f;) yield return null;
        foreach (Type type in new[] { typeof(HandZoneTracker), typeof(AEDHandHelper), typeof(HandGestureControls) })
        {
            var script = FindFirstObjectByType(type);
            var hand = type.GetField("_left", F).GetValue(script) as UnityEngine.Object;
            Check(hand != null, type.Name + " heeft een levende hand na herstart");
        }
        start = FindFirstObjectByType<StartschermManager>(FindObjectsInactive.Include);
        Check(start != null && start.gameObject.activeInHierarchy && FindFirstObjectByType<ParkArrival>() == null
              && FindObjectsByType<CarAudio>(FindObjectsSortMode.None).Length >= 5 && VrFade.Alpha == 0f, "herstart van het park: gewoon startscherm, geen bus");

        // The normal start button must give exactly the same scenario as the bus.
        start.KnopStartScenario();
        for (float t = 0f; t < 8.5f; t += Time.deltaTime) yield return null;
        string afterButton = TimerState();
        Check(afterBus == afterButton, "timer na de bus (" + afterBus + ") gelijk aan na de startknop (" + afterButton + ")");
        End(null);
    }

    IEnumerator MeasureLater(string name, float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        yield return Measure(name, _rig.Head.position, _rig.Head.rotation);
    }

    static string TimerState()
    {
        var timer = FindFirstObjectByType<TimerParkscene>(FindObjectsInactive.Include);
        bool running = (bool)typeof(TimerParkscene).GetField("isTimerRunning", F).GetValue(timer);
        return $"zichtbaar {timer.gameObject.activeInHierarchy}, aan {timer.enabled}, loopt {running}";
    }
    bool _parkWalk, _parkSit;

    void ReportRide(string part)
    {
        Note($"rit {part}: {_rideTime:0.0} s, versnelling max {_maxAccel / 2.1f:0.0} m/s2, draaien max {_maxTurn:0} graden/s, trillen {_maxSlip * 1000f:0.0} mm");
        if (Fumble) { _rideTime = _maxAccel = _maxTurn = _maxSlip = 0f; _bus = null; return; } // the head was moved on purpose
        Check(_maxSlip < 0.002f, "speler zit stil in de bus (" + part + ")");
        Check(_maxAccel / 2.1f < 2.2f, "rustig optrekken en remmen (" + part + ")");
        Check(_maxTurn < 45f, "rustige bochten (" + part + ")");
        _rideTime = _maxAccel = _maxTurn = _maxSlip = 0f;
        _bus = null;
    }

    int _failed;
    void Check(bool ok, string what)
    {
        Note((ok ? "OK    " : "FOUT  ") + what);
        if (!ok) _failed++;
    }

    void End(string problem)
    {
        if (problem != null) { Note("FOUT  " + problem); _failed++; }
        if (!Idle && _helped > 0) { Note($"FOUT  {_helped} stappen niet zelf gedaan"); _failed++; }
        _log.Add($"stappen klaar: {_stepsDone}, geholpen: {_helped}, controles fout: {_failed}");
        foreach (var n in _notes) _log.Add("LET OP " + n);
        foreach (var e in _errors) _log.Add("LOG   " + e);
        if (_outlineErrors > 0) _log.Add($"LOG   {_outlineErrors}x 'Not allowed to access ... on mesh' van QuickOutline");
        Finished?.Invoke(_failed == 0, string.Join("\n", _log));
    }

    // ---------- Pictures of what the player sees ----------
    void ShotSign(string name)
    {
        TutorialSign best = null;
        foreach (var s in FindObjectsByType<TutorialSign>(FindObjectsSortMode.None))
            if (s.Current == _step && (best == null || PlayerRig.FlatDistance(s.transform.position, _rig.Ground) < PlayerRig.FlatDistance(best.transform.position, _rig.Ground))) best = s;
        if (best != null) Shot(name, best.transform.position + Vector3.up * 3f, 40f);
    }

    void Shot(string name, Vector3? lookAt = null, float fov = 85f)
    {
        if (string.IsNullOrEmpty(ShotFolder) || _rig == null || _rig.Head == null) return;
        var go = new GameObject("TestCamera");
        var camera = go.AddComponent<Camera>();
        camera.CopyFrom(_rig.Head.GetComponent<Camera>());
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.ResetProjectionMatrix();
        camera.transform.SetPositionAndRotation(_rig.Head.position, _rig.Head.rotation);
        if (lookAt.HasValue) camera.transform.LookAt(lookAt.Value);
        camera.fieldOfView = fov;
        camera.aspect = 1.4f;
        var rt = new RenderTexture(1120, 800, 24);
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var picture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(ShotFolder, name + ".png"), picture.EncodeToPNG());
        Destroy(picture);
        Destroy(go);
        camera.targetTexture = null;
        rt.Release();
    }
}

/// <summary>Runs after all other scripts of the frame.</summary>
[DefaultExecutionOrder(20000)]
public class TutorialTestEndOfFrame : MonoBehaviour
{
    public TutorialTestDriver Driver;
    void LateUpdate() => Driver.LateStep();
}
#endif
