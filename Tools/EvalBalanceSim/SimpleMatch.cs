using System;
using System.Collections.Generic;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Evaluation;

namespace PenaltyKick.Tools.EvalBalance
{
    /// <summary>
    /// Unity 없이 평가용 봇 두 개를 붙여 보는 단순 경기.
    /// 봇 코드(GapShooter, PredictiveGoalie)와 공 발사 계산(ShotLaunch)은 저장소 코드를 그대로 쓰고,
    /// 몸의 움직임·선방 판정만 단순하게 흉내 낸다. Unity 결과와 똑같지는 않으며 "시작값 잡기"용이다.
    /// </summary>
    public sealed class SimConfig
    {
        // ---- J3에서 정할 값 (지금 BotSpec에서 0) ----
        public float ShooterRunSpeed = 5f;        // 슈터 최대 달리기 속도 m/s
        public float GoalieLateralSpeed = 2.5f;   // 키퍼 최대 좌우 속도 m/s
        // ---- 단순화한 키퍼 몸 ----
        public float GoalieReach = 1.0f;          // 몸 중심에서 이 거리(+공 반지름) 안을 지나면 선방 (m)
        public float GoalieCenterHeight = 1.0f;   // 서 있을 때 몸 중심 높이 (m)
        // ---- 평가용 봇 조정값 (RuleBots.md 6번 표) ----
        public float DiveHeightJitter = PredictiveGoalie.DefaultHeightJitter;   // 예측형 키퍼: 다이브 높이 1.22 ± 이 값 (판마다)
        public float DiveDistance = PredictiveGoalie.DefaultDiveDistance;   // 예측형 키퍼: 슈터–공 거리 ≤ 이 값이면 다이브 (0.7 m)
        public float Margin = 0.5f;               // 빈 곳 슈터: 포스트 안쪽 여유
        public float AimHeight = 0.5f;            // 빈 곳 슈터: 노릴 높이
        public float Power = 0.875f;              // 빈 곳 슈터: 세기 비율
        public float ApproachAngle = 30f;         // 빈 곳 슈터: 사선 접근 각도
        public bool RandomApproachSide = true;    // 빈 곳 슈터: 판마다 들어오는 쪽(±30°) 무작위 (팀 결정 2026-11-19)
        // ---- 경기 규칙 ----
        public bool KickTimeout = true;           // 1.6초(40결정) 안에 킥 확정 못 하면 판 종료, Miss로 셈 (팀 결정)
        // ---- J3 몸 방향 정의 비교용 ----
        public bool FacingTurnsToAimAtLock = false; // true: 킥 확정 순간 몸을 슛 목표 쪽으로 돌린다고 가정

        public SimConfig Clone() => (SimConfig)MemberwiseClone();
    }

    public struct StartPos
    {
        public int Episode;
        public float ShooterX, ShooterZ, GoalieX, GoalieZ;
    }

    public enum Outcome { Goal, Save, Miss, Timeout }   // Timeout = 킥 확정 시간 초과, 팀 규칙상 Miss로 셈

    public struct EpisodeLog
    {
        public int Episode;
        public Outcome Result;
        public float ShotY, ShotZ;                 // 고정된 슛 목표 (m)
        public bool Dived;
        public float DiveY, DiveZ;                 // 다이브 목표 (m)
        public float DiveStartRel;                 // 다이브 시작 − 발사 시각 (s), 음수면 발사 전
        public int ShotSide, DiveSide;             // −1 / +1
        public int ApproachSide;                   // 슈터가 들어온 쪽 (+1: +Z 쪽에서, −1: −Z 쪽에서)
        public bool ShooterUsedFallback;           // 키퍼가 안 움직여서 무작위 쪽을 썼는지
        public float KickTime;                     // 발사 시각 (s, 판 시작부터)
        public float GapAtBall;                    // 공이 키퍼 앞을 지날 때 키퍼 몸 중심과의 거리 (m)
    }

    public static class SimpleMatch
    {
        const float Dt = BotSpec.PhysicsDt;                      // 0.02 s
        const int StepsPerDecision = 2;                          // 25 Hz 결정
        const int KickDelayDecisions = 3;                        // 0.12 s
        const int KickTimeoutDecisions = 40;                     // 1.6 s (KickController와 같음: 40번째 결정까지 확정 못 하면)
        const float MaxEpisodeTime = 10f;

        struct Snapshot   // 키퍼가 6스텝 늦게 보는 세상
        {
            public Vec3 Self, SelfVel, Shooter, ShooterVel, Facing, Ball, BallVel;
            public bool Kicked;
        }

