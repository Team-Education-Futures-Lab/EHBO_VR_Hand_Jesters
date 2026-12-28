using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Brings the working parts of New Park Scene (player, clipboard, victim, AED, bystanders, cars) into the open
/// Tutorial scene and connects them to the TutorialManager. Can be run again at any time: it replaces its own
/// objects. New Park Scene is only read, never saved.
/// </summary>
public static partial class TutorialWiring
{
    const string Root = "Assets/EHBO-VR/Tutorial/";
    const string ParkPath = "Assets/EHBO-VR/Scenes/New Park Scene.unity";
    const string Res = Root + "Resources/Tutorial/";
    const string KitName = "TutorialGameplay";
    static readonly string[] Ours = { KitName, "Camera Rig", "clipboard grabable", "TutorialEventSystem" };

    [MenuItem("Tools/EHBO Tutorial/Wire gameplay into the open Tutorial scene")]
    public static void Wire()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (GameObject.Find("TutorialMarkers") == null) throw new Exception("[TutorialWiring] TutorialMarkers ontbreekt in " + scene.name);
        MakeAssets();

        foreach (var go in scene.GetRootGameObjects())
        {
            if (Ours.Contains(go.name)) { Object.DestroyImmediate(go); continue; }
            if (go.name == "StartMenuDisplay") go.SetActive(false);
        }

        // The NavMesh is made first: only the map, no people in it.
        var kit = new GameObject(KitName);
        BakeNavMesh(kit.transform);

        Scene park = EditorSceneManager.OpenScene(ParkPath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try { Bring(park, scene, kit.transform); }
        finally { EditorSceneManager.CloseScene(park, true); }

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[TutorialWiring] Klaar.");
    }

    const string TutorialPath = "Assets/EHBO-VR/Scenes/Tutorial scene.unity";

