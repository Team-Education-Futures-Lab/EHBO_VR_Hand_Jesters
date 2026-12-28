using UnityEngine;
using System.Collections;

public class NPCMovement : MonoBehaviour
{
    public enum MoveState { Idle, Walk, Run }

    [Header("Movement Settings")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private MoveState currentState = MoveState.Walk;
    [SerializeField] private float walkSpeed = 3f;
    [SerializeField] private float runSpeed = 6f;

    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private Animator victimAnimator; 
    [SerializeField] private Transform lookAtTarget;
    [SerializeField] private GameObject aedInHand;   
    [SerializeField] private GameObject aedOpGrond;
    
    private AudioSource dogAudio;
    private int currentWaypoint = 0;
    private bool hasArrivedAtFinal = false;

    // --- STATUS LOGICA ---
    private bool isWachtendOp112 = false; 
    private bool isWachtendBijAED = false; 

    // Leesbaar voor het 112-gesprek en de schrikreactie
    public bool WachtBijAED => isWachtendBijAED;
    public Animator Slachtoffer => victimAnimator;

    void Start()
    {
        dogAudio = GetComponent<AudioSource>();
        if (animator == null) animator = GetComponent<Animator>();
    }

    void Update()
    { // <--- DEZE MISTE HIER! Nu staat hij er netjes in.
        if (animator == null) return;

        // --- Achteruit stappen na een stopteken van de speler ---
        if (backingUp)
        {
            UpdateStepBack();
            return;
        }
        if (steppedBack)
        {
            animator.SetFloat("Speed", 0f);
            return;
        }

        // 1. STATUS OVERNEMEN (Kijken of het incident is begonnen)
        if (victimAnimator != null)
        {
            bool isVictimShocked = victimAnimator.GetBool("shocked");
            
            if (!animator.GetBool("shocked") && isVictimShocked)
            {
                animator.SetBool("shocked", true);
                currentState = MoveState.Run; 
                animator.SetFloat("Speed", 3f);
                
                // --- DE DOODSTEEK VOOR HET GLIJDEN ---
                animator.SetTrigger("startRunning"); 
                
                Debug.Log("[START] Incident begonnen! 'startRunning' trigger afgevuurd.");
            }
            else if (!isVictimShocked)
            {
                animator.SetBool("shocked", false);
            }
        }

        // 2. BLOKKADE: Wachten op het ongeluk bij de start van de game
        if (!animator.GetBool("shocked"))
        {
            animator.SetFloat("Speed", 0f);
            return;
        }

        // --- HET INCIDENT IS VANAF HIER GEACTIVEERD ---

        // 3. Geluid (Blaffen/Schrikken)
        if (dogAudio != null && !dogAudio.isPlaying && !hasArrivedAtFinal) 
        {
            dogAudio.Play();
        }

        // 4. Aankomst logica (Einde van M6 bereikt)
        if (hasArrivedAtFinal)
        {
            animator.SetFloat("Speed", 0f);
            if (lookAtTarget != null) LookAtTarget();
            return;
        }

        // 5. Wachten bij M4 of M5
        if (isWachtendOp112 || isWachtendBijAED)
        {
            if (lookAtTarget != null && isWachtendOp112) LookAtTarget();
            return;
        }

        // 6. Beweging starten
        if (waypoints.Length > 0)
        {
            MoveTowardsWaypoint();
        }
    }

    // --- NavMesh: de NPC loopt om bomen, hekken en gebouwen heen in plaats van in een rechte lijn erdoorheen ---
    private UnityEngine.AI.NavMeshAgent agent;
    private bool agentChecked = false;
    private int agentWaypoint = -1;

    private bool TryGetAgent()
    {
        if (agentChecked) return agent != null && agent.isOnNavMesh;
        agentChecked = true;
        agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent == null)
        {
            if (!UnityEngine.AI.NavMesh.SamplePosition(transform.position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
                return false; // geen NavMesh hier: oude manier (rechte lijn)
            transform.position = hit.position;
            agent = gameObject.AddComponent<UnityEngine.AI.NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.8f;
            agent.acceleration = 20f;
            agent.angularSpeed = 540f;
            agent.stoppingDistance = 0.2f;
            agent.obstacleAvoidanceType = UnityEngine.AI.ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        }
        if (animator != null) animator.applyRootMotion = false;
        return agent.isOnNavMesh;
    }

    private void StopAgent()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.ResetPath();
        }
        agentWaypoint = -1;
    }

    // --- STOPTEKEN: een paar meter achteruit en daar blijven staan ---
    private bool backingUp = false;
    private bool steppedBack = false;
    private Vector3 backTarget;

