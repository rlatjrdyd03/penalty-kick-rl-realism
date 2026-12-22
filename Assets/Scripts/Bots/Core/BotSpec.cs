using System;

namespace PenaltyKick.Bots
{
    /// <summary>경기 규격과 몸의 한계. 숫자는 모두 이곳에서만 고친다.</summary>
    public static class BotSpec
    {
        // 경기장 좌표 (팀원 A 경기장 기준): 골라인 x = 0, 공 x = −11, 슛 방향 +X, 왼쪽 −Z / 오른쪽 +Z
        public const float GoalLineX = 0f;          // 골라인 x
        public const float PenaltySpotX = -11f;     // 페널티 지점(공) x
        public const float ShootDirX = 1f;          // 슛 방향: +X (슈터 → 골대). 공 뒤 = −X 쪽

        public const float GoalHalfWidth = 3.66f;   // 골대 좌우 반폭 (z: −3.66 ~ +3.66 m)
        public const float GoalHeight = 2.44f;      // 골대 높이 (y: 0 ~ 2.44 m)

        // 슛 목표 범위: 골대 밖도 노릴 수 있게 골대보다 넓게
        public const float AimHalfWidth = 4.5f;     // 슛 목표 좌우 (z: −4.5 ~ +4.5 m)
        public const float AimMaxHeight = 3.0f;     // 슛 목표 높이 (y: 0 ~ 3.0 m)

        public const float MaxShotSpeed = 27f;      // 슛 최대 속도 m/s
        public const float MaxDiveSpeed = 6.7f;     // 다이브 속도 m/s

        // TODO(박진성, J3): 값 채우기. 0이면 행동값과 상관없이 움직이지 않음
        public const float ShooterMaxRunSpeed = 5f;     // 슈터 최대 달리기 속도 m/s
        public const float GoalieMaxLateralSpeed = 2.5f;  // 키퍼 최대 좌우 이동 속도 m/s

        // 공 물리 (ShotLaunch가 사용, A2 공 Rigidbody 설정과 같아야 함)
        public const float BallRadius = 0.11f;      // 공 반지름 m (공 시작 중심 높이 y = 0.11)
        public const float Gravity = 9.81f;         // 중력 가속도 m/s² (Unity 기본 Physics.gravity = (0, −9.81, 0))
        public const float PhysicsDt = 0.02f;       // 물리 한 스텝 s (Unity 기본 Fixed Timestep, 결정 1번 = 물리 2스텝)
        public const float BallLinearDamping = 0f;  // 공 Rigidbody Linear Damping. A2에서 바꾸면 여기도 같이 바꿈

        public const int DecisionHz = 25;           // 0.04초마다 결정
        public const int GoalieDelaySteps = 6;      // 키퍼 관측 지연 0.24초 = 6스텝
        public const float KickReach = 0.3f;        // 공 0.3 m 안이면 킥 확정 (0.12초 뒤 발사, J4)

        // ── 균형 수정 (11/29 팀 합의, 실제 페널티킥 연구 근거) ─────────────────────────
        // 슈터가 보는 키퍼 정보(위치·속도·다이브 여부) 지연: 키퍼와 같은 6스텝 = 0.24초 (11/30 동현 제안: 두 선수에 같은 인간 한계).
        // 킥 확정 → 발사 0.12초까지 더하면 공에 닿는 순간 기준 약 0.36초 전 정보 (키커 전환 한계 300~400 ms 안)
        public const int ShooterKeeperDelaySteps = GoalieDelaySteps;

