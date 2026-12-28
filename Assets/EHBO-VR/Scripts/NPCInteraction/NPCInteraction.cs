using UnityEngine;
using System.Collections;

public class NPCInteraction : MonoBehaviour
{
    private Outline outline;
    private Animator animator;
    private bool hasBeenAddressed = false;
    private bool arrivalShown = false;

    [Header("Phone Settings")]
    [SerializeField] private GameObject phone; 

    private bool canShowOutline = false; 

    void Awake()
    {
        outline = GetComponent<Outline>();
        animator = GetComponent<Animator>();

        if (outline != null) 
        {
            outline.enabled = false;
        }

        if (phone != null)
        {
            phone.SetActive(false);
        }
    }

    public void EnableOutlineCapability()
    {
        canShowOutline = true;
    }

    public void ResetForPhoneCall()
    {
        hasBeenAddressed = false; 
        canShowOutline = true; 
        Debug.Log("NPC gereset: Speler kan nu de opdracht geven om 112 te bellen.");
    }

    public void TriggerArrivalText()
    {
        EnableOutlineCapability();

        if (arrivalShown) return;
        arrivalShown = true;

        if (EHBOStappenChecker.Instance != null)
        {
            EHBOStappenChecker.Instance.RegisterStep("Start Incident");
        }
    }

    // --- HOVER LOGICA ---
    public void OnHoverEnter()
    {
        if (outline != null && canShowOutline && !hasBeenAddressed)
        {
            outline.enabled = true;
        }
    }

    public void OnHoverExit()
    {
        if (outline != null)
        {
            outline.enabled = false;
        }
    }

    // --- SCHOUDER AANRAKEN met je echte hand (zie HandGestureControls) ---
    private float lastTouchTime = -10f;

    /// <summary>Iemand raakt de schouder van een NPC aan (gebruikt door de tutorial).</summary>
    public static event System.Action<NPCInteraction> ShoulderTouched;

    public void OnShoulderTouched()
    {
        if (Time.time - lastTouchTime < 2f) return; // niet tien keer per seconde
        lastTouchTime = Time.time;
        ShoulderTouched?.Invoke(this);
        AddressNPC();
    }

    // Plek van de schouder, voor de aanraak-check.
    public Vector3 ShoulderPosition
    {
        get
        {
            if (animator != null && animator.isHuman)
            {
                Transform s = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
                Transform l = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
                if (s != null && l != null) return (s.position + l.position) * 0.5f;
                Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
                if (chest != null) return chest.position;
            }
            return transform.position + Vector3.up * 1.45f * transform.lossyScale.y;
        }
    }

    public float ShoulderWidth
    {
        get
        {
            if (animator != null && animator.isHuman)
            {
                Transform s = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
                Transform l = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
                if (s != null && l != null) return Vector3.Distance(s.position, l.position);
            }
            return 0.4f * transform.lossyScale.x;
        }
    }

    // --- SELECT LOGICA ---
    public void AddressNPC()
    {
        if (hasBeenAddressed || !canShowOutline) return;

        if (EHBOStappenChecker.Instance != null)
        {
            string currentStep = EHBOStappenChecker.Instance.GetCurrentStep();

            // Als we net klaar zijn met Omstanders, is de volgende logische klik voor 112
            if (currentStep == "Bewustzijn Check") 
            {
                hasBeenAddressed = true;
                if (outline != null) outline.enabled = false;

                // We vertellen de checker direct: de 112 stap is nu gedaan!
                EHBOStappenChecker.Instance.RegisterStep("Het slachtoffer is bewusteloos. Laat de omstander 112 voor je bellen");
                StartCalling112();
            }
            else if (currentStep == "Start Incident" || string.IsNullOrEmpty(currentStep))
            {
                hasBeenAddressed = true;
                if (outline != null) outline.enabled = false;
                EHBOStappenChecker.Instance.RegisterStep("Tik de omstander aan zodat hij in de buurt blijft");
            }
        }
    }

    public void StartCalling112()
    {
        // Haal de animator en het bewegingsscript op
        Animator npcAnimator = GetComponent<Animator>();
        NPCMovement movementScript = GetComponent<NPCMovement>();

        // FORCEER DE ANIMATOR: Zet de snelheid op 0 zodat hij stopt met de Blend Tree,
        // en activeer de belfunctie.
        if (npcAnimator != null)
        {
            npcAnimator.SetFloat("Speed", 0f);
            npcAnimator.SetTrigger("startPhoneCall");
            Debug.Log("[INTERACTION] Trigger 'startPhoneCall' verzonden naar Animator.");
        }

        if (phone != null)
        {
            phone.SetActive(true);
        }

        // Het gesprek: 112 neemt op, de telefoon gaat op de grond op de luidspreker, daarna haalt hij de AED.
        // De centralist helpt de speler verder (zie Emergency112).
        TutorialManager tutorial = TutorialManager.Instance;
        Animator slachtoffer = tutorial != null ? tutorial.Victim : movementScript != null ? movementScript.Slachtoffer : null;
        Emergency112.Begin(this, phone, slachtoffer, tutorial != null);
    }
}