    public void StepBack(Vector3 from, float distance)
    {
        Vector3 dir = transform.position - from;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = -transform.forward;
        backTarget = transform.position + dir.normalized * distance;
        if (UnityEngine.AI.NavMesh.SamplePosition(backTarget, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
            backTarget = hit.position;
        backingUp = true;
        steppedBack = false;
        agentWaypoint = -1;
        if (TryGetAgent())
        {
            agent.isStopped = false;
            agent.speed = walkSpeed;
            agent.SetDestination(backTarget);
        }
    }

    private void UpdateStepBack()
    {
        bool arrived;
        if (agent != null && agent.isOnNavMesh && agent.hasPath || (agent != null && agent.pathPending))
        {
            arrived = !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.15f;
        }
        else
        {
            Vector3 flat = new Vector3(backTarget.x, transform.position.y, backTarget.z);
            arrived = Vector3.Distance(transform.position, flat) <= 0.15f;
            if (!arrived) transform.position = Vector3.MoveTowards(transform.position, flat, walkSpeed * Time.deltaTime);
        }

        animator.SetFloat("Speed", arrived ? 0f : 1f);
        if (arrived)
        {
            backingUp = false;
            steppedBack = true;
            StopAgent();
        }
    }

    private void MoveTowardsWaypoint()
    {
        Vector3 target = waypoints[currentWaypoint].position;
        float speedValue = (currentState == MoveState.Run) ? runSpeed : walkSpeed;
        float animatorSpeed = 0f;
        if (currentState == MoveState.Walk) animatorSpeed = 1f;
        if (currentState == MoveState.Run) animatorSpeed = 3f;

        bool arrived;
        if (TryGetAgent())
        {
            agent.speed = speedValue;
            agent.isStopped = false;
            if (agentWaypoint != currentWaypoint)
            {
                agent.SetDestination(target);
                agentWaypoint = currentWaypoint;
            }
            arrived = !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.15f;
        }
        else
        {
            // Zonder NavMesh: alleen over de grond bewegen (niet zweven of wegzakken)
            Vector3 flat = new Vector3(target.x, transform.position.y, target.z);
            arrived = Vector3.Distance(transform.position, flat) <= 0.15f;
            if (!arrived)
            {
                Vector3 direction = (flat - transform.position).normalized;
                transform.position = Vector3.MoveTowards(transform.position, flat, speedValue * Time.deltaTime);
                if (direction != Vector3.zero)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), Time.deltaTime * 5f);
            }
        }

        if (!arrived)
        {
            animator.SetFloat("Speed", animatorSpeed);
        }
        else
        {
            StopAgent();
            // Check voor M4 (Index 3): Aankomst bij het slachtoffer vóór het bellen
            if (currentWaypoint == 3 && !isWachtendOp112 && !hasArrivedAtFinal)
            {
                StopBijSlachtofferVoor112();
            }
            // Check voor M5 (Index 4): Aankomst op het parkeerterrein voor de AED
            else if (currentWaypoint == 4 && !isWachtendBijAED)
            {
                StopBijAEDWachtplek();
            }
            // Normale doorloop naar volgende waypoints
            else if (currentWaypoint < waypoints.Length - 1)
            {
                currentWaypoint++;
            }
            else
            {
                StopAtLastWaypoint();
            }
        }
    }

    private void StopBijSlachtofferVoor112()
    {
        isWachtendOp112 = true; 
        animator.SetFloat("Speed", 0f); 
        currentState = MoveState.Idle;
        
        NPCInteraction interactionScript = GetComponent<NPCInteraction>();
        if (interactionScript != null)
        {
            interactionScript.TriggerArrivalText(); 
        }
    }

    public void StartRennenNaarAED()
    {
        if (isWachtendOp112)
        {
            isWachtendOp112 = false; 
            currentWaypoint = 4;     
            currentState = MoveState.Run; 
            
            animator.SetFloat("Speed", 3f); 
            animator.SetTrigger("GoRun"); 
            Debug.Log("[NPC] Omstander start the sprint naar M5!");
        }
    }

    private void StopBijAEDWachtplek()
    {
        isWachtendBijAED = true;
        animator.SetFloat("Speed", 0f); 
        Debug.Log("[NPC] Omstander is bij M5 and wacht...");
    }

    public void RentTerugMetAED()
    {
        if (isWachtendBijAED)
        {
            isWachtendBijAED = false;
            currentWaypoint = 5;         
            currentState = MoveState.Run; 
            animator.SetFloat("Speed", 3f); 
            if (aedInHand != null) aedInHand.SetActive(true);
            Debug.Log("[NPC] Omstander sprint nu terug naar M6 met de AED!");
        }
    }

    private void StopAtLastWaypoint()
    {
        if (hasArrivedAtFinal) return;

        hasArrivedAtFinal = true;
        animator.SetFloat("Speed", 0f);
        animator.SetTrigger("Arrived"); 

        // NIEUW: Start het proces om de AED netjes op de grond te leggen
        StartCoroutine(WisselAEDOmNaAnimatie());
    }

    private IEnumerator WisselAEDOmNaAnimatie()
    {
        // Wacht een aantal seconden totdat de NPC op zijn knieën zit 
        // Pas deze 2.0 seconden aan naar de lengte van jouw kniel-animatie!
        yield return new WaitForSeconds(2.0f);

        // Schakel de AED in de hand uit
        if (aedInHand != null) aedInHand.SetActive(false); 

        // Laat de AED op de grond verschijnen!
        if (aedOpGrond != null) aedOpGrond.SetActive(true);

        Debug.Log("[AED] AED ligt nu succesvol aangesloten op de grond!");
    }

    private void LookAtTarget()
    {
        Vector3 targetPos = new Vector3(lookAtTarget.position.x, transform.position.y, lookAtTarget.position.z);
        Vector3 lookDir = targetPos - transform.position;
        
        if (lookDir != Vector3.zero)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 2f);
        }
    }
}