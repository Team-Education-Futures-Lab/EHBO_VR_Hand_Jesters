using TMPro;
using UnityEngine;

/// <summary>
/// Instruction board of the training area: a big picture with a short text under it.
/// Hangs in the frame of the map; its +Z side points at the reader. The board is built in code and is only
/// visible (and only costs draw calls) while it shows a step.
/// </summary>
public class TutorialSign : MonoBehaviour
{
    const float Width = 2.6f, Height = 3.4f;
    const float CenterHeight = 3.2f;   // fits in the steel frame of the map
    const float PictureSize = 2.1f;

    static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly Color CardColor = new Color(0.93f, 0.95f, 0.98f);
    static readonly Color DoneColor = new Color(0.2f, 0.75f, 0.35f);

    GameObject _board;
    Renderer _picture, _frame;
    TextMeshPro _title, _text, _hint;
    MaterialPropertyBlock _block;

    /// <summary>The step that is on the board now, or null.</summary>
    public string Current { get; private set; }

    /// <summary>Show picture and text of a step (see TutorialSteps).</summary>
    public void Show(string stepKey)
    {
        var info = TutorialSteps.Get(stepKey);
        if (info == null) { Clear(); return; }
        if (_board == null) Build();
        _board.SetActive(true);
        if (Current == stepKey) return;
        Current = stepKey;

        var texture = Resources.Load<Texture2D>("Tutorial/Pictures/" + info.Picture);
        _picture.enabled = texture != null;
        if (texture != null)
        {
            _block.Clear();
            _block.SetTexture(BaseMap, texture);
            _block.SetColor(BaseColor, Color.white);
            _picture.SetPropertyBlock(_block);
        }
        _title.text = info.Title;
        _text.text = info.Text;
        SetHint("");
        SetDone(false);
    }

    public void Clear()
    {
        Current = null;
        if (_board != null) _board.SetActive(false);
    }

    /// <summary>Small extra line at the bottom.</summary>
    public void SetHint(string hint)
    {
        if (_hint != null && _hint.text != hint) _hint.text = hint;
    }

    /// <summary>Green border: this step went well.</summary>
    public void SetDone(bool done)
    {
        if (_frame == null) return;
        _block.Clear();
        _block.SetColor(BaseColor, done ? DoneColor : HudStyle.AccentColor);
        _frame.SetPropertyBlock(_block);
    }

    void Build()
    {
        _block = new MaterialPropertyBlock();
        _board = new GameObject("Board");
        _board.transform.SetParent(transform, false);
        // The same size in every scene, whatever the scale of the parent; turned so that quads and text face +Z.
        Vector3 s = transform.lossyScale;
        _board.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        _board.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        var flat = Resources.Load<Material>("TeleportMarker");
        var pictures = Resources.Load<Material>("Tutorial/SignPicture");
        _frame = Box("Frame", flat, new Vector3(Width + 0.12f, Height + 0.12f, 0.06f), new Vector3(0f, CenterHeight, 0.035f), HudStyle.AccentColor);
        Box("Panel", flat, new Vector3(Width, Height, 0.06f), new Vector3(0f, CenterHeight, 0.02f), HudStyle.PanelColor);

        float pictureY = CenterHeight + Height * 0.5f - 0.16f - PictureSize * 0.5f;
        Quad("Card", flat, pictureY, -0.02f, CardColor);
        _picture = Quad("Picture", pictures != null ? pictures : flat, pictureY, -0.03f, Color.white);

        float below = pictureY - PictureSize * 0.5f;
        _title = Text("Title", below - 0.24f, 0.36f, 2.6f, HudStyle.AccentColor, FontStyles.Bold);
        _text = Text("Text", below - 0.63f, 0.42f, 1.9f, HudStyle.TextColor, FontStyles.Normal);
        _hint = Text("Hint", below - 0.95f, 0.2f, 1.2f, new Color(0.75f, 0.8f, 0.86f), FontStyles.Italic);
    }

    Renderer Box(string name, Material material, Vector3 size, Vector3 position, Color color)
        => Part(PrimitiveType.Cube, name, material, size, position, color);

    Renderer Quad(string name, Material material, float y, float z, Color color)
        => Part(PrimitiveType.Quad, name, material, new Vector3(PictureSize, PictureSize, 1f), new Vector3(0f, y, z), color);

    Renderer Part(PrimitiveType type, string name, Material material, Vector3 size, Vector3 position, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        var collider = go.GetComponent<Collider>();
        if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider);
        go.name = name;
        go.transform.SetParent(_board.transform, false);
        go.transform.localScale = size;
        go.transform.localPosition = position;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        _block.Clear();
        _block.SetColor(BaseColor, color);
        r.SetPropertyBlock(_block);
        return r;
    }

    TextMeshPro Text(string name, float y, float height, float size, Color color, FontStyles style)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_board.transform, false);
        go.transform.localPosition = new Vector3(0f, y, -0.03f);
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = new Vector2(Width - 0.2f, height);
        t.enableAutoSizing = true;
        t.fontSizeMin = size * 0.5f;
        t.fontSizeMax = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.fontStyle = style;
        t.lineSpacing = -10f;
        return t;
    }
}
