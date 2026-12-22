using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Setup;
using PenaltyKick.Bots.UnityBridge;
using PenaltyKick.Mechanics;

[RequireComponent(typeof(Rigidbody))]
public class GoalieAgent : Agent
{
    [Header("참조")]
    public PenaltyEnv env;
    public ShooterAgent shooter;

    [Header("규칙 봇 (Behavior Type = Heuristic Only일 때)")]
    public GoalieBotKind heuristicBot = GoalieBotKind.TrainFollowBall;
    public int botSeed = 2;

    [Header("몸")]
    public float bodyHalfWidth = 0.3f;     // 캡슐 반지름. 몸이 포스트 밖으로 안 나가게

    [Header("C안 환경 실험 (예약 다이브)")]
    [Tooltip("켜면 발사 전 다이브는 방향만 예약하고 몸은 실제 발사 순간부터 움직임. YAML environment_parameters의 reserved_dive(1/0)가 있으면 그 값이 우선")]
    public bool reservedDive = false;

    // 키퍼가 보는 한 장면 (골대 기준 좌표). 6스텝 늦게 꺼내 쓴다
    struct Snap
    {
        public Vector3 shooterPos, shooterVel, shooterFacing, ballPos, ballVel;
        public bool kicked;
    }

    readonly DelayQueue<Snap> delay = new DelayQueue<Snap>(BotSpec.GoalieDelaySteps);   // 0.24초
    readonly float[] botActions = new float[GoalieAct.Size];
    IGoalieBot bot;
    Rigidbody rb;
    Vector3 homeLocal;          // 시작 자리 (골대 기준)
    Vector3 velLocal;           // 이동 속도 (골대 기준, m/s)
    Snap seen;                  // 이번 결정에서 보이는 장면 = 6스텝 전
    bool needQueueReset;        // 판 시작 후 첫 결정에서 큐를 채움
    float reactTime;            // 확인용: 발사 → 처음 움직임까지 걸린 시간 (−1 = 아직)
    Vector3 diveTargetLocal;    // 다이브 목표 (골대 기준, 행동이 고른 값 그대로. A7 기록용)
    Vector3 diveStartLocal;     // 다이브 시작 위치 (골대 기준)
    Vector3 diveDirLocal;       // 다이브 방향 (단위 벡터, 골대 기준)
    float diveDistance;         // 시작 → 목표 거리 (높이 하한 반영)
    float diveElapsed;          // 다이브 시작 후 지난 시간 (s)
    Transform reach;            // 판정 구(태그 Keeper, SphereCollider)가 붙은 오브젝트
    float reachRadius = 1f;     // 판정 구 반지름 (월드 m)
    CapsuleCollider armReach;   // 다이브 중에만 켜는 "팔 뻗기" 캡슐 (실행 중에 만듦, 씬에는 없음)
    readonly DiveGate gate = new DiveGate();   // C안: 발사 전 다이브 예약 (꺼져 있으면 예전과 같음)

    public bool HasDived { get; private set; }
    public Vector3 VelLocal => velLocal;
    [System.NonSerialized] public System.Func<PenaltyKickRL.Evaluation.EvaluationStart> EvaluationStartProvider;
    [System.NonSerialized] public System.Action EvaluationResetCompleted;
    [System.NonSerialized] public System.Func<IGoalieBot> EvaluationBotFactory;
    public float DiveTime { get; private set; }              // 다이브 시작 시각 (env.Now 시계), −1 = 안 함
    public Vector3 DiveTarget => diveTargetLocal;            // A7 기록용 (y, z)
    public float DiveRelToLaunch { get; private set; }       // 다이브 시작 − 발사 (s). 발사 전이면 음수, 모르면 NaN
    public bool ReservedDiveEnabled => gate.Enabled;         // 이번 판에 C안 규칙이 켜졌는지
    public bool DiveReserved => gate.Reserved;               // 발사 전에 예약했는지 (슈터에게는 안 보임)
    public float DiveReserveTime => gate.ReserveTime;        // 예약 시각 (env.Now 시계), −1 = 예약 안 함