    /// <summary>Batch: opens the Tutorial scene, wires it, renders the step pictures and saves it.</summary>
    public static void WireBatch()
    {
        int code = 0;
        try
        {
            Scene scene = EditorSceneManager.OpenScene(TutorialPath);
            Wire();
            EditorSceneManager.SaveScene(scene);
            RenderStepPictures(); // moves things around for the pictures, so not saved
        }
        catch (Exception e) { Debug.LogException(e); code = 1; }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    // ---------- Copy from the park ----------
    class Copier
    {
        readonly Dictionary<Object, Object> _map = new Dictionary<Object, Object>();
        readonly List<GameObject> _copies = new List<GameObject>();
        public Scene Park;

        public GameObject Find(string name)
        {
            foreach (var root in Park.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            throw new Exception("[TutorialWiring] Niet gevonden in het park: " + name);
        }

        public GameObject Copy(GameObject original, Transform parent, Action<GameObject> prepare = null)
        {
            Transform o = original.transform;
            var copy = Object.Instantiate(original);
            copy.name = original.name;
            if (copy.scene != SceneManager.GetActiveScene()) SceneManager.MoveGameObjectToScene(copy, SceneManager.GetActiveScene());
            copy.transform.SetPositionAndRotation(o.position, o.rotation);
            copy.transform.localScale = o.lossyScale;
            if (parent != null) copy.transform.SetParent(parent, true);
            Pair(o, copy.transform);
            prepare?.Invoke(copy);
            _copies.Add(copy);
            return copy;
        }

        void Pair(Transform a, Transform b)
        {
            _map[a.gameObject] = b.gameObject;
            var ca = a.GetComponents<Component>();
            var cb = b.GetComponents<Component>();
            for (int i = 0; i < ca.Length && i < cb.Length; i++) if (ca[i] != null && cb[i] != null) _map[ca[i]] = cb[i];
            for (int i = 0; i < a.childCount && i < b.childCount; i++) Pair(a.GetChild(i), b.GetChild(i));
        }

        public T Of<T>(T original) where T : Object
            => original != null && _map.TryGetValue(original, out var copy) ? copy as T : null;

        /// <summary>References between the copied objects now point at the copies; references to the rest of the park become empty.</summary>
        public void Reconnect()
        {
            int changed = 0, cleared = 0;
            foreach (var copy in _copies)
            {
                foreach (var c in copy.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform) continue;
                    var so = new SerializedObject(c);
                    var p = so.GetIterator();
                    bool dirty = false;
                    while (p.Next(true))
                    {
                        if (p.propertyType != SerializedPropertyType.ObjectReference) continue;
                        Object value = p.objectReferenceValue;
                        GameObject go = value is GameObject g ? g : value is Component k && k != null ? k.gameObject : null;
                        if (go == null || go.scene != Park) continue;
                        Object target = Of(value);
                        p.objectReferenceValue = target;
                        dirty = true;
                        if (target != null) changed++; else cleared++;
                    }
                    if (dirty) so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            Debug.Log($"[TutorialWiring] Verwijzingen verbonden: {changed}, naar de rest van het park leeggemaakt: {cleared}");
        }
    }

    static Transform Marker(string name)
        => GameObject.Find("TutorialMarkers").GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)
           ?? throw new Exception("[TutorialWiring] Marker ontbreekt: " + name);

    static void Bring(Scene park, Scene scene, Transform kit)
    {
        var copier = new Copier { Park = park };
        var checker = Object.FindObjectsByType<EHBOStappenChecker>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(c => c.gameObject.scene == park);

        GameObject rig = copier.Copy(copier.Find("Camera Rig"), null);
        GameObject clip = copier.Copy(copier.Find("clipboard grabable"), null);
        GameObject victim = copier.Copy(copier.Find("npc_csl_00_character_02m_02 (Victem)"), kit);
        GameObject aed = copier.Copy(copier.Find("AED Gebruik"), kit);
        GameObject bystander = copier.Copy(copier.Find("npc_csl_00_character_01m_01"), kit);
        var crowd = new[] { "Jelvin", "Jhon", "Joran" }.Select(n => copier.Copy(copier.Find(n), kit)).ToArray();
        copier.Reconnect();

        // Zones and white hands: the same ones that the step checker of the park uses.
        var so = new SerializedObject(checker);
        GameObject Part(string field) => copier.Of(so.FindProperty(field).objectReferenceValue as GameObject)
            ?? throw new Exception("[TutorialWiring] Leeg in EHBOStappenChecker: " + field);
        var zones = new[] { "HandenDetectieSchouders", "HandenDetectieKinlift", "HandenDetectieHart", "HandenDetectieBeademing" }.Select(Part).ToArray();
        var hands = new[] { "ghostHandsSchudden", "ghostHandsLuchtweg", "ghostHandsHartcompressie", "ghostHandsBeademing" }.Select(Part).ToArray();
        foreach (var g in zones.Concat(hands)) g.SetActive(false);
        Part("HandenDetectieHartRonde2").SetActive(false);
        Part("spelerTelefoon").SetActive(false);
        // Shorter show of the compressions than in the real scenario.
        SetFloat(hands[2].GetComponent<GhostHandAnimatie>(), "handmatigeAnimatieDuur", 5f);

        PrepareRig(rig);
        if (Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).All(e => e.gameObject.scene == park))
        {
            var events = copier.Copy(copier.Find("EventSystem"), null);
            events.name = "TutorialEventSystem";
        }

        // Victim: only an extra, lies on the practice spot.
        foreach (var t in new[] { typeof(VictimInteraction) }) foreach (var c in victim.GetComponents(t)) Object.DestroyImmediate(c);
        // Their outlines shine through walls and boards; the manager switches that of the bystander on when needed.
        foreach (var o in victim.GetComponentsInChildren<Outline>(true).Concat(bystander.GetComponentsInChildren<Outline>(true))) o.enabled = false;
        var animator = victim.GetComponent<Animator>();
        TutorialManager.LayVictim(animator, Marker("VictimSpot"), Marker("BystanderSpot"));
        TutorialManager.PlaceAed(aed.transform, animator, Marker("BystanderSpot"));
        aed.SetActive(false);

        // Bystander: stays where he is.
        Put(bystander.transform, Marker("BystanderSpot"), victim.transform.position);
        var movement = bystander.GetComponent<NPCMovement>();
        movement.enabled = false;

        for (int i = 0; i < crowd.Length; i++)
        {
            var marker = Marker("CrowdNpc" + (i + 1));
            crowd[i].transform.SetPositionAndRotation(marker.position, marker.rotation);
            // In the park you can walk through them; here they really block the path.
            var body = crowd[i].AddComponent<CapsuleCollider>();
            body.height = 1.75f;
            body.radius = 0.35f;
            body.center = new Vector3(0f, 0.9f, 0f);
            SetReference(crowd[i].GetComponent<CharacterSwarmer>(), "victim", null);
        }

        TutorialTraffic traffic = Cars(copier, kit);
        SignsAndDoors(scene);

        var manager = new GameObject("TutorialManager").AddComponent<TutorialManager>();
        manager.transform.SetParent(kit, false);
        manager.Connect(animator, zones.Select(z => z.GetComponent<scriptbasisdetectie>()).ToArray(), hands,
            aed.GetComponent<AEDInteraction>(), bystander.GetComponent<NPCInteraction>(),
            crowd.Select(c => c.GetComponent<CharacterSwarmer>()).ToArray(), clip.GetComponent<ClipboardScaleController>(), traffic);
        EditorUtility.SetDirty(manager);
    }

    static void PrepareRig(GameObject rig)
    {
        // Start screen, timer, end screens, texts and "hit by a car" belong to the park scenario.
        string[] parkOnly = { "StartschermManager", "Tijdsbalk", "Eindscherm Canvas", "Fail Canvas", "UitlegCanvas", "AchievementCanvas" };
        foreach (var t in rig.GetComponentsInChildren<Transform>(true).Where(t => t != null && parkOnly.Contains(t.name)).ToArray())
            if (t != null) Object.DestroyImmediate(t.gameObject);
        foreach (var c in rig.GetComponentsInChildren<PlayerCollisionCar>(true)) Object.DestroyImmediate(c);

        // The rig stands on PlayerStart in the same way as it stands on the ground (y 20) in the park.
        var player = rig.GetComponentInChildren<Oculus.Interaction.Locomotion.FirstPersonLocomotor>(true).transform;
        Transform start = Marker("PlayerStart");
        float height = player.position.y - 20f;
        rig.transform.rotation = Quaternion.Euler(0f, start.eulerAngles.y - player.eulerAngles.y, 0f) * rig.transform.rotation;
        rig.transform.position += new Vector3(start.position.x, start.position.y + height, start.position.z) - player.position;

        foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (camera.gameObject.scene == rig.scene && !camera.transform.IsChildOf(rig.transform))
            {
                Debug.Log("[TutorialWiring] Extra camera uitgezet: " + camera.name);
                camera.gameObject.SetActive(false);
            }
    }

    static void Put(Transform t, Transform marker, Vector3 lookAt)
    {
        Vector3 look = Vector3.ProjectOnPlane(lookAt - marker.position, Vector3.up);
        t.SetPositionAndRotation(marker.position, look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : marker.rotation);
    }

    static TutorialTraffic Cars(Copier copier, Transform kit)
    {
        var parent = new GameObject("TutorialCars");
        parent.transform.SetParent(kit, false);
        var list = new List<Transform>();
        foreach (var name in new[] { "Taxi", "Car", "Police", "Car (1)" })
        {
            var original = copier.Find("Vehicles").transform.Find(name).gameObject;
            var car = copier.Copy(original, parent.transform);
            foreach (var c in car.GetComponents<CarAudio>()) Object.DestroyImmediate(c);
            foreach (var c in car.GetComponents<Animator>()) Object.DestroyImmediate(c); // route of the park
            foreach (var c in car.GetComponents<Rigidbody>()) c.isKinematic = true;
            foreach (var c in car.GetComponents<BoxCollider>()) c.isTrigger = false;
            foreach (var t in car.GetComponentsInChildren<Transform>(true)) if (t.CompareTag("Car")) t.tag = "Untagged"; // "Car" restarts the game
            foreach (var s in car.GetComponents<AudioSource>()) { s.loop = true; s.playOnAwake = true; }
            list.Add(car.transform);
        }
        var traffic = parent.AddComponent<TutorialTraffic>();
        traffic.Setup(new[] { list[0], list[1] }, new[] { list[2], list[3] });
        return traffic;
    }

    static void SignsAndDoors(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Sign_") && t.IsChildOf(GameObject.Find("TutorialMarkers").transform) && t.GetComponent<TutorialSign>() == null)
                    t.gameObject.AddComponent<TutorialSign>();
                if (t.name.StartsWith("Door_")) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0); // doors must be able to move
            }
        if (Object.FindFirstObjectByType<SchoolDoors>() == null)
        {
            var door = GameObject.Find("Door_01");
            if (door != null)
            {
                var doors = door.transform.root.name.StartsWith("SchoolVR") ? door.transform.root.gameObject : door.transform.parent.gameObject;
                var s = doors.AddComponent<SchoolDoors>();
                s.openDistance = 3.8f;
                s.buitendeurenOp = false;
                Debug.Log("[TutorialWiring] SchoolDoors toegevoegd aan " + doors.name);
            }
        }
    }

    static void SetFloat(Object target, string field, float value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetReference(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------- NavMesh for the crowd ----------
    static void BakeNavMesh(Transform kit)
    {
        var go = new GameObject("TutorialNavMesh");
        go.transform.SetParent(kit, false);
        go.transform.position = Marker("CrowdSpot").position;
        var surface = go.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Volume;
        surface.center = new Vector3(0f, 1f, 0f);
        surface.size = new Vector3(36f, 6f, 30f);
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        Physics.SyncTransforms();
        surface.BuildNavMesh();
        if (surface.navMeshData == null) { Debug.LogWarning("[TutorialWiring] Geen NavMesh, de omstanders lopen zonder."); return; }
        string path = Root + "Generated/TutorialNavMesh.asset";
        Directory.CreateDirectory(Root + "Generated");
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(surface.navMeshData, path);
        EditorUtility.SetDirty(surface);
    }

    // ---------- Materials and pictures ----------
    public static void MakeAssets()
    {
        Directory.CreateDirectory(Res + "Pictures");
        Transparent(Res + "VrFade.mat", Color.black);
        Transparent(Res + "SignPicture.mat", Color.white);
        // The hand pictures are needed at runtime on the signs.
        foreach (var file in Directory.GetFiles(Root + "Pictures", "*.png"))
        {
            string target = Res + "Pictures/" + Path.GetFileName(file);
            if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(file))) File.Copy(file, target, true);
        }
        AssetDatabase.Refresh();
        foreach (var file in Directory.GetFiles(Res + "Pictures", "*.png")) ImportPicture(file.Replace('\\', '/'));
    }

    /// <summary>The same import settings as the hand pictures of the map builder.</summary>
    public static void ImportPicture(string path)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
        var android = ti.GetPlatformTextureSettings("Android");
        if (ti.textureType == TextureImporterType.Sprite && ti.maxTextureSize == 512 && ti.mipmapEnabled && android.overridden) return;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = 512;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true;
        ti.maxTextureSize = 512;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.anisoLevel = 4;
        android.overridden = true;
        android.maxTextureSize = 512;
        android.format = TextureImporterFormat.ASTC_6x6;
        ti.SetPlatformTextureSettings(android);
        ti.SaveAndReimport();
    }

    static void Transparent(string path, Color color)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3000;
        m.SetColor("_BaseColor", color);
        if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
    }
}
