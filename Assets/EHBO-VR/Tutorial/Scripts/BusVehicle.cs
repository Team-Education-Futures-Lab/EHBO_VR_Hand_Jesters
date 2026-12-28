using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A road for the bus: straight lines with rounded corners, plus a comfortable speed for every place on it
/// (slow in corners, gentle braking before a stop).
/// </summary>
public class DrivePath
{
    const float Step = 0.25f;
    readonly List<Vector3> _points = new List<Vector3>();
    readonly List<float> _maxSpeed = new List<float>();

    public float Length => (_points.Count - 1) * Step;

    /// <param name="corners">Start, corners, end.</param>
    /// <param name="radius">Radius of the corners.</param>
    public DrivePath(Vector3[] corners, float radius, float cruise, float cornerSpeed, float braking, bool stopAtEnd)
    {
        var raw = new List<Vector3> { corners[0] };
        var bends = new List<Vector2>(); // from .. to, in metres along the path
        for (int i = 1; i < corners.Length - 1; i++)
        {
            Vector3 a = (corners[i - 1] - corners[i]).normalized, b = (corners[i + 1] - corners[i]).normalized;
            Vector3 p0 = corners[i] + a * radius, p2 = corners[i] + b * radius;
            float from = PathLength(raw) + Vector3.Distance(raw[raw.Count - 1], p0);
            raw.Add(p0);
            // Quarter circle between the two straight roads (they are at right angles).
            Vector3 center = p0 + b * radius;
            Vector3 r0 = p0 - center, r1 = p2 - center;
            for (int k = 1; k <= 24; k++) raw.Add(center + Vector3.Slerp(r0, r1, k / 24f));
            bends.Add(new Vector2(from, PathLength(raw)));
        }
        raw.Add(corners[corners.Length - 1]);

        // The same distance between all points.
        float carry = 0f;
        for (int i = 1; i < raw.Count; i++)
        {
            float d = Vector3.Distance(raw[i - 1], raw[i]);
            while (carry <= d)
            {
                _points.Add(Vector3.Lerp(raw[i - 1], raw[i], d > 0f ? carry / d : 0f));
                carry += Step;
            }
            carry -= d;
        }

        for (int i = 0; i < _points.Count; i++)
        {
            float s = i * Step, v = cruise;
            foreach (var bend in bends) if (s > bend.x - 4f && s < bend.y + 2f) v = cornerSpeed;
            _maxSpeed.Add(v);
        }
        if (stopAtEnd) _maxSpeed[_maxSpeed.Count - 1] = 0f;
        for (int i = _maxSpeed.Count - 2; i >= 0; i--)
        {
            // The last bit of braking before a stop is softer, so there is no jerk when the bus stands still.
            float next = _maxSpeed[i + 1], soft = Mathf.Lerp(0.3f, 1f, next / 5f);
            _maxSpeed[i] = Mathf.Min(_maxSpeed[i], Mathf.Sqrt(next * next + 2f * braking * soft * Step));
        }
        _maxSpeed[_maxSpeed.Count - 1] = Mathf.Max(0.12f, _maxSpeed[_maxSpeed.Count - 1]); // really reach the end
    }

    static float PathLength(List<Vector3> p)
    {
        float l = 0f;
        for (int i = 1; i < p.Count; i++) l += Vector3.Distance(p[i - 1], p[i]);
        return l;
    }

    public Vector3 Position(float s)
    {
        float f = s / Step;
        int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, _points.Count - 2);
        return Vector3.LerpUnclamped(_points[i], _points[i + 1], f - i); // also a bit before and after the road
    }

    /// <summary>Direction of a long vehicle: from its rear to its front, so it turns in gradually.</summary>
    public Vector3 Direction(float s, float halfLength) => (Position(s + halfLength) - Position(s - halfLength)).normalized;

    public float MaxSpeed(float s)
    {
        float f = Mathf.Clamp(s / Step, 0f, _maxSpeed.Count - 1.001f);
        int i = (int)f;
        return Mathf.Lerp(_maxSpeed[i], _maxSpeed[i + 1], f - i);
    }
}

