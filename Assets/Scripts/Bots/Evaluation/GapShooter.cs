using System;

namespace PenaltyKick.Bots.Evaluation
{
    /// <summary>
    /// 평가용 '어려움' 슈터 (학습에 절대 쓰지 않음).
    /// 접근: 공 옆 비스듬한 지점을 거쳐 사선으로 공에 다가간다. 들어오는 쪽(+Z/−Z)은 판마다 무작위
    ///       (늘 같은 쪽에서 들어오면 몸 방향을 읽는 키퍼가 판마다 같은 쪽으로만 뛰게 됨, EvalBalanceSim.md).
    /// 킥: 공 0.3 m 안에 들어온 순간 키퍼가 먼저 움직인 반대쪽 낮은 구석을 노린다 (그 순간 결정을 고정).
    ///     키퍼가 안 움직였으면 이번 판에 미리 뽑아 둔 무작위 쪽.
    /// 학습용 코드(Training)는 참조하지 않는다.
    /// </summary>
    public sealed class GapShooter : IShooterBot
    {
        readonly Random rng;
        readonly float approachAngleDeg;   // 사선 접근 각도 (도, 공 바로 뒤 기준, +면 +Z 쪽에서 들어옴)
        readonly bool randomApproachSide;  // true면 판마다 들어오는 쪽을 무작위로 뒤집음
        readonly float margin;             // [0.9 m] 포스트에서 안쪽
        readonly float aimHeight;          // [0.5 m] 노릴 높이
        readonly float powerFraction;      // [0.85~0.90] 세기 비율
        readonly float speedFraction;      // 달리기 속도 비율
        readonly float stillSpeed;         // 키퍼 좌우 속도가 이보다 작으면 "안 움직임" (m/s)

        /// <summary>
        /// 포스트 안쪽 여유 0.9 m (골 중앙에서 2.76 m). J6 슛 오차(세기 87.5%에서 좌우 σ ≈ 0.55 m)를 넣은 뒤
        /// 0.5 m(3.16 m)는 1,000판 중 Miss 196판(20%)으로 실제 페널티(밖 약 6.5%)보다 훨씬 많아서 옮김.
        /// 실제 키커도 대부분 중앙에서 2.5~2.9 m로 찬다. Docs/RuleBots.md 6절.
        /// </summary>
        public const float DefaultMargin = 0.9f;

        const float WaypointDistance = 1.5f;   // 공에서 이만큼 떨어진 비스듬한 지점을 먼저 거침

        int fallbackSide;                  // 키퍼가 가만히 있을 때 쓸 쪽 (−1 또는 +1), 판마다 뽑음
        int lockedSide;                    // 킥 확정 순간 정한 쪽 (0이면 아직 안 정함)
        int approachSide;                  // 이번 판에 들어오는 쪽 (+1이면 approachAngleDeg 그대로, −1이면 뒤집음)

        public GapShooter(int seed, float approachAngleDeg = 30f, float margin = DefaultMargin, float aimHeight = 0.5f,
                          float powerFraction = 0.875f, float speedFraction = 0.7f, float stillSpeed = 0.1f,
                          bool randomApproachSide = true)
        {
            if (approachAngleDeg <= -80f || approachAngleDeg >= 80f)
                throw new ArgumentOutOfRangeException(nameof(approachAngleDeg), "−80~80도 사이여야 합니다.");
            if (margin < 0f || margin >= BotSpec.GoalHalfWidth)
                throw new ArgumentOutOfRangeException(nameof(margin), "0 이상, 골대 반폭 미만이어야 합니다.");
            if (aimHeight < 0f || aimHeight > BotSpec.GoalHeight)
                throw new ArgumentOutOfRangeException(nameof(aimHeight), "0~2.44 m여야 합니다.");
            if (powerFraction < 0f || powerFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(powerFraction), "0 이상 1 이하여야 합니다.");
            if (speedFraction <= 0f || speedFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(speedFraction), "0 초과 1 이하여야 합니다.");
            if (stillSpeed < 0f) throw new ArgumentOutOfRangeException(nameof(stillSpeed), "0 이상이어야 합니다.");

            rng = new Random(seed);
            this.approachAngleDeg = approachAngleDeg;
            this.randomApproachSide = randomApproachSide;
            this.margin = margin;
            this.aimHeight = aimHeight;
            this.powerFraction = powerFraction;
            this.speedFraction = speedFraction;
            this.stillSpeed = stillSpeed;
            ResetEpisode();
        }

