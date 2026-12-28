using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Runs the training area: one step after the other the player does every gesture and every first-aid
/// action of the game. Boards show a picture with a short text, a voice explains it, a green circle shows
/// where to go. Nobody gets stuck: after a while there is a hint, and after two minutes help.
/// The scene objects are connected by TutorialWiring (editor).
/// </summary>
public class TutorialManager : MonoBehaviour
{
    [Header("Slachtoffer")]
    [SerializeField] Animator victim;
    [SerializeField] scriptbasisdetectie zoneShake, zoneAirway, zoneCompress, zoneBreaths;
    [SerializeField] GameObject handsShake, handsAirway, handsCompress, handsBreaths;
    [SerializeField] AEDInteraction aed;

    [Header("Omstanders")]
    [SerializeField] NPCInteraction bystander;
    [SerializeField] CharacterSwarmer[] crowd = new CharacterSwarmer[0];

    [Header("Overig")]
    [SerializeField] ClipboardScaleController clipboard;
    [SerializeField] TutorialTraffic traffic;

    const float Radius = 1.4f;       // size of the circles
    const float InCircle = 2f;       // you do not have to stand exactly in it
    const float AwayFrom = 5.5f;     // further from the victim than this: show the way back
    const float RepeatVoice = 20f, HintAfter = 60f;
    static float HelpAfter = 120f;

    public static TutorialManager Instance { get; private set; }

    /// <summary>The step the player is doing now ("Ride" in the bus).</summary>
    public string CurrentStep { get; private set; } = "";
    /// <summary>For the test: step name and whether the player did it himself (false: helped along).</summary>
    public event Action<string, bool> StepFinished;
    public Vector3 CurrentTarget { get; private set; }
    public Animator Victim => victim;
    public AEDInteraction Aed => aed;
    public NPCInteraction Bystander => bystander;
    public CharacterSwarmer[] Crowd => crowd;
    public BusVehicle Bus => _ride != null ? _ride.Bus : null;

    PlayerRig _rig;
    AudioSource _voice;
    TutorialTarget _target;
    BusRide _ride;
    SchoolDoors _doors;
    TutorialSign[] _signs;
    readonly List<TutorialSign> _shown = new List<TutorialSign>();
    float _voiceEnd;

    // What happened since the start of the step.
    int _touches, _steppedBack;
    Vector3? _teleportedTo;
    bool _lookedLeft, _lookedRight, _practiceDone, _preferTeleport, _started;
    Vector3 _kneelSpot, _path;

    // ---------- Markers ----------
    static Transform _markers;

