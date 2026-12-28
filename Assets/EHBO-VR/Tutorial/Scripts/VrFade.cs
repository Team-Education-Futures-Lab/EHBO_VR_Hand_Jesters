using System.Collections;
using UnityEngine;

/// <summary>
/// Fade to black and back for VR: a black quad right in front of the eyes. It survives a scene change,
/// so the view stays black while the next scene is loading.
/// </summary>
public class VrFade : MonoBehaviour
{
    static VrFade _instance;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    Material _material;
    Renderer _renderer;
    Camera _camera;
    float _alpha;

    public static float Alpha => _instance != null ? _instance._alpha : 0f;

    static VrFade Instance
    {
        get
        {
            if (_instance != null) return _instance;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = nameof(VrFade);
            Destroy(go.GetComponent<Collider>());
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VrFade>();
            return _instance;
        }
    }

    void Awake()
    {
        _renderer = GetComponent<Renderer>();
        var source = Resources.Load<Material>("Tutorial/VrFade");
        _material = new Material(source != null ? source : Resources.Load<Material>("TeleportMarker")) { renderQueue = 5000 };
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        Apply(0f);
    }

    /// <summary>Show the view again by itself as soon as the next scene has been loaded.</summary>
    public static bool ClearAfterLoad;

    void OnEnable() { Application.onBeforeRender += Follow; UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnLoaded; }
    void OnDisable() { Application.onBeforeRender -= Follow; UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnLoaded; }

    void OnLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (!ClearAfterLoad) return;
        ClearAfterLoad = false;
        StartCoroutine(Clear());
    }

    static IEnumerator Clear()
    {
        for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
        yield return To(0f, 0.8f);
    }

    void LateUpdate() => Follow();

    void Follow()
    {
        if (!_renderer.enabled) return;
        if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
        if (_camera == null) return;
        Transform eye = _camera.transform;
        float distance = Mathf.Max(0.12f, _camera.nearClipPlane * 1.5f);
        transform.SetPositionAndRotation(eye.position + eye.forward * distance, eye.rotation);
        transform.localScale = Vector3.one * 6f; // far wider than the view, also for both eyes
    }

    void Apply(float alpha)
    {
        _alpha = alpha;
        _material.SetColor(BaseColor, new Color(0f, 0f, 0f, alpha));
        _renderer.enabled = alpha > 0.001f;
        Follow();
    }

    /// <summary>Black (1) or clear (0) at once.</summary>
    public static void Set(float alpha) => Instance.Apply(alpha);

    /// <summary>Fade to black (1) or back to the view (0). Use with "yield return".</summary>
    public static IEnumerator To(float target, float seconds)
    {
        var fade = Instance;
        float from = fade._alpha;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            fade.Apply(Mathf.Lerp(from, target, t / seconds));
            yield return null;
        }
        fade.Apply(target);
    }
}
