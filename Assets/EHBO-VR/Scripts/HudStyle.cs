using TMPro;
using UnityEngine;

/// <summary>
/// One clean, consistent look for all in-game messages (instructions, AED screen):
/// light text on a dark panel, no heavy outlines.
/// </summary>
public static class HudStyle
{
    public static readonly Color PanelColor = new Color(0.07f, 0.09f, 0.12f);
    public static readonly Color TextColor = new Color(0.95f, 0.96f, 0.98f);
    public static readonly Color AccentColor = new Color(1f, 0.82f, 0.25f);

    static Material _panelMaterial;

    public static Material PanelMaterial
    {
        get
        {
            if (_panelMaterial == null)
            {
                _panelMaterial = new Material(Resources.Load<Material>("TeleportMarker")) { renderQueue = 3990 };
                _panelMaterial.SetColor("_BaseColor", PanelColor);
            }
            return _panelMaterial;
        }
    }

    /// <summary>Creates a text with a dark panel behind it. Returns the text; the panel is its child.</summary>
    public static TextMeshPro CreateLabel(string name, Transform parent, float maxFontSize, Vector2 maxSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = maxFontSize * 0.4f;
        tmp.fontSizeMax = maxFontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.rectTransform.sizeDelta = maxSize;
        tmp.color = TextColor;
        tmp.fontStyle = FontStyles.Normal;
        tmp.outlineWidth = 0f;
        tmp.lineSpacing = -10f;
        // Text on top of its panel. Through TextMeshPro itself: it puts its own material back on the renderer,
        // so a change of renderer.material was lost and the panel was drawn over the text.
        tmp.fontMaterial.renderQueue = 4000;

        var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.Destroy(panel.GetComponent<Collider>());
        panel.name = "Panel";
        panel.transform.SetParent(go.transform, false);
        var r = panel.GetComponent<Renderer>();
        r.sharedMaterial = PanelMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return tmp;
    }

    /// <summary>Sizes the panel snugly around the current text.</summary>
    public static void FitPanel(TextMeshPro tmp, float padding)
    {
        var panel = tmp.transform.Find("Panel");
        if (panel == null) return;
        tmp.ForceMeshUpdate();
        Bounds b = tmp.textBounds;
        if (b.size.x <= 0f || string.IsNullOrEmpty(tmp.text)) { panel.gameObject.SetActive(false); return; }
        panel.gameObject.SetActive(true);
        panel.localPosition = new Vector3(b.center.x, b.center.y, 0.01f);
        panel.localScale = new Vector3(b.size.x + padding * 2f, b.size.y + padding * 2f, 1f);
    }
}