        // 슛 실행 오차: 표준편차(m) = 기준값 × (속력 / 18 m/s)^지수. 0으로 두면 오차 없음
        // 좌우: 골대 안쪽 50 cm 노린 땅볼이 18 m/s면 약 90%, 30 m/s면 약 76% 골대 안 → σ ≈ 0.40 m → 0.70 m (Bowtell 등)
        // 높이: 분산이 속도의 약 4.1제곱으로 커짐 (같은 연구). 기준값 0.15 m는 "빠른 땅볼도 50 cm 넘게 뜸"에서 잡은 추정
        public const float ShotNoiseRefSpeed = 18f;
        public const float ShotNoiseSideAtRef = 0.40f;
        public const float ShotNoiseSideExp = 1.15f;
        public const float ShotNoiseHeightAtRef = 0.15f;
        public const float ShotNoiseHeightExp = 2.06f;

        // 다이브: 몸(판정 구 중심)은 다이브 방향으로 최대 1.8 m를 0.6초에 걸쳐 이동하고, 팔이 최대 0.3 m 더 뻗는다.
        // 골대 중앙에서 시작하면 다이브 0.5초 뒤 약 2.75 m, 끝까지 3.1 m에 닿음
        // (실제: 킥 후 다이브 2.6~2.9 m, 킥 전 다이브 3.0~3.2 m, 측면 다이브 최소 0.6초)
        public const float DiveBodyMax = 1.8f;
        public const float DiveTime = 0.6f;
        public const float DiveArmReach = 0.3f;
        public const float DiveMinCenterHeight = 0.3f;   // 판정 구 중심이 이보다 낮아지지 않음 (땅에 박힘 방지)
    }

    /// <summary>행동 배열에서 각 값의 자리 (팀 약속 순서).</summary>
    public static class ShooterAct
    {
        public const int MoveX = 0, MoveZ = 1, AimY = 2, AimZ = 3, Power = 4;
        public const int Size = 5;
    }

    /// <summary>
    /// 3단계(A): 슈터의 좌우 선택 이산 행동 (branch 0, 크기 2).
    /// Behavior Parameters에 이산 branch가 있으면 연속 AimZ는 "얼마나 구석으로"(크기 0~1)만 뜻하고,
    /// 방향(−Z/+Z)은 이 이산 행동이 정한다. branch가 없으면 기존처럼 연속 AimZ 하나가 부호까지 정한다.
    /// 두 방식 모두 KickController에는 같은 "부호 있는 AimZ 행동값(−1~1)"이 들어가므로 판정·기록(shot_z)은 그대로다.
    /// </summary>
    public static class ShooterSide
    {
        public const int Branch = 0;           // DiscreteActions 자리
        public const int BranchSize = 2;       // Behavior Parameters의 Branch 0 Size
        public const int NegativeZ = 0, PositiveZ = 1;

        static float Clamp(float v) => Math.Max(-1f, Math.Min(1f, v));

        /// <summary>좌우 선택 + 크기 행동값(−1~1) → 부호 있는 AimZ 행동값(−1~1). 크기 −1 = 가운데(0 m), +1 = 끝(4.5 m).</summary>
        public static float ToSignedAim(int side, float magnitudeAct)
        {
            float m = (Clamp(magnitudeAct) + 1f) * 0.5f;
            return side == PositiveZ ? m : -m;
        }

        /// <summary>부호 있는 AimZ 행동값 → (좌우 선택, 크기 행동값). 규칙 봇이 Heuristic에서 이산 행동을 채울 때 쓴다.</summary>
        public static int SideOf(float signedAimAct) => signedAimAct >= 0f ? PositiveZ : NegativeZ;
        public static float MagnitudeActOf(float signedAimAct) => Math.Abs(Clamp(signedAimAct)) * 2f - 1f;
    }

    public static class GoalieAct
    {
        public const int Lateral = 0, DiveY = 1, DiveZ = 2, DiveStart = 3;
        public const int Size = 4;
    }

    /// <summary>
    /// 실제 값(m, m/s) ↔ 행동값(−1~1) 변환. 봇과 에이전트가 같이 쓴다.
    /// 슛 목표(Aim)는 골대보다 넓게(좌우 ±4.5 m, 높이 0~3.0 m), 다이브 목표(Dive)는 골대 크기.
    /// </summary>
    public static class ActionScale
    {
        static float Clamp(float v) => Math.Max(-1f, Math.Min(1f, v));

