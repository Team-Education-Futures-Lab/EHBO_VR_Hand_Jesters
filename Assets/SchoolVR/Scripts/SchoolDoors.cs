using UnityEngine;

// Put on the SchoolVR root. At startup every child named "Door_*" becomes an automatic door:
// it swings open (away from the player) when the player's head comes close, and closes again after.
public class SchoolDoors : MonoBehaviour
{
    [Tooltip("Player head/camera. Leave empty to use Camera.main (the VR center eye camera).")]
    public Transform player;
    [Tooltip("In wereldmeters: bij een grotere school ook groter zetten (1,8 x schaal).")]
    public float openDistance = 1.8f;
    public float openAngle = 95f;
    public float speed = 140f;   // degrees per second
    [Tooltip("Uit = deuren naar buiten blijven dicht (bv. tot de tutorial klaar is).")]
    public bool buitendeurenOp = true;

    void Awake()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Door_") && t.GetComponent<SchoolDoor>() == null)
                t.gameObject.AddComponent<SchoolDoor>().owner = this;
    }

    public Transform Player
    {
        get
        {
            if (player != null) return player;
            var cam = Camera.main;
            return cam != null ? cam.transform : null;
        }
    }
}