        public static EpisodeLog Play(SimConfig c, StartPos s, GapShooter shooterBot, PredictiveGoalie goalieBot)
        {
            shooterBot.ResetEpisode();
            goalieBot.ResetEpisode();
            var log = new EpisodeLog { Episode = s.Episode, Result = Outcome.Timeout, DiveStartRel = float.NaN, KickTime = float.NaN,
                                       ApproachSide = shooterBot.ApproachSide };

            // 상태
            double shX = s.ShooterX, shZ = s.ShooterZ, shVx = 0, shVz = 0;
            double fX = BotSpec.PenaltySpotX - shX, fZ = 0 - shZ;   // 처음엔 공을 봄
            Norm(ref fX, ref fZ);
            var ball = new Vec3(BotSpec.PenaltySpotX, BotSpec.BallRadius, 0f);
            double bx = ball.X, by = ball.Y, bz = ball.Z, bvx = 0, bvy = 0, bvz = 0;
            bool kicked = false, locked = false;
            int launchDecision = -1;
            float lockAimY = 0, lockAimZ = 0, lockPower = 0;

            double gX = s.GoalieX, gZ = s.GoalieZ, gVz = 0;            // 키퍼 발밑
            double pY = c.GoalieCenterHeight, pZ = gZ;                 // 키퍼 몸 중심 (y, z)
            double pVy = 0, pVz = 0;
            bool dived = false;
            double diveY = 0, diveZ = 0;

            var delay = new Queue<Snapshot>();
            var shAct = new float[ShooterAct.Size];
            var gkAct = new float[GoalieAct.Size];

            int maxSteps = (int)(MaxEpisodeTime / Dt);
            for (int step = 0; step < maxSteps; step++)
            {
                double t = step * Dt;
                if (step % StepsPerDecision == 0)
                {
                    int decision = step / StepsPerDecision;

                    // ---- 키퍼가 볼 6스텝 전 세상 (지연 큐) ----
                    var now = new Snapshot
                    {
                        Self = V(gX, 0, gZ), SelfVel = V(0, 0, gVz),
                        Shooter = V(shX, 0, shZ), ShooterVel = V(shVx, 0, shVz), Facing = V(fX, 0, fZ),
                        Ball = V(bx, by, bz), BallVel = V(bvx, bvy, bvz), Kicked = kicked,
                    };
                    if (delay.Count == 0) for (int i = 0; i < BotSpec.GoalieDelaySteps; i++) delay.Enqueue(now);
                    delay.Enqueue(now);
                    var old = delay.Dequeue();

                    // ---- 슈터 결정 (지연 없음) ----
                    var sv = new ShooterView
                    {
                        SelfPos = V(shX, 0, shZ), SelfVel = V(shVx, 0, shVz), BallPos = V(bx, by, bz),
                        GoaliePos = V(gX, 0, pZ), GoalieVel = V(0, pVy, dived ? pVz : gVz), GoalieDived = dived,
                        StepsLeft = (maxSteps - step) / StepsPerDecision,
                    };
                    shooterBot.Decide(sv, shAct);

                    // ---- 키퍼 결정 (지연된 값 + 내 다이브 여부만 현재) ----
                    var gv = new GoalieView
                    {
                        SelfPos = old.Self, SelfVel = old.SelfVel,
                        ShooterPos = old.Shooter, ShooterVel = old.ShooterVel, ShooterFacing = old.Facing,
                        BallPos = old.Ball, BallVel = old.BallVel, BallKicked = old.Kicked, HasDived = dived,
                    };
                    goalieBot.Decide(gv, gkAct);

                    // ---- 킥 상태 머신: 공 0.3 m 안 → 목표·세기 고정 → 3결정(0.12 s) 뒤 발사 ----
                    double ddx = bx - shX, ddz = bz - shZ;
                    if (!locked && Math.Sqrt(ddx * ddx + ddz * ddz) <= BotSpec.KickReach)
                    {
                        locked = true;
                        lockAimY = shAct[ShooterAct.AimY]; lockAimZ = shAct[ShooterAct.AimZ]; lockPower = shAct[ShooterAct.Power];
                        launchDecision = decision + KickDelayDecisions;
                        log.ShooterUsedFallback = Math.Abs(sv.GoalieVel.Z) < 0.1f;   // GapShooter의 stillSpeed 기본값
                        if (c.FacingTurnsToAimAtLock)
                        {
                            fX = BotSpec.GoalLineX - bx; fZ = ActionScale.ActToAimSide(lockAimZ) - bz;
                            Norm(ref fX, ref fZ);
                        }
                    }
                    else if (!locked && c.KickTimeout && decision + 1 >= KickTimeoutDecisions)
                    {
                        log.Result = Outcome.Timeout;              // 1.6초 안에 킥 확정 못 함 → 판 종료 (Miss로 셈)
                        return log;
                    }
                    if (locked && !kicked && decision == launchDecision)
                    {
                        var shot = ShotLaunch.FromActions(V(bx, by, bz), lockAimY, lockAimZ, lockPower);
                        bvx = shot.Velocity.X; bvy = shot.Velocity.Y; bvz = shot.Velocity.Z;
                        kicked = true;
                        log.KickTime = (float)t;
                        log.ShotY = shot.TargetY; log.ShotZ = shot.TargetZ;
                        log.ShotSide = Math.Sign(shot.TargetZ);
                        if (dived) log.DiveStartRel = log.DiveStartRel - (float)t;   // 발사 전 다이브: 음수로 바꿈
                    }

                    // ---- 슈터 이동 (속도 즉시 반영, 몸 방향 = 움직이는 방향) ----
                    shVx = ActionScaleRun(shAct[ShooterAct.MoveX], c); shVz = ActionScaleRun(shAct[ShooterAct.MoveZ], c);
                    if (kicked || locked) { shVx = 0; shVz = 0; }
                    double sp = Math.Sqrt(shVx * shVx + shVz * shVz);
                    if (sp > 0.05) { fX = shVx / sp; fZ = shVz / sp; }

                    // ---- 키퍼: 좌우 이동 또는 다이브 시작 ----
                    if (!dived && gkAct[GoalieAct.DiveStart] > 0f)
                    {
                        dived = true;
                        diveY = ActionScale.ActToDiveHeight(gkAct[GoalieAct.DiveY]);
                        diveZ = ActionScale.ActToDiveSide(gkAct[GoalieAct.DiveZ]);
                        log.Dived = true; log.DiveY = (float)diveY; log.DiveZ = (float)diveZ;
                        log.DiveSide = Math.Sign(diveZ);
                        log.DiveStartRel = kicked ? (float)(t - log.KickTime) : (float)t;   // 발사 전이면 발사 때 고침
                        gVz = 0;
                        double ey = diveY - pY, ez = diveZ - pZ, el = Math.Sqrt(ey * ey + ez * ez);
                        if (el > 1e-6) { pVy = ey / el * BotSpec.MaxDiveSpeed; pVz = ez / el * BotSpec.MaxDiveSpeed; }
                    }
                    if (!dived) gVz = Math.Max(-1f, Math.Min(1f, gkAct[GoalieAct.Lateral])) * c.GoalieLateralSpeed;
                }

                // ---- 물리 한 스텝 ----
                shX += shVx * Dt; shZ += shVz * Dt;

                double pPrevY = pY, pPrevZ = pZ;
                if (!dived)
                {
                    gZ = Clamp(gZ + gVz * Dt, BotSpec.GoalHalfWidth);
                    pZ = gZ;
                }
                else
                {
                    double ry = diveY - pY, rz = diveZ - pZ, rl = Math.Sqrt(ry * ry + rz * rz);
                    double move = BotSpec.MaxDiveSpeed * Dt;
                    if (rl <= move) { pY = diveY; pZ = diveZ; pVy = pVz = 0; }
                    else { pY += ry / rl * move; pZ += rz / rl * move; }
                }

                if (!kicked) continue;
                double pbx = bx, pby = by, pbz = bz;
                bvy -= BotSpec.Gravity * Dt;                            // Unity와 같은 순서: 속도 → 위치
                bx += bvx * Dt; by += bvy * Dt; bz += bvz * Dt;

                // 공이 키퍼 앞(키퍼 x)을 지나는 순간 선방 판정
                if (pbx < gX && bx >= gX)
                {
                    double f = (gX - pbx) / (bx - pbx);
                    double cy = pby + (by - pby) * f, cz = pbz + (bz - pbz) * f;
                    double ky = pPrevY + (pY - pPrevY) * f, kz = pPrevZ + (pZ - pPrevZ) * f;
                    double gap = Math.Sqrt((cy - ky) * (cy - ky) + (cz - kz) * (cz - kz));
                    log.GapAtBall = (float)gap;
                    if (gap <= c.GoalieReach + BotSpec.BallRadius) { log.Result = Outcome.Save; return log; }
                }
                // 골라인 통과: 골대 안이면 Goal, 아니면 Miss (기둥 맞음 포함)
                if (pbx < BotSpec.GoalLineX && bx >= BotSpec.GoalLineX)
                {
                    double f = (BotSpec.GoalLineX - pbx) / (bx - pbx);
                    double cy = pby + (by - pby) * f, cz = pbz + (bz - pbz) * f;
                    bool inside = Math.Abs(cz) <= BotSpec.GoalHalfWidth - BotSpec.BallRadius
                                  && cy <= BotSpec.GoalHeight - BotSpec.BallRadius && cy >= 0;
                    log.Result = inside ? Outcome.Goal : Outcome.Miss;
                    return log;
                }
            }
            return log;
        }

        static double ActionScaleRun(float a, SimConfig c) => Math.Max(-1f, Math.Min(1f, a)) * c.ShooterRunSpeed;
        static Vec3 V(double x, double y, double z) => new Vec3((float)x, (float)y, (float)z);
        static double Clamp(double v, double lim) => Math.Max(-lim, Math.Min(lim, v));
        static void Norm(ref double x, ref double z)
        {
            double l = Math.Sqrt(x * x + z * z);
            if (l > 1e-9) { x /= l; z /= l; } else { x = 1; z = 0; }
        }
    }
}