        // 슛 목표 높이 0~3.0 m ↔ −1~1
        public static float AimHeightToAct(float y) => Clamp(2f * y / BotSpec.AimMaxHeight - 1f);
        public static float ActToAimHeight(float a) => (Clamp(a) + 1f) * 0.5f * BotSpec.AimMaxHeight;

        // 슛 목표 좌우 −4.5~4.5 m ↔ −1~1
        public static float AimSideToAct(float z) => Clamp(z / BotSpec.AimHalfWidth);
        public static float ActToAimSide(float a) => Clamp(a) * BotSpec.AimHalfWidth;

        // 다이브 목표 높이 0~2.44 m ↔ −1~1
        public static float DiveHeightToAct(float y) => Clamp(2f * y / BotSpec.GoalHeight - 1f);
        public static float ActToDiveHeight(float a) => (Clamp(a) + 1f) * 0.5f * BotSpec.GoalHeight;

        // 다이브 목표 좌우 −3.66~3.66 m ↔ −1~1
        public static float DiveSideToAct(float z) => Clamp(z / BotSpec.GoalHalfWidth);
        public static float ActToDiveSide(float a) => Clamp(a) * BotSpec.GoalHalfWidth;

        // 슛 세기 0~27 m/s ↔ −1~1
        public static float SpeedToAct(float s) => Clamp(2f * s / BotSpec.MaxShotSpeed - 1f);
        public static float ActToSpeed(float a) => (Clamp(a) + 1f) * 0.5f * BotSpec.MaxShotSpeed;

        // 이동 −1~1 → 실제 속도 (월드 좌표 축 방향 성분, m/s)
        public static float ActToRunSpeed(float a) => Clamp(a) * BotSpec.ShooterMaxRunSpeed;          // 슈터 MoveX·MoveZ
        public static float ActToLateralSpeed(float a) => Clamp(a) * BotSpec.GoalieMaxLateralSpeed;   // 키퍼 Lateral
    }

    /// <summary>Unity 없이도 쓰는 작은 3차원 벡터 (UnityEngine.Vector3 대신).</summary>
    /// <summary>슛 실행 오차 (속도가 빠를수록 큼). 엔진과 무관한 순수 계산이라 테스트에서 그대로 쓴다.</summary>
    public static class ShotNoise
    {
        public static float SideSigma(float speed) => Sigma(speed, BotSpec.ShotNoiseSideAtRef, BotSpec.ShotNoiseSideExp);
        public static float HeightSigma(float speed) => Sigma(speed, BotSpec.ShotNoiseHeightAtRef, BotSpec.ShotNoiseHeightExp);

        static float Sigma(float speed, float atRef, float exp)
            => speed <= 0f ? 0f : atRef * (float)Math.Pow(speed / BotSpec.ShotNoiseRefSpeed, exp);

        /// <summary>표준정규분포 표본 (Box–Muller)</summary>
        public static float Gaussian(Random rng)
        {
            double u1 = 1.0 - rng.NextDouble();             // (0, 1] → log(0) 방지
            double u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        /// <summary>조준(골라인 위 높이·좌우, m)에 오차를 더한 실제 목표. 높이는 0 아래로 내려가지 않음</summary>
        public static void Apply(float aimY, float aimZ, float speed, Random rng, out float y, out float z)
        {
            z = aimZ + SideSigma(speed) * Gaussian(rng);
            y = Math.Max(0f, aimY + HeightSigma(speed) * Gaussian(rng));
        }
    }

    /// <summary>다이브 진행 (시작 후 지난 시간 → 몸 이동 거리, 팔 뻗은 길이).</summary>
    public static class DiveProfile
    {
        static float Frac(float elapsed) => Math.Max(0f, Math.Min(1f, elapsed / BotSpec.DiveTime));