        public string Name => "eval_shooter_gap";

        /// <summary>이번 판에 노린 쪽 (−1 왼쪽, +1 오른쪽). 킥 확정 전이면 0.</summary>
        public int LockedSide => lockedSide;

        /// <summary>이번 판에 들어오는 쪽 (+1: approachAngleDeg 그대로, 기본 30°면 +Z 쪽에서 / −1: 반대쪽에서).</summary>
        public int ApproachSide => approachSide;

        public void ResetEpisode()
        {
            fallbackSide = rng.Next(2) == 0 ? -1 : 1;   // 키퍼가 가만히 있을 때 쓸 쪽을 미리 뽑아 둠
            approachSide = randomApproachSide ? (rng.Next(2) == 0 ? -1 : 1) : 1;   // 들어오는 쪽 (노릴 쪽과 따로 뽑음)
            lockedSide = 0;
        }

        public void Decide(in ShooterView view, float[] actions)
        {
            if (actions == null || actions.Length != ShooterAct.Size)
                throw new ArgumentException($"슈터 행동 배열은 길이 {ShooterAct.Size}여야 합니다.");

            float dx = view.BallPos.X - view.SelfPos.X, dz = view.BallPos.Z - view.SelfPos.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            // 1) 이동: 멀면 비스듬한 경유 지점으로, 가까우면 공으로 곧장, 0.3 m 안이면 멈춤
            float moveX = 0f, moveZ = 0f;
            if (dist > BotSpec.KickReach)
            {
                double rad = approachSide * approachAngleDeg * Math.PI / 180.0;
                // 공 뒤 = 슛 방향의 반대쪽 (경기장: 슛 방향 +X → 공 뒤는 −X 쪽)
                float wx = view.BallPos.X - BotSpec.ShootDirX * (float)(Math.Cos(rad) * WaypointDistance);
                float wz = view.BallPos.Z + (float)(Math.Sin(rad) * WaypointDistance);
                float tx = dx, tz = dz;                                                   // 기본: 공으로
                float toWx = wx - view.SelfPos.X, toWz = wz - view.SelfPos.Z;
                float wDist = (float)Math.Sqrt(toWx * toWx + toWz * toWz);
                if (dist > WaypointDistance + 0.2f && wDist > 0.2f) { tx = toWx; tz = toWz; }  // 아직 멀면 경유 지점으로
                float len = (float)Math.Sqrt(tx * tx + tz * tz);
                moveX = tx / len * speedFraction;
                moveZ = tz / len * speedFraction;
            }
            actions[ShooterAct.MoveX] = moveX;
            actions[ShooterAct.MoveZ] = moveZ;

            // 2) 노릴 쪽: 킥 확정 순간(0.3 m 안 첫 스텝)에 정하고 그 판 끝까지 고정
            int side = lockedSide != 0 ? lockedSide : ChooseSide(view);
            if (lockedSide == 0 && dist <= BotSpec.KickReach) lockedSide = side;

            actions[ShooterAct.AimY] = ActionScale.AimHeightToAct(aimHeight);
            actions[ShooterAct.AimZ] = ActionScale.AimSideToAct(side * (BotSpec.GoalHalfWidth - margin));
            actions[ShooterAct.Power] = ActionScale.SpeedToAct(powerFraction * BotSpec.MaxShotSpeed);
        }

        /// <summary>키퍼가 움직인 반대쪽. 안 움직였으면 이번 판의 무작위 쪽.</summary>
        int ChooseSide(in ShooterView view)
        {
            float vz = view.GoalieVel.Z;
            if (vz <= -stillSpeed) return 1;     // 키퍼가 왼쪽(−Z)으로 → 오른쪽을 노림
            if (vz >= stillSpeed) return -1;     // 키퍼가 오른쪽(+Z)으로 → 왼쪽을 노림
            return fallbackSide;
        }
    }
}