    /// <summary>A place that the map builder marked (child of TutorialMarkers).</summary>
    public static Transform FindMarker(string name)
    {
        if (_markers == null)
        {
            var root = GameObject.Find("TutorialMarkers");
            if (root == null) return null;
            _markers = root.transform;
        }
        foreach (var t in _markers.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        Debug.LogWarning("[Tutorial] Marker ontbreekt: " + name);
        return null;
    }

    static Vector3 At(string marker) => FindMarker(marker) is Transform t ? t.position : Vector3.zero;

    // ---------- Start ----------
    void Awake()
    {
        Instance = this;
        HandGestureControls.ObstaclesFromFeet = true;
        _voice = gameObject.AddComponent<AudioSource>();
        _voice.spatialBlend = 0f;
        _voice.playOnAwake = false;
        _target = TutorialTarget.Create(transform);
        _ride = gameObject.AddComponent<BusRide>();
        _signs = FindObjectsByType<TutorialSign>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        _doors = FindFirstObjectByType<SchoolDoors>();
        if (_doors != null) _doors.buitendeurenOp = false;

        SetZone(null, null);
        if (aed != null) aed.gameObject.SetActive(false);
        LayVictim(victim, FindMarker("VictimSpot"), FindMarker("BystanderSpot"));
        if (victim != null) PlaceBesideVictim();
        Vector3 along = At("KerbNorth") - At("CrowdSpot");
        along.y = 0f;
        _path = along.sqrMagnitude > 1f ? along.normalized : Vector3.back;
        VrFade.Set(1f);
    }

    void OnEnable()
    {
        NPCInteraction.ShoulderTouched += OnShoulder;
        HandGestureControls.StopSignUsed += OnStopSign;
        HandGestureControls.Teleported += OnTeleported;
    }

    void OnDisable()
    {
        NPCInteraction.ShoulderTouched -= OnShoulder;
        HandGestureControls.StopSignUsed -= OnStopSign;
        HandGestureControls.Teleported -= OnTeleported;
        AEDHandHelper.AllowWithoutChecker = false;
        HandGestureControls.ObstaclesFromFeet = false;
        // Left in the middle of the teleport practice: the player keeps the mode he had.
        if (_started && !_practiceDone) HandGestureControls.SetTeleportMode(_preferTeleport);
        HandGestureControls.RememberMode = true;
        if (Instance == this) Instance = null;
    }

    void OnShoulder(NPCInteraction npc) { if (npc == bystander) _touches++; }
    void OnStopSign(int count) => _steppedBack += count;
    void OnTeleported(Vector3 p) => _teleportedTo = p;

    IEnumerator Start()
    {
        // Wait for the rig, the gesture scripts and the first head positions of the headset.
        while (_rig == null || !_rig.Valid || FindFirstObjectByType<HandGestureControls>() == null)
        {
            _rig = PlayerRig.Find();
            yield return null;
        }
        for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;

        _preferTeleport = HandGestureControls.PreferredTeleportMode;
        HandGestureControls.RememberMode = false;
        HandGestureControls.SetTeleportMode(false);
        _started = true;

        var start = FindMarker("PlayerStart");
        if (start != null) _rig.Place(start.position, start.forward);
        for (int i = 0; i < 5; i++) yield return null;
        _skipBoard = TutorialSkip.Create(transform, _rig.Ground, start != null ? start.forward : _rig.Head.forward, _rig.Head.position.y - _rig.Ground.y, () => StartCoroutine(SkipToPark()));
        yield return VrFade.To(0f, 1f);
        _lesson = StartCoroutine(Run());
    }

    TutorialSkip _skipBoard;
    Coroutine _lesson;

    /// <summary>Skip the training area: straight to the park, with its own start screen.</summary>
    IEnumerator SkipToPark()
    {
        if (_lesson != null) StopCoroutine(_lesson);
        CurrentStep = "Skip";
        _voice.Stop();
        _target.Hide();
        yield return VrFade.To(1f, 0.6f);
        BusRide.ArriveInPark = false;
        VrFade.ClearAfterLoad = true;
        UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(BusRide.ParkScene);
    }

    // ---------- The victim ----------
    const float BodyThickness = 0.11f; // from the hip bone to the back

    /// <summary>
    /// Lets the victim fall in one go and puts him with his chest on the spot, his body at right angles to
    /// the direction of the bystander. Also used in the editor for the pictures.
    /// </summary>
    public static void LayVictim(Animator victim, Transform spot, Transform bystanderSpot)
    {
        if (victim == null || spot == null) return;
        var culling = victim.cullingMode;
        victim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        victim.Rebind();
        victim.SetBool("shocked", true);
        for (int i = 0; i < 150; i++) victim.Update(0.1f);
        victim.cullingMode = culling;

        Transform hips = victim.GetBoneTransform(HumanBodyBones.Hips), head = victim.GetBoneTransform(HumanBodyBones.Head);
        Transform root = victim.transform;
        Vector3 body = Vector3.ProjectOnPlane(head.position - hips.position, Vector3.up);
        Vector3 toBystander = bystanderSpot != null ? Vector3.ProjectOnPlane(bystanderSpot.position - spot.position, Vector3.up) : spot.right;
        Vector3 wanted = Vector3.Cross(Vector3.up, toBystander);
        root.RotateAround(hips.position, Vector3.up, Vector3.SignedAngle(body, wanted, Vector3.up));
        Vector3 chest = Vector3.Lerp(hips.position, head.position, 0.6f);
        // By his body, not by his root: in the lying pose the body is about 2 m above the root.
        float back = Mathf.Min(hips.position.y, head.position.y) - BodyThickness * root.lossyScale.y;
        root.position += new Vector3(spot.position.x - chest.x, spot.position.y - back, spot.position.z - chest.z);
        Physics.SyncTransforms();
    }

    /// <summary>The player kneels opposite the bystander; the AED lies beside the head, within reach.</summary>
    void PlaceBesideVictim()
    {
        _kneelSpot = KneelSpot(victim, FindMarker("BystanderSpot"));
        if (aed != null) PlaceAed(aed.transform, victim, FindMarker("BystanderSpot"));
    }

    static void Around(Animator victim, Transform bystanderSpot, out Vector3 chest, out Vector3 toHead, out Vector3 toPlayer)
    {
        Vector3 hips = victim.GetBoneTransform(HumanBodyBones.Hips).position, head = victim.GetBoneTransform(HumanBodyBones.Head).position;
        chest = Vector3.Lerp(hips, head, 0.6f);
        chest.y = bystanderSpot != null ? bystanderSpot.position.y : 0f; // floor
        toHead = Vector3.ProjectOnPlane(head - hips, Vector3.up).normalized;
        toPlayer = Vector3.Cross(Vector3.up, toHead);
        if (bystanderSpot != null && Vector3.Dot(toPlayer, bystanderSpot.position - chest) > 0f) toPlayer = -toPlayer;
    }

    public static Vector3 KneelSpot(Animator victim, Transform bystanderSpot)
    {
        Around(victim, bystanderSpot, out Vector3 chest, out _, out Vector3 toPlayer);
        return chest + toPlayer * 1.5f;
    }

    public static void PlaceAed(Transform aed, Animator victim, Transform bystanderSpot)
    {
        Around(victim, bystanderSpot, out Vector3 chest, out Vector3 toHead, out Vector3 toPlayer);
        Vector3 p = chest + toHead * 1.5f + toPlayer * 1.0f;
        p.y = chest.y + 0.06f;
        aed.position = p;
    }

    void SetZone(scriptbasisdetectie zone, GameObject hands)
    {
        foreach (var z in new[] { zoneShake, zoneAirway, zoneCompress, zoneBreaths }) if (z != null) z.gameObject.SetActive(z == zone);
        foreach (var h in new[] { handsShake, handsAirway, handsCompress, handsBreaths }) if (h != null) h.SetActive(h == hands);
    }

    // ---------- One step ----------
    class Step
    {
        public string Key;
        public string[] Signs;
        public Vector3? Goal;                 // green circle
        public bool Walk;                     // helped by a teleport to the circle instead of skipping
        public bool MustWait;                 // never skipped: something else has to happen first (the bus)
        public Func<bool> Done;
        public Func<float> Progress;          // rises while the player is busy with it
        public Func<string> Hint;             // extra line, e.g. "stand up first"
        public Action Skip;                   // do it for the player
        public bool? Teleport;                // this step only works with teleporting on (or off): undo a switch by accident
        public Vector3? Stay;                 // place of the work: a circle shows the way back to whoever walked away
    }

    IEnumerator Do(Step step)
    {
        CurrentStep = step.Key;
        _touches = _steppedBack = 0;
        _teleportedTo = null;
        _stillFor = 0f;
        CurrentTarget = step.Goal ?? Vector3.zero;
        if (step.Goal.HasValue) _target.Show(step.Goal.Value, Radius); else _target.Hide();
        ShowOn(step.Key, step.Signs);
        Say(step.Key);

        float idle = 0f, best = Best(step);
        float nextVoice = RepeatVoice;
        bool self = true;
        while (!step.Done())
        {
            yield return null;
            Track();
            if (step.Teleport.HasValue && HandGestureControls.TeleportMode != step.Teleport.Value) HandGestureControls.SetTeleportMode(step.Teleport.Value);
            bool away = false;
            if (step.Stay.HasValue)
            {
                away = !Near(step.Stay.Value, _target.Visible ? 3f : AwayFrom);
                if (away != _target.Visible) { if (away) _target.Show(step.Stay.Value, Radius); else _target.Hide(); }
            }
            idle += Time.deltaTime;
            float now = Best(step);
            if (now > best + (step.Goal.HasValue ? 1f : 0.2f)) { best = now; idle = 0f; nextVoice = RepeatVoice; }

            if (idle > nextVoice && Time.time > _voiceEnd) { Say(step.Key); nextVoice = idle + (_voiceEnd - Time.time) + RepeatVoice; }
            string hint = step.Hint != null ? step.Hint() : null;
            if (away) hint = "Ga terug naar het slachtoffer.";
            if (string.IsNullOrEmpty(hint)) hint = idle > HintAfter ? "Lukt het niet? Kijk naar het plaatje." : "";
            foreach (var s in _shown) s.SetHint(hint);

            if (idle < HelpAfter) continue;
            if (step.Walk && PlayerRig.FlatDistance(_rig.Ground, step.Goal.Value) > Radius)
            {
                Debug.Log("[Tutorial] Speler wordt naar de cirkel gebracht: " + step.Key);
                yield return BringPlayer(step.Goal.Value);
                self = false;
                idle = 0f;
                nextVoice = RepeatVoice;
                best = Best(step);
                continue;
            }
            if (step.MustWait) { idle = 0f; nextVoice = RepeatVoice; continue; }
            Debug.Log("[Tutorial] Stap automatisch verder: " + step.Key);
            step.Skip?.Invoke();
            self = false;
            break;
        }
        foreach (var s in _shown) { s.SetHint(""); s.SetDone(true); }
        if (self) GameSounds.PlayGesture();
        _target.Hide();
        StepFinished?.Invoke(step.Key, self);
        yield return Wait(0.8f);
    }

    float Best(Step step)
    {
        float p = step.Progress != null ? step.Progress() : 0f;
        if (step.Goal.HasValue) p -= PlayerRig.FlatDistance(_rig.Ground, step.Goal.Value);
        return p;
    }

    IEnumerator BringPlayer(Vector3 spot)
    {
        yield return VrFade.To(1f, 0.3f);
        _rig.Place(spot);
        for (int i = 0; i < 4; i++) yield return null;
        yield return VrFade.To(0f, 0.4f);
    }

    static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
    }

