using UnityEngine;
using UnityEngine.AI;

public class EnemyNavmeshFSM : MonoBehaviour
{
    enum State { Patrol, Chase, Attack }

    [Header("基础组件")]
    public NavMeshAgent agent;
    public Transform player;                    // 玩家

    [Header("范围参数")]
    public float detectionRadius = 10f;         // 发现玩家
    public float attackRadius = 2f;             // 攻击范围
    public float loseRadius = 15f;              // 脱战距离

    [Header("巡逻设置")]
    public Transform[] patrolPoints;
    public float waypointTolerance = 0.3f;
    public float patrolWaitTime = 1f;

    [Header("攻击表现（跳一下）")]
    public float attackJumpHeight = 1f;
    public float attackJumpDuration = 0.4f;
    public float attackCooldown = 1f;

    [Header("视觉与音效")]
    public Renderer ballRenderer;               // 小球 Renderer
    public Color idleColor = Color.white;       // 普通颜色
    public Color alertColor = Color.red;        // 发现玩家时颜色
    public AudioClip detectSound;               // 发现玩家时音效
    [Range(0f, 1f)] public float detectVolume = 1f;

    State currentState = State.Patrol;
    int patrolIndex = 0;
    float patrolWaitTimer = 0f;

    bool isAttacking = false;
    float lastAttackTime = -999f;

    Color originalColor;
    AudioSource audioSource;

    void Awake()
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        // 自动找 Player（Tag 必须是 Player）
        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null)
            {
                player = p.transform;
            }
            else
            {
                Debug.LogError("EnemyFSM: 没找到 Tag 为 'Player' 的物体。");
            }
        }

        // 找 Renderer
        if (ballRenderer == null)
            ballRenderer = GetComponent<Renderer>();

        if (ballRenderer != null)
        {
            // 使用实例化材质，避免改动到所有球
            originalColor = ballRenderer.material.color;
            if (idleColor == default)
                idleColor = originalColor;
            ballRenderer.material.color = idleColor;
        }

        // AudioSource
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    void Start()
    {
        if (patrolPoints == null || patrolPoints.Length == 0)
        {
            currentState = State.Chase;
        }
        else
        {
            currentState = State.Patrol;
            SetNextPatrolDestination();
        }
    }

    void Update()
    {
        if (agent == null || !agent.isOnNavMesh) return;
        if (player == null) return;

        switch (currentState)
        {
            case State.Patrol: UpdatePatrol(); break;
            case State.Chase: UpdateChase(); break;
            case State.Attack: UpdateAttack(); break;
        }
    }

    //=================== 状态更新 ===================

    void UpdatePatrol()
    {
        // 发现玩家 -> 进入追击
        if (DistanceToPlayer() <= detectionRadius)
        {
            SetState(State.Chase);
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= waypointTolerance)
        {
            patrolWaitTimer += Time.deltaTime;
            if (patrolWaitTimer >= patrolWaitTime)
            {
                patrolWaitTimer = 0f;
                SetNextPatrolDestination();
            }
        }
    }

    void UpdateChase()
    {
        float dist = DistanceToPlayer();

        agent.isStopped = false;
        agent.SetDestination(player.position);

        if (dist <= attackRadius && Time.time - lastAttackTime >= attackCooldown)
        {
            SetState(State.Attack);
            return;
        }

        if (dist > loseRadius)
        {
            SetState(State.Patrol);
            SetNextPatrolDestination();
            return;
        }
    }

    void UpdateAttack()
    {
        if (isAttacking) return;
        StartCoroutine(AttackJumpRoutine());
    }

    //=================== 巡逻辅助 ===================

    void SetNextPatrolDestination()
    {
        if (patrolPoints == null || patrolPoints.Length == 0) return;

        patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
        agent.SetDestination(patrolPoints[patrolIndex].position);
    }

    //=================== 攻击跳跃协程 ===================

    System.Collections.IEnumerator AttackJumpRoutine()
    {
        isAttacking = true;
        agent.isStopped = true;

        lastAttackTime = Time.time;

        Vector3 startPos = transform.position;
        float timer = 0f;

        while (timer < attackJumpDuration)
        {
            timer += Time.deltaTime;
            float t = timer / attackJumpDuration;
            float height = Mathf.Sin(t * Mathf.PI) * attackJumpHeight;
            transform.position = new Vector3(startPos.x, startPos.y + height, startPos.z);
            yield return null;
        }

        transform.position = startPos;

        agent.isStopped = false;
        isAttacking = false;

        float dist = DistanceToPlayer();
        if (dist <= detectionRadius)
            SetState(State.Chase);
        else
        {
            SetState(State.Patrol);
            SetNextPatrolDestination();
        }
    }

    //=================== 状态切换 + 视觉/音效 ===================

    void SetState(State newState)
    {
        if (newState == currentState) return;

        State old = currentState;
        currentState = newState;

        bool oldAlert = (old == State.Chase || old == State.Attack);
        bool newAlert = (newState == State.Chase || newState == State.Attack);

        // 进入警戒（第一次看到玩家 / 从巡逻进 Chase/Attack）
        if (!oldAlert && newAlert)
            EnterAlert();

        // 脱战（从 Chase/Attack 回到 Patrol）
        if (oldAlert && !newAlert)
            ExitAlert();
    }

    void EnterAlert()
    {
        // 改成警戒颜色 + 播放音效
        if (ballRenderer != null)
            ballRenderer.material.color = alertColor;

        if (detectSound != null && audioSource != null)
            audioSource.PlayOneShot(detectSound, detectVolume);
    }

    void ExitAlert()
    {
        // 恢复原来的颜色
        if (ballRenderer != null)
            ballRenderer.material.color = idleColor;
    }

    //=================== 工具 / Gizmos ===================

    float DistanceToPlayer()
    {
        if (player == null) return Mathf.Infinity;
        return Vector3.Distance(transform.position, player.position);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRadius);

        Gizmos.color = Color.gray;
        Gizmos.DrawWireSphere(transform.position, loseRadius);
    }
}
