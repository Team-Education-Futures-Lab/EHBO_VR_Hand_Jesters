using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the training area (school, street with two tunnels, bus stop, markers, gesture poster) into the open
/// Tutorial scene. Running it again replaces only the two roots it made: TutorialMap and TutorialMarkers.
/// The school bus prefab is made by TutorialBusBuilder.
/// </summary>
public static class TutorialMapBuilder
{
    public const string ScenePath = "Assets/EHBO-VR/Scenes/Tutorial scene.unity";
    public const string Base = "Assets/EHBO-VR/Tutorial/";
    public const string Gen = Base + "Generated/";
    const string PicRes = Base + "Resources/Tutorial/Pictures/";
    const string GA = "Assets/Geimporteerde assets/";
    const string SchoolMats = "Assets/SchoolVR/Materials/";
    const string PropsDir = "Assets/SchoolVR/Props/";

    const float Scale = 2.1f;                 // the whole game world is about 2.1x real size
    const float RoadZ = -54f, RoadHalf = 9.31f;
    const float RoadN = RoadZ + RoadHalf, RoadS = RoadZ - RoadHalf;
    const float PortalX = 112f, CurtainX = 134f, TunnelEnd = 156f, ArchHalf = 9.7f;
    const float LaneSouth = -56.7f, LaneNorth = -51.3f;
    const float BlockX = 36f;                 // the player cannot go further along the street
    public const float BusDoorAhead = 3.53f;  // door is this far in front of the bus root

    static Transform _map, _markers;

