using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The school bus in the training area: comes out of the west tunnel, stops at the bus stop, takes the
/// player along and drives into the east tunnel. In the dark the park is loaded; ParkArrival goes on there.
/// </summary>
public class BusRide : MonoBehaviour
{
    public const string ParkScene = "New Park Scene";

    /// <summary>The park scene that is loaded next must begin with the arrival of the bus.</summary>
    public static bool ArriveInPark;

    public BusVehicle Bus { get; private set; }
    public bool AtStop { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => ArriveInPark = false;

    static Vector3 At(string marker) => TutorialManager.FindMarker(marker) is Transform t ? t.position : Vector3.zero;

    public IEnumerator Arrive(TutorialTraffic traffic, PlayerRig rig)
    {
        // The bus uses the same lane as the cars: first let that lane become empty.
        if (traffic != null)
        {
            traffic.EastClosed = true;
            traffic.HoldAll = false;
            // No time limit: a waiting car would otherwise be hit by the bus. Whoever stays in the road is brought
            // back to the bus stop by the step itself.
            traffic.EastPasses = true;
            while (!traffic.EastEmpty) yield return null;
        }
        Vector3 start = At("BusStart"), stop = At("BusStop");
        Bus = BusVehicle.Spawn(start, stop - start);
        Bus.Blocked = () => InFront(rig);
        Bus.Drive(new DrivePath(new[] { start, stop }, 8f, 14f, 6f, 2.6f, true));
        while (!Bus.Arrived) yield return null;
        AtStop = true;
    }

    // Never drive into the player.
    bool InFront(PlayerRig rig)
    {
        if (rig.Head == null) return false;
        Vector3 p = Quaternion.Inverse(Bus.transform.rotation) * (rig.Ground - Bus.Center);
        float braking = Bus.Speed * Bus.Speed / 12f;
        return Mathf.Abs(p.x) < Bus.HalfSize.x + 0.6f && p.z > 0f && p.z < Bus.HalfSize.z + 3f + braking;
    }

    public IEnumerator BoardAndLeave(PlayerRig rig, Action seated)
    {
        yield return VrFade.To(1f, 0.5f);
        rig.Hold();
        yield return null;
        Bus.Blocked = null;
        Bus.TakePassenger(rig);
        seated?.Invoke();
        for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
        yield return VrFade.To(0f, 0.8f);
        for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;

        Vector3 from = Bus.transform.position, to = At("BusEnd");
        to.z = Mathf.Abs(to.z - from.z) < 1f ? from.z : to.z;
        Bus.Drive(new DrivePath(new[] { from, to }, 8f, 18f, 6f, 2.6f, false));
        while (Bus.Remaining > 14f) yield return null; // the marker is inside the tunnel
        yield return VrFade.To(1f, 0.7f);

        // Load only now, while the view is black and still: loading makes the picture stutter.
        ArriveInPark = true;
        SceneManager.LoadSceneAsync(ParkScene);
    }
}