    void Track()
    {
        _stillFor = HandGestureControls.Mover == HandGestureControls.MoveSource.None ? _stillFor + Time.deltaTime : 0f;
    }
    float _stillFor;

    static Emergency112.Stage OperatorStage(string key) => key switch
    {
        "Airway" => Emergency112.Stage.Airway,
        "Compress" => Emergency112.Stage.Compress,
        "Breaths" => Emergency112.Stage.Breaths,
        "AedOpen" => Emergency112.Stage.AedOpen,
        "AedPads" => Emergency112.Stage.AedPads,
        "AedShock" => Emergency112.Stage.AedShock,
        _ => Emergency112.Stage.None,
    };

    void Say(string key)
    {
        // During the 112 call the operator explains the step, just like in the park.
        var stage = OperatorStage(key);
        if (stage != Emergency112.Stage.None && Emergency112.Current != null && Emergency112.Current.Guiding)
        {
            _voice.Stop();
            _voiceEnd = Time.time + Emergency112.Current.Instruct(stage);
            return;
        }
        var clip = Resources.Load<AudioClip>("Tutorial/Voice/" + key);
        _voice.Stop();
        _voice.clip = clip;
        _voiceEnd = Time.time + (clip != null ? clip.length : 0f);
        if (clip != null) _voice.Play();
        else Debug.LogWarning("[Tutorial] Stem ontbreekt: " + key);
    }