    // 다이브 시작 문턱. ML-Agents는 학습 중 연속 행동을 clamp(-3,3)/3 해서 보내므로 초기 무작위 정책의 값은 약 N(0, 0.33).
    // 문턱이 0이면 결정마다 50% 확률로 뛰어 판 시작 직후 무조건 다이브(기다리기를 못 배움). 0.6이면 결정마다 약 3.6% → 무작위로도 0.5~1.5초쯤 뜀.
    // 규칙 봇은 다이브 때 +1, 아닐 때 −1을 내므로 영향 없음.
    public const float DiveTrigger = 0.6f;

    // 학습용 Mix 봇의 진행률(0~1). YAML environment_parameters의 bot_progress를 판마다 읽음 (없으면 0)
    static float BotProgress() => Academy.Instance.EnvironmentParameters.GetWithDefault("bot_progress", 0f);

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        bot = EvaluationBotFactory != null ? EvaluationBotFactory() : BotFactory.CreateGoalie(heuristicBot, botSeed, BotProgress);
        homeLocal = env.ToGoal(transform.position);
        env.EpisodeEnded += OnEpisodeEnded;
        env.BallLaunched += OnBallLaunched;
        CreateArmReach();
    }

    // 다이브 중 판정: 판정 구(반지름 1 m)를 다이브 방향으로 늘린 캡슐. 같은 반지름, 길이만 팔 뻗은 만큼 길어짐.
    // 판정 구 오브젝트의 자식으로 만들어 같이 움직이고, 태그 Keeper라 공이 닿으면 선방 판정(BallContact)이 그대로 동작
    void CreateArmReach()
    {
        foreach (var c in GetComponentsInChildren<SphereCollider>(true))
            if (c.CompareTag("Keeper")) { reach = c.transform; reachRadius = c.radius * MaxAbs(c.transform.lossyScale); break; }
        if (reach == null) { reach = transform; }
        var go = new GameObject("DiveArmReach (runtime)");
        go.tag = "Keeper";
        go.layer = reach.gameObject.layer;
        go.transform.SetParent(reach, false);
        armReach = go.AddComponent<CapsuleCollider>();
        armReach.direction = 1;             // 자식의 위쪽(Y)이 다이브 방향을 보게 돌려서 씀
        armReach.enabled = false;
    }

    static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));

    // 팔 뻗은 길이 ext(m)만큼 다이브 방향으로 늘어난 캡슐: 판정 구 중심에서 시작해 ext만큼 앞까지
    void UpdateArmReach(float ext)
    {
        if (armReach == null) return;
        Transform t = armReach.transform;
        t.localPosition = Vector3.zero;                              // 판정 구 중심에서 시작
        t.rotation = Quaternion.FromToRotation(Vector3.up, env.goalCenter.TransformDirection(diveDirLocal));
        float s = Mathf.Max(1e-4f, MaxAbs(t.lossyScale));          // 부모 크기 보정 (월드 m → 로컬)
        armReach.radius = reachRadius / s;
        armReach.height = (2f * reachRadius + ext) / s;
        armReach.center = new Vector3(0f, 0.5f * ext / s, 0f);
    }

    public override void OnEpisodeBegin()
    {
        bot.ResetEpisode();
        velLocal = Vector3.zero;
        HasDived = false;
        reactTime = -1f;
        DiveTime = -1f;
        DiveRelToLaunch = float.NaN;
        diveElapsed = 0f;
        gate.Reset();
        gate.Enabled = Academy.Instance.EnvironmentParameters.GetWithDefault("reserved_dive", reservedDive ? 1f : 0f) > 0.5f;
        if (armReach != null) armReach.enabled = false;
        Vector3 home = env.FromGoal(homeLocal);
        if(EvaluationStartProvider != null)
        {
            var row=EvaluationStartProvider();
            // A5 stores feet. GoalieAgent controls the centre of the 1m sphere.
            home=env.FromGoal(row.goalieFootPosition+Vector3.up);
            transform.rotation=env.goalCenter.rotation*Quaternion.Euler(0,row.goalieYawDegrees,0);
        }
        rb.position = home;                 // 순간이동 (Kinematic)
        transform.position = home;
        needQueueReset = true;              // 슈터 배치가 끝난 뒤 첫 결정에서 큐를 채움
        if(EvaluationStartProvider!=null) EvaluationResetCompleted?.Invoke();
    }

    // 지금 이 순간의 장면 (지연 없음)
    Snap Capture() => new Snap
    {
        shooterPos = env.ToGoal(shooter.transform.position),
        shooterVel = shooter.VelLocal,
        shooterFacing = env.goalCenter.InverseTransformDirection(shooter.transform.forward),
        ballPos = env.ToGoal(env.ball.position),
        ballVel = env.goalCenter.InverseTransformDirection(env.ball.linearVelocity),
        kicked = env.Kicked,
    };

    // 관측 17개 (Behavior Parameters의 Space Size = 17). 결정 스텝마다 한 번 → Push도 한 번
    public override void CollectObservations(VectorSensor sensor)
    {
        Snap now = Capture();
        if (needQueueReset) { delay.Reset(now); needQueueReset = false; }
        seen = delay.Push(now);

        // 내 상태: 지연 없음
        Vector3 self = env.ToGoal(rb.position);
        sensor.AddObservation(self.z / BotSpec.GoalHalfWidth);                    // 1
        sensor.AddObservation(self.y / BotSpec.GoalHeight);                       // 2  다이브하면 바뀜
        sensor.AddObservation(velLocal.z / BotSpec.MaxDiveSpeed);                 // 3
        sensor.AddObservation(HasDived || gate.Reserved ? 1f : 0f);               // 4  예약도 "이미 정함"으로 봄 (C안)
        // 슈터·공: 6스텝(0.24초) 전 장면
        sensor.AddObservation(seen.shooterPos.x / 11f);                           // 5
        sensor.AddObservation(seen.shooterPos.z / 11f);                           // 6
        sensor.AddObservation(seen.shooterVel.x / BotSpec.ShooterMaxRunSpeed);    // 7
        sensor.AddObservation(seen.shooterVel.z / BotSpec.ShooterMaxRunSpeed);    // 8
        sensor.AddObservation(seen.shooterFacing.x);                              // 9
        sensor.AddObservation(seen.shooterFacing.z);                              // 10
        sensor.AddObservation(seen.ballPos.x / 11f);                              // 11
        sensor.AddObservation(seen.ballPos.y / BotSpec.AimMaxHeight);             // 12
        sensor.AddObservation(seen.ballPos.z / BotSpec.AimHalfWidth);             // 13
        sensor.AddObservation(seen.ballVel / BotSpec.MaxShotSpeed);               // 14~16 (x, y, z)
        sensor.AddObservation(seen.kicked ? 1f : 0f);                             // 17
    }

    // 결정 스텝마다 한 번 (Take Actions Between Decisions는 끔)
    public override void OnActionReceived(ActionBuffers actions)
    {
        var a = actions.ContinuousActions;

        // 다이브: 판마다 한 번. 고른 순간의 목표(높이·좌우)로 고정.
        // C안이 켜져 있고 아직 발사 전이면 예약만 하고(몸은 안 움직임) 발사 순간 OnBallLaunched에서 시작
        if (!HasDived && a[GoalieAct.DiveStart] > DiveTrigger)
        {
            float y = ActionScale.ActToDiveHeight(a[GoalieAct.DiveY]);   // 0~2.44 m
            float z = ActionScale.ActToDiveSide(a[GoalieAct.DiveZ]);     // −3.66~3.66 m
            if (gate.Request(env.Kicked, env.Now, y, z)) StartDive(y, z);
        }

        // 좌우 이동은 다이브 전까지 (예약 중에도 가능: 예약 없는 판과 같은 조건)
        if (!HasDived)
            velLocal = new Vector3(0f, 0f, ActionScale.ActToLateralSpeed(a[GoalieAct.Lateral]));
    }

    // 몸이 실제로 다이브를 시작: 지금 위치에서 목표(y, z) 쪽으로
    void StartDive(float targetY, float targetZ)
    {
        HasDived = true;
        DiveTime = env.Now;
        Vector3 self = env.ToGoal(rb.position);
        diveTargetLocal = new Vector3(self.x, targetY, targetZ);
        Vector3 aim = diveTargetLocal;
        aim.y = Mathf.Max(aim.y, BotSpec.DiveMinCenterHeight);    // 판정 구가 땅에 박히지 않게
        diveStartLocal = self;
        Vector3 d = aim - self;
        diveDistance = d.magnitude;
        diveDirLocal = diveDistance > 1e-4f ? d / diveDistance : Vector3.up;
        diveElapsed = 0f;
        if (armReach != null) { UpdateArmReach(0f); armReach.enabled = true; }
    }

    // 발사 순간 (PenaltyEnv.NotifyKick): 예약해 둔 다이브가 있으면 지금 시작
    void OnBallLaunched()
    {
        if (gate.OnLaunch()) StartDive(gate.TargetY, gate.TargetZ);
    }

    // 규칙 봇이 행동을 정함 (Heuristic Only일 때). 봇도 지연된 장면만 본다
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var view = new GoalieView
        {
            SelfPos = env.ToGoal(rb.position).ToVec3(),
            SelfVel = velLocal.ToVec3(),
            ShooterPos = seen.shooterPos.ToVec3(),
            ShooterVel = seen.shooterVel.ToVec3(),
            ShooterFacing = seen.shooterFacing.ToVec3(),
            BallPos = seen.ballPos.ToVec3(),
            BallVel = seen.ballVel.ToVec3(),
            BallKicked = seen.kicked,
            HasDived = HasDived || gate.Reserved,   // 규칙 봇도 예약 후엔 "이미 정함"
        };
        bot.Decide(view, botActions);
        BotBridge.CopyTo(botActions, actionsOut);
    }

    // 물리 스텝마다: 다이브 전엔 좌우 이동. 다이브 후엔 몸이 최대 1.8 m를 0.6초에 걸쳐 목표 쪽으로 가고 팔이 0.3 m 더 뻗음 (BotSpec.Dive*)
    void FixedUpdate()
    {
        Vector3 cur = env.ToGoal(rb.position);
        Vector3 p;
        if (HasDived)
        {
            diveElapsed += Time.fixedDeltaTime;
            p = diveStartLocal + diveDirLocal * DiveProfile.BodyTravel(diveElapsed, diveDistance);
            velLocal = (p - cur) / Time.fixedDeltaTime;          // 슈터가 보는 키퍼 속도 (도착하면 0)
            UpdateArmReach(DiveProfile.ArmExtension(diveElapsed));
        }
        else
        {
            p = cur + velLocal * Time.fixedDeltaTime;
            float limit = BotSpec.GoalHalfWidth - bodyHalfWidth;
            if (Mathf.Abs(p.z) > limit) { p.z = Mathf.Clamp(p.z, -limit, limit); velLocal.z = 0f; }
        }
        rb.MovePosition(env.FromGoal(p));

        // 발사 기준 다이브 시각: 발사 전 다이브도 발사 순간에 음수로 계산됨
        if (HasDived && env.Kicked && float.IsNaN(DiveRelToLaunch))
            DiveRelToLaunch = DiveTime - env.KickTime;

        if (reactTime < 0f && env.Kicked && Mathf.Abs(velLocal.z) > 1e-3f)
            reactTime = env.Now - env.KickTime;  // 확인용 기록 (판이 끝나면 KickTime이 리셋될 수 있어 지금 계산)
    }

    void OnEpisodeEnded(KickResult r, Vector3 hitLocal, float time)
    {
        float keeperZ = env.ToGoal(rb.position).z;
        string react = reactTime >= 0f ? $"{reactTime:F2}s" : "안 움직임";
        string dive = HasDived
            ? $"다이브 목표 y={diveTargetLocal.y:F2} z={diveTargetLocal.z:F2} 발사 기준 {DiveRelToLaunch:F2}s" + (gate.Reserved ? $" (예약 {gate.ReserveTime:F2}s)" : "")
            : gate.Reserved ? "예약했지만 발사 없음" : "다이브 안 함";
        Debug.Log($"[Goalie] {r} 키퍼 z={keeperZ:F2} 첫 반응 {react} {dive}");
        SetReward(r == KickResult.Goal ? -1f : 1f);     // 슈터 보상의 반대
        EndEpisode();
    }

    void OnDestroy()
    {
        if (env == null) return;
        env.EpisodeEnded -= OnEpisodeEnded;
        env.BallLaunched -= OnBallLaunched;
    }
}
