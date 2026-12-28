using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Check of the built training map: pictures (../shots/map_*.png), a walk through all markers, and counts.</summary>
public static class TutorialMapCheck
{
    static string Out => Path.GetFullPath("../shots/");

    static void Shot(string name, Vector3 pos, Vector3 look, float fov = 75, float ortho = 0, int w = 1200, int h = 800)
    {
        var go = new GameObject("shotcam"); var c = go.AddComponent<Camera>();
        c.transform.position = pos; c.transform.rotation = Quaternion.LookRotation(look - pos, Mathf.Abs(Vector3.Dot((look - pos).normalized, Vector3.up)) > .99f ? Vector3.forward : Vector3.up);
        c.nearClipPlane = 0.1f; c.farClipPlane = 1500; c.fieldOfView = fov; if (ortho > 0) { c.orthographic = true; c.orthographicSize = ortho; }
        var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 }; c.targetTexture = rt; c.Render(); RenderTexture.active = rt;
        var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
        File.WriteAllBytes(Out + "map_" + name + ".png", t.EncodeToPNG()); RenderTexture.active = null; Object.DestroyImmediate(go);
    }

    public static void RunBatch() { EditorSceneManager.OpenScene(TutorialMapBuilder.ScenePath); try { Run(); } catch (System.Exception e) { Debug.LogException(e); } EditorApplication.Exit(0); }

    public static void Run()
    {
        Directory.CreateDirectory(Out);
        var sb = new StringBuilder();
        var markers = GameObject.Find("TutorialMarkers").transform;
        Vector3 M(string n) => markers.Find(n).position;
        const float eye = 3.36f;
        Vector3 E(string n) => M(n) + Vector3.up * eye;

        // counts
        var rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        long T(IEnumerable<MeshRenderer> l) => l.Select(r => r.GetComponent<MeshFilter>()).Where(m => m && m.sharedMesh).Sum(m => (long)Enumerable.Range(0, m.sharedMesh.subMeshCount).Sum(i => (int)m.sharedMesh.GetIndexCount(i) / 3));
        sb.AppendLine($"renderers {rs.Length}, submeshes {rs.Sum(r => r.sharedMaterials.Length)}, triangles {T(rs)}, colliders {Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length}");
        foreach (var g in rs.GroupBy(r => { var t = r.transform; while (t.parent && t.parent.parent) t = t.parent; return t.name; }).OrderByDescending(g => T(g))) sb.AppendLine($"   {g.Key}: {g.Count()} renderers, {g.Sum(r => r.sharedMaterials.Length)} draws, {T(g)} tris");
        foreach (var r in rs) foreach (var m in r.sharedMaterials) if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name.Contains("Error") || m.shader.name == "Standard") sb.AppendLine($"BAD MATERIAL {r.name} {(m ? m.name : "null")}");
        foreach (Transform t in markers) sb.AppendLine($"MARKER {t.name} {t.position:F2} yaw {t.eulerAngles.y:F0}");
        foreach (var r in rs.Where(r => r.name == "Weg" || r.name == "Grond en heuvels")) sb.AppendLine($"{r.name} bounds {r.bounds}");
        for (float z = -44.2f; z > -64.5f; z -= .4f) if (Physics.Raycast(new Vector3(3, 3, z), Vector3.down, out var gh, 8)) sb.Append($"{z:F1}:{gh.point.y:F2} "); sb.AppendLine();

        // door kinds on the scaled school
        var doors = Object.FindAnyObjectByType<SchoolDoors>();
        foreach (var t in doors.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Door_")))
        {
            var had = t.GetComponent<MeshCollider>();
            var d = t.gameObject.AddComponent<SchoolDoor>(); d.owner = doors;
            typeof(SchoolDoor).GetMethod("Start", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(d, null);
            sb.AppendLine($"{t.name} pos {t.position:F1} buitendeur {d.IsBuitendeur} collider {(had ? "ja" : "NEE")}");
        }

        // walk: 0.63 m capsule from the hall to the bus door, front doors open
        Shot("hall_doors", new Vector3(0, eye, 14), new Vector3(0, 2.8f, 0));
        foreach (var n in new[] { "Door_01", "Door_02" }) doors.transform.Find(n).gameObject.SetActive(false);
        Physics.SyncTransforms();
        var route = new List<Vector3> { M("PlayerStart"), M("Walk1"), M("Walk2"), M("Teleport1"), M("Walk2"), M("ClipSpot"), M("CrowdSpot"), new Vector3(0, 0, -20), M("BystanderSpot") + new Vector3(-4.5f, 0, 2), M("KneelMove"), new Vector3(0, 0, -34), M("KerbNorth"), M("KerbSouth"), M("BusStopWait"), new Vector3(20, 0, -60.3f) };
        for (int i = 0; i + 1 < route.Count; i++)
        {
            Vector3 a = route[i], b = route[i + 1]; float y = G(a);
            for (float s = 0; s <= 1; s += .25f / Vector3.Distance(a, b))
            {
                var p = Vector3.Lerp(a, b, s); float ny = G(new Vector3(p.x, y, p.z));
                if (Mathf.Abs(ny - y) > .75f) { sb.AppendLine($"WALK {i}: step {ny - y:F2} at {p}"); break; }
                y = ny;
                var hit = Physics.OverlapCapsule(new Vector3(p.x, y + .75f + .64f, p.z), new Vector3(p.x, y + 3.2f, p.z), .63f, ~0, QueryTriggerInteraction.Ignore).Where(c => !(c.name == "Grond en heuvels")).ToArray();
                if (hit.Length > 0) { sb.AppendLine($"WALK {i}: {string.Join(",", hit.Select(h => h.name))} in the way at {p}"); break; }
            }
        }
        sb.AppendLine("walk done");
        // can the player get out? shoot rays from the yard outwards at chest height
        int open = 0; for (int a = 0; a < 360; a += 2) { var d = Quaternion.Euler(0, a, 0) * Vector3.forward; foreach (var o in new[] { new Vector3(10, 1.4f, -38), new Vector3(0, 1.4f, -61.5f) }) if (!Physics.Raycast(o, d, 130f)) { open++; sb.AppendLine($"LEAK from {o} angle {a}"); } }

        Shot("top", new Vector3(0, 300, -20), new Vector3(0, 0, -20), 60, 190, 1600, 1500);
        Shot("top_yard", new Vector3(0, 100, -32), new Vector3(0, 0, -32), 60, 45, 1500, 1200);
        Shot("hall_start", E("PlayerStart"), M("Sign_Hall1") + Vector3.up * 3, 90);
        Shot("hall_walk1", E("Walk1"), M("Sign_Hall2") + Vector3.up * 3, 90);
        Shot("poster", new Vector3(-3.4f, 3.7f, 9.6f), new Vector3(-10, 3.8f, 9.6f), 75);
        Shot("poster_far", new Vector3(3f, eye, 6f), new Vector3(-10, 3.6f, 9.6f), 75);
        Shot("door", new Vector3(0, eye, -1.5f), new Vector3(0, 2.4f, -40), 90);
        Shot("victim", new Vector3(1f, eye, -21), new Vector3(9.2f, 1, -28), 85);
        Shot("kerb_front", E("KerbNorth") + Vector3.forward * 5, new Vector3(4, 2, -62), 95);
        Shot("kerb_west", E("KerbNorth"), new Vector3(-100, 3, -53), 70);
        Shot("kerb_east", E("KerbNorth"), new Vector3(100, 3, -53), 70);
        Shot("school", new Vector3(8, eye, -61.5f), new Vector3(-4, 6, 0), 90);
        Shot("tunnel_close", new Vector3(80, 4, -58), new Vector3(112, 6, -54), 75);
        Shot("tunnel_in", new Vector3(108, 4, -56.7f), new Vector3(140, 4, -56.7f), 90);
        Shot("houses", new Vector3(-20, 12, -40), new Vector3(10, 4, -92), 80);
        Shot("sky_overview", new Vector3(-70, 45, -20), new Vector3(20, 0, -50), 80);

        // bus at the stop
        var prefab = Resources.Load<GameObject>("Tutorial/SchoolBus");
        var stop = markers.Find("BusStop");
        var bus = (GameObject)PrefabUtility.InstantiatePrefab(prefab); bus.transform.SetPositionAndRotation(stop.position, stop.rotation);
        foreach (var t in bus.GetComponentsInChildren<Transform>()) sb.AppendLine($"BUS {t.name} local {t.localPosition:F2} world {t.position:F2}");
        sb.AppendLine($"BUS tris {T(bus.GetComponentsInChildren<MeshRenderer>())}");
        Shot("busstop", new Vector3(6, eye, -52), new Vector3(16, 2.5f, -63), 85);
        Shot("busstop_wait", E("BusStopWait"), new Vector3(20, 3, -56), 95);
        Shot("busstop_sign", E("BusStopWait") + new Vector3(-2, 0, 0), M("Sign_Bus") + Vector3.up * 3, 85);
        Shot("bus_side", bus.transform.TransformPoint(new Vector3(15, 4, -2)), bus.transform.TransformPoint(new Vector3(0, 3, -2)), 60);
        Shot("bus_left", bus.transform.TransformPoint(new Vector3(-13, 4, 10)), bus.transform.TransformPoint(new Vector3(0, 3, 0)), 60);
        var seat = bus.transform.Find("Seat"); var head = seat.position + Vector3.up * 2.3f;
        Shot("seat_front", head, head + seat.forward, 90); Shot("seat_right", head, head + seat.right + seat.forward * .3f, 90); Shot("seat_left", head, head - seat.right + seat.forward * .3f, 90); Shot("seat_back", head, head - seat.forward, 90);
        var alt = bus.transform.TransformPoint(new Vector3(-1.32f, 1.93f, 1.0f)) + Vector3.up * 2.3f;
        Shot("seatL_front", alt, alt + seat.forward, 90); Shot("seatL_left", alt, alt - seat.right + seat.forward * .3f, 90);
        Object.DestroyImmediate(bus);
        foreach (var n in new[] { "Door_01", "Door_02" }) doors.transform.Find(n).gameObject.SetActive(true);
        File.WriteAllText(Out + "map_check.txt", sb.ToString());
    }

    static float G(Vector3 p) => Physics.RaycastAll(new Vector3(p.x, p.y + 1.2f, p.z), Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Select(h => h.point.y).DefaultIfEmpty(-99).First();
}
