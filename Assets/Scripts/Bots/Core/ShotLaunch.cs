using System;

namespace PenaltyKick.Bots
{
    /// <summary>ShotLaunch.Solve의 결과.</summary>
    public readonly struct ShotLaunchResult
    {
        /// <summary>공에 줄 초기 속도 (m/s, 월드 좌표). Unity: rb.linearVelocity = Velocity.ToVector3()</summary>
        public readonly Vec3 Velocity;
        /// <summary>이 세기로 목표에 닿을 수 있는지. false면 가장 멀리 가는 각도로 차고(짧게 떨어짐) Velocity는 그 값.</summary>
        public readonly bool Reachable;
        /// <summary>실제로 노린 높이·좌우 (m). 높이는 공 반지름 아래로 내려가지 않게 자른 값.</summary>
        public readonly float TargetY, TargetZ;
        /// <summary>발사부터 공 중심이 골라인을 지날 때까지 걸리는 시간 (s). 닿지 못하면 float.NaN.</summary>
        public readonly float FlightTime;

        public ShotLaunchResult(Vec3 velocity, bool reachable, float targetY, float targetZ, float flightTime)
        {
            Velocity = velocity; Reachable = reachable; TargetY = targetY; TargetZ = targetZ; FlightTime = flightTime;
        }
    }

    /// <summary>
    /// 공 발사 계산: 슛 목표(골라인 위 높이 y, 좌우 z)와 세기(속력) → 공의 초기 속도 벡터.
    /// 킥(J4)과 공(A2)이 같이 쓴다. Unity에 의존하지 않는 순수 계산이라 EditMode 테스트로 확인할 수 있다.
    ///
    /// 약속
    /// - "목표에 닿는다" = 공 중심이 골라인(x = GoalLineX)을 지날 때 높이·좌우가 목표와 같다.
    /// - 세기 = 초기 속력 |v| (m/s). 방향만 계산으로 정한다.
    /// - 같은 세기로 닿는 각도가 두 개면 낮은(빠른) 쪽을 고른다. 로브 슛은 쓰지 않는다.
    /// - Unity 물리처럼 0.02초 스텝으로 움직인다고 보고 그 오차까지 맞춘다
    ///   (스텝마다 속도에 중력 더하기 → 감쇠 곱하기 → 위치에 속도×dt 더하기).
    /// - 공기 저항·회전(커브)·잔디와의 충돌은 없다고 본다. 목표 높이를 공 반지름 이상으로 자르므로
    ///   감쇠가 0이면 골라인까지 땅에 닿지 않는다.
    /// </summary>
    public static class ShotLaunch
    {
        const int MaxIterations = 12;      // 스텝 오차·감쇠 보정 반복 횟수 상한
        const double Tolerance = 1e-4;     // 골라인에서 목표와의 허용 오차 (m)
        const double MaxSimTime = 10.0;    // 시뮬레이션 최대 시간 (s)

        /// <summary>행동값(−1~1) 그대로 받는 편의 함수. AimY·AimZ·Power는 ShooterAct 자리의 값.</summary>
        public static ShotLaunchResult FromActions(Vec3 ballPos, float aimYAct, float aimZAct, float powerAct)
            => Solve(ballPos, ActionScale.ActToAimHeight(aimYAct), ActionScale.ActToAimSide(aimZAct),
                     ActionScale.ActToSpeed(powerAct));

        /// <param name="ballPos">발사 순간 공 중심 위치 (경기장 좌표, m)</param>
        /// <param name="targetY">골라인에서의 목표 높이 (m). 공 반지름보다 낮으면 반지름으로 올림</param>
        /// <param name="targetZ">골라인에서의 목표 좌우 (m). 골대 밖도 그대로 노림</param>
        /// <param name="speed">초기 속력 (m/s)</param>
        /// <param name="damping">공 Linear Damping (기본 BotSpec 값)</param>
        /// <param name="dt">물리 한 스텝 (s). 0이면 연속(이상적인 포물선)으로 계산</param>
        public static ShotLaunchResult Solve(Vec3 ballPos, float targetY, float targetZ, float speed,
                                             float damping = BotSpec.BallLinearDamping, float dt = BotSpec.PhysicsDt)
        {
            double toGoal = (BotSpec.GoalLineX - ballPos.X) * BotSpec.ShootDirX;
            if (!(toGoal > 1e-3)) throw new ArgumentException("공이 골라인 앞(슛 방향 반대쪽)에 있어야 합니다.", nameof(ballPos));
            if (damping < 0f) throw new ArgumentOutOfRangeException(nameof(damping), "0 이상이어야 합니다.");
            if (dt < 0f) throw new ArgumentOutOfRangeException(nameof(dt), "0 이상이어야 합니다.");

            float ty = Math.Max(targetY, BotSpec.BallRadius);
            float tz = targetZ;
            if (!(speed > 0f)) return new ShotLaunchResult(Vec3.Zero, false, ty, tz, float.NaN);

            // 1) 이상적인 포물선으로 첫 답을 구한 뒤, 2) 스텝·감쇠를 넣어 굴려 보고 빗나간 만큼 노리는 점을 옮겨 다시 푼다.
            double aimY = ty, aimZ = tz;
            Vec3 v = Parabola(ballPos, aimY, aimZ, speed, out bool reachable);
            if (dt == 0f && damping == 0f)
                return new ShotLaunchResult(v, reachable, ty, tz, reachable ? (float)FlightTimeContinuous(ballPos, v) : float.NaN);

            for (int i = 0; i < MaxIterations; i++)
            {
                if (!CrossGoalLine(ballPos, v, damping, dt, out float hy, out float hz, out float t))
                    return new ShotLaunchResult(v, false, ty, tz, float.NaN);
                double ey = ty - hy, ez = tz - hz;
                if (Math.Abs(ey) < Tolerance && Math.Abs(ez) < Tolerance)
                    return new ShotLaunchResult(v, reachable, ty, tz, t);
                aimY += ey; aimZ += ez;
                v = Parabola(ballPos, aimY, aimZ, speed, out reachable);
                if (!reachable) break;
            }
            bool ok = CrossGoalLine(ballPos, v, damping, dt, out float fy, out float fz, out float ft)
                      && Math.Abs(ty - fy) < 0.01 && Math.Abs(tz - fz) < 0.01;
            return new ShotLaunchResult(v, ok, ty, tz, ok ? ft : float.NaN);
        }