    void ShowOn(string key, string[] names)
    {
        foreach (var s in _shown) if (Array.IndexOf(names, s.name) < 0) s.Clear();
        _shown.Clear();
        foreach (var s in _signs)
            if (s != null && Array.IndexOf(names, s.name) >= 0) { s.Show(key); _shown.Add(s); }
    }

    bool Near(Vector3 p, float distance = InCircle) => PlayerRig.FlatDistance(_rig.Ground, p) < distance;

    // ---------- The whole lesson ----------
    static readonly string[] Hall = { "Sign_Hall1", "Sign_Hall2", "Sign_Clip" };
    static readonly string[] CrowdSigns = { "Sign_Clip", "Sign_Crowd" };
    static readonly string[] VictimSigns = { "Sign_Crowd", "Sign_Victim" };
    static readonly string[] KerbSigns = { "Sign_Victim", "Sign_Kerb" };
    static readonly string[] BusSigns = { "Sign_Kerb", "Sign_Bus" };

    IEnumerator Run()
    {
        Vector3 walk1 = At("Walk1");
        // Teleporting starts in the first circle: within reach (8 m), on the free floor towards the doors.
        Vector3 teleport1 = Vector3.MoveTowards(walk1, At("Walk2"), 5.5f);

        yield return Do(new Step { Key = "Welcome", Signs = Hall, Done = () => Time.time > _voiceEnd });
        yield return Do(new Step { Key = "WalkThumb", Signs = Hall, Teleport = false, Goal = walk1, Walk = true, Done = () => Near(walk1) });
        yield return Do(new Step { Key = "StopWalk", Signs = Hall, Teleport = false, Goal = walk1, Walk = true, Done = () => Near(walk1, 3f) && _stillFor > 1f });

        // Teleporting. Whoever already prefers it keeps it on.
        if (!HandGestureControls.TeleportMode)
            yield return Do(new Step
            {
                Key = "TeleportOn", Signs = Hall, Done = () => HandGestureControls.TeleportMode,
                Skip = () => HandGestureControls.SetTeleportMode(true),
            });
        yield return Do(new Step
        {
            Key = "Teleport", Signs = Hall, Teleport = true, Goal = teleport1, Walk = true,
            Done = () => _teleportedTo.HasValue && PlayerRig.FlatDistance(_teleportedTo.Value, teleport1) < 3f,
        });
        if (!_preferTeleport)
            yield return Do(new Step
            {
                Key = "TeleportOff", Signs = Hall, Done = () => !HandGestureControls.TeleportMode,
                Skip = () => HandGestureControls.SetTeleportMode(false),
            });
        // From here on the mode is the player's own choice again, and it is remembered.
        _practiceDone = true;
        HandGestureControls.RememberMode = true;

        yield return Do(new Step
        {
            Key = "ClipOpen", Signs = Hall, Done = () => clipboard == null || clipboard.IsFocused,
            Skip = () => clipboard.ToggleFocus(),
        });
        yield return Wait(1.5f); // have a look at it
        yield return Do(new Step
        {
            Key = "ClipClose", Signs = Hall, Done = () => clipboard == null || !clipboard.IsFocused,
            Skip = () => clipboard.ToggleFocus(),
        });
        if (_doors != null)
        {
            _doors.buitendeurenOp = true;
            _doors.openDistance = Mathf.Max(_doors.openDistance, 5f);
        }

        if (_skipBoard != null) Destroy(_skipBoard.gameObject);

        // ---------- Outside ----------
        Vector3 crowdSpot = At("CrowdSpot");
        yield return Do(new Step { Key = "StepBack", Signs = CrowdSigns, Goal = crowdSpot, Done = () => _steppedBack > 0 });
        StartCoroutine(ClearPath());
        yield return Wait(1.5f);

        Outline outline = bystander != null ? bystander.GetComponent<Outline>() : null;
        Vector3 bystanderAt = bystander != null ? bystander.transform.position : _kneelSpot;
        if (outline != null) outline.enabled = true;
        yield return Do(new Step
        {
            Key = "Bystander", Signs = VictimSigns, Goal = bystanderAt, Done = () => _touches > 0,
            Hint = () => HandGestureControls.IsCrouching ? "Je zit nog. Duim omlaag om op te staan." : null,
        });
        if (outline != null) outline.enabled = false;

        yield return Do(new Step
        {
            Key = "Kneel", Signs = VictimSigns, Goal = _kneelSpot,
            Done = () => HandGestureControls.IsCrouching && Near(_kneelSpot, 6f),
            Hint = () => HandGestureControls.IsCrouching ? "Ga naar de groene cirkel." : null,
            Skip = () => _rig.Locomotor.Crouch(true),
        });

        yield return Zone("Shake", zoneShake, handsShake);

        if (outline != null) outline.enabled = true;
        yield return Do(new Step
        {
            Key = "Call112", Signs = VictimSigns, Goal = bystanderAt, Done = () => _touches > 0,
            Hint = () => HandGestureControls.IsCrouching ? "Sta eerst op: duim omlaag." : null,
        });
        if (outline != null) outline.enabled = false;
        if (bystander != null)
        {
            StartCoroutine(Call112());
            CurrentStep = "Calling";
            // First the call: he lays the phone down and the operator takes over the explanation.
            for (float t = 0f; t < 45f && (Emergency112.Current == null || !Emergency112.Current.Guiding); t += Time.deltaTime) yield return null;
        }

        yield return Zone("Airway", zoneAirway, handsAirway);
        yield return Zone("Compress", zoneCompress, handsCompress);
        yield return Zone("Breaths", zoneBreaths, handsBreaths);
        SetZone(null, null);

        if (aed != null) yield return UseAed();

        if (Emergency112.Current != null) Emergency112.Current.HangUp();

        Vector3 kneelMove = At("KneelMove");
        yield return Do(new Step
        {
            Key = "KneelMove", Signs = VictimSigns, Goal = kneelMove, Walk = true,
            Done = () => HandGestureControls.IsCrouching && Near(kneelMove, 1.2f),
            Hint = () => HandGestureControls.IsCrouching ? null : "Kniel eerst: duim omlaag.",
        });
        yield return Do(new Step
        {
            Key = "Stand", Signs = VictimSigns, Done = () => !HandGestureControls.IsCrouching,
            Skip = () => _rig.Locomotor.Crouch(false),
        });

        // ---------- Crossing and bus ----------
        Vector3 kerb = At("KerbNorth"), across = At("KerbSouth") - kerb, busWait = At("BusStopWait");
        _lookedLeft = _lookedRight = false;
        yield return Do(new Step
        {
            Key = "LookBoth", Signs = KerbSigns, Goal = kerb, Walk = true,
            Progress = () => (_lookedLeft ? 2f : 0f) + (_lookedRight ? 2f : 0f),
            Done = () => LookedBothWays(kerb, across),
        });
        if (traffic != null) { traffic.HoldAll = true; traffic.EastClosed = true; } // the bus needs an empty lane
        yield return Do(new Step { Key = "Cross", Signs = BusSigns, Goal = busWait, Walk = true, Done = () => Near(busWait) });

        ShowOn("WaitBus", BusSigns);
        StartCoroutine(_ride.Arrive(traffic, _rig));
        yield return Do(new Step { Key = "WaitBus", Signs = BusSigns, Goal = busWait, Walk = true, MustWait = true, Done = () => _ride.AtStop });
        Vector3 door = _ride.Bus.DoorOutside;
        yield return Do(new Step { Key = "BoardBus", Signs = BusSigns, Goal = door, Walk = true, Done = () => Near(door, 3f) });

        CurrentStep = "Ride";
        _target.Hide();
        yield return _ride.BoardAndLeave(_rig, () =>
        {
            foreach (var s in _shown) s.Clear();
            if (clipboard != null && clipboard.IsFocused) clipboard.ToggleFocus(); // no gestures in the bus: it could not be closed there
            if (traffic != null) traffic.HoldAll = false;
            Say("Ride");
        });
    }

