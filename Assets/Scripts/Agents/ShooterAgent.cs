using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Setup;
using PenaltyKick.Bots.UnityBridge;
using PenaltyKick.Mechanics;

public class ShooterAgent : Agent
{
    [Header("참조")]
    public PenaltyEnv env;
    public Transform goalie;                       // 지금은 TempKeeper

    [Header("규칙 봇 (Behavior Type = Heuristic Only일 때)")]
    public ShooterBotKind heuristicBot = ShooterBotKind.TrainCenter;
    public int botSeed = 1;

    readonly KickController kick = new KickController();      // 0.3 m 확정, 0.12초 뒤 발사, 1.6초 제한
    readonly float[] botActions = new float[ShooterAct.Size];
    IShooterBot bot;
    Vector3 velLocal;                    // 이동 속도 (골대 기준 좌표, m/s)
    GoalieAgent goalieAgent;             // goalie에 붙은 GoalieAgent (없으면 null)

    public Vector3 VelLocal => velLocal;   // 키퍼 관측용 (읽기 전용)
    // Optional evaluation hooks. Null preserves the training/random reset path.
    [System.NonSerialized] public System.Func<PenaltyKickRL.Evaluation.EvaluationStart> EvaluationStartProvider;
    [System.NonSerialized] public System.Action EvaluationResetCompleted;
    public float LockedShotY => kick.LockedAimHeight;
    public float LockedShotZ => kick.LockedAimSide;
    public KickPhase KickPhase => kick.Phase;   // 읽기 전용: 킥 단계 (블록 인형 등 보이는 것용, 학습에는 안 씀)
    int goals, saves, misses;

    // 학습용 Mix 봇의 진행률(0~1). YAML environment_parameters의 bot_progress를 판마다 읽음 (없으면 0)
    static float BotProgress() => Academy.Instance.EnvironmentParameters.GetWithDefault("bot_progress", 0f);

    [Header("보상 (팀 회의 11/24)")]
    [Tooltip("킥 확정 전까지 공에 가까워진 1 m당 보상. YAML environment_parameters의 approach_reward가 있으면 그 값을 씀")]
    public float approachRewardPerMeter = 0.1f;
    float prevDist;                      // 직전 결정 스텝의 공까지 거리 (−1이면 이번 판 첫 스텝)
    bool timedOut;                       // 이번 판이 1.6초 킥 제한으로 끝났는지 (기록용)

    [Header("균형 수정 (11/29)")]
    [Tooltip("슛 실행 오차 사용 (BotSpec.ShotNoise*). 끄면 조준한 곳으로 정확히 감")]
    public bool shotNoise = true;
    [Tooltip("슛 오차 난수 시드. 0이면 Unity 난수(학습 --seed)에서 정함")]
    public int shotNoiseSeed = 0;
    System.Random noiseRng;
    public float LastActualShotY { get; private set; }   // 오차를 더한 실제 목표 (기록용)
    public float LastActualShotZ { get; private set; }

    // realism_env=1 확장 행동 (Continuous 8: [5]=독립 페인트 각도, [6]=사이드스핀, [7]=탑스핀)
    const int ActFeintYaw = 5;
    const int ActSideSpin = 6;
    const int ActTopSpin = 7;
    const float MaxFeintYawDeg = 45f;
    const float MaxSideSpinRad = 22f;
    const float MaxTopSpinRad = 14f;
    float feintYawDeg;
    float lockedSideSpinRad;
    float lockedTopSpinRad;

    // 슈터가 보는 키퍼 정보: 기본 6스텝(0.24초), realism_env=1에서는 4스텝(0.16초, 인간 시각 반응 지연)
    struct KeeperSeen { public float z, vz; public bool dived; }
    readonly DelayQueue<KeeperSeen> keeperDelay = new DelayQueue<KeeperSeen>(BotSpec.ShooterKeeperDelaySteps);
    readonly DelayQueue<KeeperSeen> keeperDelayRealism = new DelayQueue<KeeperSeen>(4);
    bool needKeeperQueueReset = true;

    public override void Initialize()
    {
        goalieAgent = goalie.GetComponent<GoalieAgent>();
        bot = BotFactory.CreateShooter(heuristicBot, botSeed, BotProgress);
        env.EpisodeEnded += OnEpisodeEnded;
        IgnoreBallCollision();
        noiseRng = new System.Random(shotNoiseSeed != 0 ? shotNoiseSeed : Random.Range(1, int.MaxValue));
    }

