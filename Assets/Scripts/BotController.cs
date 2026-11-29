using Mirror;
using UnityEngine;

// 服务端 AI 机器人：追击、时刻瞄准玩家；砖墙挡路拆墙，钢墙挡路侧绕，卡死自动脱困，炮管对准才开火
public class BotController : MonoBehaviour
{
    private enum BotState
    {
        Approach,   // 朝玩家推进
        BreakWall,   // 前方砖墙：停稳对准并拆墙
        AvoidSteel,  // 前方钢墙：侧绕
        Unstuck      // 卡死脱困：后退 + 反向打方向
    }

    [Header("AI 行为")]
    [Tooltip("超过此距离向玩家全速推进")]
    public float approachDistance = 10f;

    [Tooltip("小于此距离向后拉开")]
    public float retreatDistance = 3f;

    [Tooltip("此距离内且视线通畅、炮管对准才允许开火")]
    public float fireRange = 12f;

    [Tooltip("炮管对准玩家的角度容差（度），超出不开火，避免背对时打到自己基地")]
    public float fireAngle = 15f;

    [Tooltip("车头障碍探测距离")]
    public float obstacleRange = 2.2f;

    [Tooltip("连续多久前方无钢墙才退出绕行（秒）")]
    public float exitClearTime = 1.0f;

    [Tooltip("单方向绕行超时（秒），超时后换另一侧")]
    public float avoidMaxTime = 3f;

    [Tooltip("多久位移不足判定卡死（秒），触发脱困后退 + 换边")]
    public float stuckTimeLimit = 1.2f;

    [Tooltip("脱困单次后退时长（秒）")]
    public float unstuckBackTime = 0.4f;

    [Tooltip("砖墙射线短暂离开后，保持拆墙姿态的时长（秒）")]
    public float wallHoldTime = 0.6f;

    [Tooltip("AI 射击冷却下限（秒）")]
    public float botFireMin = 0.8f;

    [Tooltip("AI 射击冷却上限（秒）")]
    public float botFireMax = 1.5f;

    [Tooltip("调试日志开关，定位完成后可关")]
    public bool debugLog = false;

    private TankController self;
    private TankController target;
    private Rigidbody2D rb;
    private Collider2D selfCollider;
    private float nextFireTime;

    private BotState state = BotState.Approach;
    private float lockedAvoidDir;
    private float avoidTimer;
    private float clearTimer;
    private float wallHoldTimer;
    private int steelStreak;
    private float stuckTimer;
    private float unstuckTimer;
    private Vector2 lastPos;
    private float debugTimer;

    void Awake()
    {
        self = GetComponent<TankController>();
        rb = self.GetComponent<Rigidbody2D>();
        selfCollider = GetComponent<Collider2D>();
        lastPos = self.transform.position;
    }

    void Start()
    {
        nextFireTime = Time.time + Random.Range(botFireMin, botFireMax);
    }

    void Update()
    {
        if (!NetworkServer.active) return;
        if (self == null) return;

        if (GameManager.singleton != null && GameManager.singleton.isGameOver) return;

        if (target == null) target = FindPlayer();
        if (target == null)
        {
            if (debugLog) Debug.LogWarning("[Bot] 未找到玩家坦克（slot 0）");
            return;
        }

        Steer();
    }

    TankController FindPlayer()
    {
        foreach (TankController t in FindObjectsOfType<TankController>())
        {
            if (t != self && t.playerSlot == 0) return t;
        }
        return null;
    }

    // 车头正前方障碍探测；命中玩家坦克不算障碍
    bool DetectAhead(out string tag)
    {
        tag = null;
        Vector2 origin = self.transform.position + self.transform.up * 0.6f;
        RaycastHit2D hit = Physics2D.Raycast(origin, self.transform.up, obstacleRange);
        if (hit.collider == null) return false;
        if (selfCollider != null && hit.collider == selfCollider) return false;
        if (hit.collider.GetComponent<TankController>() != null) return false;
        tag = hit.collider.tag;
        return true;
    }

    // 视线检测：返回是否能直接看到玩家；被挡时输出遮挡物标签
    bool HasLineOfSight(out string blockerTag)
    {
        blockerTag = null;

        Vector2 origin = self.transform.position + self.transform.up * 0.5f;
        Vector2 targetPos = target.transform.position;
        Vector2 dir = targetPos - origin;
        float dist = dir.magnitude;
        if (dist < 0.01f) return true;

        RaycastHit2D hit = Physics2D.Raycast(origin, dir.normalized, dist);
        if (hit.collider == null) return true;
        if (selfCollider != null && hit.collider == selfCollider) return true;
        if (hit.collider.GetComponent<TankController>() != null) return true;

        blockerTag = hit.collider.tag;
        return false;
    }

    // 选择绕行方向：朝玩家所在一侧；三点一线时叉积接近 0，随机定一侧并锁定
    float ChooseAvoidDir(Vector3 toTarget, Vector3 forward)
    {
        float side = Vector3.Cross(forward, toTarget.normalized).z;
        if (Mathf.Abs(side) < 0.1f)
        {
            return Random.value > 0.5f ? 1f : -1f;
        }
        return side >= 0f ? 1f : -1f;
    }