    IEnumerator Zone(string key, scriptbasisdetectie zone, GameObject hands)
    {
        if (zone == null) yield break;
        SetZone(zone, hands);
        yield return Do(new Step
        {
            Key = key, Signs = VictimSigns, Stay = _kneelSpot, Done = () => zone.isTaskFinished,
            Progress = () => zone.elapsedActionTime,
            Hint = () => HandGestureControls.IsCrouching ? null : "Kniel bij het slachtoffer: duim omlaag.",
        });
        // The white hands show the compressions for a moment (GhostHandAnimatie switches them off itself).
        if (hands != null && hands.GetComponent<GhostHandAnimatie>() != null && zone.isTaskFinished)
            for (float t = 0f; t < 8f && hands.activeSelf; t += Time.deltaTime) yield return null;
        SetZone(null, null);
    }

    IEnumerator UseAed()
    {
        aed.gameObject.SetActive(true);
        AEDHandHelper.AllowWithoutChecker = true;
        GameSounds.PlayGesture();
        yield return null; // AEDInteraction.Start
        Func<string> kneel = () => HandGestureControls.IsCrouching ? null : "Kniel bij het slachtoffer: duim omlaag.";
        yield return Do(new Step { Key = "AedOpen", Signs = VictimSigns, Stay = _kneelSpot, Done = () => aed.IsOpen, Hint = kneel, Skip = () => aed.OnAEDClicked() });
        yield return Do(new Step
        {
            Key = "AedPads", Signs = VictimSigns, Stay = _kneelSpot, Done = () => aed.IsLinksGeplakt && aed.IsRechtsGeplakt, Hint = kneel,
            Progress = () => (aed.IsLinksGeplakt ? 1f : 0f) + (aed.IsRechtsGeplakt ? 1f : 0f),
            Skip = () => { aed.PlakElektrode(true); aed.PlakElektrode(false); },
        });
        yield return Do(new Step { Key = "AedShock", Signs = VictimSigns, Stay = _kneelSpot, Done = () => aed.IsAfgerond, Hint = kneel, Skip = () => aed.OnAEDClicked() });
        if (Emergency112.Current != null) Emergency112.Current.Instruct(Emergency112.Stage.Quiet); // now the AED speaks
        yield return Wait(Mathf.Min(aed.SchokDuur, 6f));
        AEDHandHelper.AllowWithoutChecker = false;
    }