/// <summary>
/// The school bus. Drives along a DrivePath and takes the player along. It moves before all other scripts
/// (execution order), so head, hands and clipboard are placed with the new bus position in the same frame
/// and nothing trembles.
/// </summary>
[DefaultExecutionOrder(-20000)]
public class BusVehicle : MonoBehaviour
{
    const float Acceleration = 2.8f;   // world units: the world is 2.1x real size, so about 1.3 m/s2
    const float Jerk = 2.8f;           // the acceleration itself also starts gently
    const float HalfWheelBase = 5.7f;
    const float EyeAboveSeat = 2.3f;

    DrivePath _path;
    float _s, _speed, _accel;
    PlayerRig _passenger;
    Vector3 _seatPos;
    Transform _seat;
    Quaternion _seatRot;
    readonly List<Transform> _wheels = new List<Transform>();
    AudioSource _engine;
    Vector3 _pivotToCenter;

    /// <summary>When this returns true the bus brakes (somebody in front of it).</summary>
    public System.Func<bool> Blocked;

    public float Speed => _speed;
    public float Remaining => _path != null ? _path.Length - _s : 0f;
    public bool Arrived { get; private set; } = true;
    public Vector3 Center => transform.position + transform.rotation * _pivotToCenter;
    public Vector3 HalfSize { get; private set; } = new Vector3(2.7f, 2.8f, 9.2f);

    /// <summary>Makes the bus of Resources/Tutorial/SchoolBus.</summary>
    public static BusVehicle Spawn(Vector3 roadPoint, Vector3 forward)
    {
        var prefab = Resources.Load<GameObject>("Tutorial/SchoolBus");
        if (prefab == null) Debug.LogError("[Bus] Resources/Tutorial/SchoolBus ontbreekt: de rit gaat door zonder zichtbare bus.");
        var root = new GameObject("SchoolBus (rijdend)");
        if (prefab != null)
        {
            var model = Instantiate(prefab, root.transform);
            model.transform.localPosition = Vector3.zero;
        }
        var bus = root.AddComponent<BusVehicle>();
        bus.Measure();
        bus.Put(roadPoint, forward);
        return bus;
    }