    // 슈터 몸(콜라이더)과 공은 서로 부딪히지 않게 한다. 킥은 KickController가 속도로 직접 주므로 몸 충돌은 필요 없다.
    // 몸 반지름(0.5 m)이 킥 거리(0.3 m)보다 커서, 그대로 두면 발사 직후 공이 슈터 몸에 맞고 꺾인다
    // (석용 11/27 감사: 조준 대비 실제 골라인 통과 좌우 오차 평균 5.9 m → 충돌 제외 시 0.05 m).
    // 콜라이더를 껐다 켜면 무시 설정이 풀리고, 블록 인형처럼 나중에 붙는 콜라이더도 있어 판마다 다시 건다.
    void IgnoreBallCollision()
    {
        var ballColliders = env.ball.GetComponentsInChildren<Collider>(true);
        foreach (var body in GetComponentsInChildren<Collider>(true))
            foreach (var b in ballColliders)
                Physics.IgnoreCollision(body, b, true);
    }

    public override void OnEpisodeBegin()
    {
        env.ResetEpisode();
        kick.Reset();
        bot.ResetEpisode();
        velLocal = Vector3.zero;
        prevDist = -1f;
        timedOut = false;
        feintYawDeg = 0f;
        lockedSideSpinRad = 0f;
        lockedTopSpinRad = 0f;
        IgnoreBallCollision();
        needKeeperQueueReset = true;        // 키퍼 배치가 끝난 뒤 첫 결정에서 지연 큐를 채움

        if (EvaluationStartProvider != null)
        {
            var row = EvaluationStartProvider();
            transform.position = env.FromGoal(row.shooterFootPosition);
            transform.rotation = env.goalCenter.rotation * Quaternion.Euler(0,row.shooterYawDegrees,0);
            EvaluationResetCompleted?.Invoke();
            return;
        }

        // 공 뒤 2~4 m, ±15°에서 출발해 공을 바라봄
        Vector3 ball = env.ToGoal(env.ballStart.position);
        float d = Random.Range(2f, 4f);
        float a = Random.Range(-15f, 15f) * Mathf.Deg2Rad;
        Vector3 start = new Vector3(ball.x - d * Mathf.Cos(a), 0f, ball.z + d * Mathf.Sin(a));
        transform.position = env.FromGoal(start);
        Face(new Vector3(ball.x - start.x, 0f, ball.z - start.z));
    }

