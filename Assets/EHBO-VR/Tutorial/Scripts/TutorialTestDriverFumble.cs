#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Oculus.Interaction.Input;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>The clumsy player: wrong gestures, wrong order, walking away, standing in the road, recentering in the bus.</summary>
public partial class TutorialTestDriver
{
    /// <summary>Play as a clumsy player.</summary>
    public static bool Fumble;

    int _phase;
    float _phaseStart, _carHits, _busHits, _worstSeat;
    bool _targetSeen, _backAgain;
    Vector3 _headShift;
    float _headTurn;
    Vector3 _pointFrom;

    float InPhase => Time.time - _phaseStart;
    void Next() { _phase++; _phaseStart = Time.time; }
    void FumbleNewStep() { _phase = 0; _phaseStart = Time.time; }

    /// <summary>True while the player is doing something wrong in this step.</summary>
    bool FumbleAct()
    {
        if (!HandGestureControls.Suspended) WatchCars();
        switch (_step)
        {
            case "WalkThumb": // switches to teleporting by accident, before that was explained
            case "Teleport":  // and switches it off by accident when it is needed
                if (_phase == 0) { Peace(_left); if (InPhase > 2.6f) Next(); return true; }
                if (_phase == 1) { if (InPhase > 0.4f) Next(); return true; }
                return false;
            case "TeleportOn": // first the wrong hand
                if (_phase == 0) { Peace(_right); if (InPhase > 1f) { _pointFrom = _rig.Ground; Next(); } return true; }
                if (_phase == 1) // points in walk mode: that must not move the player
                {
                    _left.Set(FakeHand.Shape.Point, Eye + Flat * 0.8f - Side * 0.3f - Vector3.up * 0.5f, Flat, Vector3.up);
                    if (InPhase < 2f) return true;
                    float moved = PlayerRig.FlatDistance(_pointFrom, _rig.Ground);
                    Check(moved < 0.05f, $"wijzen laat je niet meer lopen, {moved:0.00} m verplaatst");
                    Next();
                }
                return false;
            case "Bystander": // kneels much too early
                if (_phase == 0) { if (Crouch(true)) Next(); return true; }
                if (_phase == 1) { if (InPhase > 2f) Next(); return true; }
                return false;
            case "Shake": // stands up and walks away
                if (_phase == 0) { if (Crouch(false)) Next(); return true; }
                if (_phase == 1) { if (Walk(new Vector3(0f, 0f, -12f), 2f) || InPhase > 15f) Next(); return true; }
                if (_phase == 2)
                {
                    var target = FindFirstObjectByType<TutorialTarget>();
                    if (target != null && target.Visible) _targetSeen = true;
                    if (InPhase < 2f) return true;
                    Check(_targetSeen, "weggelopen van het slachtoffer: groene cirkel wijst de weg terug");
                    Next();
                }
                if (_phase == 3)
                {
                    if (Walk(TutorialManager.KneelSpot(_manager.Victim, TutorialManager.FindMarker("BystanderSpot")), 1.2f) || InPhase > 25f) Next();
                    return true;
                }
                return false;
            case "Airway": // takes the hands away too early
                if (_phase == 0) { if (InPhase > 1f && HandZoneTracker.HandsNearZone) Next(); return false; }
                if (_phase == 1) { if (InPhase > 1.5f) Next(); return false; }
                if (_phase == 2) { if (InPhase > 1.5f) Next(); return true; }
                return false;
            case "LookBoth": // does not look, runs into the road beside the crossing, in front of the cars
                if (_phase == 0) { if (Walk(new Vector3(-0.5f, 0f, -46f), 1.5f) || InPhase > 20f) Next(); return true; }
                if (_phase == 1) { if (Walk(new Vector3(-13f, 0f, -51.3f), 1.5f) || InPhase > 15f) Next(); return true; }
                if (_phase == 2) { if (InPhase > 12f) { Note("stond op de weg bij " + _rig.Ground); Next(); } return true; }
                if (_phase == 3) { if (Walk(new Vector3(-13f, 0f, -56.7f), 1.5f) || InPhase > 10f) Next(); return true; }
                if (_phase == 4) { if (InPhase > 15f) Next(); return true; }
                return false;
            case "WaitBus": // stands on the crossing, so neither the cars nor the bus can pass
                if (_phase == 0) { if (InPhase > 0.5f) { _rig.Place(new Vector3(0f, 0f, -51.3f)); Next(); } return true; } // at once, while the cars still wait
                if (_phase == 1) { if (InPhase > 40f) { Note("stond op het zebrapad bij " + _rig.Ground); Next(); } return true; }
                Walk(_manager.CurrentTarget, 1f);
                return true;
            case "BoardBus": // with the clipboard open, sitting
                if (_phase == 0) { Peace(_right); if (InPhase > 0.8f) Next(); return true; }
                return false;
        }
        return false;
    }

