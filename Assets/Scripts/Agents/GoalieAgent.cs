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

    // 키퍼가 보는 한 장면 (골대 기준 좌표). 기본 6스텝(0.24s), realism_env=1에서는 3스텝(0.14s 수준)
    struct Snap
    {
        public Vector3 shooterPos, shooterVel, shooterFacing, ballPos, ballVel;
        public float ballSpinY, ballSpinZ;
        public bool kicked;
    }

    readonly DelayQueue<Snap> delay = new DelayQueue<Snap>(BotSpec.GoalieDelaySteps);   // 0.24초
    readonly DelayQueue<Snap> delayRealism = new DelayQueue<Snap>(3);                   // ~0.14초 (인간 시각 반응 지연)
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
    SphereCollider reachSphere; // 원래 1m 판정 구 (realism_env=1에서는 끄고 5-서브스텝 1:1 인체 스윕 사용)
    float reachRadius = 1f;     // 판정 구 반지름 (월드 m)
    CapsuleCollider armReach;   // 다이브 중에만 켜는 "팔 뻗기" 캡슐 (실행 중에 만듦, 씬에는 없음)
    readonly DiveGate gate = new DiveGate();   // C안: 발사 전 다이브 예약 (꺼져 있으면 예전과 같음)

    // realism_env=1: 1:1 인체 비율 스윕 판정 & 생체역학 파워스텝 다이브 상수 (PenaltyShootoutUnity 규격)
    public const float TorsoMeshRadius = 0.22f;
    public const float LegsMeshRadius = 0.20f;
    public const float ArmMeshRadius = 0.09f;
    public const float GloveMeshRadius = 0.14f;
    const float MaxHorizontalPushAccel = 17.5f;
    const float MaxTakeoffSpeed = 4.65f;
    const float PushOffDuration = 0.26f;
    const float MaxDiveArmReach = 1.15f;
    const float MaxStandingHandReachZ = 0.65f;

    bool realismMode;
    int obsSpaceSize = 17;
    float diveDirSign;          // -1 (-Z), 0 (Center), +1 (+Z)
    float divePushRatio = 1f;
    float diveHeightAim = 1.1f;
    float handReachZ;           // 대기 중 자발적 좌우 팔 뻗기 (-0.65 ~ +0.65 m)
    Vector3 biomechVelLocal;
    Vector3 prevCenterLocal;
    Vector3 prevGloveLLocal, prevGloveRLocal;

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
        var bp = GetComponent<Unity.MLAgents.Policies.BehaviorParameters>();
        if (bp != null) obsSpaceSize = bp.BrainParameters.VectorObservationSize;
        if (env != null && env.goalieRef == null) env.goalieRef = this;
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
            if (c.CompareTag("Keeper")) { reach = c.transform; reachSphere = c; reachRadius = c.radius * MaxAbs(c.transform.lossyScale); break; }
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
        realismMode = Academy.Instance.EnvironmentParameters.GetWithDefault("realism_env", env != null && env.realismEnv ? 1f : 0f) > 0.5f;
        if (reachSphere != null) reachSphere.enabled = !realismMode;
        if (armReach != null) armReach.enabled = false;
        diveDirSign = 0f;
        divePushRatio = 1f;
        diveHeightAim = 1.1f;
        handReachZ = 0f;
        biomechVelLocal = Vector3.zero;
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
        prevCenterLocal = env.ToGoal(home);
        ComputeGlovePositions(prevCenterLocal, out prevGloveLLocal, out prevGloveRLocal);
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
        ballSpinY = env.goalCenter.InverseTransformDirection(env.ball.angularVelocity).y,
        ballSpinZ = env.goalCenter.InverseTransformDirection(env.ball.angularVelocity).z,
        kicked = env.Kicked,
    };

    // 관측 17개 (Behavior Parameters의 Space Size = 17). 결정 스텝마다 한 번 → Push도 한 번
    public override void CollectObservations(VectorSensor sensor)
    {
        Snap now = Capture();
        var q = realismMode ? delayRealism : delay;
        if (needQueueReset) { q.Reset(now); needQueueReset = false; }
        seen = q.Push(now);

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
        if (obsSpaceSize >= 20)
        {
            sensor.AddObservation(Mathf.Clamp(seen.ballSpinY / 25f, -1f, 1f));    // 18 사이드스핀
            sensor.AddObservation(Mathf.Clamp(seen.ballSpinZ / 20f, -1f, 1f));    // 19 탑스핀
            sensor.AddObservation(handReachZ / MaxStandingHandReachZ);            // 20 대기 팔 뻗기
        }
    }

    // 결정 스텝마다 한 번 (Take Actions Between Decisions는 끔)
    public override void OnActionReceived(ActionBuffers actions)
    {
        var a = actions.ContinuousActions;
        var d = actions.DiscreteActions;

        if (realismMode && d.Length >= 2)
        {
            // 하이브리드 행동 공간 (Discrete [3방향, 2커밋] + Continuous 4)
            int dirBranch = d[0]; // 0 = -Z, 1 = Center, 2 = +Z
            int commitBranch = d[1]; // 0 = Wait/Footwork, 1 = Launch Dive
            float lateral = ActionScale.ActToLateralSpeed(a[0]);
            float heightTarget = Mathf.Lerp(0.35f, 2.30f, (Mathf.Clamp(a[1], -1f, 1f) + 1f) * 0.5f);
            float pushRatio = Mathf.Lerp(0.45f, 1.0f, (Mathf.Clamp(a[2], -1f, 1f) + 1f) * 0.5f);
            float reachZAct = Mathf.Clamp(a[3], -1f, 1f) * MaxStandingHandReachZ;

            if (!HasDived)
            {
                handReachZ = reachZAct;
                velLocal = new Vector3(0f, 0f, lateral);
                if (commitBranch == 1)
                {
                    float sign = dirBranch == 0 ? -1f : (dirBranch == 2 ? 1f : 0f);
                    float targetZ = env.ToGoal(rb.position).z + sign * 2.4f;
                    diveDirSign = sign;
                    divePushRatio = pushRatio;
                    diveHeightAim = heightTarget;
                    if (gate.Request(env.Kicked, env.Now, heightTarget, targetZ))
                        StartDive(heightTarget, targetZ);
                }
            }
            return;
        }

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
        if (realismMode)
        {
            float upVy = Mathf.Clamp((aim.y - self.y) * 3.2f + 1.4f, -0.5f, 4.2f);
            biomechVelLocal = new Vector3(0f, upVy, velLocal.z * 0.5f);
        }
        else if (armReach != null)
        {
            UpdateArmReach(0f);
            armReach.enabled = true;
        }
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
        prevCenterLocal = cur;
        ComputeGlovePositions(cur, out prevGloveLLocal, out prevGloveRLocal);

        Vector3 p;
        if (HasDived)
        {
            diveElapsed += Time.fixedDeltaTime;
            if (realismMode)
            {
                if (diveElapsed <= PushOffDuration)
                {
                    float accelZ = diveDirSign * MaxHorizontalPushAccel * divePushRatio;
                    biomechVelLocal.z = Mathf.Clamp(biomechVelLocal.z + accelZ * Time.fixedDeltaTime,
                        -MaxTakeoffSpeed * divePushRatio, MaxTakeoffSpeed * divePushRatio);
                }
                biomechVelLocal.y -= 9.81f * Time.fixedDeltaTime;
                p = cur + biomechVelLocal * Time.fixedDeltaTime;
                if (p.y < 0.38f) { p.y = 0.38f; biomechVelLocal.y = Mathf.Max(0f, biomechVelLocal.y); }
                float zLim = BotSpec.GoalHalfWidth - 0.25f;
                p.z = Mathf.Clamp(p.z, -zLim, zLim);
                velLocal = (p - cur) / Time.fixedDeltaTime;
            }
            else
            {
                p = diveStartLocal + diveDirLocal * DiveProfile.BodyTravel(diveElapsed, diveDistance);
                velLocal = (p - cur) / Time.fixedDeltaTime;          // 슈터가 보는 키퍼 속도 (도착하면 0)
                UpdateArmReach(DiveProfile.ArmExtension(diveElapsed));
            }
        }
        else
        {
            p = cur + velLocal * Time.fixedDeltaTime;
            float limit = BotSpec.GoalHalfWidth - (realismMode ? 0.25f : bodyHalfWidth);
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

    void ComputeGlovePositions(Vector3 centerLocal, out Vector3 leftGlove, out Vector3 rightGlove)
    {
        if (HasDived)
        {
            float extBlend = Mathf.Clamp01(diveElapsed / 0.22f);
            Vector3 dir = diveDirSign != 0f
                ? new Vector3(0f, Mathf.Clamp((diveHeightAim - centerLocal.y) * 0.6f, -0.3f, 0.7f), diveDirSign).normalized
                : Vector3.up;
            float reachLen = Mathf.Lerp(0.55f, MaxDiveArmReach, extBlend);
            Vector3 perp = new Vector3(0f, -dir.z, dir.y) * 0.16f;
            leftGlove = centerLocal + dir * reachLen + perp;
            rightGlove = centerLocal + dir * reachLen - perp;
        }
        else
        {
            float reachY = Mathf.Clamp(centerLocal.y + 0.25f, 0.45f, 2.05f);
            leftGlove = new Vector3(centerLocal.x, reachY, centerLocal.z - 0.36f + handReachZ);
            rightGlove = new Vector3(centerLocal.x, reachY, centerLocal.z + 0.36f + handReachZ);
        }
    }

    // 5-서브스텝 1:1 인체 비율 연속 스윕 판정 (Torso 0.22m, Legs 0.20m, Arms 0.09m, Gloves 0.14m)
    public bool TrySweptBodyIntercept(Vector3 ballPrevLocal, Vector3 ballCurLocal, float ballRadius, out Vector3 hitLocal)
    {
        Vector3 curCenter = env.ToGoal(rb.position);
        ComputeGlovePositions(curCenter, out Vector3 curGloveL, out Vector3 curGloveR);

        const int substeps = 5;
        for (int s = 1; s <= substeps; s++)
        {
            float t = s / (float)substeps;
            Vector3 bp = Vector3.Lerp(ballPrevLocal, ballCurLocal, t);
            Vector3 kc = Vector3.Lerp(prevCenterLocal, curCenter, t);
            Vector3 gL = Vector3.Lerp(prevGloveLLocal, curGloveL, t);
            Vector3 gR = Vector3.Lerp(prevGloveRLocal, curGloveR, t);

            Vector3 bodyDir = HasDived && diveDirSign != 0f
                ? new Vector3(0f, 0.25f, diveDirSign).normalized
                : Vector3.up;
            Vector3 head = kc + bodyDir * 0.68f;
            Vector3 feet = kc - bodyDir * 0.85f;
            Vector3 shoulderL = kc + bodyDir * 0.42f + new Vector3(0f, 0f, -0.22f);
            Vector3 shoulderR = kc + bodyDir * 0.42f + new Vector3(0f, 0f, 0.22f);

            if (DistPointSegment(bp, kc, head) <= TorsoMeshRadius + ballRadius ||
                DistPointSegment(bp, feet, kc) <= LegsMeshRadius + ballRadius ||
                DistPointSegment(bp, shoulderL, gL) <= ArmMeshRadius + ballRadius ||
                DistPointSegment(bp, shoulderR, gR) <= ArmMeshRadius + ballRadius ||
                Vector3.Distance(bp, gL) <= GloveMeshRadius + ballRadius ||
                Vector3.Distance(bp, gR) <= GloveMeshRadius + ballRadius)
            {
                hitLocal = bp;
                return true;
            }
        }
        hitLocal = Vector3.zero;
        return false;
    }

    static float DistPointSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 1e-6f) return Vector3.Distance(p, a);
        float u = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
        return Vector3.Distance(p, a + ab * u);
    }

    void OnDestroy()
    {
        if (env == null) return;
        env.EpisodeEnded -= OnEpisodeEnded;
        env.BallLaunched -= OnBallLaunched;
    }
}