    bool LookedBothWays(Vector3 kerb, Vector3 across)
    {
        if (!Near(kerb, 3f)) return false;
        Vector3 look = Vector3.ProjectOnPlane(_rig.Head.forward, Vector3.up);
        float angle = Vector3.SignedAngle(across, look, Vector3.up);
        if (angle < -50f && angle > -150f) _lookedLeft = true;
        if (angle > 50f && angle < 150f) _lookedRight = true;
        return _lookedLeft && _lookedRight;
    }

    // ---------- Bystanders ----------
    IEnumerator Call112()
    {
        var animator = bystander.GetComponent<Animator>();
        int idle = animator != null ? animator.GetCurrentAnimatorStateInfo(0).fullPathHash : 0;
        bystander.StartCalling112(); // the whole call, see Emergency112
        while (Emergency112.Current != null && !Emergency112.Current.CallerDone) yield return null;
        if (animator != null) animator.CrossFadeInFixedTime(idle, 0.4f);
    }

    /// <summary>After the step back the crowd also goes aside, so the path to the road is free.</summary>
    IEnumerator ClearPath()
    {
        var from = new Vector3[crowd.Length];
        for (int i = 0; i < crowd.Length; i++) if (crowd[i] != null) from[i] = crowd[i].transform.position;
        yield return Wait(2.2f);
        Vector3 side = Vector3.Cross(Vector3.up, _path);
        Vector3 center = At("CrowdSpot");
        for (int i = 0; i < crowd.Length; i++)
        {
            if (crowd[i] == null) continue;
            Vector3 p = crowd[i].transform.position;
            float offset = Vector3.Dot(p - center, side);
            float sign = Mathf.Abs(offset) > 0.3f ? Mathf.Sign(offset) : (i % 2 == 0 ? 1f : -1f);
            StartCoroutine(StepAside(crowd[i], side * sign, Mathf.Max(1.5f, 5f - Mathf.Abs(offset))));
        }
    }