    void Steer()
    {
        Vector3 toTarget = target.transform.position - self.transform.position;
        float dist = toTarget.magnitude;
        Vector3 forward = self.transform.up;
        float angleTo = Vector3.SignedAngle(forward, toTarget.normalized, Vector3.forward);
        float rotate = Mathf.Clamp(-angleTo / 45f, -1f, 1f);

        DetectAhead(out string aheadTag);
        bool los = HasLineOfSight(out string losTag);

        if (aheadTag == "Steel") steelStreak++;
        else steelStreak = 0;

        // 位移监测：用于全局卡死判定
        Vector2 curPos = self.transform.position;
        float moved = Vector2.Distance(lastPos, curPos);
        lastPos = curPos;

        // 1) 脱困状态：先完成本次后退 + 打方向，结束后回到追击
        if (state == BotState.Unstuck)
        {
            unstuckTimer -= Time.deltaTime;
            DriveUnstuck();

            if (unstuckTimer <= 0f)
            {
                state = BotState.Approach;
                stuckTimer = 0f;
            }

            EmitDebug(dist, angleTo, aheadTag, los, lockedAvoidDir, -0.5f);
            return;
        }

        // 2) 全局卡死判定：除停墙拆墙外，主动前进却几乎没动，累计超时则脱困
        bool wantsMove = state != BotState.BreakWall;
        if (wantsMove && moved < 0.03f)
        {
            stuckTimer += Time.deltaTime;
            if (stuckTimer >= stuckTimeLimit)
            {
                EnterUnstuck();
                DriveUnstuck();
                EmitDebug(dist, angleTo, aheadTag, los, lockedAvoidDir, -0.5f);
                return;
            }
        }
        else
        {
            stuckTimer = 0f;
        }

        // 3) 砖墙迟滞：命中砖墙进入拆墙；短暂离开后仍保持一段时间
        if (aheadTag == "Wall")
        {
            if (state != BotState.BreakWall) state = BotState.BreakWall;
            wallHoldTimer = 0f;
        }
        else if (state == BotState.BreakWall)
        {
            wallHoldTimer += Time.deltaTime;
            if (wallHoldTimer >= wallHoldTime) state = BotState.Approach;
        }

        // 4) 钢墙迟滞：连续命中进入绕行；连续通畅一段时间才退出
        if (steelStreak >= 2)
        {
            if (state != BotState.AvoidSteel)
            {
                lockedAvoidDir = ChooseAvoidDir(toTarget, forward);
                avoidTimer = 0f;
                clearTimer = 0f;
            }
            state = BotState.AvoidSteel;
            clearTimer = 0f;
        }
        else if (state == BotState.AvoidSteel)
        {
            clearTimer += Time.deltaTime;
            if (clearTimer >= exitClearTime) state = BotState.Approach;
        }

        switch (state)
        {
            case BotState.BreakWall:
                {
                    // 停稳对准，冷却到就把前方墙打掉
                    self.ServerDrive(0f, rotate);
                    Fire();
                    EmitDebug(dist, angleTo, aheadTag, los, rotate, 0f);
                    break;
                }

            case BotState.AvoidSteel:
                {
                    avoidTimer += Time.deltaTime;

                    // 单方向绕不出去，超时换另一侧
                    if (avoidTimer >= avoidMaxTime)
                    {
                        lockedAvoidDir = -lockedAvoidDir;
                        avoidTimer = 0f;
                    }

                    self.ServerDrive(0.5f, lockedAvoidDir);
                    EmitDebug(dist, angleTo, aheadTag, los, lockedAvoidDir, 0.5f);
                    break;
                }

            default:
                {
                    // 距离 / 视线决定前进量
                    float move;
                    if (dist < retreatDistance)
                    {
                        move = -1f;
                    }
                    else if (!los)
                    {
                        move = 1f;
                    }
                    else
                    {
                        move = dist > approachDistance ? 1f : 0.5f;
                    }

                    self.ServerDrive(move, rotate);

                    // 开火三条件：视线通畅 + 炮管对准玩家 + 进入射程（冷却由 Fire 内部兜底）
                    if (los && Mathf.Abs(angleTo) < fireAngle && dist < fireRange)
                    {
                        Fire();
                    }

                    EmitDebug(dist, angleTo, aheadTag, los, rotate, move);
                    break;
                }
        }
    }

    void EnterUnstuck()
    {
        state = BotState.Unstuck;
        unstuckTimer = unstuckBackTime;
        stuckTimer = 0f;

        // 反方向尝试；方向未初始化时随机定一侧
        if (lockedAvoidDir == 0f)
        {
            lockedAvoidDir = Random.value > 0.5f ? 1f : -1f;
        }
        else
        {
            lockedAvoidDir = -lockedAvoidDir;
        }
    }

    void DriveUnstuck()
    {
        self.ServerDrive(-0.5f, lockedAvoidDir);
    }

    void Fire()
    {
        // 冷却兜底：未到冷却直接返回，避免拆墙状态每帧连发
        if (Time.time < nextFireTime) return;

        self.ServerBotFire();
        nextFireTime = Time.time + Random.Range(botFireMin, botFireMax);
    }

    // 节流输出 AI 状态
    void EmitDebug(float dist, float angleTo, string aheadTag, bool los, float rotate, float move)
    {
        if (!debugLog) return;

        debugTimer -= Time.deltaTime;
        if (debugTimer > 0f) return;
        debugTimer = 0.5f;

        string tgt = target != null ? target.transform.position.ToString("0.0") : "null";
        float cool = Mathf.Max(0f, nextFireTime - Time.time);

        Debug.Log($"[Bot] state={state} frozen={self.DebugFrozen} rbNull={self.DebugRbMissing} " +
                  $"in={self.DebugMoveInput:0.0}/{self.DebugRotateInput:0.0} joy={self.DebugJoystick} " +
                  $"IsBot={self.IsBot} stage={self.countdownStage} " +
                  $"pos={self.transform.position.ToString("0.0")} target={tgt} dist={dist:0.0} " +
                  $"angle={angleTo:0} ahead={aheadTag} los={los} cool={cool:0.0} " +
                  $"move={move:0.0} rot={rotate:0.0}");
    }
}
