using System.Reflection;
using Oculus.Interaction.Locomotion;
using UnityEngine;

/// <summary>
/// The player's camera rig of the current scene: put the player somewhere, or hold him still
/// (bus ride) and hand control back afterwards without the locomotor being out of step.
/// </summary>
public class PlayerRig
{
    public readonly FirstPersonLocomotor Locomotor;
    public readonly Oculus.Interaction.Locomotion.CharacterController Character;
    public readonly Transform Origin;
    readonly Collider[] _bodies;

    static readonly int EventId = 0x5455544F;
    Transform _head;

    public Transform Head
    {
        get
        {
            if (_head == null && Camera.main != null) _head = Camera.main.transform;
            return _head;
        }
    }

    public bool Valid => Locomotor != null && Origin != null && Head != null;

    public static PlayerRig Find()
    {
        var locomotor = Object.FindFirstObjectByType<FirstPersonLocomotor>(FindObjectsInactive.Include);
        return locomotor != null ? new PlayerRig(locomotor) : null;
    }

    PlayerRig(FirstPersonLocomotor locomotor)
    {
        Locomotor = locomotor;
        Character = locomotor.GetComponentInChildren<Oculus.Interaction.Locomotion.CharacterController>(true);
        var field = typeof(FirstPersonLocomotor).GetField("_playerOrigin", BindingFlags.NonPublic | BindingFlags.Instance);
        Origin = field != null ? field.GetValue(locomotor) as Transform : null;

        var list = new System.Collections.Generic.List<Collider>();
        foreach (var c in locomotor.GetComponents<CapsuleCollider>()) list.Add(c);
        if (Origin != null) foreach (var c in Origin.GetComponents<Collider>()) list.Add(c);
        _bodies = list.ToArray();
    }

    /// <summary>Where the player stands (under the head).</summary>
    public Vector3 Ground
    {
        get
        {
            Vector3 p = Head.position;
            p.y = Character != null ? Character.Pose.position.y - Character.Height * 0.5f : Origin.position.y;
            return p;
        }
    }

    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    /// <summary>Stop walking, gestures and collisions; the rig may now be moved freely.</summary>
    public void Hold()
    {
        HandGestureControls.Suspended = true;
        Locomotor.Crouch(false);
        Locomotor.enabled = false;
        foreach (var c in _bodies) if (c != null) c.enabled = false;
    }

    /// <summary>Give control back. Call after Place().</summary>
    public void Release()
    {
        foreach (var c in _bodies) if (c != null) c.enabled = true;
        Locomotor.Velocity = Vector3.zero;
        // Held before its first frame (arrival in the park), this value of the locomotor is still empty and it would
        // turn the rig back to its place in the scene: the player then looks the wrong way.
        typeof(FirstPersonLocomotor).GetField("_accumulatedDeltaFrame", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(Locomotor, Pose.identity);
        Locomotor.enabled = true;
        HandGestureControls.Suspended = false;
    }

    /// <summary>Turn the rig around the head so that the player looks in this direction.</summary>
    public void FaceHead(Vector3 forward)
    {
        Vector3 look = Vector3.ProjectOnPlane(Head.forward, Vector3.up);
        if (look.sqrMagnitude < 0.01f) look = Vector3.ProjectOnPlane(Head.up, Vector3.up); // looking straight down
        float turn = Vector3.SignedAngle(look, Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.up);
        Origin.RotateAround(Head.position, Vector3.up, turn);
    }

    /// <summary>
    /// Put the player with his feet on this spot. Rig and locomotor capsule are moved together, so no
    /// difference between them is left that the locomotor would "correct" later. The Absolute event then
    /// lets the locomotor find the exact ground, the same way as a teleport does.
    /// </summary>
    public void Place(Vector3 feet, Vector3? forward = null)
    {
        if (forward.HasValue) FaceHead(forward.Value);
        Vector3 move = feet - Head.position;
        move.y = feet.y + Locomotor.HeightOffset + (Locomotor.IsCrouching ? Locomotor.CrouchHeightOffset : 0f) - Origin.position.y;
        Origin.position += move;
        if (Character != null)
        {
            Character.SetPosition(feet + Vector3.up * (Character.Height * 0.5f + Character.SkinWidth + 0.02f));
            Physics.SyncTransforms();
        }
        Locomotor.HandleLocomotionEvent(new LocomotionEvent(EventId, feet, LocomotionEvent.TranslationType.Absolute));
    }
}