    // 관찰 10개 (Behavior Parameters의 Space Size = 10)
    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 self = env.ToGoal(transform.position);
        Vector3 ball = env.ToGoal(env.ball.position);
        var keeperNow = new KeeperSeen
        {
            z = env.ToGoal(goalie.position).z,
            vz = goalieAgent != null ? goalieAgent.VelLocal.z : 0f,
            dived = goalieAgent != null && goalieAgent.HasDived,
        };
        var q = env.RealismEnabled ? keeperDelayRealism : keeperDelay;
        if (needKeeperQueueReset) { q.Reset(keeperNow); needKeeperQueueReset = false; }
        KeeperSeen keeper = q.Push(keeperNow);
        sensor.AddObservation(self.x / 11f);
        sensor.AddObservation(self.z / 11f);
        sensor.AddObservation(velLocal.x / BotSpec.ShooterMaxRunSpeed);
        sensor.AddObservation(velLocal.z / BotSpec.ShooterMaxRunSpeed);
        sensor.AddObservation((ball.x - self.x) / 5f);
        sensor.AddObservation((ball.z - self.z) / 5f);
        sensor.AddObservation(keeper.z / BotSpec.GoalHalfWidth);               // 키퍼 위치 (0.24초 전)
        sensor.AddObservation(keeper.vz / BotSpec.MaxDiveSpeed);                // 키퍼 좌우 속도 (0.24초 전)
        sensor.AddObservation(keeper.dived ? 1f : 0f);                          // 키퍼 다이브 여부 (0.24초 전)
        sensor.AddObservation(kick.StepsElapsed / (float)kick.MaxApproachSteps);   // 킥 제한 시간 진행률
    }

    // 결정 스텝마다 한 번 (Take Actions Between Decisions를 꺼야 함)
    public override void OnActionReceived(ActionBuffers actions)
    {
        var a = actions.ContinuousActions;
        Vector3 self = env.ToGoal(transform.position);
        Vector3 ball = env.ToGoal(env.ball.position);
        float dist = new Vector2(ball.x - self.x, ball.z - self.z).magnitude;

        // 접근 보상: 킥 확정 전(접근 중)에만, 거리 '차이'로 줌 → 멀어지면 음수라 왔다 갔다로 쌓을 수 없음.
        // 한 판 합계 최대 k × (시작 거리 − 0.3 m) ≈ 0.17~0.37 (k = 0.1)로 골 +1보다 작다.
        if (prevDist >= 0f && kick.MovementAllowed)
        {
            float k = Academy.Instance.EnvironmentParameters.GetWithDefault("approach_reward", approachRewardPerMeter);
            AddReward(k * (prevDist - dist));
        }
        prevDist = dist;

        // 3단계(A): 이산 branch가 있으면 방향은 이산 행동, 연속 AimZ는 크기. 없으면 기존 방식(연속 AimZ가 부호까지)
        var d = actions.DiscreteActions;
        float aimZ = d.Length > 0
            ? ShooterSide.ToSignedAim(d[ShooterSide.Branch], a[ShooterAct.AimZ])
            : a[ShooterAct.AimZ];

        bool wasApproaching = kick.MovementAllowed;
        if (env.RealismEnabled && a.Length > ActFeintYaw)
            feintYawDeg = Mathf.Clamp(a[ActFeintYaw], -1f, 1f) * MaxFeintYawDeg;
        else
            feintYawDeg = 0f;

        var phase = kick.Update(dist, a[ShooterAct.AimY], aimZ, a[ShooterAct.Power]);
        if (wasApproaching && (phase == KickPhase.Locked || phase == KickPhase.FireNow))
        {
            lockedSideSpinRad = (env.RealismEnabled && a.Length > ActSideSpin)
                ? Mathf.Clamp(a[ActSideSpin], -1f, 1f) * MaxSideSpinRad
                : 0f;
            lockedTopSpinRad = (env.RealismEnabled && a.Length > ActTopSpin)
                ? Mathf.Clamp(a[ActTopSpin], -1f, 1f) * MaxTopSpinRad
                : 0f;
            RecordAimChoice();                                                  // 킥 확정 순간 한 번만
        }

        velLocal = kick.MovementAllowed
            ? new Vector3(ActionScale.ActToRunSpeed(a[ShooterAct.MoveX]), 0f, ActionScale.ActToRunSpeed(a[ShooterAct.MoveZ]))
            : Vector3.zero;                                                     // 확정 후엔 완전 정지
        velLocal = Vector3.ClampMagnitude(velLocal, BotSpec.ShooterMaxRunSpeed); // 대각선이 더 빠르지 않게

        if (phase == KickPhase.FireNow)
        {
            // 조준(LockedShotY/Z, CSV의 shot_y/shot_z)에 속도 비례 실행 오차를 더한 곳으로 실제로 찬다
            float speed = kick.LockedShotSpeed, shotY = kick.LockedAimHeight, shotZ = kick.LockedAimSide;
            if (shotNoise) ShotNoise.Apply(shotY, shotZ, speed, noiseRng, out shotY, out shotZ);
            LastActualShotY = shotY;
            LastActualShotZ = shotZ;
            var shot = ShotLaunch.Solve(ball.ToVec3(), shotY, shotZ, speed);
            env.ball.linearVelocity = env.goalCenter.TransformDirection(shot.Velocity.ToVector3());
            if (env.RealismEnabled && (Mathf.Abs(lockedSideSpinRad) > 1e-3f || Mathf.Abs(lockedTopSpinRad) > 1e-3f))
                env.ball.angularVelocity = env.goalCenter.TransformDirection(new Vector3(0f, lockedSideSpinRad, lockedTopSpinRad));
            env.NotifyKick();
        }
        else if (phase == KickPhase.TimedOut)
        {
            timedOut = true;
            env.NotifyKickTimeout();
        }
    }

    // 규칙 봇이 행동을 정함 (Heuristic Only일 때)
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var view = new ShooterView
        {
            SelfPos = env.ToGoal(transform.position).ToVec3(),
            SelfVel = velLocal.ToVec3(),
            BallPos = env.ToGoal(env.ball.position).ToVec3(),
            GoaliePos = env.ToGoal(goalie.position).ToVec3(),
            GoalieVel = (goalieAgent != null ? goalieAgent.VelLocal : Vector3.zero).ToVec3(),
            GoalieDived = goalieAgent != null && goalieAgent.HasDived,
            StepsLeft = kick.MaxApproachSteps - kick.StepsElapsed,
        };
        bot.Decide(view, botActions);
        BotBridge.CopyTo(botActions, actionsOut);

        // 3단계(A) 씬: 봇의 부호 있는 조준을 (방향 이산 행동, 크기 연속 행동)으로 나눠 넣음 → OnActionReceived에서 같은 값으로 복원
        var d = actionsOut.DiscreteActions;
        if (d.Length > 0)
        {
            float signedAim = botActions[ShooterAct.AimZ];
            d[ShooterSide.Branch] = ShooterSide.SideOf(signedAim);
            var c = actionsOut.ContinuousActions;                              // 구조체 속성이라 지역 변수로 받아서 씀
            c[ShooterAct.AimZ] = ShooterSide.MagnitudeActOf(signedAim);
        }
    }

    // 킥 확정 순간의 조준 선택 기록 (TensorBoard: Aim/*). 2단계(연속)·3단계(이산) 모두 같은 기준으로 비교 가능
    void RecordAimChoice()
    {
        var stats = Academy.Instance.StatsRecorder;
        float z = kick.LockedAimSide;                                           // 확정된 조준 좌우 (m)
        float keeperZ = env.ToGoal(goalie.position).z;                          // 확정 순간 키퍼 위치 (m)
        stats.Add("Aim/PositiveZ", z > 0f ? 1f : 0f);                           // +Z 쪽을 고른 비율
        stats.Add("Aim/AbsZ", Mathf.Abs(z));                                    // 얼마나 구석으로 (m)
        stats.Add("Aim/OutsidePost", Mathf.Abs(z) > BotSpec.GoalHalfWidth ? 1f : 0f);   // 골대 밖 조준 비율
        if (Mathf.Abs(keeperZ) >= 0.3f)                                         // 키퍼가 한쪽에 치우쳐 있을 때만
            stats.Add("Aim/AwayFromKeeper", Mathf.Sign(z) != Mathf.Sign(keeperZ) ? 1f : 0f);   // 키퍼 반대쪽을 고른 비율
    }

    // 물리 스텝마다: 정한 속도로 이동, realism_env=1이면 독립 상체 페인트 각도를 반영
    void FixedUpdate()
    {
        if (velLocal.sqrMagnitude > 1e-6f)
        {
            Vector3 faceDir = env.RealismEnabled
                ? Quaternion.Euler(0f, feintYawDeg, 0f) * velLocal
                : velLocal;
            Face(faceDir);
        }
        transform.position += env.goalCenter.TransformDirection(velLocal) * Time.fixedDeltaTime;
    }

    void Face(Vector3 dirLocal) =>
        transform.rotation = Quaternion.LookRotation(env.goalCenter.TransformDirection(dirLocal.normalized));

    void OnEpisodeEnded(KickResult r, Vector3 hitLocal, float time)
    {
        if (r == KickResult.Goal) goals++; else if (r == KickResult.Save) saves++; else misses++;
        int n = goals + saves + misses;
        Debug.Log($"[Shooter] #{n} {r} z={hitLocal.z:F2} y={hitLocal.y:F2} t={time:F2}s 발사 후 {(env.Kicked ? time - env.KickTime : -1f):F2}s  골 {(float)goals / n:P0} 선방 {(float)saves / n:P0} 밖 {(float)misses / n:P0}");
        // 학습 보상에는 접근 보상이 섞이므로 진짜 결과는 따로 기록 (TensorBoard: Outcome/*)
        var stats = Academy.Instance.StatsRecorder;
        stats.Add("Outcome/Goal", r == KickResult.Goal ? 1f : 0f);
        stats.Add("Outcome/Save", r == KickResult.Save ? 1f : 0f);
        stats.Add("Outcome/Miss", r == KickResult.Miss && !timedOut ? 1f : 0f);
        stats.Add("Outcome/Timeout", timedOut ? 1f : 0f);
        // 마지막 스텝 보상은 정확히 ±1 (SetReward는 이 스텝 보상만 덮어씀 → 앞 스텝 접근 보상은 유지, 자기 대전 승패 판정에 안전)
        SetReward(r == KickResult.Goal ? 1f : -1f);
        EndEpisode();                    // → 곧바로 OnEpisodeBegin이 불려 다음 판
    }

    void OnDestroy() { if (env != null) env.EpisodeEnded -= OnEpisodeEnded; }
}