    void Measure()
    {
        Bounds b = default;
        bool any = false;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
            string n = r.name.ToLowerInvariant();
            if (n.StartsWith("wheel")) _wheels.Add(r.transform); // pivot is on the axle
        }
        if (any)
        {
            HalfSize = b.extents;
            _pivotToCenter = b.center - transform.position;
            _pivotToCenter.y = b.min.y - transform.position.y; // "center" is at road height
        }
        foreach (var c in GetComponentsInChildren<Collider>())
        {
            if (c.CompareTag("Car")) c.tag = "Untagged"; // "Car" means: hit by a car, restart the game
        }
        _engine = GetComponentInChildren<AudioSource>();
    }

    /// <summary>The root of the bus (on the road, between the wheels) on this point of the road.</summary>
    public void Put(Vector3 roadPoint, Vector3 forward)
    {
        transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.up);
        transform.position = roadPoint;
    }

    Transform Find(params string[] names)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            foreach (var n in names)
                if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    /// <summary>Place on the pavement in front of the door (right side, just behind the front wheel).</summary>
    public Vector3 DoorOutside
    {
        get
        {
            var door = Find("Door");
            if (door != null) return door.position;
            Vector3 p = Center + transform.rotation * new Vector3(HalfSize.x, 0f, HalfSize.z * 0.6f);
            Vector3 local = Quaternion.Inverse(transform.rotation) * (p - Center);
            local.x = HalfSize.x + 0.9f;
            local.y = 0f;
            return Center + transform.rotation * local;
        }
    }

    /// <summary>Eyes of a passenger on the window seat behind the door.</summary>
    Vector3 SeatEye
    {
        get
        {
            if (_seat == null) _seat = Find("Seat");
            if (_seat != null) return _seat.position + Vector3.up * EyeAboveSeat;
            return Center + transform.rotation * new Vector3(HalfSize.x * 0.5f, HalfSize.y * 1.45f, HalfSize.z * 0.3f);
        }
    }

    public void Drive(DrivePath path)
    {
        _path = path;
        _s = 0f;
        _speed = _accel = 0f;
        Arrived = false;
        PlaceOnPath();
    }

    /// <summary>The player sits down, looking ahead. He keeps his own head movements.</summary>
    public void TakePassenger(PlayerRig rig)
    {
        if (_passenger == null && OVRManager.display != null) OVRManager.display.RecenteredPose += SitAgain;
        rig.FaceHead(transform.forward);
        rig.Origin.position += SeatEye - rig.Head.position;
        _seatPos = Quaternion.Inverse(transform.rotation) * (rig.Origin.position - transform.position);
        _seatRot = Quaternion.Inverse(transform.rotation) * rig.Origin.rotation;
        _passenger = rig;
    }

    public void DropPassenger()
    {
        if (_passenger != null && OVRManager.display != null) OVRManager.display.RecenteredPose -= SitAgain;
        _passenger = null;
    }

    void OnDestroy() => DropPassenger();

    /// <summary>The view was recentered: look ahead again from the seat.</summary>
    void SitAgain()
    {
        if (_passenger != null && _passenger.Origin != null && _passenger.Head != null) TakePassenger(_passenger);
    }

    // Headset taken off and put on somewhere else, or the player really sat down: his head would be outside the
    // seat or even the bus. Glide back to the seat; normal leaning and looking around is left alone.
    const float SideRoom = 1.3f, HeightRoom = 0.7f; // world units: 0.6 m and 0.33 m in real size
    float _outOfSeat;
    bool _backToSeat;

    // After all Updates: only then the position of the head is certainly that of the headset (in the park a
    // Cinemachine camera of the scene moves the same camera at the end of the frame).
    System.Collections.IEnumerator Start()
    {
        while (true)
        {
            yield return null;
            if (_passenger != null && _passenger.Origin != null && _passenger.Head != null) KeepInSeat(Time.deltaTime);
        }
    }

    void KeepInSeat(float dt)
    {
        Transform origin = _passenger.Origin;
        Vector3 head = _seatPos + _seatRot * (Quaternion.Inverse(origin.rotation) * (_passenger.Head.position - origin.position));
        Vector3 off = Quaternion.Inverse(transform.rotation) * (SeatEye - transform.position) - head;
        bool outside = Mathf.Abs(off.y) > HeightRoom || new Vector2(off.x, off.z).magnitude > SideRoom;
        _outOfSeat = outside ? _outOfSeat + dt : 0f;
        if (_outOfSeat > 0.7f) _backToSeat = true;
        if (!_backToSeat) return;
        _seatPos += off * (1f - Mathf.Exp(-5f * dt));
        if (off.magnitude < 0.05f) _backToSeat = false;
    }

    void PlaceOnPath() => Put(_path.Position(_s), _path.Direction(_s, HalfWheelBase));

    void Update()
    {
        float dt = Time.deltaTime;
        if (!Arrived && _path != null && dt > 0f)
        {
            bool blocked = Blocked != null && Blocked();
            float limit = blocked ? 0f : _path.MaxSpeed(_s);
            if (limit >= _speed)
            {
                _accel = Mathf.Min(Acceleration, _accel + Jerk * dt);
                _speed = Mathf.Min(limit, _speed + _accel * dt);
            }
            else
            {
                _accel = 0f;
                _speed = blocked ? Mathf.Max(0f, _speed - 6f * dt) : limit;
            }
            float move = _speed * dt;
            _s = Mathf.Min(_s + move, _path.Length);
            if (_s >= _path.Length)
            {
                _speed = 0f;
                Arrived = true;
            }
            PlaceOnPath();
            foreach (var w in _wheels)
                if (w != null) w.Rotate(move / 0.96f * Mathf.Rad2Deg, 0f, 0f, Space.Self);
        }
        if (_engine != null) _engine.pitch = Mathf.Lerp(0.8f, 1.3f, _speed / 20f);
        FollowPassenger();
    }

    void FollowPassenger()
    {
        if (_passenger == null || _passenger.Origin == null) return;
        _passenger.Origin.SetPositionAndRotation(transform.position + transform.rotation * _seatPos, transform.rotation * _seatRot);
    }
}
