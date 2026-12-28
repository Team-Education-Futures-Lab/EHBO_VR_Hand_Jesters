using UnityEngine;

// One automatic door leaf; added at runtime by SchoolDoors. The object pivot is the hinge.
public class SchoolDoor : MonoBehaviour
{
    public SchoolDoors owner;

    Quaternion closedRot;
    Vector3 localUp;
    Vector3 hinge, center, normal;
    float angle, targetSign;

    void Start()
    {
        closedRot = transform.localRotation;
        localUp = transform.parent != null ? transform.parent.InverseTransformDirection(Vector3.up) : Vector3.up;

        hinge = transform.position;   // pivot is on the hinge
        var r = GetComponent<Renderer>();
        center = r != null ? r.bounds.center : hinge;
        var along = Vector3.ProjectOnPlane(center - hinge, Vector3.up).normalized;
        normal = Vector3.Cross(Vector3.up, along);   // positive rotation swings the door toward +normal

        // A moving door shouldn't use a static, non-convex collider; make it kinematic-friendly.
        if (GetComponent<Rigidbody>() == null)
        {
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }
        foreach (var mc in GetComponents<MeshCollider>()) mc.convex = true;

        // Buitendeur = aan één kant van de deur zit geen dak van de school
        // (ook 6 m verder kijken: bij de hoofdingang zit een luifel boven de stoep)
        // De afstanden zijn voor de school op schaal 1; de tutorial zet de school groter neer.
        float schaal = Schaal;
        bool KantBinnen(float s) => OnderDak(center + normal * 1.2f * schaal * s) && OnderDak(center + normal * 6f * schaal * s);
        IsBuitendeur = !KantBinnen(1f) || !KantBinnen(-1f);
    }

    public bool IsBuitendeur { get; private set; }

    float Schaal => owner != null ? Mathf.Max(0.01f, owner.transform.lossyScale.x) : 1f;

    bool OnderDak(Vector3 p)
    {
        if (owner == null) return true;
        foreach (var h in Physics.RaycastAll(p, Vector3.up, 30f * Schaal, ~0, QueryTriggerInteraction.Ignore))
            if (h.transform.IsChildOf(owner.transform) && h.transform != transform) return true;
        return false;
    }

    void Update()
    {
        var p = owner != null ? owner.Player : null;
        bool open = false;
        if (p != null)
        {
            var flat = Vector3.ProjectOnPlane(p.position - center, Vector3.up);
            open = flat.magnitude < owner.openDistance && (owner.buitendeurenOp || !IsBuitendeur);
            // decide the swing direction only while (nearly) closed, so it never flips mid-swing
            if (open && Mathf.Abs(angle) < 1f)
                targetSign = Vector3.Dot(p.position - hinge, normal) > 0 ? -1f : 1f;
        }

        float target = open ? owner.openAngle * targetSign : 0f;
        angle = Mathf.MoveTowards(angle, target, owner.speed * Time.deltaTime);
        transform.localRotation = Quaternion.AngleAxis(angle, localUp) * closedRot;
    }
}
