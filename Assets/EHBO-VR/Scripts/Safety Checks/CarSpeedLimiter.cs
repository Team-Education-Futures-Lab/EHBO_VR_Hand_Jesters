using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes the cars drive at about 45 km/h. The cars move with animation clips, so their speed
/// depends on the clip. This script measures how fast each car really moves and adjusts the
/// animation speed until it drives 45 km/h (12.5 m/s). Stops in the animation stay stops.
/// Created automatically in every scene, no setup needed.
/// </summary>
public class CarSpeedLimiter : MonoBehaviour
{
    public const float TargetKmh = 45f;
    const float TargetSpeed = TargetKmh / 3.6f; // m/s

    class CarState
    {
        public Animator animator;
        public Vector3 lastPos;
        public float smoothSpeed;
        public bool hasPos;
    }

    readonly List<CarState> _cars = new List<CarState>();
    float _nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<CarSpeedLimiter>() != null) return;
        var go = new GameObject(nameof(CarSpeedLimiter));
        DontDestroyOnLoad(go);
        go.AddComponent<CarSpeedLimiter>();
    }

    void Update()
    {
        if (Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + 2f;
            _cars.RemoveAll(c => c.animator == null);
            foreach (var audio in FindObjectsByType<CarAudio>(FindObjectsSortMode.None))
            {
                if (audio.animator == null || _cars.Exists(c => c.animator == audio.animator)) continue;
                _cars.Add(new CarState { animator = audio.animator });
            }
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        foreach (var car in _cars)
        {
            if (car.animator == null || !car.animator.enabled) { car.hasPos = false; continue; }
            Vector3 pos = car.animator.transform.position;
            if (!car.hasPos) { car.lastPos = pos; car.hasPos = true; continue; }

            Vector3 d = pos - car.lastPos;
            d.y = 0f;
            car.lastPos = pos;
            float speed = d.magnitude / dt;
            if (speed > 80f) continue; // animation jumped back to the start: ignore

            car.smoothSpeed = Mathf.Lerp(car.smoothSpeed, speed, 1f - Mathf.Exp(-4f * dt));

            // Only adjust while the car is really driving (not while it waits/stops).
            float animSpeed = Mathf.Max(car.animator.speed, 0.01f);
            if (car.smoothSpeed > 1f)
            {
                float wanted = animSpeed * TargetSpeed / car.smoothSpeed;
                car.animator.speed = Mathf.Clamp(Mathf.Lerp(animSpeed, wanted, 1f - Mathf.Exp(-2f * dt)), 0.05f, 5f);
            }
        }
    }
}
