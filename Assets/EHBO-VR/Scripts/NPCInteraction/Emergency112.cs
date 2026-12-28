using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// The 112 call. The bystander calls, the operator answers, he lays the phone on the floor beside the victim
/// (on speaker) and runs for the AED. From then on the operator tells the player what to do, step by step,
/// and counts along with the compressions. In the park this follows EHBOStappenChecker; in the training area
/// TutorialManager says which step it is.
/// All lines are separate files in Resources/Call112, so each one can be replaced by a real recording with the same name.
/// </summary>
public class Emergency112 : MonoBehaviour
{
    public enum Stage { None, Airway, Compress, Breaths, AedComing, AedOpen, AedPads, AedShock, Quiet, Again, End }

    public static Emergency112 Current { get; private set; }

    /// <summary>The phone lies on the floor on speaker and the operator helps the player.</summary>
    public bool Guiding { get; private set; }
    /// <summary>The bystander has nothing more to do here.</summary>
    public bool CallerDone { get; private set; }
    public Stage Now { get; private set; }
    public Transform FloorPhone { get; private set; }
    public string Line => _phone != null && _phone.isPlaying && _phone.clip != null ? _phone.clip.name : "";

    const float WorldScale = 2.1f;        // the whole game world is about twice life size
    const float RepeatAfter = 20f;

    NPCInteraction _npc;
    NPCMovement _movement;
    Animator _animator, _victim;
    GameObject _handPhone;
    AudioSource _phone, _caller;
    TextMeshPro _screenText;
    AEDInteraction _aed;
    float _callStart, _quietSince;
    int _nudge;
    bool _tutorial, _hungUp;
    Coroutine _talk;

    public static Emergency112 Begin(NPCInteraction npc, GameObject handPhone, Animator victim, bool tutorial)
    {
        if (Current != null) Destroy(Current.gameObject);
        var call = new GameObject(nameof(Emergency112)).AddComponent<Emergency112>();
        Current = call;
        call._npc = npc;
        call._movement = npc.GetComponent<NPCMovement>();
        call._animator = npc.GetComponent<Animator>();
        call._handPhone = handPhone;
        call._victim = victim;
        call._tutorial = tutorial;
        call.StartCoroutine(call.Call());
        return call;
    }

    void Awake()
    {
        _phone = Source("Telefoon", 5f);
        _caller = Source("Beller", 4f);
    }

