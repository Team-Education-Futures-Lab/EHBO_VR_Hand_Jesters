using UnityEngine;

/// <summary>
/// Extra game sounds, created automatically in every scene:
///  - footsteps while the player walks (hand gesture or controller),
///  - soft wind in the trees as background,
///  - a short click when a hand gesture does something (sit, clipboard, mode switch, teleport).
/// Sounds live in Assets/EHBO-VR/Resources/Sounds.
/// </summary>
public class GameSounds : MonoBehaviour
{
    static GameSounds _instance;

    AudioSource _footsteps, _wind, _ui;
    AudioClip _gestureOk, _teleport;
    Transform _rig;
    Vector3 _lastRigPos;
    float _nextSearch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (_instance != null) return;
        var go = new GameObject(nameof(GameSounds));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<GameSounds>();
    }

    void Awake()
    {
        _footsteps = MakeSource(Resources.Load<AudioClip>("Sounds/Footsteps"), 0.6f, true);
        _wind = MakeSource(Resources.Load<AudioClip>("Sounds/Wind"), 0.15f, true);
        _ui = MakeSource(null, 0.7f, false);
        _gestureOk = Resources.Load<AudioClip>("Sounds/GestureOk");
        _teleport = Resources.Load<AudioClip>("Sounds/Teleport");
        if (_wind.clip != null) _wind.Play();
    }

    AudioSource MakeSource(AudioClip clip, float volume, bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip;
        s.volume = volume;
        s.loop = loop;
        s.playOnAwake = false;
        s.spatialBlend = 0f; // 2D: always around the player
        return s;
    }

    public static void PlayGesture() => Play(_instance != null ? _instance._gestureOk : null);
    public static void PlayTeleport() => Play(_instance != null ? _instance._teleport : null);

    static void Play(AudioClip clip)
    {
        if (_instance != null && clip != null) _instance._ui.PlayOneShot(clip);
    }

    void Update()
    {
        if (_rig == null)
        {
            if (Time.unscaledTime < _nextSearch) return;
            _nextSearch = Time.unscaledTime + 2f;
            var rig = FindFirstObjectByType<OVRCameraRig>();
            if (rig == null) return;
            _rig = rig.transform;
            _lastRigPos = _rig.position;
            return;
        }

        // The rig only moves when the player walks/teleports, not when they move their head.
        Vector3 delta = _rig.position - _lastRigPos;
        _lastRigPos = _rig.position;
        delta.y = 0f;
        float speed = Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;
        bool walking = speed > 0.3f && speed < 15f && !HandGestureControls.Suspended; // very large jumps are teleports, suspended = in the bus

        if (_footsteps.clip == null) return;
        if (walking && !_footsteps.isPlaying) _footsteps.Play();
        else if (!walking && _footsteps.isPlaying) _footsteps.Stop();
    }
}
