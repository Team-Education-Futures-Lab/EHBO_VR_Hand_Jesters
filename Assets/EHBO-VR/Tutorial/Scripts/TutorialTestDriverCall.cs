#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

/// <summary>Skips the tutorial with the board, and then plays the park up to the ambulance, with the 112 call.</summary>
public partial class TutorialTestDriver
{
    public static bool SkipRun;

    void SkipAct()
    {
        var board = FindFirstObjectByType<TutorialSkip>();
        if (board == null || Time.time < 4f) return;
        LookAt(board.Button);
        if (Time.time < 6f) { if (Time.time > 5f) Shot("skip_board"); return; }
        Reach("overslaan-knop", board.Button);
        Touch(_right, board.Button);
    }

    static string Checker => EHBOStappenChecker.Instance.GetCurrentStep();
    string _heard = "";

    IEnumerator Until(Func<bool> done, float limit, string what)
    {
        float t0 = Time.time;
        while (!done() && Time.time - t0 < limit)
        {
            string line = Emergency112.Current != null ? Emergency112.Current.Line : "";
            if (line != _heard) { _heard = line; if (line != "") Note("   112: " + line + "  (stap: " + Checker + ")"); }
            yield return null;
        }
        Check(done(), $"{what} ({Time.time - t0:0.0} s)");
    }

    IEnumerator Pause(float s) => Until2(s);
    IEnumerator Until2(float s)
    {
        for (float t = 0f; t < s; t += Time.deltaTime)
        {
            string line = Emergency112.Current != null ? Emergency112.Current.Line : "";
            if (line != _heard) { _heard = line; if (line != "") Note("   112: " + line + "  (stap: " + Checker + ")"); }
            yield return null;
        }
    }

