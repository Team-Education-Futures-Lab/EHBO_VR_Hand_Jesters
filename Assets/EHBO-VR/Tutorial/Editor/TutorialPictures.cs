using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Pictures for the steps that have no hand icon, made of the real objects in the wired scene.</summary>
public static partial class TutorialWiring
{
    const int PictureSize = 768, PictureLayer = 31;
    static readonly Color Backdrop = new Color(0.36f, 0.55f, 0.66f);
    static readonly Color ArrowColor = new Color(1f, 0.78f, 0.1f);

    /// <summary>
    /// Needs the wired Tutorial scene to be open. Objects are moved for the pictures: the scene is opened
    /// again afterwards, without saving.
    /// </summary>
    [MenuItem("Tools/EHBO Tutorial/Render step pictures")]
    public static void RenderStepPictures()
    {
        Scene scene = SceneManager.GetActiveScene();
        var kit = GameObject.Find(KitName) ?? throw new Exception("[TutorialWiring] Eerst Wire() uitvoeren.");
        if (scene.isDirty && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string path = scene.path;
        Directory.CreateDirectory(Res + "Pictures");
        try { Pictures(kit.transform); }
        finally { EditorSceneManager.OpenScene(path); }
        AssetDatabase.Refresh();
        foreach (var file in Directory.GetFiles(Res + "Pictures", "*.png")) ImportPicture(file.Replace('\\', '/'));
        Debug.Log("[TutorialWiring] Plaatjes gemaakt.");
    }

    static Transform Deep(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

    static void Pictures(Transform kit)
    {
        var manager = Object.FindFirstObjectByType<TutorialManager>();
        var victim = manager.Victim;
        var bystander = manager.Bystander;
        TutorialManager.LayVictim(victim, Marker("VictimSpot"), Marker("BystanderSpot"));
        Vector3 hips = victim.GetBoneTransform(HumanBodyBones.Hips).position, head = victim.GetBoneTransform(HumanBodyBones.Head).position;
        Vector3 chest = Vector3.Lerp(hips, head, 0.6f), toHead = Vector3.ProjectOnPlane(head - hips, Vector3.up).normalized;
        Vector3 toPlayer = Vector3.ProjectOnPlane(TutorialManager.KneelSpot(victim, Marker("BystanderSpot")) - chest, Vector3.up).normalized;

        // Seen over the shoulder of the player, a bit from the feet, so face and hands are both visible.
        void Care(string name, string hands, Vector3 target, float distance)
        {
            var show = Deep(victim.transform, hands).gameObject;
            show.SetActive(true);
            for (Transform t = show.transform; t != victim.transform; t = t.parent) t.gameObject.SetActive(true);
            Shoot(name, target, (toPlayer * 0.75f + Vector3.up * 1.0f - toHead * 0.45f).normalized * distance, 34f, true, null, victim.gameObject);
            show.SetActive(false);
        }
        Care("Shake", "GhostHands_Schudden", chest + toHead * 0.25f, 4.3f);
        Care("Airway", "GhostHands_Luchtweg", head, 4.0f);
        Care("Compress", "GhostHands_Hartcompressie", chest + toHead * 0.15f, 4.3f);
        Care("Breaths", "GhostHands_Beademing", head, 4.0f);

        var aed = manager.Aed;
        aed.gameObject.SetActive(true);
        Bounds box = BoundsOf(aed.gameObject);
        Shoot("AedOpen", box.center, (toPlayer + Vector3.up * 1.1f).normalized * Mathf.Max(box.size.magnitude * 2.0f, 1.5f), 34f, true, "OpenHand", aed.gameObject);

        var so = new SerializedObject(aed);
        foreach (var field in new[] { "elektrodeLinksOpBorst", "elektrodeRechtsOpBorst" })
        {
            var pad = so.FindProperty(field).objectReferenceValue as GameObject;
            if (pad != null) { pad.SetActive(true); foreach (var r in pad.GetComponentsInChildren<Renderer>(true)) r.enabled = true; }
        }
        var off = so.FindProperty("objectenDieUitMoeten");
        for (int i = 0; i < off.arraySize; i++) if (off.GetArrayElementAtIndex(i).objectReferenceValue is GameObject cloth) cloth.SetActive(false);
        if (so.FindProperty("bloteBorstMesh").objectReferenceValue is GameObject bare) bare.SetActive(true);
        Shoot("AedPads", chest, (toPlayer * 0.55f + Vector3.up * 1.1f - toHead * 0.2f).normalized * 4.2f, 34f, true, null, victim.gameObject);

        // Bystander with a hand on his shoulder, standing in his normal pose.
        Pose(bystander.GetComponent<Animator>());
        Vector3 shoulder = bystander.ShoulderPosition, front = bystander.transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, front);
        Shoot("Bystander", shoulder - Vector3.up * 0.25f, (front + right * 0.25f + Vector3.up * 0.1f).normalized * 4.6f, 34f, true, "OpenHand@", bystander.gameObject);

        // Crossing: somebody at the kerb, with an arrow to each side.
        var walker = manager.Crowd[0].gameObject;
        Vector3 kerb = Marker("KerbNorth").position, across = (Marker("KerbSouth").position - kerb).normalized;
        Pose(walker.GetComponent<Animator>());
        walker.transform.SetPositionAndRotation(kerb, Quaternion.LookRotation(across));
        Shoot("LookBoth", kerb + Vector3.up * 2.6f + across * 2f, -across * 8.5f + Vector3.up * 2.6f, 48f, false, "<>", walker);

        var bus = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Res + "SchoolBus.prefab"));
        bus.transform.SetPositionAndRotation(Marker("BusStop").position, Marker("BusStop").rotation);
        Shoot("Bus", bus.transform.position + Vector3.up * 2.4f, (bus.transform.forward * 0.8f + bus.transform.right * 0.75f + Vector3.up * 0.18f).normalized * 27f, 34f, true, null, bus);
    }

    static void Pose(Animator animator)
    {
        if (animator == null) return;
        Vector3 p = animator.transform.position;
        Quaternion q = animator.transform.rotation;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Rebind();
        for (int i = 0; i < 10; i++) animator.Update(0.1f);
        animator.transform.SetPositionAndRotation(p, q);
    }

    static Bounds BoundsOf(GameObject go)
    {
        Bounds b = default;
        bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
        }
        return b;
    }

    static void Shoot(string name, Vector3 target, Vector3 offset, float fov, bool alone, string overlay, params GameObject[] subjects)
    {
        var layers = new Dictionary<GameObject, int>();
        if (alone)
            foreach (var s in subjects)
                foreach (var t in s.GetComponentsInChildren<Transform>(true)) { layers[t.gameObject] = t.gameObject.layer; t.gameObject.layer = PictureLayer; }

        var go = new GameObject("PictureCamera");
        var camera = go.AddComponent<Camera>();
        camera.transform.position = target + offset;
        camera.transform.LookAt(target);
        camera.fieldOfView = fov;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 300f;
        if (alone)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Backdrop;
            camera.cullingMask = 1 << PictureLayer;
        }
        // "OpenHand@": hand picture with the fingers on the shoulder
        Vector3 onto = camera.WorldToViewportPoint(overlay == "OpenHand@" ? subjects[0].GetComponent<Animator>().GetBoneTransform(HumanBodyBones.LeftUpperArm).position : target);
        var rt = new RenderTexture(PictureSize, PictureSize, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        camera.targetTexture = rt;
        camera.Render();
        camera.Render(); // skinned meshes are up to date in the second one
        RenderTexture.active = rt;
        var picture = new Texture2D(PictureSize, PictureSize, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, PictureSize, PictureSize), 0, 0);
        RenderTexture.active = null;
        if (overlay == "<>") { Arrow(picture, 150, 600, -1); Arrow(picture, 618, 600, 1); }
        else if (overlay != null)
        {
            bool atTarget = overlay.Contains("@");
            if (atTarget) Icon(picture, overlay.TrimEnd('@'), 0.42f, onto.x - 0.21f, onto.y - 0.30f);
            else Icon(picture, overlay, 0.40f, 0.58f, 0.02f);
        }
        picture.Apply();
        File.WriteAllBytes(Res + "Pictures/" + name + ".png", picture.EncodeToPNG());
        camera.targetTexture = null;
        rt.Release();
        Object.DestroyImmediate(picture);
        Object.DestroyImmediate(go);
        foreach (var l in layers) l.Key.layer = l.Value;
    }

    /// <summary>Fat arrow to the left (-1) or right (1) with a dark edge.</summary>
    static void Arrow(Texture2D t, int cx, int cy, int dir)
    {
        bool Inside(float x, float y, float grow)
        {
            x *= dir;
            y = Mathf.Abs(y);
            if (x > -100 - grow && x < 10 && y < 26 + grow) return true;
            return x > 0 - grow && x < 100 + grow * 1.6f && y < (100 + grow * 1.6f - x) * 0.72f;
        }
        for (int y = -100; y <= 100; y++)
            for (int x = -130; x <= 130; x++)
            {
                if (Inside(x, y, 0)) t.SetPixel(cx + x, cy + y, ArrowColor);
                else if (Inside(x, y, 9)) t.SetPixel(cx + x, cy + y, new Color(0.08f, 0.13f, 0.18f));
            }
    }

    /// <summary>Puts a hand picture over the photo.</summary>
    static void Icon(Texture2D t, string icon, float size, float left, float bottom)
    {
        var hand = new Texture2D(2, 2);
        hand.LoadImage(File.ReadAllBytes(Root + "Pictures/" + icon + ".png"));
        int n = Mathf.RoundToInt(size * PictureSize), x0 = Mathf.RoundToInt(left * PictureSize), y0 = Mathf.RoundToInt(bottom * PictureSize);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int px = x0 + x, py = y0 + y;
                if (px >= PictureSize || py >= PictureSize) continue;
                Color c = hand.GetPixelBilinear((x + 0.5f) / n, (y + 0.5f) / n);
                t.SetPixel(px, py, Color.Lerp(t.GetPixel(px, py), new Color(c.r, c.g, c.b, 1f), c.a));
            }
        Object.DestroyImmediate(hand);
    }
}
