using UnityEngine;

/// <summary>Green circle on the floor with a bobbing arrow above it: "go here".</summary>
public class TutorialTarget : MonoBehaviour
{
    static readonly Color Green = new Color(0.15f, 0.9f, 0.3f);
    LineRenderer _ring, _inner, _arrow;
    float _radius = 1.4f;

    public bool Visible => gameObject.activeSelf;

    public static TutorialTarget Create(Transform parent)
    {
        var go = new GameObject("TutorialTarget");
        go.transform.SetParent(parent, false);
        var target = go.AddComponent<TutorialTarget>();
        target._ring = target.Line("Ring", 0.14f, 40, true);
        target._inner = target.Line("Inner", 0.05f, 40, true);
        target._arrow = target.Line("Arrow", 1f, 2, false);
        target._arrow.widthCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0.8f), new Keyframe(1f, 0.8f, 0.8f, 0f));
        go.SetActive(false);
        return target;
    }

    LineRenderer Line(string name, float width, int points, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = Resources.Load<Material>("TeleportMarker");
        line.widthMultiplier = width;
        line.positionCount = points;
        line.loop = loop;
        line.useWorldSpace = true;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", Green);
        line.SetPropertyBlock(block);
        return line;
    }

    public void Show(Vector3 floor, float radius = 1.4f)
    {
        // Marker height can differ a little from the real floor.
        if (Physics.Raycast(floor + Vector3.up * 1f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) floor.y = hit.point.y;
        transform.position = floor;
        _radius = radius;
        gameObject.SetActive(true);
        Circle(_ring, _radius);
        Update();
    }

    public void Hide() => gameObject.SetActive(false);

    void Circle(LineRenderer line, float radius)
    {
        for (int i = 0; i < line.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / line.positionCount;
            line.SetPosition(i, transform.position + new Vector3(Mathf.Cos(a) * radius, 0.05f, Mathf.Sin(a) * radius));
        }
    }

    void Update()
    {
        Circle(_inner, _radius * Mathf.Repeat(Time.time * 0.6f, 1f));
        // Close by, the ring is enough: the arrow would hang in front of the board.
        var head = Camera.main;
        _arrow.enabled = head == null || PlayerRig.FlatDistance(head.transform.position, transform.position) > 3.5f;
        Vector3 tip = transform.position + Vector3.up * (2.2f + 0.25f * Mathf.Sin(Time.time * 3f));
        _arrow.SetPosition(0, tip);
        _arrow.SetPosition(1, tip + Vector3.up * 0.9f);
    }
}