    IEnumerator CallInPark()
    {
        bool fast = Environment.GetEnvironmentVariable("CALL_FAST") == "1";
        _parkTest = true;
        _rig = null;
        yield return Pause(3f);
        var start = FindFirstObjectByType<StartschermManager>(FindObjectsInactive.Include);
        Check(start != null && start.gameObject.activeInHierarchy && FindFirstObjectByType<ParkArrival>() == null, "na overslaan: gewoon startscherm, geen bus");
        Check(VrFade.Alpha == 0f && !HandGestureControls.Suspended, "beeld weer helder, besturing aan");
        Shot("skip_park");
        start.KnopStartScenario();
        yield return Pause(1f);
        FindFirstObjectByType<IncidentCountdown>().Activate();

        var bystander = GameObject.Find("npc_csl_00_character_01m_01");
        var npc = bystander.GetComponent<NPCInteraction>();
        var movement = bystander.GetComponent<NPCMovement>();
        var victim = movement.Slachtoffer;
        Check(victim != null && victim.isHuman, "slachtoffer bekend bij de omstander");
        yield return Until(() => victim.GetBool("shocked"), 30f, "slachtoffer valt");
        float fall = Time.time;
        yield return Until(() => SimplePanicAudio.LaatsteKreet >= fall, 15f, "schrikreactie na de val");
        Check(SimplePanicAudio.LaatsteKreet - fall < 2f, $"schrik {SimplePanicAudio.LaatsteKreet - fall:0.0} s na de val");
        yield return Until(() => (bool)typeof(NPCMovement).GetField("isWachtendOp112", F).GetValue(movement), 60f, "omstander bij slachtoffer");

        // Stand beside the victim, on the other side than the bystander.
        Vector3 hips = victim.GetBoneTransform(HumanBodyBones.Hips).position, head = victim.GetBoneTransform(HumanBodyBones.Head).position;
        Vector3 body = Vector3.ProjectOnPlane(head - hips, Vector3.up).normalized, chest = Vector3.Lerp(hips, head, 0.6f);
        Vector3 side = Vector3.Cross(Vector3.up, body);
        if (Vector3.Dot(side, bystander.transform.position - chest) > 0f) side = -side;
        Vector3 spot = chest + side * 1.5f; spot.y = _rig.Ground.y;
        _rig.Place(spot, -side);
        _yaw = Mathf.Atan2(-side.x, -side.z) * Mathf.Rad2Deg;
        yield return Pause(1f);
        var checker = EHBOStappenChecker.Instance;
        const string Tap = "Tik de omstander aan zodat hij in de buurt blijft", Aware = "Bewustzijn Check",
            Call = "Het slachtoffer is bewusteloos. Laat de omstander 112 voor je bellen",
            Air = "Open de luchtweg van het slachtoffer door het hoofd naar achter te kantelen",
            Push = "Voer 30 borstcompressies uit met een snelheid van 2 compressies per seconde",
            Blow = "Geef het slachtoffer mond-op-mondbeademing. Blaas binnen tien seconden twee keer in de mond";
        checker.RegisterStep(Tap);
        checker.RegisterStep(Aware);
        yield return Pause(0.5f);
        npc.OnShoulderTouched();
        Check(Checker == Call, "aanraken: hij belt 112, stap " + Checker);
        var call = Emergency112.Current;
        Check(call != null, "112-gesprek begonnen");
        if (call == null) { End("geen gesprek"); yield break; }
        yield return Pause(3f);
        Shot("call_talking", npc.ShoulderPosition, 60f);
        if (fast) { checker.RegisterStep(Air); checker.RegisterStep(Push); checker.RegisterStep(Blow); Note("snelle speler: beademd tijdens het gesprek"); }

        yield return Until(() => call.FloorPhone != null, 60f, "telefoon op de grond");
        if (call.FloorPhone == null) { End("telefoon niet neergelegd"); yield break; }
        Vector3 phone = call.FloorPhone.position;
        Note($"   telefoon {phone:0.00}, voeten omstander {bystander.transform.position:0.00}, borst {chest:0.00}, speler {_rig.Ground:0.00}");
        Check(PlayerRig.FlatDistance(phone, chest) < 2.8f && Mathf.Abs(phone.y - bystander.transform.position.y) < 0.5f, $"telefoon ligt naast het slachtoffer, {PlayerRig.FlatDistance(phone, chest) / 2.1f:0.00} m echte maat");
        _parkSit = true; yield return Pause(1.5f); _parkSit = false;
        Shot("call_phone_close", phone, 14f);
        Shot("call_floor_kneel", phone, 75f);
        yield return Until(() => call.Guiding, 40f, "112 helpt verder, omstander weg voor de AED");
        yield return Pause(1.5f);
        Shot("call_running", bystander.transform.position + Vector3.up * 2f, 60f);

        if (!fast)
        {
            yield return Heard("op_airway");
            yield return Until(() => call.Line == "op_go1", 60f, "aanmoediging als er niets gebeurt");
            yield return HandsAt("HandenDetectieKinlift", Air, 20f);
            yield return Heard("op_compress");
            yield return Until(() => call.Line == "op_count", 30f, "hij telt mee");
            yield return HandsAt("HandenDetectieHart", Push, 40f);
            yield return Heard("op_breaths");
            yield return HandsAt("HandenDetectieBeademing", Blow, 30f);
        }
        yield return Heard("op_aedcoming");
        AEDInteraction aed = null;
        yield return Until(() => (aed = FindFirstObjectByType<AEDInteraction>()) != null, 120f, "omstander legt de AED neer");
        if (aed == null) { End("geen AED"); yield break; }
        yield return Heard("op_aedopen");
        yield return Pause(5f);
        _parkHands = aed.transform.position;
        yield return Until(() => aed.IsOpen, 10f, "AED open");
        _parkHands = null;
        yield return Heard("op_aedpads");
        yield return Pause(2f);
        foreach (string pad in new[] { "elektrodeLinksOpBorst", "elektrodeRechtsOpBorst" }) { _parkHands = Field<GameObject>(aed, pad).transform.position; yield return Pause(1.5f); }
        _parkHands = null;
        yield return Until(() => aed.IsLinksGeplakt && aed.IsRechtsGeplakt, 5f, "elektroden geplakt");
        yield return Heard("op_shock");
        yield return Pause(3f);
        _parkHands = aed.transform.position;
        yield return Until(() => aed.IsAfgerond, 10f, "schok");
        _parkHands = null;
        yield return Until(() => call.Line == "", 3f, "112 is stil tijdens de schok");
        yield return Until(() => Checker == "AED aansluiten", 40f, "schok klaar");
        yield return Heard("op_again");
        yield return HandsAt("HandenDetectieHartRonde2", "Hulpverleners nemen over", 60f);
        yield return Until(() => call.Line == "op_end", 120f, "112 sluit af als de ambulance er is");
        Shot("call_end");
        for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup < t + 9f;) yield return null; // sound runs in real time
        Check(call.Line == "", "daarna is het stil, hoort: " + call.Line);
        End(null);
    }

    IEnumerator Heard(string line)
    {
        yield return Until(() => Emergency112.Current.Line == line, 6f, "112 zegt " + line);
    }

    IEnumerator HandsAt(string field, string step, float limit)
    {
        var zone = typeof(EHBOStappenChecker).GetField(field, F).GetValue(EHBOStappenChecker.Instance) as GameObject;
        Check(zone != null && zone.activeInHierarchy, "zone aan: " + field);
        if (zone != null && zone.activeInHierarchy) _parkHands = zone.GetComponent<Collider>().bounds.center;
        yield return Until(() => Checker == step || !zone.activeInHierarchy, limit, "handen in " + field);
        _parkHands = null;
        yield return Until(() => Checker == step, limit, "stap klaar: " + step);
    }
}
#endif
