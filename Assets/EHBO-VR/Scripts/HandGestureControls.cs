using Oculus.Interaction.Input;
using Oculus.Interaction.Locomotion;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hand-gesture controls so the game can be played without controllers:
///  - RIGHT thumbs up: walk forward in the direction you look. This is the only way to walk.
///  - Teleport mode: aim at the ground with your LEFT index finger and hold still 1 s to
///    teleport there. In walk mode pointing does nothing.
///  - LEFT thumbs down, hold 2 s: sit / kneel, again for 2 s to stand up.
///  - RIGHT peace sign "V", hold 0.5 s: open / close the clipboard.
///  - LEFT peace sign "V", hold 2 s: switch between walking and teleporting
///    (teleporting is for players who get dizzy). The choice is remembered.
///  - LEFT flat hand pushed forward (stop sign): bystanders step back.
///  - Touch the shoulder of the bystander (brown shirt) with your hand: he responds.
/// Created automatically in every scene, no setup needed.
/// </summary>
public class HandGestureControls : MonoBehaviour
{
    const float WalkSpeed = 1f;            // walking pace is set by the locomotor speed (20)
    const float PointDelay = 0.25f;        // short pokes on buttons don't start the teleport ray
    const float PointGrace = 0.15f;         // ignore short tracking dropouts
    const float WalkAcceleration = 3f;     // how fast you speed up / slow down
    float _lastPointTime = -10f;
    GestureInfo _lastPoint;
    Vector3 _walkDir, _walkVelocity;
    const float SitHoldTime = 1f;
    const float ClipboardHoldTime = 0.5f;
    const float ModeHoldTime = 2f;
    const float TeleportDwell = 1f;
    const float TeleportMaxDistance = 8f;
    const float KneelOffset = -0.7f;
    const string ModePref = "EHBO_TeleportMode";

    IHand _left, _right;
    FirstPersonLocomotor _locomotor;
    Transform _head;
    float _nextSearch, _pointTimer, _fistTimer, _thumbTimer, _peaceTimer, _dwellTimer, _stopTimer;
    bool _fistUsed, _thumbUsed, _peaceUsed, _stopUsed;
    float _lastThumbWalkTime = -10f;
    float _thumbWalkHeld;
    float _lastRightSeenTime = -10f;
    float _nextBlockLog;
    const float StopHoldTime = 0.4f;
    const float StepBackDistance = 2.5f;
    bool _teleportMode;
    Vector3 _dwellPoint;
    LineRenderer _ray, _ring;
    TextMeshPro _popup;
    float _popupUntil;
    readonly int _id = 0x48474C;

    // ---------- State for other scripts (tutorial, bus ride) ----------
    public enum MoveSource { None, Thumb }

    /// <summary>Middle of the palm of a tracked hand.</summary>
    public static bool TryGetPalm(bool left, out Vector3 palm)
    {
        palm = default;
        IHand hand = _instance == null ? null : left ? _instance._left : _instance._right;
        if (hand == null || !hand.IsTrackedDataValid) return false;
        if (!hand.GetJointPose(HandJointId.HandWristRoot, out Pose wrist) || !hand.GetJointPose(HandJointId.HandMiddle1, out Pose knuckle)) return false;
        palm = Vector3.Lerp(wrist.position, knuckle.position, 0.7f);
        return true;
    }

    static HandGestureControls _instance;
    bool _suspended;

    /// <summary>What is moving the player right now.</summary>
    public static MoveSource Mover { get; private set; }
    /// <summary>True while teleporting is on instead of walking.</summary>
    public static bool TeleportMode => _instance != null && _instance._teleportMode;
    public static bool IsCrouching => _instance != null && _instance._locomotor != null && _instance._locomotor.IsCrouching;
    /// <summary>False: a left peace sign still switches the mode, but the choice is not remembered (practice).</summary>
    public static bool RememberMode = true;
    /// <summary>
    /// The rig origin is about 1 m below the feet, so obstacles are normally looked for below the floor.
    /// True (training area): look above the floor, otherwise paving and curbs with their own collider block you.
    /// </summary>
    public static bool ObstaclesFromFeet;
    /// <summary>Called with the number of bystanders that stepped back after a stop sign.</summary>
    public static event System.Action<int> StopSignUsed;
    /// <summary>Called with the floor position after a teleport.</summary>
    public static event System.Action<Vector3> Teleported;
    /// <summary>The remembered choice of the player.</summary>
    public static bool PreferredTeleportMode => PlayerPrefs.GetInt(ModePref, 0) == 1;

