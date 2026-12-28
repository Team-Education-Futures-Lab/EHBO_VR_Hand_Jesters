using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The end of the bus ride in New Park Scene. Only does something when the player comes with the bus from
/// the training area; the park scene itself is not changed. The start screen is skipped by calling the same
/// method as its start button.
/// </summary>
public class ParkArrival : MonoBehaviour
{
    const float RoadY = 20.05f;
    // Out of the tunnel to the south, right at the crossing (west), left (south), to the place of the parked bus.
    static readonly Vector3[] Route =
    {
        new Vector3(270.7f, RoadY, 392f), new Vector3(270.7f, RoadY, 279.8f), new Vector3(38.57f, RoadY, 279.8f), new Vector3(38.57f, RoadY, 169.54f),
    };

    /// <summary>For the test: the bus ride is over and the player has control.</summary>
    public static bool Finished { get; private set; }
    public BusVehicle Bus { get; private set; }

    static readonly BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

    StartschermManager _start;
    CheckSafetyBeforeCrossing[] _checks;
    GameObject _vehicles;
    PlayerRig _rig;
    Vector3 _startFeet;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        Finished = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!BusRide.ArriveInPark || scene.name != BusRide.ParkScene) return;
        BusRide.ArriveInPark = false;
        new GameObject(nameof(ParkArrival)).AddComponent<ParkArrival>();
    }

    // Runs before the Start of the objects in the park.
    void Awake()
    {
        VrFade.Set(1f);
        _start = FindFirstObjectByType<StartschermManager>(FindObjectsInactive.Include);
        if (_start != null)
        {
            // Its Start (screen on, walking speed 0) must not run before we are there.
            _start.enabled = false;
            ShowStartScreen(false);
        }
        // Looking around in the bus is not "looked left and right before crossing".
        _checks = FindObjectsByType<CheckSafetyBeforeCrossing>(FindObjectsSortMode.None);
        foreach (var c in _checks) c.enabled = false;

        var cars = FindFirstObjectByType<CarAudio>();
        if (cars != null) _vehicles = cars.transform.parent.gameObject; // "Vehicles", with the parked bus
        if (_vehicles != null) _vehicles.SetActive(false);

        _rig = PlayerRig.Find();
        if (_rig != null)
        {
            _startFeet = _rig.Locomotor.transform.position;
            _startFeet.y = 20f;
            _rig.Hold();
        }
        StartCoroutine(Arrive());
    }

    void ShowStartScreen(bool on)
    {
        var canvas = typeof(StartschermManager).GetField("startschermCanvas", F)?.GetValue(_start) as GameObject;
        if (canvas != null) canvas.SetActive(on);
    }

    IEnumerator Arrive()
    {
        // Wait until the headset gives head positions again.
        for (float t = 0f; t < 0.6f || _rig == null || _rig.Head == null; t += Time.deltaTime)
        {
            if (t > 5f) break;
            yield return null;
        }
        if (_rig == null || _rig.Head == null)
        {
            Debug.LogError("[ParkArrival] Geen speler gevonden, park start gewoon.");
            HandGestureControls.Suspended = false;
            if (_rig != null) _rig.Locomotor.enabled = true;
            yield return Begin();
            VrFade.Set(0f);
            Finished = true;
            yield break;
        }

        var path = new DrivePath(Route, 9.5f, 25f, 6.5f, 3f, true);
        Bus = BusVehicle.Spawn(Route[0], Route[1] - Route[0]);
        Bus.TakePassenger(_rig);
        Bus.Drive(path);
        yield return null;
        yield return VrFade.To(0f, 1.2f);

        var clip = Resources.Load<AudioClip>("Tutorial/Voice/Arrive");
        while (Bus.Remaining > 70f) yield return null;
        var voice = gameObject.AddComponent<AudioSource>();
        voice.spatialBlend = 0f;
        float voiceEnd = Time.time;
        if (clip != null) { voice.PlayOneShot(clip); voiceEnd += clip.length; }

        while (!Bus.Arrived || Time.time < voiceEnd - 0.5f) yield return null;
        yield return VrFade.To(1f, 0.5f);

        // Out of the bus, to the place where the park always starts.
        Bus.DropPassenger();
        yield return null;
_rig.Place(_startFeet, Vector3.right);
_rig.Release();
        Destroy(Bus.gameObject);
        yield return Begin();
        yield return VrFade.To(0f, 0.8f);
        Finished = true;
        Debug.Log("[ParkArrival] Klaar, de speler staat in het park.");
        while (Time.time < voiceEnd) yield return null;
        Destroy(gameObject);
    }

    /// <summary>From here on the park runs exactly as after its own start button.</summary>
    IEnumerator Begin()
    {
        // The parked bus of the park stands in the same place and drives off to the south by itself.
        if (_vehicles != null) _vehicles.SetActive(true);
        if (_start == null) yield break;
        ShowStartScreen(true); // the component is on this object
        _start.enabled = true;
        // Its Start freezes the walking speed after 0.1 s; the button restores it.
        // Also some frames: with one long hitch the freeze would come after the button.
        int frames = 0;
        for (float t = 0f; t < 0.4f || frames < 6; t += Time.deltaTime, frames++) yield return null;
        _start.KnopStartScenario();
        foreach (var c in _checks) if (c != null) c.enabled = true;
    }
}