        /// <summary>
        /// Unity 물리처럼 스텝으로 굴려서 공 중심이 골라인을 지나는 높이·좌우·시간을 구한다 (스텝 사이는 직선 보간).
        /// 테스트와 시뮬레이션에서도 쓴다. dt = 0이면 연속 포물선(감쇠 무시)으로 계산.
        /// </summary>
        public static bool CrossGoalLine(Vec3 ballPos, Vec3 velocity, float damping, float dt,
                                         out float y, out float z, out float time)
        {
            y = z = time = float.NaN;
            if (dt == 0f)
            {
                double t0 = FlightTimeContinuous(ballPos, velocity);
                if (double.IsNaN(t0)) return false;
                y = (float)(ballPos.Y + velocity.Y * t0 - 0.5 * BotSpec.Gravity * t0 * t0);
                z = (float)(ballPos.Z + velocity.Z * t0);
                time = (float)t0;
                return true;
            }

            double px = ballPos.X, py = ballPos.Y, pz = ballPos.Z;
            double vx = velocity.X, vy = velocity.Y, vz = velocity.Z;
            double keep = Math.Max(0.0, 1.0 - damping * dt);
            int steps = (int)(MaxSimTime / dt);
            for (int k = 1; k <= steps; k++)
            {
                vy -= BotSpec.Gravity * dt;                        // 중력
                vx *= keep; vy *= keep; vz *= keep;                // 감쇠
                double nx = px + vx * dt, ny = py + vy * dt, nz = pz + vz * dt;
                double before = (BotSpec.GoalLineX - px) * BotSpec.ShootDirX;
                double after = (BotSpec.GoalLineX - nx) * BotSpec.ShootDirX;
                if (before > 0 && after <= 0)                      // 이번 스텝에 골라인을 지남
                {
                    double f = before / (before - after);
                    y = (float)(py + (ny - py) * f);
                    z = (float)(pz + (nz - pz) * f);
                    time = (float)((k - 1 + f) * dt);
                    return true;
                }
                px = nx; py = ny; pz = nz;
                if (vx * BotSpec.ShootDirX <= 1e-6) return false;  // 골대 쪽으로 더 못 감
            }
            return false;
        }

        /// <summary>감쇠 없는 연속 포물선에서 골라인까지 걸리는 시간. 골대 쪽으로 안 가면 NaN.</summary>
        static double FlightTimeContinuous(Vec3 ballPos, Vec3 v)
        {
            double toGoal = (BotSpec.GoalLineX - ballPos.X) * BotSpec.ShootDirX;
            double vForward = v.X * BotSpec.ShootDirX;
            return vForward > 1e-9 ? toGoal / vForward : double.NaN;
        }

        /// <summary>
        /// 이상적인 포물선 역산. 수평 거리 D, 높이 차 h, 속력 s일 때 발사각의 tan 값 T는
        /// a·T² − D·T + (a + h) = 0 (a = g·D² / (2·s²)) 의 근이다. 낮은 쪽 근을 쓴다.
        /// 근이 없으면(세기 부족) 그 거리에서 가장 높이 올라가는 각도 T = D / (2a)로 차고 reachable = false.
        /// </summary>
        static Vec3 Parabola(Vec3 ballPos, double aimY, double aimZ, double speed, out bool reachable)
        {
            double dx = BotSpec.GoalLineX - ballPos.X, dz = aimZ - ballPos.Z;
            double d = Math.Sqrt(dx * dx + dz * dz);              // 수평 거리
            double h = aimY - ballPos.Y;                           // 높이 차
            double a = BotSpec.Gravity * d * d / (2.0 * speed * speed);
            double disc = d * d - 4.0 * a * (a + h);
            double tan;
            if (disc >= 0) { tan = (d - Math.Sqrt(disc)) / (2.0 * a); reachable = true; }
            else { tan = d / (2.0 * a); reachable = false; }

            double cos = 1.0 / Math.Sqrt(1.0 + tan * tan);
            double horizontal = speed * cos, vertical = speed * cos * tan;
            return new Vec3((float)(horizontal * dx / d), (float)vertical, (float)(horizontal * dz / d));
        }
    }
}