    /// <summary>Switch walking / teleporting without changing the remembered choice.</summary>
    public static void SetTeleportMode(bool on)
    {
        if (_instance == null) return;
        _instance._teleportMode = on;
        _instance.HideTeleport();
    }

    /// <summary>True during the bus ride: no gestures and no height smoothing.</summary>
    public static bool Suspended
    {
        get => _instance != null && _instance._suspended;
        set
        {
            if (_instance == null || _instance._suspended == value) return;
            _instance._suspended = value;
            _instance.ResetGestures();
        }
    }

    void ResetGestures()
    {
        HideTeleport();
        _walkVelocity = _walkDir = Vector3.zero;
        _pointTimer = _fistTimer = _thumbTimer = _peaceTimer = _stopTimer = _thumbWalkHeld = 0f;
        _lastPointTime = _lastThumbWalkTime = _lastRightSeenTime = -10f;
        _hasSmoothY = false;
        Mover = MoveSource.None;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<HandGestureControls>() != null) return;
        var go = new GameObject(nameof(HandGestureControls));
        DontDestroyOnLoad(go);
        go.AddComponent<HandGestureControls>();

        // Fixed foveated rendering: render the edges of the view at lower resolution (smoother on Quest).
        OVRManager.foveatedRenderingLevel = OVRManager.FoveatedRenderingLevel.High;
        OVRManager.useDynamicFoveatedRendering = true;
    }

    void Awake()
    {
        _instance = this;
        _teleportMode = PlayerPrefs.GetInt(ModePref, 0) == 1;
        var mat = Resources.Load<Material>("TeleportMarker");
        _ray = MakeLine("TeleportRay", mat, 0.01f);
        _ring = MakeLine("TeleportRing", mat, 0.02f);
        _ring.loop = true;
        _ring.positionCount = 32;

        // Clean instruction card: light text on a dark panel, a bit below eye height.
        _popup = HudStyle.CreateLabel("GesturePopup", transform, 0.55f, new Vector2(1.3f, 0.4f));
        _popup.gameObject.SetActive(false);
    }

    LineRenderer MakeLine(string name, Material mat, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.widthMultiplier = width;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.enabled = false;
        return lr;
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.onBeforeRender += SmoothHeightBeforeRender;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.onBeforeRender -= SmoothHeightBeforeRender;
    }
    void OnSceneLoaded(Scene s, LoadSceneMode m)
    {
        // The hands are kept through an interface, so "== null" does not notice that they were destroyed.
        _nextSearch = 0f;
        _left = _right = null;
        Mover = MoveSource.None;
    }

    void Update()
    {
        if (Time.unscaledTime >= _nextSearch && (_locomotor == null || _left == null || _right == null || _head == null))
        {
            _nextSearch = Time.unscaledTime + 2f;
            HandGestureAutoWire.FindHands(out _left, out _right);
            _locomotor = FindFirstObjectByType<FirstPersonLocomotor>();
            if (_locomotor != null)
            {
                // The camera rig is scaled (2.1x), so a fixed -0.7 m was hardly noticeable.
                // Scale the kneel depth with the rig so you really go down to the victim.
                var originField = typeof(FirstPersonLocomotor).GetField("_playerOrigin",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var origin = originField != null ? originField.GetValue(_locomotor) as Transform : null;
                float rigScale = origin != null ? Mathf.Max(1f, origin.lossyScale.y) : 1f;
                _locomotor.CrouchHeightOffset = -0.8f * rigScale;
                _locomotor.SpeedFactor = Mathf.Min(_locomotor.SpeedFactor, 20f); // walk, don't run
            }
            if (Camera.main != null) _head = Camera.main.transform;
        }
        UpdatePopup();
        Mover = MoveSource.None;
        if (_head == null || _suspended) return;

        GestureInfo l = Detect(_left), r = Detect(_right);
        GestureInfo pointing = l.Gesture == Gesture.Point ? l : default; // only the left hand teleports

        // Right thumbs up = walk forward where you look.
        // Hysteresis: start after holding 0.15 s, keep going through short tracking dropouts (0.3 s).
        // Once walking, keep walking while the hand is out of view of the headset cameras
        // (a thumb held low is often not tracked for a moment). Stop only when the right hand
        // is clearly seen without a thumbs up, or after 6 s without seeing it at all.
        bool rightTracked = _right != null && _right.IsTrackedDataValid;
        if (r.Gesture == Gesture.ThumbsUp) { _lastThumbWalkTime = Time.time; _thumbWalkHeld += Time.deltaTime; _lastRightSeenTime = Time.time; }
        else if (rightTracked) _lastRightSeenTime = Time.time;

        float sinceThumb = Time.time - _lastThumbWalkTime;
        // Hand seen without thumbs up -> stop almost at once (0.1 s, just enough to ignore a one-frame glitch).
        // Hand not seen at all -> keep walking (up to 6 s), the headset simply lost your hand.
        bool keepGoing = _thumbWalkHeld >= 0.15f &&
            (sinceThumb <= 0.1f || (!rightTracked && sinceThumb <= 6f && Time.time - _lastRightSeenTime >= sinceThumb - 0.05f));
        if (!keepGoing && sinceThumb > 0.1f) _thumbWalkHeld = 0f;
        bool thumbWalk = keepGoing;
        // No walking while you sit/kneel or while your hands are at the victim (white hands),
        // otherwise a hand pose during CPR could make you slide away.
        bool walkBlocked = HandZoneTracker.HandsNearZone; // you can move while sitting, but slower
        if (walkBlocked) thumbWalk = false;

        // --- Point: teleport (only in teleport mode) ---
        // Hand tracking sometimes misses the pose for a frame or two. Keep the gesture
        // "alive" for a short grace time so the teleport ray doesn't flicker.
        if (pointing.Gesture == Gesture.Point)
        {
            _lastPointTime = Time.time;
            _lastPoint = pointing;
            _pointTimer += Time.deltaTime;
        }
        else if (Time.time - _lastPointTime > PointGrace)
        {
            _pointTimer = 0f;
        }
        bool pointActive = _pointTimer >= PointDelay && Time.time - _lastPointTime <= PointGrace;
        if (walkBlocked) _walkVelocity = Vector3.zero; // stop immediately

        if (_teleportMode)
        {
            _walkVelocity = Vector3.zero;
            UpdateTeleport(pointActive ? _lastPoint : default);
        }
        else
        {
            HideTeleport();
            Vector3 targetVelocity = Vector3.zero;
            if (thumbWalk)
            {
                Vector3 look = Vector3.ProjectOnPlane(_head.forward, Vector3.up);
                if (look.sqrMagnitude > 0.01f)
                {
                    _walkDir = look.normalized;
                    targetVelocity = _walkDir * WalkSpeed;
                }
            }
            else _walkDir = Vector3.zero;

            // Gentle speed-up and slow-down instead of instant start/stop.
            // Speed up gently, but stop quickly when the gesture ends.
            float accel = targetVelocity.sqrMagnitude > 0.0001f ? WalkAcceleration : 1000f; // stop instantly
            _walkVelocity = Vector3.MoveTowards(_walkVelocity, targetVelocity, accel * Time.deltaTime);
            if (_walkVelocity.sqrMagnitude > 0.0001f) Mover = MoveSource.Thumb;
            if (_walkVelocity.sqrMagnitude > 0.0001f) MovePlayer(_walkVelocity * ((_locomotor != null && _locomotor.IsCrouching) ? CrouchMetersPerSecond : WalkMetersPerSecond) * Time.deltaTime);
        }

        // --- Left thumbs down 2 s: sit / stand ---
        if (Hold(l.Gesture == Gesture.ThumbsDown || r.Gesture == Gesture.ThumbsDown, ref _fistTimer, ref _fistUsed, SitHoldTime)
            && _locomotor != null)
        {
            _locomotor.ToggleCrouch();
            ShowPopup(_locomotor.IsCrouching ? "Zitten" : "Staan");
            GameSounds.PlayGesture();
        }

        // --- Right peace sign: clipboard ---
        if (Hold(r.Gesture == Gesture.Peace, ref _thumbTimer, ref _thumbUsed, ClipboardHoldTime))
        {
            var clip = FindFirstObjectByType<ClipboardScaleController>();
            if (clip != null) { clip.ToggleFocus(); GameSounds.PlayGesture(); }
        }

        // --- Left peace sign 2 s: switch walk / teleport ---
        if (Hold(l.Gesture == Gesture.Peace, ref _peaceTimer, ref _peaceUsed, ModeHoldTime))
        {
            _teleportMode = !_teleportMode;
            if (RememberMode)
            {
                PlayerPrefs.SetInt(ModePref, _teleportMode ? 1 : 0);
                PlayerPrefs.Save();
            }
            // (no text: only sit/stand shows a text)
            GameSounds.PlayGesture();
        }

        // --- Left stop sign: bystanders step back ---
        bool stopSign = l.Gesture == Gesture.OpenPalm && IsStopSign(l);
        if (Hold(stopSign, ref _stopTimer, ref _stopUsed, StopHoldTime))
        {
            int n = 0;
            Vector3 from = _head.position;
            Vector3 fwd = Vector3.ProjectOnPlane(_head.forward, Vector3.up).normalized;
            foreach (var npc in FindObjectsByType<CharacterSwarmer>(FindObjectsSortMode.None))
            {
                Vector3 to = npc.transform.position - from;
                to.y = 0f;
                if (to.magnitude > 12f || Vector3.Dot(to.normalized, fwd) < 0.2f) continue; // only NPCs in front of you
                npc.StepBack(from, StepBackDistance);
                n++;
            }
            // Other bystanders with a walking route (e.g. the woman by the bench),
            // but NOT the bystander in the brown shirt (he has to stay to help you).
            foreach (var npc in FindObjectsByType<NPCMovement>(FindObjectsSortMode.None))
            {
                if (npc.GetComponent<NPCInteraction>() != null) continue;
                Vector3 to = npc.transform.position - from;
                to.y = 0f;
                if (to.magnitude > 12f || Vector3.Dot(to.normalized, fwd) < 0.2f) continue;
                npc.StepBack(from, StepBackDistance);
                n++;
            }
            if (n > 0) GameSounds.PlayGesture();
            StopSignUsed?.Invoke(n);
        }

        // --- Touch the bystander's shoulder ---
        CheckShoulderTouch(_left);
        CheckShoulderTouch(_right);
    }

    bool IsStopSign(GestureInfo g)
    {
        // Hand in front of you, fingers pointing up, palm facing forward.
        Vector3 toHand = g.Origin - _head.position;
        float ahead = Vector3.Dot(toHand, _head.forward);
        bool fingersUp = Vector3.Dot(g.Direction, Vector3.up) > 0.3f;
        Vector3 flatFwd = Vector3.ProjectOnPlane(_head.forward, Vector3.up).normalized;
        bool palmForward = Mathf.Abs(Vector3.Dot(g.Normal, flatFwd)) > 0.5f;
        return ahead > g.HandSize * 1.5f && fingersUp && palmForward;
    }

    void CheckShoulderTouch(IHand hand)
    {
        if (hand == null || !hand.IsTrackedDataValid) return;
        if (!hand.GetJointPose(HandJointId.HandMiddle1, out Pose palm)) return;
        hand.GetJointPose(HandJointId.HandIndexTip, out Pose tip);
        foreach (var npc in FindObjectsByType<NPCInteraction>(FindObjectsSortMode.None))
        {
            Vector3 shoulder = npc.ShoulderPosition;
            float reach = Mathf.Max(0.25f, npc.ShoulderWidth * 0.9f);
            if (Vector3.Distance(palm.position, shoulder) < reach || Vector3.Distance(tip.position, shoulder) < reach)
                npc.OnShoulderTouched();
        }
    }

    // Fires once when a gesture has been held long enough; it must be released before it can fire again.
    static bool Hold(bool active, ref float timer, ref bool used, float holdTime)
    {
        if (!active) { timer = 0f; used = false; return false; }
        timer += Time.deltaTime;
        if (used || timer < holdTime) return false;
        used = true;
        return true;
    }

    void UpdateTeleport(GestureInfo pointing)
    {
        if (pointing.Gesture != Gesture.Point || _pointTimer < PointDelay || _locomotor == null)
        {
            HideTeleport();
            return;
        }

        Vector3 origin = pointing.Origin;
        bool valid = TryFindFloor(origin, pointing.Direction, out Vector3 target);
        _ray.enabled = true;
        _ray.positionCount = 2;
        _ray.SetPosition(0, origin);
        _ray.SetPosition(1, valid ? target : origin + pointing.Direction * 2f);
        if (!valid) { _ring.enabled = false; _dwellTimer = 0f; return; }

        if (Vector3.Distance(target, _dwellPoint) > 0.3f) { _dwellPoint = target; _dwellTimer = 0f; }
        _dwellTimer += Time.deltaTime;

        // Ring shrinks while you hold still; when it is fully closed you teleport.
        float radius = Mathf.Lerp(0.35f, 0.1f, _dwellTimer / TeleportDwell);
        _ring.enabled = true;
        for (int i = 0; i < _ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / _ring.positionCount;
            _ring.SetPosition(i, _dwellPoint + new Vector3(Mathf.Cos(a), 0.02f, Mathf.Sin(a)) * radius);
        }

        if (_dwellTimer >= TeleportDwell)
        {
            _locomotor.HandleLocomotionEvent(new LocomotionEvent(_id, _dwellPoint, LocomotionEvent.TranslationType.Absolute));
            GameSounds.PlayTeleport();
            Teleported?.Invoke(_dwellPoint);
            _dwellTimer = 0f;
            _pointTimer = -0.5f; // short pause so you don't teleport twice in a row
            HideTeleport();
        }
    }

    bool TryFindFloor(Vector3 origin, Vector3 dir, out Vector3 point)
    {
        point = default;
        var hits = Physics.RaycastAll(origin, dir, TeleportMaxDistance, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        Transform player = _locomotor.transform.root;
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(player) || h.distance < 0.3f) continue;
            if (Vector3.Dot(h.normal, Vector3.up) < 0.7f) return false; // wall or object in the way
            point = h.point;
            return true;
        }
        return false;
    }

    void HideTeleport()
    {
        _ray.enabled = false;
        _ring.enabled = false;
        _dwellTimer = 0f;
    }

    void ShowPopup(string text) => ShowPopup(text, 2f);

    void ShowPopup(string text, float seconds)
    {
        bool wasHidden = !_popup.gameObject.activeSelf;
        _popup.text = text;
        _popup.gameObject.SetActive(true);
        HudStyle.FitPanel(_popup, 0.05f);
        _popupUntil = Time.time + seconds;
        if (wasHidden) _popupPlaced = false; // appear straight in front of you
    }

    bool _popupPlaced;
    Vector3 _popupPos;

    /// <summary>Show an instruction in front of the player (used by other scripts too).</summary>
    public static void ShowMessage(string text, float seconds)
    {
        var inst = FindFirstObjectByType<HandGestureControls>();
        // Instruction texts are turned off on request: only sitting/standing shows a text.
        _ = inst;
    }

    // --- Hand walking: our own fixed-speed walk (no physics velocity that can run away) ---
    const float WalkMetersPerSecond = 3.5f;   // running pace
    const float CrouchMetersPerSecond = 1.0f; // slow while sitting/kneeling

    Transform PlayerOrigin()
    {
        if (_origin == null && _locomotor != null)
        {
            var field = typeof(FirstPersonLocomotor).GetField("_playerOrigin",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            _origin = field != null ? field.GetValue(_locomotor) as Transform : null;
        }
        return _origin;
    }

    void MovePlayer(Vector3 move)
    {
        Transform origin = PlayerOrigin();
        if (origin == null || _head == null) return;
        move.y = 0f;
        float dist = move.magnitude;
        if (dist < 0.00001f) return;

        // Body position = under your head, at the height of your feet.
        Vector3 feet = new Vector3(_head.position.x, origin.position.y, _head.position.z);
        const float radius = 0.3f;
        Vector3 castFrom = feet + Vector3.up * 0.75f; // above curbs and small steps
        if (ObstaclesFromFeet) castFrom.y = _locomotor.transform.position.y + 0.8f;

        // Don't walk through walls, cars, fences: slide along them instead.
        for (int attempt = 0; attempt < 2 && dist > 0.00001f; attempt++)
        {
            if (!BlockingHit(castFrom, move / dist, dist + 0.05f, radius, origin, out RaycastHit hit)) break;
            LogBlock("obstakel: " + (hit.collider != null ? hit.collider.name : "rand van het gebied"));
            Vector3 n = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            move = Vector3.ProjectOnPlane(move, n);
            dist = move.magnitude;
        }
        if (dist < 0.00001f) return;
        if (ObstaclesFromFeet && BlockingHit(castFrom, move / dist, dist + 0.05f, radius, origin, out _)) return; // corner

        // Only walk where there is ground (don't walk off the map or into the sky).
        Vector3 target = feet + move;
        if (!Physics.Raycast(target + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 4f, ~0, QueryTriggerInteraction.Ignore))
        { LogBlock("geen grond"); return; }
        if (Vector3.Dot(ground.normal, Vector3.up) < 0.6f) { LogBlock("te steil: " + ground.collider.name); return; } // too steep

        origin.position += move;
    }

    void LogBlock(string why)
    {
        if (Time.time < _nextBlockLog) return;
        _nextBlockLog = Time.time + 1f;
        Debug.Log("[HandWalk] Geblokkeerd: " + why);
    }

    readonly Collider[] _touching = new Collider[16];

    bool BlockingHit(Vector3 from, Vector3 dir, float distance, float radius, Transform origin, out RaycastHit best)
    {
        best = default;
        bool found = false;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.SphereCastAll(from, radius, dir, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(origin) || (_locomotor != null && t.IsChildOf(_locomotor.transform))) continue; // ourselves
            if (h.distance <= 0f) continue; // already overlapping (e.g. standing on it): don't get stuck
            if (Vector3.Dot(h.normal, Vector3.up) > 0.7f) continue; // floor or a small step, walkable
            if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
        }
        // Training area: a wall that you already touch is skipped above, and then you could walk straight through
        // it out of the area. The middle of the body may never pass a wall.
        if (!found && ObstaclesFromFeet)
            foreach (var h in Physics.RaycastAll(from, dir, distance + 0.1f, ~0, QueryTriggerInteraction.Ignore))
            {
                Transform t = h.collider.transform;
                if (t.IsChildOf(origin) || (_locomotor != null && t.IsChildOf(_locomotor.transform))) continue;
                if (Vector3.Dot(h.normal, Vector3.up) > 0.7f) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
            }
        // Leaned into the edge of the area ("Grens"): only the way back is free.
        if (!found && ObstaclesFromFeet)
        {
            int n = Physics.OverlapSphereNonAlloc(from, 0.05f, _touching, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && !found; i++)
            {
                if (_touching[i].name != "Grens") continue;
                Transform wall = _touching[i].transform;
                Vector3 back = wall.InverseTransformPoint(from).x < 0f ? -wall.right : wall.right;
                if (Vector3.Dot(dir, back) < -0.0001f) { best.normal = back; found = true; }
            }
        }
        return found;
    }

    // --- Smooth walking over bumpy ground ---
    // The locomotor puts the camera exactly on the ground height every frame, so every small bump in the
    // park terrain or a curb makes the view jump up and down. We ease the height instead.
    Transform _origin;
    float _smoothY;
    bool _hasSmoothY;

    void SmoothHeightBeforeRender()
    {
        if (_suspended) return;
        if (_origin == null)
        {
            if (_locomotor == null) return;
            var field = typeof(FirstPersonLocomotor).GetField("_playerOrigin",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            _origin = field != null ? field.GetValue(_locomotor) as Transform : null;
            if (_origin == null) return;
            _hasSmoothY = false;
        }

        float targetY = _origin.position.y; // what the locomotor wants this frame
        float scale = Mathf.Max(0.1f, _origin.lossyScale.y);
        if (!_hasSmoothY || Mathf.Abs(targetY - _smoothY) > 1.5f * scale) // teleport or big drop: jump directly
        {
            _smoothY = targetY;
            _hasSmoothY = true;
            return;
        }
        _smoothY = Mathf.Lerp(_smoothY, targetY, 1f - Mathf.Exp(-10f * Time.deltaTime));
        Vector3 p = _origin.position;
        p.y = _smoothY;
        _origin.position = p;
    }

    void UpdatePopup()
    {
        if (!_popup.gameObject.activeSelf) return;
        if (Time.time > _popupUntil || _head == null) { _popup.gameObject.SetActive(false); return; }
        Vector3 fwd = Vector3.ProjectOnPlane(_head.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = _head.forward;
        Vector3 target = _head.position + fwd * 1.4f + Vector3.down * 0.35f;

        // Lazy follow: the card glides after your view instead of sticking to your head.
        if (!_popupPlaced) { _popupPos = target; _popupPlaced = true; }
        else _popupPos = Vector3.Lerp(_popupPos, target, 1f - Mathf.Exp(-3f * Time.deltaTime));
        _popup.transform.position = _popupPos;
        Vector3 look = _popupPos - _head.position;
        look.y = 0f;
        if (look.sqrMagnitude > 0.0001f) _popup.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
    }

    enum Gesture { None, Point, Fist, ThumbsUp, ThumbsDown, Peace, OpenPalm }

    struct GestureInfo
    {
        public Gesture Gesture;
        public Vector3 Origin, Direction, Normal;
        public float HandSize;
    }

    static GestureInfo Detect(IHand hand)
    {
        var info = new GestureInfo();
        if (hand == null || !hand.IsTrackedDataValid) return info;
        if (!hand.GetJointPose(HandJointId.HandWristRoot, out Pose wrist)) return info;

        bool index = Extended(hand, wrist, HandJointId.HandIndex1, HandJointId.HandIndexTip, out bool indexCurled);
        bool middle = Extended(hand, wrist, HandJointId.HandMiddle1, HandJointId.HandMiddleTip, out bool middleCurled);
        bool ring = Extended(hand, wrist, HandJointId.HandRing1, HandJointId.HandRingTip, out bool ringCurled);
        bool pinky = Extended(hand, wrist, HandJointId.HandPinky1, HandJointId.HandPinkyTip, out bool pinkyCurled);
        bool noFingerExtended = !index && !middle && !ring && !pinky;

        if (!hand.GetJointPose(HandJointId.HandThumbTip, out Pose thumbTip) ||
            !hand.GetJointPose(HandJointId.HandThumb2, out Pose thumbBase) ||
            !hand.GetJointPose(HandJointId.HandIndex1, out Pose indexBase) ||
            !hand.GetJointPose(HandJointId.HandIndexTip, out Pose indexTip)) return info;

        // The camera rig is scaled, so measure relative to the size of the hand.
        hand.GetJointPose(HandJointId.HandMiddle1, out Pose middleBase);
        hand.GetJointPose(HandJointId.HandPinky1, out Pose pinkyBase);
        hand.GetJointPose(HandJointId.HandMiddleTip, out Pose middleTip);
        float handSize = Mathf.Max(0.01f, Vector3.Distance(wrist.position, middleBase.position));
        info.HandSize = handSize;
        bool thumbOut = Vector3.Distance(thumbTip.position, indexBase.position) > 0.6f * handSize;
        float thumbUp = Vector3.Dot((thumbTip.position - thumbBase.position).normalized, Vector3.up);
        bool othersCurled = middleCurled && ringCurled && pinkyCurled;

        // Thumbs up / down: a closed-ish hand (no finger stretched out) with the thumb clearly out.
        // Checked first and with looser limits, so it is recognised reliably.
        if (noFingerExtended && thumbOut && thumbUp > 0.5f)
        {
            info.Gesture = Gesture.ThumbsUp;
        }
        else if (noFingerExtended && thumbOut && thumbUp < -0.5f)
        {
            info.Gesture = Gesture.ThumbsDown;
        }
        else if (index && othersCurled)
        {
            info.Gesture = Gesture.Point;
            info.Origin = indexTip.position;
            info.Direction = (indexTip.position - indexBase.position).normalized;
        }
        else if (indexCurled && othersCurled)
        {
            if (!thumbOut) info.Gesture = Gesture.Fist;
        }
        else if (index && middle && ringCurled && pinkyCurled)
        {
            info.Gesture = Gesture.Peace;
        }
        else if (index && middle &&
                 Extended(hand, wrist, HandJointId.HandRing1, HandJointId.HandRingTip, out _) &&
                 Extended(hand, wrist, HandJointId.HandPinky1, HandJointId.HandPinkyTip, out _))
        {
            info.Gesture = Gesture.OpenPalm;
            info.Origin = middleBase.position;
            info.Direction = (middleTip.position - wrist.position).normalized;
            info.Normal = Vector3.Cross(indexBase.position - wrist.position, pinkyBase.position - wrist.position).normalized;
        }
        return info;
    }

    // A finger is extended when its tip is much further from the wrist than its base knuckle.
    static bool Extended(IHand hand, Pose wrist, HandJointId knuckle, HandJointId tip, out bool curled)
    {
        curled = false;
        if (!hand.GetJointPose(knuckle, out Pose k) || !hand.GetJointPose(tip, out Pose t)) return false;
        float baseDist = Vector3.Distance(wrist.position, k.position);
        if (baseDist < 0.01f) return false;
        float ratio = Vector3.Distance(wrist.position, t.position) / baseDist;
        curled = ratio < 1.25f;
        return ratio > 1.6f;
    }
}