        /// <summary>몸(판정 구 중심)이 다이브 방향으로 간 거리. 목표까지 거리(distance)보다 멀리 가지 않음</summary>
        public static float BodyTravel(float elapsed, float distance)
            => Math.Min(Math.Min(distance, BotSpec.DiveBodyMax), BotSpec.DiveBodyMax * Frac(elapsed));

        /// <summary>팔이 다이브 방향으로 더 뻗은 길이</summary>
        public static float ArmExtension(float elapsed) => BotSpec.DiveArmReach * Frac(elapsed);
    }

    /// <summary>
    /// C안(예약 다이브) 환경 실험: 발사 전에 낸 다이브는 "예약"만 하고 몸은 실제 발사 순간부터 움직인다.
    /// 예약은 몸이 안 움직이므로 슈터 관측(키퍼 위치·속도·다이브 여부)에 보이지 않는다.
    /// 발사 후 다이브(예약 없이 발사를 보고 뛰는 경우)는 꺼져 있을 때와 똑같이 바로 시작한다.
    /// 공식 규칙(IFAB 14조)을 옮긴 것이 아니라 우리 환경의 가설이다.
    /// </summary>
    public sealed class DiveGate
    {
        public bool Enabled;                         // false면 예전 그대로 (요청 즉시 다이브)
        public bool Reserved { get; private set; }   // 발사 전에 예약했는지
        public bool Started { get; private set; }    // 몸이 실제로 다이브를 시작했는지
        public float ReserveTime { get; private set; } = -1f;   // 예약 시각 (판 시계), −1 = 예약 안 함
        public float TargetY { get; private set; }
        public float TargetZ { get; private set; }

        public void Reset()
        {
            Reserved = Started = false;
            ReserveTime = -1f;
            TargetY = TargetZ = 0f;
        }

        /// <summary>다이브 행동이 들어옴. 지금 몸을 움직여야 하면 true (판마다 한 번, 예약 후 요청은 무시)</summary>
        public bool Request(bool kicked, float now, float y, float z)
        {
            if (Started || Reserved) return false;
            TargetY = y; TargetZ = z;
            if (Enabled && !kicked) { Reserved = true; ReserveTime = now; return false; }
            Started = true;
            return true;
        }

        /// <summary>발사 순간 호출. 예약이 있으면 그 목표로 지금 다이브 시작 → true</summary>
        public bool OnLaunch()
        {
            if (!Reserved || Started) return false;
            Started = true;
            return true;
        }
    }

    /// <summary>공이 지금 위치·속도 그대로 날아가면 골라인(x = 0)을 어디서 지나는지 (중력 포함, 감쇠 0).</summary>
    public static class GoalLinePredict
    {
        /// <returns>골라인을 앞으로 지나면 true (공이 골라인 뒤에 있고 골대 쪽으로 움직일 때)</returns>
        public static bool Cross(Vec3 pos, Vec3 vel, out float y, out float z)
        {
            y = z = 0f;
            if (!(pos.X < 0f) || !(vel.X > 1e-3f)) return false;
            float t = -pos.X / vel.X;
            y = Math.Max(BotSpec.BallRadius, pos.Y + vel.Y * t - 0.5f * BotSpec.Gravity * t * t);   // 땅 아래면 굴러간 것으로
            z = pos.Z + vel.Z * t;
            return true;
        }

        /// <summary>골대 안인지 (PenaltyEnv의 골 판정과 같은 기준: 공 전체가 들어가야 골)</summary>
        public static bool Inside(float y, float z)
            => Math.Abs(z) < BotSpec.GoalHalfWidth - BotSpec.BallRadius && y < BotSpec.GoalHeight - BotSpec.BallRadius;
    }

    public readonly struct Vec3
    {
        public readonly float X, Y, Z;
        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);
    }
}