    IEnumerator StepAside(CharacterSwarmer npc, Vector3 direction, float distance)
    {
        Vector3 start = npc.transform.position;
        npc.StepBack(start - direction, distance);
        yield return Wait(1.5f);
        if (Vector3.Distance(npc.transform.position, start) > 0.5f) yield break;

        // No NavMesh here: walk without it.
        var agent = npc.GetComponent<NavMeshAgent>();
        var animator = npc.GetComponent<Animator>();
        npc.enabled = false;
        if (agent != null) agent.enabled = false;
        Vector3 goal = start + direction * distance;
        if (animator != null) animator.SetFloat("Speed", 1.5f);
        while (Vector3.Distance(npc.transform.position, goal) > 0.05f)
        {
            npc.transform.position = Vector3.MoveTowards(npc.transform.position, goal, 1.5f * Time.deltaTime);
            npc.transform.rotation = Quaternion.Slerp(npc.transform.rotation, Quaternion.LookRotation(direction), 5f * Time.deltaTime);
            yield return null;
        }
        if (animator != null) animator.SetFloat("Speed", 0f);
    }

#if UNITY_EDITOR
    /// <summary>For the test: seconds before the player is helped along.</summary>
    public static float TestHelpAfter { set => HelpAfter = value; }

    /// <summary>Used by TutorialWiring.</summary>
    public void Connect(Animator victimAnimator, scriptbasisdetectie[] zones, GameObject[] hands, AEDInteraction aedObject,
        NPCInteraction bystanderNpc, CharacterSwarmer[] crowdNpcs, ClipboardScaleController clip, TutorialTraffic cars)
    {
        victim = victimAnimator;
        zoneShake = zones[0]; zoneAirway = zones[1]; zoneCompress = zones[2]; zoneBreaths = zones[3];
        handsShake = hands[0]; handsAirway = hands[1]; handsCompress = hands[2]; handsBreaths = hands[3];
        aed = aedObject;
        bystander = bystanderNpc;
        crowd = crowdNpcs;
        clipboard = clip;
        traffic = cars;
    }
#endif
}