    // Cars and bus may never go through the player or through each other.
    Collider[] _cars;
    void WatchCars()
    {
        if (_cars == null) _cars = FindFirstObjectByType<TutorialTraffic>(FindObjectsInactive.Include).GetComponentsInChildren<BoxCollider>(true);
        Vector3 me = _rig.Ground;
        var bus = _manager.Bus;
        foreach (var c in _cars)
        {
            if (c == null || !c.gameObject.activeInHierarchy) continue;
            Bounds b = c.bounds;
            me.y = b.center.y;
            if (b.Contains(me)) { if (_carHits == 0f) Note($"auto {c.name} rijdt door de speler bij {me}"); _carHits++; }
            if (bus != null)
            {
                Vector3 p = b.center; p.y = bus.Center.y;
                if (new Bounds(bus.Center, new Vector3(bus.HalfSize.z * 2f + 6f, 3f, 5f)).Contains(p)) { if (_busHits == 0f) Note($"bus rijdt door {c.name} bij {p}"); _busHits++; }
            }
        }
        if (bus != null && bus.Speed > 0.5f)
        {
            me.y = bus.Center.y;
            if (new Bounds(bus.Center, new Vector3(bus.HalfSize.z * 2f, 3f, bus.HalfSize.x * 2f)).Contains(me)) { if (_carHits == 0f) Note("bus rijdt door de speler bij " + me); _carHits++; }
        }
    }

    // In the bus: recentered / headset taken off and put on again somewhere else, and a long hitch.
    IEnumerator FumbleRide(string part)
    {
        for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
        var clip = FindFirstObjectByType<ClipboardScaleController>();
        if (part == "tutorial") Check(clip != null && !clip.IsFocused, "klembord is dicht in de bus");
        Vector3 before = SeatOffset();
        _headShift = part == "park" ? new Vector3(-0.6f, 0f, 0.7f) : new Vector3(0.7f, -0.45f, -0.6f); // real metres
        _headTurn = 0f;
        float step = Time.captureDeltaTime;
        Time.captureDeltaTime = 0.33f; // as after a pause
        yield return null;
        yield return null;
        Time.captureDeltaTime = step;
        for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
        float off = Vector3.Distance(before, SeatOffset());
        Check(off < 0.3f, $"na het verzetten van de bril weer op de stoel ({part}), {off:0.00} m ernaast");
        Shot("fumble_seat_" + part);
        // Recenter: the headset makes the current direction the new "ahead".
        _headTurn = 120f;
        yield return null;
        var display = OVRManager.display;
        var field = display != null ? typeof(OVRDisplay).GetField("RecenteredPose", BindingFlags.NonPublic | BindingFlags.Instance) : null;
        var bus = FindFirstObjectByType<BusVehicle>();
        if (display != null) (field?.GetValue(display) as System.Action)?.Invoke();
        else typeof(BusVehicle).GetMethod("SitAgain", F).Invoke(bus, null); // no OVRDisplay without a headset
        yield return null;
        yield return null;
        float turned = Vector3.Angle(Vector3.ProjectOnPlane(_rig.Head.forward, Vector3.up), bus.transform.forward);
        Check(turned < 10f, $"na opnieuw centreren kijkt de speler vooruit ({part}), {turned:0} graden ernaast");
    }

    Vector3 SeatOffset()
    {
        var bus = FindFirstObjectByType<BusVehicle>();
        return Quaternion.Inverse(bus.transform.rotation) * (_rig.Head.position - bus.transform.position);
    }