    AudioSource Source(string name, float near)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.dopplerLevel = 0f;
        s.minDistance = near;
        s.maxDistance = 60f;
        s.priority = 10;
        return s;
    }

    void OnDestroy() { if (Current == this) Current = null; }

    static AudioClip Clip(string name) => Resources.Load<AudioClip>("Call112/" + name);

    static IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }

    IEnumerator Play(AudioSource source, AudioClip clip, float cut = 0f)
    {
        if (clip == null) yield break;
        source.Stop();
        source.loop = false;
        source.clip = clip;
        source.Play();
        yield return Wait(Mathf.Max(0.1f, clip.length - cut));
    }

    // ---------- The conversation ----------
    IEnumerator Call()
    {
        _callStart = Time.time;
        _phone.volume = 0.4f; // at his ear: you hear the operator softly
        yield return Play(_caller, Resources.Load<AudioClip>("Sounds/Ik112Bellen"), 1.1f);
        _callStart = Time.time;
        yield return Play(_phone, Clip("ring"), 0.5f);
        yield return Play(_phone, Clip("op_open"));
        yield return Play(_caller, Clip("c_ambulance"));

        _phone.volume = 0.7f; // now on speaker, still in his hand
        Coroutine down = null;
        var clip = Clip("op_ambulance");
        if (clip != null)
        {
            _phone.clip = clip;
            _phone.Play();
            yield return Wait(clip.length * 0.62f);
            down = StartCoroutine(PutDown());
            yield return Wait(clip.length * 0.38f);
        }
        if (down == null) down = StartCoroutine(PutDown());
        yield return down;

        if (!_tutorial)
        {
            yield return Play(_phone, Clip("op_aed"));
            yield return Play(_caller, Clip("c_aed"), 0.6f);
            if (_movement != null) _movement.StartRennenNaarAED();
            Fade("Running with AED");
        }
        CallerDone = true;
        Guiding = true;
        _quietSince = Time.time;
    }

    void Fade(string state)
    {
        if (_animator == null) return;
        int id = Animator.StringToHash(state);
        if (_animator.HasState(0, id)) _animator.CrossFadeInFixedTime(id, 0.35f);
    }

    /// <summary>He goes down on his knees and lays the phone beside the victim.</summary>
    IEnumerator PutDown()
    {
        if (_animator != null) _animator.SetFloat("Speed", 0f);
        Fade("AED Neerleggen");
        yield return Wait(1.7f);
        LayPhone();
        yield return Wait(1.1f);
    }

    void LayPhone()
    {
        Vector3 feet = _npc.transform.position, spot = feet + _npc.transform.forward * 1.1f;
        Vector3 along = _npc.transform.right;
        if (_victim != null && _victim.isHuman)
        {
            Vector3 hips = _victim.GetBoneTransform(HumanBodyBones.Hips).position, head = _victim.GetBoneTransform(HumanBodyBones.Head).position;
            Vector3 body = Vector3.ProjectOnPlane(head - hips, Vector3.up).normalized;
            Vector3 chest = Vector3.Lerp(hips, head, 0.6f);
            Vector3 side = Vector3.ProjectOnPlane(feet - chest, Vector3.up);
            side -= body * Vector3.Dot(side, body); // straight out from his body, on the side of the caller
            if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(Vector3.up, body);
            // Beside his head, so the player on the other side can see it too.
            spot = chest + side.normalized * 1.15f + body * 1.6f;
            along = body;
        }
        spot.y = feet.y;
        // The real floor: the feet of the bystander can be a little above or below it.
        float best = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(spot + Vector3.up * 1.2f, Vector3.down, 2.4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<Animator>() != null || hit.collider.attachedRigidbody != null || hit.normal.y < 0.7f) continue;
            float off = Mathf.Abs(hit.point.y - feet.y);
            if (off < best && off < 0.5f) { best = off; spot.y = hit.point.y; }
        }

        FloorPhone = BuildPhone().transform;
        // The screen can be read by the player, who sits on the other side of the victim.
        Vector3 up = Vector3.ProjectOnPlane(spot - (_victim != null ? _victim.GetBoneTransform(HumanBodyBones.Chest).position : feet), Vector3.up);
        if (up.sqrMagnitude < 0.01f) up = along;
        FloorPhone.SetPositionAndRotation(spot + Vector3.up * 0.012f, Quaternion.LookRotation(up.normalized, Vector3.up) * Quaternion.Euler(0f, 14f, 0f));
        if (_handPhone != null) _handPhone.SetActive(false);
        _phone.transform.position = spot + Vector3.up * 0.1f;
        _phone.volume = 1f;
    }

    // A simple phone, built in code: dark body with a lit screen. Y is up, +Z the top of the phone.
    GameObject BuildPhone()
    {
        var root = new GameObject("Telefoon 112");
        root.transform.SetParent(transform, false);
        var material = Resources.Load<Material>("TeleportMarker");
        var size = new Vector3(0.078f, 0.009f, 0.162f) * WorldScale;
        Part(root.transform, material, size, new Vector3(0f, size.y * 0.5f, 0f), new Color(0.04f, 0.04f, 0.05f));
        Part(root.transform, material, new Vector3(size.x * 0.92f, 0.002f, size.z * 0.95f), new Vector3(0f, size.y + 0.001f, 0f), new Color(0.08f, 0.13f, 0.2f));
        Part(root.transform, material, new Vector3(size.x * 0.92f, 0.002f, size.z * 0.17f), new Vector3(0f, size.y + 0.002f, -size.z * 0.34f), new Color(0.75f, 0.12f, 0.12f));

        var text = new GameObject("Scherm");
        text.transform.SetParent(root.transform, false);
        text.transform.localPosition = new Vector3(0f, size.y + 0.008f, 0.01f);
        text.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        _screenText = text.AddComponent<TextMeshPro>();
        _screenText.rectTransform.sizeDelta = new Vector2(size.x * 0.88f, size.z * 0.9f);
        _screenText.alignment = TextAlignmentOptions.Center;
        _screenText.fontSize = 0.27f;
        _screenText.color = Color.white;
        _screenText.fontMaterial.renderQueue = 4000; // on top of the screen
        return root;
    }

    static void Part(Transform parent, Material material, Vector3 size, Vector3 position, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localScale = size;
        go.transform.localPosition = position;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        r.SetPropertyBlock(block);
    }

    // ---------- Helping the player ----------
    int _shownSecond = -1;

    void Update()
    {
        if (_npc == null) return;
        if (FloorPhone == null) // the sound comes from the phone in his hand
            _phone.transform.position = _handPhone != null && _handPhone.activeInHierarchy ? _handPhone.transform.position : _npc.ShoulderPosition;
        _caller.transform.position = _npc.ShoulderPosition + Vector3.up * 0.25f * WorldScale;

        if (_screenText != null && !_hungUp)
        {
            int s = Mathf.FloorToInt(Time.time - _callStart);
            if (s != _shownSecond) { _shownSecond = s; _screenText.text = $"<size=190%><b>112</b></size>\n{s / 60:00}:{s % 60:00}\nluidspreker\n \n<size=85%>Ophangen</size>"; }
        }
        if (_tutorial) return;

        // A fast player can be ready before the bystander is at the AED: then he comes back as soon as he has it.
        Stage stage = ParkStage();
        if (CallerDone && stage == Stage.AedComing && _movement != null && _movement.WachtBijAED) _movement.RentTerugMetAED();
        if (!Guiding) return;
        if (stage != Now) Instruct(stage);
        else if (_talk == null && stage != Stage.Quiet && stage != Stage.End && Time.time - _quietSince > RepeatAfter)
        {
            // Now and then a kind word, and after that the instruction again.
            if (_nudge++ % 2 == 0) _talk = StartCoroutine(Talk(_nudge % 4 == 1 ? "op_go1" : "op_go2", false));
            else Instruct(stage);
        }
    }

    Stage ParkStage()
    {
        var checker = EHBOStappenChecker.Instance;
        if (checker == null) return Stage.None;
        string step = checker.GetCurrentStep();
        if (step.StartsWith("Het slachtoffer is bewusteloos")) return Stage.Airway;
        if (step.StartsWith("Open de luchtweg")) return Stage.Compress;
        if (step.StartsWith("Voer 30")) return Stage.Breaths;
        if (step.StartsWith("Geef het slachtoffer"))
        {
            if (_aed == null || !_aed.isActiveAndEnabled) _aed = FindAed();
            if (_aed == null) return Stage.AedComing;
            if (!_aed.IsOpen) return Stage.AedOpen;
            if (!_aed.IsLinksGeplakt || !_aed.IsRechtsGeplakt) return Stage.AedPads;
            return _aed.IsAfgerond ? Stage.Quiet : Stage.AedShock; // the AED itself speaks during the shock
        }
        if (step.StartsWith("AED aansluiten")) return Stage.Again;
        // Until the ambulance is really there he keeps counting along.
        if (step.StartsWith("Herhaal") || step.StartsWith("Hulpverleners"))
            return checker.ambulanceMovement == null || checker.ambulanceMovement.IsAangekomen ? Stage.End : Stage.Again;
        return Now;
    }

    float _nextAedSearch;
    AEDInteraction FindAed()
    {
        if (Time.time < _nextAedSearch) return null;
        _nextAedSearch = Time.time + 0.5f;
        return FindFirstObjectByType<AEDInteraction>();
    }

    /// <summary>The operator explains this step. Returns how long the explanation takes.</summary>
    public float Instruct(Stage stage)
    {
        bool again = stage == Now;
        Now = stage;
        if (_hungUp) return 0f;
        string line = stage switch
        {
            Stage.Airway => "op_airway",
            Stage.Compress => "op_compress",
            Stage.Breaths => "op_breaths",
            Stage.AedComing => "op_aedcoming",
            Stage.AedOpen => "op_aedopen",
            Stage.AedPads => "op_aedpads",
            Stage.AedShock => "op_shock",
            Stage.Again => "op_again",
            Stage.End => "op_end",
            _ => null,
        };
        bool count = stage == Stage.Compress || stage == Stage.Again;
        if (again && count && _talk != null) return 0f; // he is already counting along
        if (_talk != null) StopCoroutine(_talk);
        _talk = null;
        if (line == null) { _talk = StartCoroutine(Hush()); return 0f; }
        _talk = StartCoroutine(Talk(line, count));
        var clip = Clip(line);
        return clip != null ? clip.length : 0f;
    }

    IEnumerator Talk(string line, bool count)
    {
        yield return Hush();
        yield return Play(_phone, Clip(line));
        var counting = count ? Clip("op_count") : null;
        if (counting != null)
        {
            _phone.clip = counting;
            _phone.loop = true;
            _phone.Play();
            yield break; // goes on until the next step
        }
        _quietSince = Time.time;
        _talk = null;
    }

    /// <summary>Stop talking without a click.</summary>
    IEnumerator Hush()
    {
        float volume = FloorPhone != null ? 1f : _phone.volume;
        if (_phone.isPlaying)
            for (float t = 0f; t < 0.12f; t += Time.deltaTime) { _phone.volume = volume * (1f - t / 0.12f); yield return null; }
        _phone.Stop();
        _phone.loop = false;
        _phone.volume = volume;
        yield return Wait(0.25f);
    }

    /// <summary>End of the call (training area).</summary>
    public void HangUp()
    {
        if (_hungUp) return;
        _hungUp = true;
        Guiding = false;
        if (_talk != null) StopCoroutine(_talk);
        _talk = null;
        _phone.Stop();
        if (_screenText != null) _screenText.text = "Gesprek\nbeëindigd";
    }
}
