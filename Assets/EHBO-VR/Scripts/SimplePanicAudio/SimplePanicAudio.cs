using UnityEngine;

/// <summary>
/// Schrikreactie van een omstander. Vlak nadat het slachtoffer valt een korte schrikkreet,
/// daarna roept ze om hulp. Het geluid komt van haar zelf (3D).
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class SimplePanicAudio : MonoBehaviour
{
    [Header("Audio Instellingen (leeg = standaardgeluid uit Resources/Sounds)")]
    [SerializeField] private AudioClip schrikClip;
    [SerializeField] private AudioClip hulpClip;
    [SerializeField] private float schrikNa = 0.8f;
    [SerializeField] private float hulpNa = 2.4f;
    [SerializeField] private string animatorParameter = "shocked";

    private AudioSource audioSource;
    private Animator animator;
    private NPCMovement movement;
    private float timer;
    private int stap;

    /// <summary>Tijd van de laatste kreet, voor de test.</summary>
    public static float LaatsteKreet { get; private set; } = -1f;

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        animator = GetComponent<Animator>();
        movement = GetComponent<NPCMovement>();
        if (schrikClip == null) schrikClip = Resources.Load<AudioClip>("Sounds/PaniekSchrik");
        if (hulpClip == null) hulpClip = Resources.Load<AudioClip>("Sounds/PaniekHulp");
        audioSource.spatialBlend = 1f;
        audioSource.dopplerLevel = 0f;
        audioSource.minDistance = 5f; // de wereld is ongeveer twee keer zo groot als in het echt
        audioSource.maxDistance = 80f;
    }

    void Update()
    {
        // Het moment dat het slachtoffer valt; zonder slachtoffer haar eigen paniek.
        Animator bron = movement != null && movement.Slachtoffer != null ? movement.Slachtoffer : animator;
        if (bron == null || !bron.GetBool(animatorParameter))
        {
            timer = 0f;
            stap = 0;
            return;
        }
        if (stap >= 2) return;

        timer += Time.deltaTime;
        if (stap == 0 && timer >= schrikNa) Speel(schrikClip);
        else if (stap == 1 && timer >= hulpNa) Speel(hulpClip);
    }

    private void Speel(AudioClip clip)
    {
        stap++;
        LaatsteKreet = Time.time;
        if (clip != null) audioSource.PlayOneShot(clip);
    }
}
