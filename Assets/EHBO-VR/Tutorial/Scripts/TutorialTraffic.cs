using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A few cars that drive from tunnel to tunnel in both lanes. They stop at the line before the zebra crossing
/// while the player is on or near it (or while HoldAll is set), and never drive into the player.
/// </summary>
public class TutorialTraffic : MonoBehaviour
{
    [SerializeField] Transform[] eastCars = new Transform[0];
    [SerializeField] Transform[] westCars = new Transform[0];

    const float Cruise = 12.5f;     // 45 km/h, the same as in the park
    const float Accelerate = 4f, Brake = 6f, HardBrake = 16f;
    const float CarGap = 9f;        // from middle to middle, for cars that wait behind each other
    const float NearCrossing = 5f;

    class Car
    {
        public Transform Body;
        public float S, Speed, Wait;
        public bool OnRoad;
        public Animator[] Wheels;
        public AudioSource Engine;
        public GameObject[] Visuals;
        public float HalfLength;
    }

    class Lane
    {
        public Vector3 Start, Direction;
        public float Length, Hold;
        public readonly List<Car> Cars = new List<Car>();
        public bool Closed;
    }

    Lane _east, _west;
    Vector3 _kerbA, _kerbB;
    Transform _head;

    /// <summary>All cars wait at the crossing, wherever the player is.</summary>
    public bool HoldAll { get; set; }

    /// <summary>No new cars in the lane of the bus.</summary>
    public bool EastClosed { set { if (_east != null) _east.Closed = value; } }
    /// <summary>The last cars in the lane of the bus drive on, although somebody stands near the crossing (they still stop for him).</summary>
    public bool EastPasses { get; set; }
    public bool EastEmpty => _east == null || !_east.Cars.Exists(c => c.OnRoad);

    /// <summary>True when no car is between the stop line and the crossing.</summary>
    public bool CrossingSafe => Safe(_east) && Safe(_west);

    public void Setup(Transform[] east, Transform[] west) { eastCars = east; westCars = west; }

    static bool Safe(Lane lane)
        => lane == null || !lane.Cars.Exists(c => c.OnRoad && c.Speed > 0.5f && c.S + c.HalfLength > lane.Hold + 1f && c.S < lane.Hold + 22f);

    void Start()
    {
        _kerbA = Marker("KerbNorth");
        _kerbB = Marker("KerbSouth");
        _east = MakeLane("CarEastStart", "CarEastEnd", "CarHoldEast", eastCars);
        _west = MakeLane("CarWestStart", "CarWestEnd", "CarHoldWest", westCars);
    }

    static Vector3 Marker(string name) => TutorialManager.FindMarker(name) is Transform t ? t.position : Vector3.zero;

    static Lane MakeLane(string start, string end, string hold, Transform[] cars)
    {
        Transform a = TutorialManager.FindMarker(start), b = TutorialManager.FindMarker(end), h = TutorialManager.FindMarker(hold);
        if (a == null || b == null) { foreach (var c in cars) if (c != null) c.gameObject.SetActive(false); return null; }
        var lane = new Lane { Start = a.position, Direction = b.position - a.position };
        lane.Length = lane.Direction.magnitude;
        lane.Direction /= lane.Length;
        lane.Hold = h != null ? Vector3.Dot(h.position - a.position, lane.Direction) : lane.Length * 0.45f;
        for (int i = 0; i < cars.Length; i++)
        {
            if (cars[i] == null) continue;
            var car = new Car { Body = cars[i], Wait = 1f + i * 7f, Wheels = cars[i].GetComponentsInChildren<Animator>(), Engine = cars[i].GetComponent<AudioSource>() };
            var box = cars[i].GetComponent<BoxCollider>();
            car.HalfLength = box != null ? box.size.z * 0.5f * cars[i].lossyScale.z : 4.5f;
            cars[i].gameObject.SetActive(false);
            lane.Cars.Add(car);
        }
        return lane;
    }

    void Update()
    {
        if (_head == null) { if (Camera.main == null) return; _head = Camera.main.transform; }
        bool hold = HoldAll || DistanceToCrossing(_head.position) < NearCrossing;
        Drive(_east, hold && !EastPasses);
        Drive(_west, hold);
    }

    float DistanceToCrossing(Vector3 p)
    {
        p.y = 0f;
        Vector3 a = _kerbA, b = _kerbB;
        a.y = b.y = 0f;
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(p, a + ab * t);
    }

    void Drive(Lane lane, bool hold)
    {
        if (lane == null) return;
        float dt = Time.deltaTime;
        foreach (var car in lane.Cars)
        {
            if (!car.OnRoad)
            {
                car.Wait -= dt;
                bool free = !lane.Cars.Exists(o => o.OnRoad && o.S < CarGap * 2f);
                if (car.Wait > 0f || lane.Closed || !free) continue;
                car.OnRoad = true;
                car.S = 0f;
                car.Speed = Cruise;
                car.Body.gameObject.SetActive(true);
            }

            // The nearest thing to stop for: stop line, car in front, player on the road.
            float room = float.MaxValue;
            bool emergency = false;
            float front = car.S + car.HalfLength;
            float toLine = lane.Hold - front;
            // Too close to the line to stop normally: drive on (the crossing is then still some metres away).
            if (hold && toLine > -0.5f && toLine >= car.Speed * car.Speed / (2f * Brake) - 0.5f) room = toLine;
            foreach (var other in lane.Cars)
                if (other != car && other.OnRoad && other.S > car.S) room = Mathf.Min(room, other.S - car.S - CarGap);

            Vector3 toHead = _head.position - lane.Start;
            float along = Vector3.Dot(toHead, lane.Direction) - front;
            float side = Vector3.Cross(lane.Direction, Vector3.ProjectOnPlane(toHead, Vector3.up)).magnitude;
            if (side < 3.2f && along > -2f && along < 40f && along - 3f < room) { room = along - 3f; emergency = true; }

            float limit = room >= 1000f ? Cruise : Mathf.Min(Cruise, Mathf.Sqrt(2f * Brake * Mathf.Max(0f, room)));
            // Somebody steps right in front of it: brake as hard as is needed to stop before him.
            float brake = emergency ? Mathf.Max(HardBrake, car.Speed * car.Speed / (2f * Mathf.Max(0.1f, along - 0.8f))) : Brake * 1.6f;
            car.Speed = limit < car.Speed
                ? Mathf.Max(limit, car.Speed - brake * dt)
                : Mathf.Min(limit, car.Speed + Accelerate * dt);
            car.S += car.Speed * dt;

            if (car.S >= lane.Length)
            {
                car.OnRoad = false;
                car.Wait = Random.Range(2f, 8f);
                car.Body.gameObject.SetActive(false);
                continue;
            }
            car.Body.SetPositionAndRotation(lane.Start + lane.Direction * car.S, Quaternion.LookRotation(lane.Direction, Vector3.up));
            foreach (var w in car.Wheels) w.speed = car.Speed / Cruise * 1.5f;
            if (car.Engine != null) car.Engine.pitch = Mathf.Lerp(0.6f, 1f, car.Speed / Cruise);
        }
    }
}
