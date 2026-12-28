using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using MB = TutorialMapBuilder.MB;

/// <summary>
/// Makes Resources/Tutorial/SchoolBus.prefab from the school bus the park uses, with windows you can look through.
/// Root: road level, centred between the wheels, front +Z, scale 1 (the park scale is baked into the meshes).
/// </summary>
public static class TutorialBusBuilder
{
    const string Source = "Assets/Geimporteerde assets/school/Prefabs/props/bus.prefab";
    public const string PrefabPath = TutorialMapBuilder.Base + "Resources/Tutorial/SchoolBus.prefab";
    static readonly Vector3 ParkScale = new Vector3(1.73f, 1.9f, 1.9f);

    // all numbers below are in the source model, relative to Centre (ground level, middle of the body)
    static readonly Vector3 CentreLine = new Vector3(0.0115f, 0, 0);
    static readonly Vector2 Dark = new Vector2(.65f, .08f), Grey = new Vector2(.50f, .07f), Yellow = new Vector2(.49f, .63f), Cream = new Vector2(.79f, .66f), Trim = new Vector2(.20f, .65f);

    struct Vtx { public Vector3 p, n; public Vector2 u; }
    static Vtx Mix(Vtx a, Vtx b, float t) => new Vtx { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t), u = Vector2.Lerp(a.u, b.u, t) };

    [MenuItem("Tools/EHBO Tutorial/Build School Bus")]
    public static void Build()
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
        var inst = Object.Instantiate(src);
        inst.transform.position = Vector3.zero;
        var parts = inst.GetComponentsInChildren<MeshFilter>();
        var body = parts.First(m => m.sharedMesh.vertexCount > 3000);
        var wheels = parts.Where(m => m != body).ToArray();
        float ground = wheels.Min(w => w.GetComponent<Renderer>().bounds.min.y);
        float zFront = wheels.Max(w => w.GetComponent<Renderer>().bounds.center.z), zRear = wheels.Min(w => w.GetComponent<Renderer>().bounds.center.z);
        var origin = new Vector3(body.GetComponent<Renderer>().bounds.center.x, ground, (zFront + zRear) / 2);
        // source world -> root space (park scale baked in)
        var toRoot = Matrix4x4.Scale(ParkScale) * Matrix4x4.Translate(-origin);

        var bodyMat = body.GetComponent<MeshRenderer>().sharedMaterial;
        var glassMat = GlassMat();

        var mesh = body.sharedMesh; var v = mesh.vertices; var n = mesh.normals; var u = mesh.uv; var tr = mesh.triangles;
        var l2w = body.transform.localToWorldMatrix;
        var tris = new List<Vtx[]>();
        for (int i = 0; i < tr.Length; i += 3)
            tris.Add(Enumerable.Range(0, 3).Select(k => new Vtx { p = l2w.MultiplyPoint3x4(v[tr[i + k]]) - origin, n = l2w.MultiplyVector(n[tr[i + k]]).normalized, u = u[tr[i + k]] }).ToArray());

        bool Is(Vtx[] t, Vector2 c) => Mathf.Abs(t[0].u.x - c.x) < .02f && Mathf.Abs(t[0].u.y - c.y) < .02f;
        Vector3 N(Vtx[] t) => Vector3.Cross(t[1].p - t[0].p, t[2].p - t[0].p).normalized;
        float zDoor0 = 2.45f - 1.05f, zDoor1 = 3.36f - 1.05f;       // the door, relative to the wheels' middle

        var glass = new List<Vtx[]>(); var rest = new List<Vtx[]>();
        foreach (var t in tris)
        {
            var c = (t[0].p + t[1].p + t[2].p) / 3; var nn = N(t); bool pane = false;
            if (Is(t, Dark) && nn != Vector3.zero)
            {
                bool atDoor = c.x > 0 && c.z > zDoor0 && c.z < zDoor1;
                if (Mathf.Abs(nn.x) > .9f && Mathf.Abs(c.x) > 1.1f) pane = c.y > 1.7f || atDoor && c.y > .6f;
                else if (nn.z > .9f && c.z > 2.2f && c.z < 2.6f && c.y > 1.7f) pane = true;               // windscreen
                else if (nn.z < -.9f && c.z < -5.7f && c.y > 1.55f && Mathf.Abs(c.x) < .6f) pane = true;    // rear window
            }
            (pane ? glass : rest).Add(t);
        }

        // group the pane triangles into panes: connected through shared corners
        var panes = new List<List<Vtx[]>>();
        foreach (var t in glass)
        {
            bool Touch(List<Vtx[]> g) => g.Any(q => Mathf.Abs(Vector3.Dot(N(q), N(t))) > .9f && q.Any(a => t.Any(b => (a.p - b.p).sqrMagnitude < 1e-6f)));
            var hit = panes.Where(Touch).ToList();
            var g = new List<Vtx[]> { t };
            foreach (var h in hit) { g.AddRange(h); panes.Remove(h); }
            panes.Add(g);
        }
        // cut the panes' outline out of every wall layer in front of and behind the glass
        int cut = 0;
        foreach (var pane in panes)
        {
            var b = new Bounds(pane[0][0].p, Vector3.zero);
            foreach (var t in pane) foreach (var q in t) b.Encapsulate(q.p);
            int ax = b.size.x < b.size.z ? 0 : 2, i1 = 1, i2 = ax == 0 ? 2 : 0;
            if (b.size[i1] < .05f || b.size[i2] < .05f) continue;
            float lo1 = b.min[i1] + .004f, hi1 = b.max[i1] - .004f, lo2 = b.min[i2] + .004f, hi2 = b.max[i2] - .004f;
            var next = new List<Vtx[]>();
            foreach (var t in rest)
            {
                var nn = N(t); var c = (t[0].p + t[1].p + t[2].p) / 3;
                bool wall = (Is(t, Yellow) || Is(t, Cream) || Is(t, Trim) || Is(t, Dark)) && Mathf.Abs(nn[ax]) > .9f && Mathf.Abs(c[ax] - b.center[ax]) < .22f;
                if (!wall) { next.Add(t); continue; }
                var poly = new List<Vtx>(t); var outside = new List<List<Vtx>>();
                Split(ref poly, outside, i1, lo1, true); Split(ref poly, outside, i1, hi1, false);
                Split(ref poly, outside, i2, lo2, true); Split(ref poly, outside, i2, hi2, false);
                if (poly.Count < 3) { next.Add(t); continue; }
                cut++;
                foreach (var o in outside) for (int k = 1; k + 1 < o.Count; k++) next.Add(new[] { o[0], o[k], o[k + 1] });
            }
            rest = next;
        }
        // window frames only have an outside: give them an inside too
        foreach (var t in rest.ToArray())
        {
            var c = (t[0].p + t[1].p + t[2].p) / 3;
            if ((Is(t, Grey) || Is(t, Trim)) && c.y > .5f && (Mathf.Abs(c.x) > 1.1f && Mathf.Abs(c.x) < 1.35f && c.z < 2.5f && (c.y > 1.6f || c.z > zDoor0 && c.x > 0) || c.z > 2.2f && c.z < 2.6f && c.y > 1.7f || c.z < -5.6f && c.y > 1.5f))
                rest.Add(new[] { Flip(t[0]), Flip(t[2]), Flip(t[1]) });
        }

        var root = new GameObject("SchoolBus");
        var bodyMesh = TutorialMapBuilder.SaveMesh(ToMesh(new[] { rest, glass }, toRootLinear: ParkScale), "SchoolBus_Body");
        var bodyGo = new GameObject("Body"); bodyGo.transform.SetParent(root.transform, false);
        bodyGo.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
        bodyGo.AddComponent<MeshRenderer>().sharedMaterials = new[] { bodyMat, glassMat };

        foreach (var w in wheels)
        {
            var wb = w.GetComponent<Renderer>().bounds; var c = wb.center - origin;
            string name = wb.size.x > 1.5f ? "WheelsRear" : c.x > 0 ? "WheelFrontRight" : "WheelFrontLeft";
            var wm = w.sharedMesh; var wl = w.transform.localToWorldMatrix; var wv = wm.vertices; var wn = wm.normals; var wu = wm.uv; var wt = wm.triangles;
            var list = new List<Vtx[]>();
            for (int i = 0; i < wt.Length; i += 3)
                list.Add(Enumerable.Range(0, 3).Select(k => new Vtx { p = wl.MultiplyPoint3x4(wv[wt[i + k]]) - wb.center, n = wl.MultiplyVector(wn[wt[i + k]]).normalized, u = wu[wt[i + k]] }).ToArray());
            var go = new GameObject(name); go.transform.SetParent(root.transform, false);
            go.transform.localPosition = Vector3.Scale(c, ParkScale);
            go.AddComponent<MeshFilter>().sharedMesh = TutorialMapBuilder.SaveMesh(ToMesh(new[] { list }, ParkScale), "SchoolBus_" + name);
            go.AddComponent<MeshRenderer>().sharedMaterial = bodyMat;
        }

        // passenger: window seat, front row on the right (behind the door); head sits about 2.3 m above this point
        var seat = new GameObject("Seat").transform; seat.SetParent(root.transform, false); seat.localPosition = SeatPos;
        var door = new GameObject("Door").transform; door.SetParent(root.transform, false);
        door.localPosition = new Vector3(3.0f, 0, TutorialMapBuilder.BusDoorAhead); door.localRotation = Quaternion.Euler(0, 90, 0);

        var bb = bodyMesh.bounds;
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0, bb.center.y, bb.center.z); col.size = new Vector3(2.5f * ParkScale.x, bb.size.y, bb.size.z);

        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root); Object.DestroyImmediate(inst);
        Debug.Log($"[TutorialMap] bus: origin {origin}, {panes.Count} panes, {glass.Count} glass triangles, {cut} wall triangles cut, {rest.Count} body triangles, bounds {bb}");
    }

    public static readonly Vector3 SeatPos = new Vector3(1.32f, 1.93f, 1.95f);

    static Vtx Flip(Vtx a) { a.n = -a.n; return a; }

    /// <summary>Keeps the part of `poly` on the wanted side of a line in `poly`; the other part goes to `outside`.</summary>
    static void Split(ref List<Vtx> poly, List<List<Vtx>> outside, int axis, float at, bool keepAbove)
    {
        if (poly.Count < 3) return;
        var a = new List<Vtx>(); var b = new List<Vtx>();
        for (int i = 0; i < poly.Count; i++)
        {
            var p = poly[i]; var q = poly[(i + 1) % poly.Count];
            float dp = (p.p[axis] - at) * (keepAbove ? 1 : -1), dq = (q.p[axis] - at) * (keepAbove ? 1 : -1);
            (dp >= 0 ? a : b).Add(p);
            if (dp >= 0 != dq >= 0) { var m = Mix(p, q, dp / (dp - dq)); a.Add(m); b.Add(m); }
        }
        poly = a; if (b.Count >= 3) outside.Add(b);
    }

    static Mesh ToMesh(IList<List<Vtx[]>> subs, Vector3 toRootLinear)
    {
        var mesh = new Mesh(); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var tris = new List<List<int>>();
        var inv = new Vector3(1 / toRootLinear.x, 1 / toRootLinear.y, 1 / toRootLinear.z);
        var map = new Dictionary<(Vector3, Vector3, Vector2), int>();
        foreach (var s in subs)
        {
            var idx = new List<int>(); tris.Add(idx);
            foreach (var t in s)
            {
                if (Vector3.Cross(t[1].p - t[0].p, t[2].p - t[0].p).sqrMagnitude < 1e-14f) continue;
                foreach (var q in t)
                {
                    var key = (q.p, q.n, q.u);
                    if (!map.TryGetValue(key, out int i)) { map[key] = i = v.Count; v.Add(Vector3.Scale(q.p, toRootLinear)); n.Add(Vector3.Scale(q.n, inv).normalized); u.Add(q.u); }
                    idx.Add(i);
                }
            }
        }
        mesh.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u); mesh.subMeshCount = tris.Count;
        for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Material GlassMat()
    {
        const string path = TutorialMapBuilder.Gen + "Materials/BusRuit.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { Directory.CreateDirectory(TutorialMapBuilder.Gen + "Materials"); m = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/SchoolVR/Materials/Glass.mat")); AssetDatabase.CreateAsset(m, path); }
        // plain tint without reflections: from the seat you look at the street, not at a mirrored sky
        m.SetColor("_BaseColor", new Color(.22f, .30f, .34f, .20f));
        m.shader = Shader.Find("Universal Render Pipeline/Unlit"); m.renderQueue = 3000;
        m.SetFloat("_Cull", (float)CullMode.Off);
        EditorUtility.SetDirty(m);
        return m;
    }
}