    // ------------------------------------------------------------------ entry points
    [MenuItem("Tools/EHBO Tutorial/Build Map")]
    public static void BuildMap()
    {
        foreach (var n in new[] { "TutorialMap", "TutorialMarkers" })
            foreach (var g in EditorSceneManager.GetActiveScene().GetRootGameObjects().Where(g => g.name == n).ToArray())
                Object.DestroyImmediate(g);
        Directory.CreateDirectory(Gen + "Materials");
        ImportPictures();
        _map = new GameObject("TutorialMap").transform;
        _markers = new GameObject("TutorialMarkers").transform;

        BuildLight(); BuildReflection();
        BuildSchool();
        BuildGround();
        BuildRoad();
        BuildTunnel(1); BuildTunnel(-1);
        BuildYard();
        BuildBusStop();
        BuildHouses();
        BuildGreenery();
        BuildPoster();
        Physics.SyncTransforms();
        BuildMarkers();
        TutorialBusBuilder.Build();

        foreach (var g in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (g.name == "StartMenuDisplay") g.SetActive(false);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    public static void BuildMapBatch()
    {
        int code = 0;
        try
        {
            EditorSceneManager.OpenScene(ScenePath);
            BuildMap();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            TutorialMapCheck.Run();
        }
        catch (System.Exception e) { Debug.LogException(e); code = 1; }
        EditorApplication.Exit(code);
    }

    // ------------------------------------------------------------------ light
    static void BuildLight()
    {
        var go = Child(_map, "Zon");
        go.transform.rotation = Quaternion.Euler(50.70f, 205.25f, 11.36f);   // same sun as the park
        var l = go.gameObject.AddComponent<Light>();
        l.type = LightType.Directional; l.color = new Color(1f, 0.957f, 0.839f); l.intensity = 1f; l.shadows = LightShadows.Soft;
        go.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();

        RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(GA + "AllSkyFree/Epic_BlueSunset/Epic_BlueSunset.mat");
        RenderSettings.fog = false;
        RenderSettings.sun = l;
        // Take the sky's ambient light over as three fixed colours: a build has no baked lighting data for this scene.
        RenderSettings.ambientMode = AmbientMode.Skybox; RenderSettings.ambientIntensity = 1f;
        DynamicGI.UpdateEnvironment();
        var dirs = new[] { Vector3.up, Vector3.forward, Vector3.back, Vector3.left, Vector3.right, Vector3.down };
        var c = new Color[6];
        RenderSettings.ambientProbe.Evaluate(dirs, c);
        Color side = (c[1] + c[2] + c[3] + c[4]) / 4f;
        Debug.Log($"[TutorialMap] sky ambient up {c[0]} side {side} down {c[5]}");
        if (side.maxColorComponent < 0.05f) { c[0] = new Color(.45f, .55f, .7f); side = new Color(.42f, .45f, .5f); c[5] = new Color(.25f, .24f, .22f); }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        // the blue sky makes everything in the shade (and the whole school hall) blue: keep it lighter and more neutral
        Color Soft(Color k) { float g = k.r * .3f + k.g * .59f + k.b * .11f; return Color.Lerp(k, new Color(g, g, g), .7f) * 1.45f; }
        for (int i = 0; i < c.Length; i++) c[i] = Soft(c[i]);
        side = Soft(side);
        RenderSettings.ambientSkyColor = Srgb(c[0]); RenderSettings.ambientEquatorColor = Srgb(side);
        RenderSettings.ambientGroundColor = Srgb(Color.Lerp(c[5], side, 0.35f));   // a bit of floor bounce, so ceilings are not dark
    }

    /// <summary>Small picture of the sky for reflections, for the same reason.</summary>
    static void BuildReflection()
    {
        const string path = Gen + "LuchtReflectie.asset";
        AssetDatabase.DeleteAsset(path);   // our own generated file: always made fresh
        var cube = new Cubemap(64, TextureFormat.RGBA32, true);
        var go = new GameObject("cubecam"); var cam = go.AddComponent<Camera>(); cam.cullingMask = 0; cam.clearFlags = CameraClearFlags.Skybox;
        cam.transform.position = new Vector3(0, 5, 0);
        bool ok = cam.RenderToCubemap(cube);
        Object.DestroyImmediate(go);
        for (int f = 0; f < 6; f++) cube.SetPixels(cube.GetPixels((CubemapFace)f), (CubemapFace)f);
        cube.Apply(true); AssetDatabase.CreateAsset(cube, path);
        Debug.Log("[TutorialMap] sky reflection " + ok + " " + cube.GetPixel(CubemapFace.PositiveY, 32, 32) + cube.GetPixel(CubemapFace.PositiveX, 32, 20));
        if (!ok) return;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = cube; RenderSettings.reflectionIntensity = .7f;
    }
    static Color Srgb(Color linear) { var g = linear.gamma; g.a = 1; return g; }

    // ------------------------------------------------------------------ school
    [System.Serializable] class Item { public string model = ""; public float x = 0, y = 0, z = 0, fx = 0, fy = 0; }
    [System.Serializable] class Data { public Item[] items = null; }

    static void BuildSchool()
    {
        var school = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SchoolVR/SchoolVR.fbx"));
        school.name = "SchoolVR";
        school.transform.SetParent(_map, false);
        school.transform.position = new Vector3(31.5f, 0, 42f);
        school.transform.localScale = Vector3.one * Scale;
        var doors = school.AddComponent<SchoolDoors>();
        doors.openDistance = 1.8f * Scale;
        doors.buitendeurenOp = false;            // opened by the tutorial after the clipboard step

        var casts = new HashSet<string> { "Structure", "Exterior", "Grounds" };
        foreach (var mf in school.GetComponentsInChildren<MeshFilter>())
        {
            bool door = mf.name.StartsWith("Door_");
            mf.GetComponent<MeshRenderer>().shadowCastingMode = casts.Contains(mf.name) ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            if (!door) MakeStatic(mf.gameObject);
        }

        // downloaded furniture, see SchoolPropPlacer in the school project; here merged per room and model
        var solid = new HashSet<string> { "SchoolChair_01", "SchoolDesk_01", "wheelchair_01", "korean_fire_extinguisher_01" };
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PropsDir.TrimEnd('/') }))
        {
            var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
            if (ti == null) continue;
            bool ch = false;
            if (ti.assetPath.Contains("_nor_") && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ch = true; }
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; ch = true; }
            if (ch) ti.SaveAndReimport();
        }
        var data = JsonUtility.FromJson<Data>(File.ReadAllText(PropsDir + "placements.json"));
        var props = Child(_map, "SchoolVR_Props");
        var groups = new Dictionary<string, MB>();
        int missing = 0;
        foreach (var it in data.items)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsDir}{it.model}/{it.model}.fbx");
            if (prefab == null) { missing++; continue; }
            Vector3 pos = school.transform.TransformPoint(new Vector3(-it.x, it.z, -it.y));
            Quaternion rot = Quaternion.LookRotation(new Vector3(-it.fx, 0, -it.fy), Vector3.up);
            var place = Matrix4x4.TRS(pos, rot, Vector3.one * Scale);
            string room = it.x > 35 ? "Sporthal" : it.y < 8.2f ? "Lokaal" + (it.x < 10 ? 1 : it.x < 20 ? 2 : 3) : "Voorkant" + (it.x < 10 ? 1 : it.x < 20 ? 2 : 3);
            if (!groups.TryGetValue(room, out var mb)) groups[room] = mb = new MB();
            var b = new Bounds(); bool first = true;
            var inv = prefab.transform.worldToLocalMatrix;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                // as in the placer: the prefab root keeps its own import rotation only through its children
                var m = place * inv * mf.transform.localToWorldMatrix;
                mb.AddMesh(mf.sharedMesh, mf.GetComponent<MeshRenderer>().sharedMaterials, m);
                foreach (var v in mf.sharedMesh.vertices)
                { var p = (inv * mf.transform.localToWorldMatrix).MultiplyPoint3x4(v); if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p); }
            }
            if (solid.Contains(it.model))
            {
                var c = Child(props, "Botsing " + it.model);
                c.SetPositionAndRotation(pos, rot); c.localScale = Vector3.one * Scale;
                var bc = c.gameObject.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size;
                c.gameObject.isStatic = true;
            }
        }
        foreach (var kv in groups)
        {
            var r = kv.Value.ToObject(props, "Meubels " + kv.Key, false);
            r.shadowCastingMode = ShadowCastingMode.Off;
            // hide the furniture from far away (from the street you cannot see it anyway)
            var lod = r.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.18f, new Renderer[] { r }) });
            lod.RecalculateBounds();
        }
        if (missing > 0) Debug.LogWarning($"[TutorialMap] {missing} school props missing");
    }

    // ------------------------------------------------------------------ ground and hills
    static float S(float a, float b, float v) { float t = Mathf.Clamp01((v - a) / (b - a)); return t * t * (3 - 2 * t); }

    /// <summary>Top of the portal wall / hill directly behind it, by distance from the road centre.</summary>
    static float PortalTop(float z) => 13f * S(38f, 13f, Mathf.Abs(z - RoadZ));

    static float Rim(float x, float z)
    {
        float n = Mathf.PerlinNoise(x * 0.021f + 7.3f, z * 0.021f + 3.1f);
        float south = S(-112f, -165f, z) * (17f + 13f * n);
        float north = S(98f, 150f, z) * (15f + 13f * n);
        return Mathf.Max(south, north) - 0.6f;   // below the flat ground where there is no hill
    }

    static float Height(float x, float z, bool behindPortal)
    {
        float ax = Mathf.Abs(x);
        float rim = Rim(x, z);
        if (behindPortal)
        {
            float n = Mathf.PerlinNoise(x * 0.03f + 11f, z * 0.03f + 5f);
            float back = S(PortalX, PortalX + 42f, ax) * (18f + 12f * n);
            float baseY = z > RoadS ? -0.44f : -0.02f;
            return Mathf.Max(rim, Mathf.Max(baseY, Mathf.Max(PortalTop(z), Mathf.Lerp(PortalTop(z), 30f, 0) + back * (1f - PortalTop(z) / 26f))));
        }
        if (z <= RoadS + 0.001f) return Mathf.Max(-0.02f, rim);
        if (z < RoadN - 0.001f) return -0.5f;                          // under the road
        if (z < RoadN + 0.001f) return -0.02f;
        if (ax < 93.5f && z > -41.5f && z < 93.5f) return -0.9f;       // under the school's own grass
        return Mathf.Max(-0.44f, rim);
    }

    static void BuildGround()
    {
        var zs = new List<float>();
        for (float z = -200; z <= 190; z += 7.5f) zs.Add(z);
        zs.RemoveAll(z => z > RoadS - 3 && z < -40f || Mathf.Abs(z - 94) < 3f);
        zs.AddRange(new[] { RoadS, RoadS + 0.6f, RoadZ, RoadN - 0.6f, RoadN, -43.0f, -41.5f, 93.5f, 94.4f });
        zs.Sort();
        var mb = new MB();
        var grass = SchoolMat("Grass");
        void Patch(float x0, float x1, bool behind, float step)
        {
            var xs = new List<float>();
            for (int i = 0, n = Mathf.CeilToInt((x1 - x0) / step); i <= n; i++) xs.Add(Mathf.Lerp(x0, x1, i / (float)n));
            if (!behind) { xs.RemoveAll(x => Mathf.Abs(Mathf.Abs(x) - 94) < 3); xs.AddRange(new[] { -94.4f, -93.5f, 93.5f, 94.4f }); xs.Sort(); }
            mb.AddGrid(grass, xs, zs, (x, z) => Height(x, z, behind), (x, z) => new Vector2(x, z) / Scale);
        }
        Patch(-PortalX, PortalX, false, 8f);
        Patch(PortalX, 215f, true, 6f); Patch(-215f, -PortalX, true, 6f);
        var r = mb.ToObject(_map, "Grond en heuvels", true);
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ road
    static void BuildRoad()
    {
        var tile = AssetDatabase.LoadAssetAtPath<GameObject>(GA + "Arabic Neoclassical/Street Road/Prefab/V3/V3_Road2Lane_Straight.prefab");
        var mf = tile.GetComponentInChildren<MeshFilter>();
        var mats = mf.GetComponent<MeshRenderer>().sharedMaterials;
        var inv = tile.transform.worldToLocalMatrix;
        var mb = new MB();
        const float len = 5.6f;
        for (int i = 0; i < 40; i++)
            mb.AddMesh(mf.sharedMesh, mats, Matrix4x4.TRS(new Vector3(-PortalX + i * len, 0, RoadS), Quaternion.identity, Vector3.one * 0.7f) * inv * mf.transform.localToWorldMatrix);
        var road = mb.ToObject(_map, "Weg", true);
        road.shadowCastingMode = ShadowCastingMode.Off;
        Physics.SyncTransforms();

        // zebra (stripes along the driving direction), give-way "haaientanden" are drawn as a stop line
        float y = RoadY(0, LaneSouth) + 0.012f;
        var white = Mat("WegWit", new Color(.93f, .93f, .9f), null, 0.1f);
        var z = new MB();
        for (int i = 0; i < 6; i++)
        {
            float zc = RoadZ + (i - 2.5f) * 1.9f;
            z.AddFlat(white, new Rect(-3.9f, zc - 0.5f, 7.8f, 1.0f), y);
        }
        z.AddFlat(white, new Rect(-6.6f, LaneSouth - 2.5f, 0.7f, 5.0f), y);
        z.AddFlat(white, new Rect(5.9f, LaneNorth - 2.5f, 0.7f, 5.0f), y);
        z.ToObject(_map, "Zebrapad", false).shadowCastingMode = ShadowCastingMode.Off;
    }

    static float RoadY(float x, float z)
    {
        float best = -99;
        foreach (var h in Physics.RaycastAll(new Vector3(x, 4f, z), Vector3.down, 8f)) if (h.collider.name == "Weg") best = Mathf.Max(best, h.point.y);
        return best < -50 ? 0 : best;
    }

    // ------------------------------------------------------------------ tunnels
    static float Arch(float dz) => 3.2f + 7.0f * Mathf.Sqrt(Mathf.Max(0, 1 - dz * dz / (ArchHalf * ArchHalf)));

    static void BuildTunnel(int side)
    {
        var mb = new MB();
        var concrete = Mat("Beton", new Color(.70f, .68f, .64f), Tex("FacadeRender"), 0.1f, new Vector2(.33f, .33f));
        var trim = Mat("BetonDonker", new Color(.36f, .36f, .37f), Tex("FacadeRender"), 0.1f, new Vector2(.33f, .33f));
        var dark = GradientMat();
        var black = Mat("Zwart", Color.black, null, 0, null, true);
        var lamp = Mat("TunnelLamp", new Color(1f, .86f, .55f), null, 0, null, true);
        float X(float d) => side * (PortalX + d);
        Vector3 face = new Vector3(-side, 0, 0);

        // portal wall: hill outline on top, arch cut out
        var dzs = new List<float>();
        for (int i = 0; i <= 24; i++) dzs.Add(-ArchHalf * Mathf.Cos(Mathf.PI * i / 24f));
        for (float d = 12; d <= 39; d += 3) { dzs.Add(d); dzs.Add(-d); }
        dzs.Sort();
        for (int i = 0; i + 1 < dzs.Count; i++)
        {
            float a = dzs[i], b = dzs[i + 1];
            bool open = Mathf.Abs((a + b) / 2) < ArchHalf;
            float ba = open ? Arch(a) : -0.6f, bb = open ? Arch(b) : -0.6f;
            float ta = PortalTop(RoadZ + a) + 0.45f, tb = PortalTop(RoadZ + b) + 0.45f;
            Vector3 P(float dz, float yy, float d) => new Vector3(X(d), yy, RoadZ + dz);
            mb.AddQuadFacing(concrete, P(a, ba, 0), P(b, bb, 0), P(b, tb, 0), P(a, ta, 0), face, 1 / Scale);
            // coping stone on top
            mb.AddQuadFacing(trim, P(a, ta, -0.35f), P(b, tb, -0.35f), P(b, tb, 1.2f), P(a, ta, 1.2f), Vector3.up, 1 / Scale);
            mb.AddQuadFacing(trim, P(a, ta - .6f, -0.35f), P(b, tb - .6f, -0.35f), P(b, tb, -0.35f), P(a, ta, -0.35f), face, 1 / Scale);
            mb.AddQuadFacing(trim, P(a, ta - .6f, -0.35f), P(b, tb - .6f, -0.35f), P(b, tb - .6f, 0f), P(a, ta - .6f, 0f), Vector3.down, 1 / Scale);
            if (!open) continue;
            // ring around the arch
            Vector3 Out(float dz) { float yy = Arch(dz); var o = new Vector2(dz / ArchHalf, Mathf.Max(0, yy - 3.2f) / 7f).normalized * 0.9f; return new Vector3(0, yy + o.y, dz + o.x); }
            Vector3 oa = Out(a), ob = Out(b);
            Vector3 Q(Vector3 v, float d) => new Vector3(X(d), v.y, RoadZ + v.z);
            mb.AddQuadFacing(trim, P(a, Arch(a), -.25f), P(b, Arch(b), -.25f), Q(ob, -.25f), Q(oa, -.25f), face, 1 / Scale);
            mb.AddQuadFacing(trim, Q(oa, -.25f), Q(ob, -.25f), Q(ob, 0), Q(oa, 0), new Vector3(0, 1, (a + b) / 2 / ArchHalf), 1 / Scale);
            mb.AddQuadFacing(trim, P(a, Arch(a), -.25f), P(b, Arch(b), -.25f), P(b, Arch(b), 0), P(a, Arch(a), 0), new Vector3(0, -1, -(a + b) / 2 / ArchHalf), 1 / Scale);
        }
        foreach (int s in new[] { -1, 1 })   // straight part of the ring
            mb.AddBox(trim, new Vector3(X(-.12f), 1.5f, RoadZ + s * (ArchHalf + .45f)), new Vector3(.26f, 3.6f, .9f), 1 / Scale);

        // lining, gets darker inwards (u of the gradient = depth)
        const int N = 20; float L = TunnelEnd - PortalX;
        for (int i = 0; i <= N + 1; i++)
        {
            float Ang(int k) => Mathf.PI * (k - 1) / (N - 0f);
            Vector2 C(int k) => k <= 0 ? new Vector2(-ArchHalf, -.3f) : k > N + 1 ? new Vector2(ArchHalf, -.3f) : new Vector2(-ArchHalf * Mathf.Cos(Ang(k)), 3.2f + 7f * Mathf.Sin(Ang(k)));
            Vector2 p = C(i), q = C(i + 1);
            Vector3 mid = new Vector3(0, 4f - (p.y + q.y) / 2, -(p.x + q.x) / 2);
            mb.AddQuadUV(dark, new Vector3(X(0), p.y, RoadZ + p.x), new Vector3(X(0), q.y, RoadZ + q.x), new Vector3(X(L), q.y, RoadZ + q.x), new Vector3(X(L), p.y, RoadZ + p.x),
                new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(1, .5f), mid);
        }
        float ry = RoadY(side * 100f, LaneSouth);
        mb.AddQuadUV(dark, new Vector3(X(0), ry, RoadZ - ArchHalf), new Vector3(X(0), ry, RoadZ + ArchHalf), new Vector3(X(L), ry, RoadZ + ArchHalf), new Vector3(X(L), ry, RoadZ - ArchHalf),
            new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(1, .5f), Vector3.up);
        foreach (float d in new[] { CurtainX - PortalX, L })
            foreach (int f in new[] { -1, 1 })
                mb.AddQuadFacing(black, new Vector3(X(d), -.4f, RoadZ - 10), new Vector3(X(d), -.4f, RoadZ + 10), new Vector3(X(d), 10.4f, RoadZ + 10), new Vector3(X(d), 10.4f, RoadZ - 10), new Vector3(f, 0, 0), 1);
        for (float d = 5; d < 21; d += 5)
            foreach (int s in new[] { -1, 1 })
            {
                float dz = s * 7.6f;
                mb.AddBox(lamp, new Vector3(X(d), Arch(dz) - .35f, RoadZ + dz), new Vector3(1.8f, .14f, .4f), 1);
            }
        var r = mb.ToObject(_map, side > 0 ? "Tunnel oost" : "Tunnel west", true);
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Material GradientMat()
    {
        const string path = Gen + "TunnelVerloop.png";
        if (!File.Exists(path))
        {
            var t = new Texture2D(128, 4, TextureFormat.RGB24, false);
            for (int x = 0; x < 128; x++)
            {
                float d = x / 127f * (TunnelEnd - PortalX);
                float v = 0.40f * Mathf.Pow(Mathf.Clamp01(1 - d / 20f), 1.6f);
                for (int y = 0; y < 4; y++) t.SetPixel(x, y, new Color(v, v * .97f, v * .92f));
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = false; ti.npotScale = TextureImporterNPOTScale.None; ti.SaveAndReimport();
        }
        return Mat("TunnelDonker", Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>(path), 0, null, true);
    }

    // ------------------------------------------------------------------ school yard: path, practice spot, hedges, barriers
    static void BuildYard()
    {
        var paving = SchoolMat("Paving");
        var mb = new MB();
        mb.AddBox(paving, new Vector3(0, -.25f, (-42f + RoadN) / 2), new Vector3(6.3f, .5f, -42f - RoadN), 1 / Scale);
        mb.AddBox(paving, new Vector3(8.95f, -.25f, -26.5f), new Vector3(11.6f, .5f, 13f), 1 / Scale);          // practice spot beside the path
        mb.AddBox(paving, new Vector3(13f, -.25f, RoadS - 2f), new Vector3(15f, .496f, 4f), 1 / Scale);          // behind the bus stop
        mb.ToObject(_map, "Bestrating", true).shadowCastingMode = ShadowCastingMode.Off;

        var hedge = Mat("Haag", new Color(.50f, .68f, .42f), Tex("Grass"), 0f, new Vector2(.5f, .5f));
        var h = new MB();
        void Hedge(Vector3 a, Vector3 b, float height, float baseY)
        {
            h.AddHedge(hedge, a, b, height, 1.5f, baseY);
            Wall(a, b, 6f, 1.3f);
        }
        const float hx = 32.6f, hz = -43.6f;
        Hedge(new Vector3(-hx, 0, .5f), new Vector3(-hx, 0, hz), 3f, -.5f);
        Hedge(new Vector3(hx, 0, .5f), new Vector3(hx, 0, hz), 3f, -.5f);
        Hedge(new Vector3(-hx, 0, hz), new Vector3(-5.0f, 0, hz), 2.0f, -.5f);
        Wall(new Vector3(4.4f, 0, hz), new Vector3(9f, 0, hz), 6f, 1.3f);       // the crossing sign stands here
        Hedge(new Vector3(8.9f, 0, hz), new Vector3(hx, 0, hz), 2.0f, -.5f);
        Hedge(new Vector3(-104, 0, -69f), new Vector3(104, 0, -69f), 2.2f, -.1f);
        h.ToObject(_map, "Hagen", false).shadowCastingMode = ShadowCastingMode.Off;

        // street closed for walkers: barriers on both pavements, and an invisible wall across the road
        var stripes = Mat("RoodWit", Color.white, StripeTex(), .2f);
        var steel = SchoolMat("Aluminium");
        var b = new MB();
        foreach (int s in new[] { -1, 1 })
        {
            foreach (float zc in new[] { RoadN - 1.8f, RoadS + 1.8f })
            {
                foreach (float yy in new[] { 1.0f, 1.9f }) b.AddBox(stripes, new Vector3(s * BlockX, yy, zc), new Vector3(.12f, .5f, 3.4f), 1 / 1.2f);
                foreach (float dz in new[] { -1.4f, 1.4f }) { b.AddBox(steel, new Vector3(s * BlockX, 1.1f, zc + dz), new Vector3(.1f, 2.2f, .1f), 1); b.AddBox(steel, new Vector3(s * BlockX, .06f, zc + dz), new Vector3(1.3f, .12f, .14f), 1); }
            }
            Wall(new Vector3(s * BlockX, 0, -42f), new Vector3(s * BlockX, 0, -70f), 6f, .4f);
        }
        b.ToObject(_map, "Afzetting", false);
    }

    static Texture2D StripeTex()
    {
        const string path = Gen + "RoodWit.png";
        if (!File.Exists(path))
        {
            var t = new Texture2D(64, 64, TextureFormat.RGB24, false);
            for (int x = 0; x < 64; x++) for (int y = 0; y < 64; y++) t.SetPixel(x, y, (x + y) / 32 % 2 == 0 ? new Color(.8f, .08f, .08f) : Color.white);
            File.WriteAllBytes(path, t.EncodeToPNG()); AssetDatabase.ImportAsset(path);
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Invisible wall between two points.</summary>
    static void Wall(Vector3 a, Vector3 b, float height, float thick)
    {
        var w = Child(_map.Find("Grenzen") ? _map.Find("Grenzen") : Child(_map, "Grenzen"), "Grens");
        w.position = (a + b) / 2 + Vector3.up * (height / 2 - .5f);
        w.rotation = Quaternion.LookRotation(b - a);
        w.gameObject.AddComponent<BoxCollider>().size = new Vector3(thick, height, (b - a).magnitude + thick);
        w.gameObject.isStatic = true;
    }

    // ------------------------------------------------------------------ bus stop
    static void BuildBusStop()
    {
        var root = Child(_map, "Bushalte");
        var frame = SchoolMat("FrameDark"); var glass = SchoolMat("Glass");
        var blue = Mat("HalteBlauw", new Color(.03f, .22f, .62f), null, .3f); var white = Mat("WegWit", new Color(.93f, .93f, .9f), null, .1f);
        var yellow = Mat("HalteGeel", new Color(.98f, .78f, .1f), null, .3f);
        const float x0 = 6.8f, x1 = 13.6f, zb = -66.7f, zf = -64.0f, top = 5.3f;
        var mb = new MB();
        foreach (float x in new[] { x0, (x0 + x1) / 2, x1 }) mb.AddBox(frame, new Vector3(x, top / 2, zb), new Vector3(.16f, top, .16f), 1);
        foreach (float x in new[] { x0, x1 }) mb.AddBox(frame, new Vector3(x, top / 2, zf), new Vector3(.16f, top, .16f), 1);
        mb.AddBox(frame, new Vector3((x0 + x1) / 2, top + .1f, (zb + zf) / 2 + .2f), new Vector3(x1 - x0 + .8f, .22f, zf - zb + 1.2f), 1);
        mb.AddBox(yellow, new Vector3((x0 + x1) / 2, top + .1f, zf + .83f), new Vector3(x1 - x0 + .8f, .23f, .05f), 1);
        mb.AddBox(frame, new Vector3((x0 + x1) / 2, .5f, zb), new Vector3(x1 - x0, .1f, .1f), 1);
        // sign pole
        const float px = 14.9f, pz = -60.35f;
        mb.AddBox(frame, new Vector3(px, 3f, pz), new Vector3(.14f, 6f, .14f), 1);
        mb.AddBox(blue, new Vector3(px, 5.6f, pz), new Vector3(.2f, 1.5f, 1.5f), 1);
        mb.AddBox(yellow, new Vector3(px, 4.55f, pz), new Vector3(.2f, .5f, 1.5f), 1);
        mb.AddBox(white, new Vector3(px, 2.9f, pz + .02f), new Vector3(.2f, 1.2f, .9f), 1);
        mb.ToObject(root, "Abri", false);
        var g = new MB();
        g.AddBox(glass, new Vector3((x0 + x1) / 2, 2.8f, zb), new Vector3(x1 - x0 - .1f, 4.4f, .05f), 1);
        foreach (float x in new[] { x0, x1 }) g.AddBox(glass, new Vector3(x, 2.8f, (zb + zf) / 2), new Vector3(.05f, 4.4f, zf - zb - .1f), 1);
        g.ToObject(root, "Abri glas", false).shadowCastingMode = ShadowCastingMode.Off;
        Box(root, new Vector3((x0 + x1) / 2, 2.7f, zb), new Vector3(x1 - x0, 5.4f, .2f));
        Box(root, new Vector3(x0, 2.7f, (zb + zf) / 2), new Vector3(.2f, 5.4f, zf - zb));
        Box(root, new Vector3(x1, 2.7f, (zb + zf) / 2), new Vector3(.2f, 5.4f, zf - zb));
        Box(root, new Vector3(px, 3f, pz), new Vector3(.2f, 6f, .2f));
        foreach (int s in new[] { -1, 1 })
        {
            Text(root, "BUS", new Vector3(px + s * .115f, 5.6f, pz), new Vector3(s, 0, 0), new Vector2(1.4f, .8f), Color.white, 6.5f, true);
            Text(root, "112  Park", new Vector3(px + s * .115f, 4.55f, pz), new Vector3(s, 0, 0), new Vector2(1.4f, .45f), new Color(.08f, .08f, .1f), 2.9f, true);
        }
        Text(root, "Yonder school", new Vector3((x0 + x1) / 2, top - .35f, zb + .08f), Vector3.forward, new Vector2(6, .6f), Color.white, 4.2f, true);

        var bench = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GA + "City park/Bench/Bench.prefab"));
        bench.transform.SetParent(root, false); bench.transform.SetPositionAndRotation(new Vector3((x0 + x1) / 2, 0, zb + 1.05f), Quaternion.Euler(0, -90, 0));
        MakeStatic(bench);
        var bin = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GA + "City park/Garbage_can/Garbage_can_low.prefab"));
        bin.transform.SetParent(root, false); bin.transform.position = new Vector3(15.2f, 0, -64.6f); bin.transform.localScale *= 1.2f;
        MakeStatic(bin);
        Box(root, new Vector3(15.2f, .9f, -64.6f), new Vector3(1.1f, 1.8f, 1.1f));
    }

    // ------------------------------------------------------------------ Dutch terraced houses across the street
    static void BuildHouses()
    {
        var bricks = new[] { Mat("Baksteen1", new Color(.86f, .62f, .52f), Tex("brick_texture3326"), .05f, new Vector2(.5f, .5f)), Mat("Baksteen2", new Color(.72f, .62f, .56f), Tex("brick_texture3326"), .05f, new Vector2(.5f, .5f)) };
        var roofs = new[] { Mat("Dak1", new Color(.60f, .28f, .20f), null, .1f), Mat("Dak2", new Color(.25f, .26f, .29f), null, .1f) };
        var white = Mat("KozijnWit", new Color(.92f, .92f, .9f), null, .2f);
        var glass = Mat("RuitDonker", new Color(.16f, .21f, .26f), null, .85f);
        var doorMats = new[] { Mat("Deur1", new Color(.10f, .28f, .20f), null, .3f), Mat("Deur2", new Color(.12f, .20f, .38f), null, .3f), Mat("Deur3", new Color(.50f, .10f, .10f), null, .3f) };
        var paving = SchoolMat("Paving");
        const float w = 12.4f, d = 18f, eave = 12.2f, ridge = 18.5f, zf = -92f;
        var mb = new MB();
        int id = 0;
        foreach (var block in new[] { (-101f, 4), (-43f, 3), (3f, 4), (61f, 3) })
        {
            int style = (id / 3) % 2;
            var brick = bricks[style]; var roof = roofs[style];
            float bx0 = block.Item1, bx1 = bx0 + w * block.Item2;
            float zm = zf - d / 2, u = 1 / Scale;
            mb.AddQuadFacing(brick, new Vector3(bx0, -.2f, zf), new Vector3(bx1, -.2f, zf), new Vector3(bx1, eave, zf), new Vector3(bx0, eave, zf), Vector3.forward, u);
            foreach (float x in new[] { bx0, bx1 })
            {
                Vector3 f = x == bx0 ? Vector3.left : Vector3.right;
                mb.AddQuadFacing(brick, new Vector3(x, -.2f, zf), new Vector3(x, -.2f, zf - d), new Vector3(x, eave, zf - d), new Vector3(x, eave, zf), f, u);
                mb.AddTriFacing(brick, new Vector3(x, eave, zf), new Vector3(x, eave, zf - d), new Vector3(x, ridge, zm), f, u);
            }
            const float o = .7f; float drop = o * (ridge - eave) / (d / 2);
            mb.AddQuadFacing(roof, new Vector3(bx0 - .3f, eave - drop, zf + o), new Vector3(bx1 + .3f, eave - drop, zf + o), new Vector3(bx1 + .3f, ridge, zm), new Vector3(bx0 - .3f, ridge, zm), new Vector3(0, 1, 1), u);
            mb.AddQuadFacing(roof, new Vector3(bx0 - .3f, eave - drop, zf - d - o), new Vector3(bx1 + .3f, eave - drop, zf - d - o), new Vector3(bx1 + .3f, ridge, zm), new Vector3(bx0 - .3f, ridge, zm), new Vector3(0, 1, -1), u);
            mb.AddBox(white, new Vector3((bx0 + bx1) / 2, eave - drop - .15f, zf + o), new Vector3(bx1 - bx0 + .6f, .4f, .3f), 1);
            for (int i = 0; i < block.Item2; i++, id++)
            {
                float x = bx0 + w * i;
                bool mirror = i % 2 == 1;
                float X(float f) => x + (mirror ? w - f : f);
                void Window(float cx, float cy, float ww, float hh, int panes)
                {
                    mb.AddBox(white, new Vector3(X(cx), cy, zf + .06f), new Vector3(ww + .4f, hh + .4f, .2f), 1);
                    for (int k = 0; k < panes; k++) { float pw = ww / panes; mb.AddBox(glass, new Vector3(X(cx - ww / 2 + pw * (k + .5f)), cy, zf + .12f), new Vector3(pw - .18f, hh, .12f), 1); }
                }
                Window(7.8f, 3.6f, 5.4f, 3.6f, 3);
                Window(3.0f, 9.2f, 2.6f, 2.8f, 2);
                Window(8.6f, 9.2f, 3.8f, 2.8f, 2);
                mb.AddBox(white, new Vector3(X(2.2f), 2.5f, zf + .06f), new Vector3(2.6f, 5.2f, .2f), 1);
                mb.AddBox(doorMats[id % 3], new Vector3(X(2.2f), 2.3f, zf + .12f), new Vector3(2.0f, 4.5f, .14f), 1);
                mb.AddBox(paving, new Vector3(X(2.2f), -.1f, (zf - 70f) / 2), new Vector3(2.6f, .24f, -70f - zf), 1 / Scale);
                mb.AddBox(brick, new Vector3(x + w, ridge + .4f, zm), new Vector3(1.6f, 2.6f, 1.4f), 1 / Scale);
            }
        }
        mb.ToObject(_map, "Huizen", false).shadowCastingMode = ShadowCastingMode.Off;

        // two parked cars on the front gardens' drives
        var car = AssetDatabase.LoadAssetAtPath<GameObject>(GA + "High Matters/Free American Sedans/Prefabs/Car_stylized.prefab");
        int n = 0;
        foreach (var p in new[] { new Vector3(-24f, .12f, -79f), new Vector3(40f, .12f, -80f) })
        {
            var c = (GameObject)PrefabUtility.InstantiatePrefab(car);
            c.name = "Geparkeerde auto " + ++n; c.transform.SetParent(_map, false); c.transform.SetPositionAndRotation(p, Quaternion.Euler(0, n == 1 ? 0 : 180, 0)); c.transform.localScale *= 1.9f;
            foreach (var comp in c.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(comp);
            MakeStatic(c);
            foreach (var r in c.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }
        var drive = new MB();
        drive.AddBox(paving, new Vector3(-24f, 0, -80f), new Vector3(6f, .24f, 21f), 1 / Scale);
        drive.AddBox(paving, new Vector3(40f, 0, -80f), new Vector3(6f, .24f, 21f), 1 / Scale);
        drive.ToObject(_map, "Opritten", false).shadowCastingMode = ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ trees, lamps, fence
    static void BuildGreenery()
    {
        var rnd = new System.Random(112);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        var trees = new MB();
        var kinds = new[] { "SM_Tree_03", "SM_Tree_01", "SM_Tree_02" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(GA + "Playground Low Poly/Prefabs/" + n + ".prefab")).ToArray();
        void Tree(float x, float z, int kind, float s)
        {
            var p = kinds[kind];
            float y = Height(x, z, Mathf.Abs(x) > PortalX) - .15f;
            if (y < -.5f) y = -.5f;
            trees.AddPrefab(p, Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0, R(0, 360), 0), Vector3.one * s));
        }
        for (float x = -100; x <= 104; x += 17f) Tree(x + R(-1.5f, 1.5f), -73.5f + R(-1f, 1f), 0, R(1.7f, 2.2f));             // street trees behind the hedge
        for (float x = -106; x <= 108; x += 11f) Tree(x + R(-3, 3), R(-124, -114), rnd.Next(3), R(2.6f, 3.6f));                   // behind the houses
        for (float x = -108; x <= 108; x += 13f) Tree(x + R(-3, 3), R(99, 116), rnd.Next(3), R(2.6f, 3.6f));                       // behind the school
        foreach (int s in new[] { -1, 1 })
        {
            for (float z = -38; z < 100; z += 14f) Tree(s * R(100, 109), z + R(-3, 3), rnd.Next(3), R(2.3f, 3.2f));
            for (int i = 0; i < 9; i++) Tree(s * R(122, 160), R(-120, 60), 1 + rnd.Next(2), R(2.4f, 3.6f));
            Tree(s * 41f, -30f, 0, 2.3f); Tree(s * 58f, -33f, 0, 2.5f); Tree(s * 77f, -31f, 0, 2.2f);
        }
        trees.ToObject(_map, "Bomen", false).shadowCastingMode = ShadowCastingMode.Off;

        var lamps = new MB();
        var lamp = AssetDatabase.LoadAssetAtPath<GameObject>(GA + "Playground Low Poly/Prefabs/SM_Lamp_01.prefab");
        for (float x = -98; x <= 98; x += 28f)
            foreach (float z in new[] { RoadN - .7f, RoadS + .5f })
            {
                float lx = x + (z == RoadS + .5f ? 14 : 0);
                if (z < RoadZ && lx > -2 && lx < 26) continue;      // keep the crossing and the bus stop free
                lamps.AddPrefab(lamp, Matrix4x4.TRS(new Vector3(lx, 0, z), Quaternion.identity, Vector3.one * 2.2f));
                if (Mathf.Abs(lx) < BlockX) Box(_map.Find("Grenzen"), new Vector3(lx, 3f, z), new Vector3(.4f, 6f, .4f));
            }
        lamps.ToObject(_map, "Lantaarns", false).shadowCastingMode = ShadowCastingMode.Off;

        // park fence as a gate beside the school path
        var fence = new MB();
        var post = AssetDatabase.LoadAssetAtPath<GameObject>(GA + "City park/Fence/Fence_p2_low.prefab");
        foreach (int s in new[] { -1, 1 })
        {
            fence.AddPrefab(post, Matrix4x4.TRS(new Vector3(s * 3.95f, -1.15f, -43.6f), Quaternion.identity, Vector3.one * .72f));
            Box(_map.Find("Grenzen"), new Vector3(s * 3.95f, 1.2f, -43.6f), new Vector3(1.1f, 3.4f, 1.1f));
        }
        fence.ToObject(_map, "Poort", false);
    }

    // ------------------------------------------------------------------ gesture poster
    static void ImportPictures()
    {
        Directory.CreateDirectory(PicRes);
        bool copied = false;
        foreach (var src in Directory.GetFiles(Base + "Pictures", "*.png"))
        {
            string dst = PicRes + Path.GetFileName(src);
            if (!File.Exists(dst) || File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(dst)) { File.Copy(src, dst, true); copied = true; }
        }
        if (copied) AssetDatabase.Refresh();
        foreach (var file in Directory.GetFiles(PicRes, "*.png"))
        {
            var ti = AssetImporter.GetAtPath(file.Replace('\\', '/')) as TextureImporter;
            if (ti == null) continue;
            var a = ti.GetPlatformTextureSettings("Android");
            if (ti.textureType == TextureImporterType.Sprite && ti.maxTextureSize == 512 && ti.mipmapEnabled && a.overridden) continue;
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.spritePixelsPerUnit = 512;
            ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.maxTextureSize = 512; ti.wrapMode = TextureWrapMode.Clamp; ti.npotScale = TextureImporterNPOTScale.None;
            ti.anisoLevel = 4;
            a.overridden = true; a.maxTextureSize = 512; a.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(a);
            ti.SaveAndReimport();
        }
    }

    static void BuildPoster()
    {
        var root = Child(_map, "Poster handgebaren");
        root.SetPositionAndRotation(new Vector3(-10.17f, 3.85f, 9.6f), Quaternion.LookRotation(Vector3.right));
        const float W = 10.2f, H = 4.9f;
        var mb = new MB { Local = root };
        mb.AddBox(SchoolMat("FrameDark"), Vector3.zero, new Vector3(W + .2f, H + .2f, .06f), 1);
        mb.AddBox(Mat("PosterDonker", new Color(.06f, .12f, .18f), null, 0, null, true), new Vector3(0, 0, .03f), new Vector3(W, H, .04f), 1);
        var card = Mat("PosterVak", new Color(.80f, .87f, .90f), null, 0, null, true);
        var cells = new (string pic, string name, string act)[]
        {
            ("ThumbsUp", "Duim omhoog", "Lopen"), ("OpenHand", "Open hand", "Stoppen"),
            ("Point", "Wijzen", "Teleporteren"), ("PeaceLeft", "V-teken links", "Teleporteren aan/uit"),
            ("PeaceRight", "V-teken rechts", "Klembord"), ("StopSign", "Stopteken", "Omstanders achteruit"),
            ("ThumbsDown", "Duim omlaag", "Knielen / opstaan"),
        };
        Vector3 At(float right, float up, float fwd) => root.TransformPoint(new Vector3(-right, up, fwd));   // right as seen by the reader
        Text(root, "Handgebaren", At(0, H / 2 - .32f, .07f), root.forward, new Vector2(W, .6f), Color.white, 4.4f, true);
        for (int i = 0; i < cells.Length; i++)
        {
            int row = i < 4 ? 0 : 1, col = i < 4 ? i : i - 4, n = row == 0 ? 4 : 3;
            float cx = (col - (n - 1) / 2f) * 2.5f, cy = row == 0 ? .78f : -1.38f;
            mb.AddBox(card, new Vector3(-cx, cy + .30f, .05f), new Vector3(1.9f, 1.36f, .03f), 1);
            var q = Child(root, "Plaatje " + cells[i].pic);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(PicRes + cells[i].pic + ".png");
            q.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = q.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = PictureMat(cells[i].pic, tex); r.shadowCastingMode = ShadowCastingMode.Off;
            q.SetPositionAndRotation(At(cx, cy + .30f, .075f), Quaternion.LookRotation(-root.forward)); q.localScale = Vector3.one * 1.28f;
            MakeStatic(q.gameObject);
            Text(root, cells[i].name, At(cx, cy - .53f, .07f), root.forward, new Vector2(2.45f, .32f), Color.white, 2.5f, true);
            Text(root, cells[i].act, At(cx, cy - .82f, .07f), root.forward, new Vector2(2.45f, .3f), new Color(.45f, .88f, .95f), 2.15f, false);
        }
        mb.ToObject(root, "Bord", false).shadowCastingMode = ShadowCastingMode.Off;
    }

    static Material PictureMat(string name, Texture2D tex)
    {
        var m = Mat("Gebaar_" + name, Color.white, tex, 0, null, true);
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0); m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ markers
    static void Marker(string name, Vector3 pos, Vector3 faceTo)
    {
        var t = Child(_markers, name);
        t.position = pos;
        var f = faceTo - pos; f.y = 0;
        t.rotation = Quaternion.LookRotation(f.normalized);
    }

    static void Sign(string name, Vector3 pos, Vector3 reader)
    {
        Marker(name, pos, reader);
        var t = _markers.Find(name);
        var mb = new MB { Local = t };
        var steel = SchoolMat("FrameDark");
        // posts and a back plate; the board itself (2.6 x 3.4, centre 3.2 m) is drawn by TutorialSign in front of it
        foreach (int s in new[] { -1, 1 })
        {
            mb.AddBox(steel, new Vector3(s * 1.36f, 2.5f, -.08f), new Vector3(.12f, 5.0f, .12f), 1);
            mb.AddBox(steel, new Vector3(s * 1.36f, .05f, -.08f), new Vector3(.16f, .1f, 1.1f), 1);
        }
        mb.AddBox(steel, new Vector3(0, 3.2f, -.1f), new Vector3(2.7f, 3.5f, .06f), 1);
        var fr = mb.ToObject(t, "Frame", false, "Bordframe");
        fr.shadowCastingMode = ShadowCastingMode.Off;
        var c = t.Find("Frame").gameObject.AddComponent<BoxCollider>(); c.center = new Vector3(0, 2.5f, -.08f); c.size = new Vector3(2.9f, 5f, .2f);
        var type = System.Type.GetType("TutorialSign, Assembly-CSharp");
        if (type != null) t.gameObject.AddComponent(type);
    }

    static void BuildMarkers()
    {
        Vector3 V(float x, float z, float y = 0) => new Vector3(x, y, z);
        // hall
        var hall1 = V(-6.3f, 3.0f); var hall2 = V(8.6f, 6.6f); var clip = V(3.9f, 1.7f);
        Marker("PlayerStart", V(-2.8f, 16.2f), hall1);
        Marker("Walk1", V(-4.0f, 9.0f), hall1);
        Marker("Walk2", V(4.6f, 4.6f), hall2);
        Marker("Teleport1", V(6.4f, 11.0f), hall2);
        Marker("ClipSpot", V(0f, 4.6f), clip);
        Sign("Sign_Hall1", hall1, V(-3.5f, 12.5f));
        Sign("Sign_Hall2", hall2, V(1.5f, 6.8f));
        Sign("Sign_Clip", clip, V(0f, 5.2f));
        // plaza
        var crowd = V(0, -6.0f);
        Marker("CrowdSpot", crowd, V(0, -12));
        Marker("CrowdNpc1", V(-2.1f, -11.0f), crowd); Marker("CrowdNpc2", V(0f, -11.6f), crowd); Marker("CrowdNpc3", V(2.1f, -11.0f), crowd);
        Sign("Sign_Crowd", V(-6.2f, -11.4f), crowd);
        // practice spot
        Marker("VictimSpot", V(9.2f, -26.0f), V(9.2f, 0));
        Marker("BystanderSpot", V(11.2f, -26.0f), V(9.2f, -26.0f));
        Marker("KneelMove", V(6.2f, -29.6f), V(9.2f, -26.0f));
        Sign("Sign_Victim", V(9.2f, -32.2f), V(8.4f, -24f));
        // street
        Marker("KerbNorth", V(0, -45.9f), V(0, -60));
        Marker("KerbSouth", V(0, -61.6f), V(0, -70));
        Sign("Sign_Kerb", V(6.1f, -44.4f), V(0f, -43.2f));    // beside the kerb, so it does not hide the traffic
        Marker("BusStopWait", V(17.6f, -61.6f), V(17.6f, -50));
        Sign("Sign_Bus", V(24.6f, -62.4f), V(12f, -60.2f));
        float ry = RoadY(20, LaneSouth), rn = RoadY(20, LaneNorth);
        Marker("BusStart", V(-145.5f, LaneSouth, ry), V(0, LaneSouth, ry));
        Marker("BusStop", V(20f - BusDoorAhead, LaneSouth, ry), V(100, LaneSouth, ry));
        Marker("BusEnd", V(145f, LaneSouth, ry), V(300, LaneSouth, ry));
        // CarEast drives to the east (+X, south lane), CarWest to the west (-X, north lane)
        Marker("CarEastStart", V(-142f, LaneSouth, ry), V(0, LaneSouth, ry));
        Marker("CarEastEnd", V(142f, LaneSouth, ry), V(300, LaneSouth, ry));
        Marker("CarHoldEast", V(-6.8f, LaneSouth, ry), V(0, LaneSouth, ry));
        Marker("CarWestStart", V(142f, LaneNorth, rn), V(0, LaneNorth, rn));
        Marker("CarWestEnd", V(-142f, LaneNorth, rn), V(-300, LaneNorth, rn));
        Marker("CarHoldWest", V(6.8f, LaneNorth, rn), V(0, LaneNorth, rn));
    }

    // ------------------------------------------------------------------ helpers
    static Transform Child(Transform parent, string name) { var g = new GameObject(name); g.transform.SetParent(parent, false); return g.transform; }

    static void Box(Transform parent, Vector3 center, Vector3 size)
    { var t = Child(parent, "Botsing"); t.position = center; t.gameObject.AddComponent<BoxCollider>().size = size; t.gameObject.isStatic = true; }

    public static void MakeStatic(GameObject g)
    {
        foreach (var t in g.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
    }

    /// <summary>3D text whose front looks along `facing`.</summary>
    static void Text(Transform parent, string s, Vector3 pos, Vector3 facing, Vector2 size, Color color, float fontSize, bool bold)
    {
        var t = Child(parent, "Tekst " + s.Replace('/', '-'));
        var tmp = t.gameObject.AddComponent<TextMeshPro>();
        t = tmp.transform;   // TMP replaces the Transform by a RectTransform
        t.SetPositionAndRotation(pos, Quaternion.LookRotation(-facing));
        tmp.rectTransform.sizeDelta = size;
        tmp.text = s; tmp.color = color; tmp.alignment = TextAlignmentOptions.Center; tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        tmp.enableAutoSizing = true; tmp.fontSizeMin = .5f; tmp.fontSizeMax = fontSize; tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.ForceMeshUpdate();
        t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static Texture2D Tex(string name) =>
        new[] { ".png", ".jpeg" }.Select(e => AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/SchoolVR/Textures/" + name + e)).First(t => t != null);
    static Material SchoolMat(string name) => AssetDatabase.LoadAssetAtPath<Material>(SchoolMats + name + ".mat");

    public static Material Mat(string name, Color color, Texture tex, float smooth, Vector2? tiling = null, bool unlit = false)
    {
        string path = Gen + "Materials/" + name + ".mat";
        var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : smooth > .4f ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Simple Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { Directory.CreateDirectory(Gen + "Materials"); m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetColor("_BaseColor", color);
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_SpecColor") && !unlit) m.SetColor("_SpecColor", new Color(.1f, .1f, .1f, smooth));
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Saves a mesh, keeping the asset's identity when it already exists.</summary>
    public static Mesh SaveMesh(Mesh mesh, string name)
    {
        string path = Gen + name + ".asset";
        mesh.name = name;
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
        // refill it by hand: CopySerialized leaves the old shape on the graphics card until the next restart
        old.Clear();
        old.indexFormat = mesh.indexFormat;
        old.SetVertices(mesh.vertices); old.SetNormals(mesh.normals); old.SetUVs(0, mesh.uv);
        if (mesh.tangents.Length > 0) old.SetTangents(mesh.tangents);
        old.subMeshCount = mesh.subMeshCount;
        for (int i = 0; i < mesh.subMeshCount; i++) old.SetTriangles(mesh.GetTriangles(i), i);
        old.RecalculateBounds(); old.name = name; EditorUtility.SetDirty(old);
        Object.DestroyImmediate(mesh);
        return old;
    }

    /// <summary>Collects geometry per material and turns it into one object with one generated mesh.</summary>
    public class MB
    {
        public Transform Local;    // when set, positions are local to this object
        class Part { public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> u = new List<Vector2>(); public readonly List<int> t = new List<int>(); }
        readonly Dictionary<Material, Part> _parts = new Dictionary<Material, Part>();
        Part P(Material m) { if (m == null) throw new System.Exception("material missing"); if (!_parts.TryGetValue(m, out var p)) _parts[m] = p = new Part(); return p; }

        public void AddPrefab(GameObject prefab, Matrix4x4 m)
        {
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
                AddMesh(mf.sharedMesh, mf.GetComponent<MeshRenderer>().sharedMaterials, m * prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix);
        }

        public void AddMesh(Mesh mesh, Material[] mats, Matrix4x4 m)
        {
            var v = mesh.vertices; var n = mesh.normals; var u = mesh.uv;
            var nm = m.inverse.transpose; bool flip = m.determinant < 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var p = P(mats[Mathf.Min(s, mats.Length - 1)]);
                var map = new Dictionary<int, int>();
                var idx = mesh.GetTriangles(s);
                for (int i = 0; i < idx.Length; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = idx[i + (flip ? 2 - k : k)];
                        if (!map.TryGetValue(a, out int b))
                        { b = p.v.Count; map[a] = b; p.v.Add(m.MultiplyPoint3x4(v[a])); p.n.Add(nm.MultiplyVector(n[a]).normalized); p.u.Add(u.Length > 0 ? u[a] : Vector2.zero); }
                        p.t.Add(b);
                    }
            }
        }

        static Vector2 Planar(Vector3 p, Vector3 n, float s)
        {
            n = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            return (n.y > n.x && n.y > n.z ? new Vector2(p.x, p.z) : n.x > n.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y)) * s;
        }

        void Poly(Material m, Vector3[] c, Vector2[] uv, Vector3 facing)
        {
            var p = P(m); var n = Vector3.Cross(c[1] - c[0], c[2] - c[0]);
            if (n.sqrMagnitude < 1e-10f && c.Length > 3) n = Vector3.Cross(c[2] - c[0], c[3] - c[0]);
            if (n.sqrMagnitude < 1e-10f) return;
            bool flip = Vector3.Dot(n, facing) < 0; if (flip) n = -n; n.Normalize();
            int b = p.v.Count;
            for (int i = 0; i < c.Length; i++) { p.v.Add(c[i]); p.n.Add(n); p.u.Add(uv[i]); }
            for (int i = 1; i + 1 < c.Length; i++) { p.t.Add(b); p.t.Add(b + (flip ? i + 1 : i)); p.t.Add(b + (flip ? i : i + 1)); }
        }
        public void AddQuadUV(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 facing) => Poly(m, new[] { a, b, c, d }, new[] { ua, ub, uc, ud }, facing);
        public void AddQuadFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, float uv)
        { var n = Vector3.Cross(b - a, d - a); Poly(m, new[] { a, b, c, d }, new[] { Planar(a, n, uv), Planar(b, n, uv), Planar(c, n, uv), Planar(d, n, uv) }, facing); }
        public void AddTriFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 facing, float uv)
        { var n = Vector3.Cross(b - a, c - a); Poly(m, new[] { a, b, c }, new[] { Planar(a, n, uv), Planar(b, n, uv), Planar(c, n, uv) }, facing); }
        public void AddFlat(Material m, Rect r, float y) =>
            AddQuadFacing(m, new Vector3(r.xMin, y, r.yMin), new Vector3(r.xMax, y, r.yMin), new Vector3(r.xMax, y, r.yMax), new Vector3(r.xMin, y, r.yMax), Vector3.up, 1);

        public void AddBox(Material m, Vector3 c, Vector3 size, float uv)
        {
            var h = size / 2;
            for (int ax = 0; ax < 3; ax++)
                for (int s = -1; s <= 1; s += 2)
                {
                    int i = (ax + 1) % 3, j = (ax + 2) % 3;
                    Vector3 C(int a, int b) { var p = c; p[ax] += s * h[ax]; p[i] += a * h[i]; p[j] += b * h[j]; return p; }
                    var f = Vector3.zero; f[ax] = s;
                    AddQuadFacing(m, C(-1, -1), C(1, -1), C(1, 1), C(-1, 1), f, uv);
                }
        }

        public void AddHedge(Material m, Vector3 a, Vector3 b, float height, float width, float baseY)
        {
            var dir = (b - a).normalized; var side = Vector3.Cross(Vector3.up, dir);
            a -= dir * width / 2; b += dir * width / 2;
            int n = Mathf.CeilToInt((b - a).magnitude / 2.2f);
            Vector3 J(Vector3 p) => p + new Vector3(Mathf.PerlinNoise(p.x * 1.3f + p.y, p.z * 1.3f) - .5f, (Mathf.PerlinNoise(p.z * 1.1f + 9, p.x * 1.1f + p.y) - .5f) * .8f, Mathf.PerlinNoise(p.z * 1.7f, p.x * 1.7f + 5) - .5f) * .35f;
            Vector3[] Ring(int i)
            {
                var c = Vector3.Lerp(a, b, i / (float)n); float w = width / 2;
                Vector3 At(float s, float y) => new Vector3(c.x, baseY + y * (height - baseY), c.z) + side * s;
                return new[] { At(-w, 0), J(At(-w * 1.02f, .55f)), J(At(-w * .8f, .97f)), J(At(w * .8f, .97f)), J(At(w * 1.02f, .55f)), At(w, 0) };
            }
            for (int i = 0; i < n; i++)
            {
                var p = Ring(i); var q = Ring(i + 1);
                for (int k = 0; k < 5; k++) AddQuadFacing(m, p[k], q[k], q[k + 1], p[k + 1], k < 2 ? -side : k == 2 ? Vector3.up : side, 1);
                if (i == 0) for (int k = 1; k < 5; k++) AddTriFacing(m, p[0], p[k], p[k + 1 > 5 ? 5 : k + 1], -dir, 1);
                if (i == n - 1) for (int k = 1; k < 5; k++) AddTriFacing(m, q[0], q[k], q[k + 1 > 5 ? 5 : k + 1], dir, 1);
            }
        }

        public void AddGrid(Material m, List<float> xs, List<float> zs, System.Func<float, float, float> h, System.Func<float, float, Vector2> uv)
        {
            var p = P(m); int b = p.v.Count, nz = zs.Count;
            foreach (float x in xs) foreach (float z in zs)
                {
                    p.v.Add(new Vector3(x, h(x, z), z)); p.u.Add(uv(x, z));
                    const float e = 1.5f;
                    float sx = Mathf.Clamp(x, xs[0] + e, xs[xs.Count - 1] - e);
                    var g = new Vector3(h(sx - e, z) - h(sx + e, z), 2 * e, h(x, z - e) - h(x, z + e));
                    // the flat part around the road has small steps: shade it as flat
                    p.n.Add(Mathf.Abs(h(x, z)) < 1f && Mathf.Abs(g.z) < 1.2f && Mathf.Abs(g.x) < 1.2f ? Vector3.up : g.normalized);
                }
            for (int i = 0; i + 1 < xs.Count; i++) for (int j = 0; j + 1 < nz; j++)
                { int a = b + i * nz + j; p.t.AddRange(new[] { a, a + 1, a + nz, a + nz, a + 1, a + nz + 1 }); }
        }

        public MeshRenderer ToObject(Transform parent, string name, bool collider, string assetName = null)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>();
            foreach (var p in _parts.Values) { v.AddRange(p.v); n.AddRange(p.n); u.AddRange(p.u); }
            var mesh = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u); mesh.subMeshCount = _parts.Count;
            int off = 0, s = 0;
            foreach (var p in _parts.Values) { mesh.SetTriangles(p.t, s++, true, off); off += p.v.Count; }
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            mesh = SaveMesh(mesh, (assetName ?? name).Replace(' ', '_'));
            var t = Child(parent, name);
            if (Local == null) t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = t.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterials = _parts.Keys.ToArray();
            if (collider) t.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
            MakeStatic(t.gameObject);
            return r;
        }
    }
}