    /// <summary>Park: hit by a car, restart, zones with hands, back to the training area.</summary>
    IEnumerator FumblePark()
    {
        Check(_carHits == 0f, "geen auto of bus door de speler");
        Check(_busHits == 0f, "bus niet door de auto's");
        var hit = FindFirstObjectByType<PlayerCollisionCar>();
        var car = FindObjectsByType<Collider>(FindObjectsSortMode.None).FirstOrDefault(c => c.CompareTag("Car"));
        Check(hit != null && car != null, "auto en botsing in het park");
        typeof(PlayerCollisionCar).GetMethod("OnTriggerEnter", F).Invoke(hit, new object[] { car });
        for (float t = Time.realtimeSinceStartup; hit != null && Time.realtimeSinceStartup < t + 20f;) yield return null;
        Check(hit == null, "aangereden: park start opnieuw");
        for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
        var start = FindFirstObjectByType<StartschermManager>(FindObjectsInactive.Include);
        Check(start.gameObject.activeInHierarchy && FindFirstObjectByType<ParkArrival>() == null, "daarna het gewone startscherm");
        start.KnopStartScenario();
        for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;

        // White hands of the park with the hands of the player.
        var checker = FindFirstObjectByType<EHBOStappenChecker>();
        var zoneObject = typeof(EHBOStappenChecker).GetField("HandenDetectieSchouders", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)?.GetValue(checker) as GameObject;
        zoneObject.SetActive(true);
        var zone = zoneObject.GetComponent<scriptbasisdetectie>();
        Vector3 at = zoneObject.GetComponent<Collider>().bounds.center;
        _parkHands = at;
        for (float t = 0f; t < 9f && !zone.isTaskFinished; t += Time.deltaTime)
        {
            if (!zoneObject.activeSelf && !zone.isTaskFinished) zoneObject.SetActive(true); // the step checker closes all zones at "Start Incident"
            yield return null;
        }
        _parkHands = null;
        Check(zone.isTaskFinished, "handen werken in de zones van het park na een herstart");

        // Back to the training area with the button of the start screen.
        start.KnopGaNaarTutorial();
        yield return null;
        yield return null;
        _parkTest = false;
        _backAgain = true;
        _rig = null; _manager = null; _cars = null; _step = "";
        for (float t = 0f; t < 60f && _step != "StopWalk"; t += Time.deltaTime) yield return null;
        Check(_step == "StopWalk", "terug in het oefengebied: lopen werkt weer, stap " + _step);
        Check(VrFade.Alpha == 0f && !HandGestureControls.Suspended && HandGestureControls.ObstaclesFromFeet, "oefengebied opnieuw schoon begonnen");
        Check(FindObjectsByType<VrFade>(FindObjectsSortMode.None).Length == 1, "een enkele VrFade");
        var helper = FindFirstObjectByType<AEDHandHelper>();
        Check(helper.transform.Cast<Transform>().All(t => t.name.StartsWith("Pad") || t.name == "AED Screen"), "geen oude elektroden: " + string.Join(", ", helper.transform.Cast<Transform>().Select(t => t.name)));
        yield return WanderOff();
    }
    Vector3? _parkHands;

    // Walk away in all directions: the player must stay inside the area and on the ground.
    Vector3? _wander;
    IEnumerator WanderOff()
    {
        _manager.StopAllCoroutines();
        float lowest = 0f, farX = 0f, minZ = 0f;
        foreach (var from in new[] { new Vector3(0f, 0f, -20f), new Vector3(20f, 0f, -61f) })
            for (int i = 0; i < 8; i++)
            {
                _wander = null;
                _rig.Place(from);
                for (int k = 0; k < 10; k++) yield return null;
                _wander = from + Quaternion.Euler(0f, i * 45f + 10f, 0f) * Vector3.forward * 300f;
                for (float t = 0f; t < (i * 45 % 90 == 0 ? 45f : 25f); t += Time.deltaTime) yield return null;
                Vector3 p = _rig.Ground;
                Note($"   weggelopen naar {i * 45 + 10} graden: eindigt bij {p}");
                Shot("rand_" + (from.z < -50f ? "weg" : "plein") + i);
                lowest = Mathf.Min(lowest, p.y);
                farX = Mathf.Max(farX, Mathf.Abs(p.x));
                minZ = Mathf.Min(minZ, p.z);
            }
        _wander = null;
        Check(lowest > -1.5f && farX < 140f && minZ > -69f, $"speler blijft in het gebied (laagste {lowest:0.0}, x tot {farX:0}, z tot {minZ:0})");
    }

    // ---------- Popup and performance ----------
    void ReportPopup(string where)
    {
        foreach (var tmp in FindObjectsByType<TextMeshPro>(FindObjectsSortMode.None))
            if (tmp.name == "GesturePopup")
            {
                int text = tmp.renderer.sharedMaterial.renderQueue, panel = tmp.transform.Find("Panel").GetComponent<Renderer>().sharedMaterial.renderQueue;
                Check(text > panel, $"tekst '{tmp.text}' voor zijn paneel ({where}): tekst {text}, paneel {panel}");
            }
    }

    /// <summary>Draw calls of one camera. The counters are of the whole frame, so without this camera is subtracted.</summary>
    IEnumerator Measure(string name, Vector3 position, Quaternion rotation)
    {
        string[] names = { "Batches Count", "Draw Calls Count", "SetPass Calls Count", "Triangles Count", "Shadow Casters Count" };
        var recorders = names.Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Render, n)).ToArray();
        var go = new GameObject("MeasureCamera");
        var camera = go.AddComponent<Camera>();
        camera.CopyFrom(Camera.main);
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.ResetProjectionMatrix();
        camera.fieldOfView = 96f;
        camera.aspect = 1f;
        camera.enabled = false;
        camera.targetTexture = new RenderTexture(1680, 1680, 24);
        camera.transform.SetPositionAndRotation(position, rotation);
        yield return null; yield return null; yield return null;
        var empty = recorders.Select(r => r.LastValue).ToArray();
        for (int i = 0; i < 3; i++) { camera.Render(); yield return null; }
        var full = recorders.Select(r => r.LastValue).ToArray();
        Note("PRESTATIE " + name + ": " + string.Join(", ", names.Select((n, i) => n.Replace(" Count", "") + " " + (full[i] - empty[i]))));
        foreach (var r in recorders) r.Dispose();
        Destroy(go);
    }
}
#endif
