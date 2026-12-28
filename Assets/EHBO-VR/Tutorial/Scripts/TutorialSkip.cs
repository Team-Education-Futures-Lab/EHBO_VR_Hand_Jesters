using System;
using TMPro;
using UnityEngine;

/// <summary>
/// Board beside the start of the training area: hold your hand on it and the tutorial is skipped.
/// The hand has to stay there for a moment, so nobody skips it by accident.
/// </summary>
public class TutorialSkip : MonoBehaviour
{
    const float HoldTime = 1.5f;
    const float Width = 0.95f, Height = 1.25f;
    static readonly Color Orange = new Color(1f, 0.55f, 0.1f);

    /// <summary>The spot for the hand, in the world.</summary>
    public Vector3 Button => transform.TransformPoint(new Vector3(0f, 0.18f, 0f));
    public float Progress => Mathf.Clamp01(_held / HoldTime);

    Action _skip;
    float _held;
    Transform _bar;
    bool _done;

    /// <param name="front">Way the player looks at the start.</param>
    public static TutorialSkip Create(Transform parent, Vector3 feet, Vector3 front, float eyeHeight, Action skip)
    {
        front = Vector3.ProjectOnPlane(front, Vector3.up).normalized;
        Vector3 left = Vector3.Cross(front, Vector3.up);
        var board = new GameObject("Tutorial overslaan").AddComponent<TutorialSkip>();
        board.transform.SetParent(parent, false);
        // Left in front, within reach of an arm (0.6 m in real life); also right for someone who sits on a chair.
        Vector3 p = feet + left * 1.05f + front * 0.75f + Vector3.up * Mathf.Clamp(eyeHeight - 0.85f, 1.2f, 2.7f);
        Vector3 toPlayer = Vector3.ProjectOnPlane(feet - p, Vector3.up).normalized;
        board.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-toPlayer) * Quaternion.Euler(18f, 0f, 0f)); // text faces -Z
        board._skip = skip;
        board.Build(feet.y);
        return board;
    }

    void Build(float floor)
    {
        var flat = Resources.Load<Material>("TeleportMarker");
        var picture = Resources.Load<Material>("Tutorial/SignPicture");
        Part(PrimitiveType.Cube, flat, new Vector3(Width + 0.05f, Height + 0.05f, 0.03f), new Vector3(0f, 0f, 0.03f), Orange, null);
        Part(PrimitiveType.Cube, flat, new Vector3(Width, Height, 0.03f), new Vector3(0f, 0f, 0.02f), HudStyle.PanelColor, null);
        Part(PrimitiveType.Quad, flat, new Vector3(0.72f, 0.72f, 1f), new Vector3(0f, 0.2f, -0.004f), Orange, null);
        Part(PrimitiveType.Quad, picture != null ? picture : flat, new Vector3(0.66f, 0.66f, 1f), new Vector3(0f, 0.2f, -0.01f), Color.white, Resources.Load<Texture2D>("Tutorial/Pictures/OpenHand"));
        _bar = Part(PrimitiveType.Quad, flat, new Vector3(0.001f, 0.05f, 1f), new Vector3(0f, -0.575f, -0.01f), new Color(0.2f, 0.9f, 0.3f), null);
        Text("Tutorial overslaan", -0.27f, 0.14f, 0.85f, HudStyle.AccentColor, FontStyles.Bold);
        Text("Houd je hand op het plaatje. Je gaat dan meteen naar het park.", -0.44f, 0.17f, 0.6f, HudStyle.TextColor, FontStyles.Normal);

        // Pole to the floor.
        var pole = Part(PrimitiveType.Cube, flat, Vector3.one, Vector3.zero, new Color(0.12f, 0.13f, 0.15f), null);
        pole.rotation = Quaternion.identity;
        float top = transform.position.y - 0.4f;
        pole.position = new Vector3(transform.position.x, (top + floor) * 0.5f, transform.position.z) + Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * 0.13f;
        pole.localScale = new Vector3(0.08f, top - floor, 0.08f);
    }

    Transform Part(PrimitiveType type, Material material, Vector3 size, Vector3 position, Color color, Texture texture)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = size;
        go.transform.localPosition = position;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        if (texture != null) block.SetTexture("_BaseMap", texture);
        r.SetPropertyBlock(block);
        return go.transform;
    }

    void Text(string text, float y, float height, float size, Color color, FontStyles style)
    {
        var go = new GameObject(text);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, y, -0.012f);
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = new Vector2(Width - 0.08f, height);
        t.enableAutoSizing = true;
        t.fontSizeMin = size * 0.4f;
        t.fontSizeMax = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.fontStyle = style;
        t.text = text;
        t.fontMaterial.renderQueue = 4000;
    }

    void Update()
    {
        if (_done) return;
        bool touching = Touches(true) || Touches(false);
        _held = touching ? _held + Time.deltaTime : Mathf.Max(0f, _held - Time.deltaTime * 2f);
        float w = 0.8f * Progress;
        _bar.localScale = new Vector3(Mathf.Max(0.001f, w), 0.05f, 1f);
        _bar.localPosition = new Vector3(-0.4f + w * 0.5f, -0.575f, -0.01f);
        if (_held < HoldTime) return;
        _done = true;
        GameSounds.PlayGesture();
        _skip?.Invoke();
    }

    bool Touches(bool left)
    {
        if (!HandGestureControls.TryGetPalm(left, out Vector3 palm)) return false;
        Vector3 p = transform.InverseTransformPoint(palm) - new Vector3(0f, 0.18f, 0f);
        return Mathf.Abs(p.x) < 0.42f && Mathf.Abs(p.y) < 0.42f && p.z > -0.32f && p.z < 0.3f;
    }
}
