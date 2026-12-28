using Oculus.Interaction.Locomotion;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerCollisionCar : MonoBehaviour
{
    private bool gotHit = false;
    public TextMeshProUGUI hitText;

    public FirstPersonLocomotor locomotor;

    // Voeg hier je crash-geluid toe in de Inspector
    public AudioSource crashSound;

    // Melding die in VR recht voor je ogen zweeft (een Screen Space canvas is in de bril niet goed zichtbaar).
    private TextMeshPro vrHitMessage;
    private Transform head;

    private void Start()
    {
        if (hitText != null) hitText.enabled = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Car") && !gotHit)
        {
            Debug.Log("Je bent aangereden door een auto: " + other.gameObject.name);
            gotHit = true;
            if (hitText != null) hitText.enabled = true;
            ShowVrHitMessage();

            // Crash-geluid afspelen
            if (crashSound != null)
                crashSound.Play();

            if (locomotor != null) locomotor.enabled = false;

            Animator carAnimator = other.GetComponent<Animator>();
            if (carAnimator != null)
            {
                carAnimator.enabled = false;
            }

            StartCoroutine(RestartGameAfterDelay(4f));
        }
    }

    private void ShowVrHitMessage()
    {
        head = Camera.main != null ? Camera.main.transform : null;
        if (head == null) return;

        var go = new GameObject("VR Hit Message");
        vrHitMessage = go.AddComponent<TextMeshPro>();
        vrHitMessage.text = hitText != null && !string.IsNullOrEmpty(hitText.text)
            ? hitText.text
            : "Helaas, je bent aangereden.\nLet eerst op je eigen veiligheid!";
        vrHitMessage.fontSize = 0.9f;
        vrHitMessage.alignment = TextAlignmentOptions.Center;
        vrHitMessage.rectTransform.sizeDelta = new Vector2(1.4f, 0.8f);
        vrHitMessage.color = new Color(1f, 0.25f, 0.25f);
        vrHitMessage.outlineWidth = 0.25f;
        vrHitMessage.outlineColor = Color.black;
        // Altijd boven alles tekenen, zodat de auto of een muur de tekst niet verbergt.
        vrHitMessage.isOverlay = true;
        PlaceInFrontOfHead();
    }

    private void LateUpdate()
    {
        if (vrHitMessage != null) PlaceInFrontOfHead();
    }

    private void PlaceInFrontOfHead()
    {
        if (head == null) return;
        Vector3 fwd = head.forward;
        vrHitMessage.transform.position = head.position + fwd * 1.0f;
        vrHitMessage.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
    }

    private IEnumerator RestartGameAfterDelay(float delay)
    {
        Debug.Log("Game wordt opnieuw gestart over " + delay + " seconden...");
        yield return new WaitForSecondsRealtime(delay);

        // Huidige scene herladen
        Scene currentScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(currentScene.name);
    }
}
