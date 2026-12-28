using UnityEngine;
using UnityEngine.InputSystem;

public class ClipboardScaleController : MonoBehaviour
{
    [Header("Anchors")]
    public Transform normalAnchor;
    public Transform focusAnchor;

    [Header("Instellingen")]
    public float transitionSpeed = 15f; // Iets sneller voor minder 'lag'
    public InputActionProperty toggleAction;

    private bool isFocused = false;
    public bool IsFocused => isFocused;

    void OnEnable()
    {
        Application.onBeforeRender += SnapToTarget;
        if (toggleAction.action != null)
        {
            toggleAction.action.Enable();
        }
    }

    void Start()
    {
        // Extra veiligheid: Mocht het Input System bij OnEnable nog niet klaar zijn,
        // dan forceren we de knop hier bij de start nogmaals aan.
        if (toggleAction.action != null && !toggleAction.action.enabled)
        {
            toggleAction.action.Enable();
        }

        // Zorg dat het klembord direct naar zijn beginpositie schiet
        Transform target = isFocused ? focusAnchor : normalAnchor;
        if (target != null)
        {
            transform.position = target.position;
            transform.rotation = target.rotation;
            transform.localScale = target.localScale;
        }
    }

    // Na de overgang zit het klembord "vast" aan het anker. Zonder vertraging volgt het
    // dan je hoofd, zodat het niet meer hapert of achter je blik aan zwemt.
    private bool locked = false;

    void OnDisable()
    {
        Application.onBeforeRender -= SnapToTarget;
    }

    // Kan ook aangeroepen worden door een handgebaar (zie HandGestureControls).
    public void ToggleFocus()
    {
        isFocused = !isFocused;
        locked = false;
        Debug.Log("Switching Clipboard. Focused: " + isFocused);
    }

    void LateUpdate() // LateUpdate werkt beter voor objecten die de camera volgen
    {
        if (toggleAction.action != null && toggleAction.action.WasPressedThisFrame())
        {
            ToggleFocus();
        }

        Transform target = isFocused ? focusAnchor : normalAnchor;
        if (target == null) return;

        if (locked)
        {
            SnapToTarget();
            return;
        }

        float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, target.position, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, target.rotation, t);
        transform.localScale = Vector3.Lerp(transform.localScale, target.localScale, t);

        if (Vector3.Distance(transform.position, target.position) < 0.01f &&
            Quaternion.Angle(transform.rotation, target.rotation) < 1f)
        {
            locked = true;
            SnapToTarget();
        }
    }

    // Ook vlak voor het tekenen, na de laatste hoofdpositie van de bril.
    private void SnapToTarget()
    {
        if (!locked || this == null) return;
        Transform target = isFocused ? focusAnchor : normalAnchor;
        if (target == null) return;
        transform.SetPositionAndRotation(target.position, target.rotation);
        transform.localScale = target.localScale;
    }
}
