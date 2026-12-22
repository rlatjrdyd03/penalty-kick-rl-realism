using System;

namespace PenaltyKick.Bots.Evaluation
{
    /// <summary>
    /// 평가용 '어려움' 키퍼 (학습에 절대 쓰지 않음).
    /// 다이브 전: 공의 좌우 위치를 따라 골라인 위를 움직인다 (골대 안쪽까지).
    /// 예측: 슈터 몸 방향을 공 위치에서 골라인까지 그대로 늘여 공이 갈 좌우를 예측한다.
    /// 다이브: 슈터와 공 거리가 diveDistance 이하가 되면(또는 공이 이미 차였으면) 예측한 쪽으로 한 번 다이브.
    /// 다이브 높이: 판마다 골대 중간(1.22 m) ± heightJitter(기본 0.3 m) 안에서 무작위 (시드 고정이라 실행마다 같은 순서).
    ///   손 닿는 거리 1.0 m 판정에서는 ±0.3 m까지 득점률이 그대로라(EvalBalanceSim.md) 난이도를 바꾸지 않고 다이브 모습만 다양해진다.
    /// View 값은 모두 에이전트가 넣어 준 0.24초 지연된 값이다.
    /// </summary>
    public sealed class PredictiveGoalie : IGoalieBot
    {
        /// <summary>기본 다이브 거리 0.7 m: 키퍼 몸 크기·속도 값이 어떻게 정해져도 득점률이 가장 안정적 (Docs/EvalBalanceSim.md).</summary>
        public const float DefaultDiveDistance = 0.7f;

        /// <summary>판마다 다이브 높이를 중간에서 이만큼 위아래로 무작위로 바꿈 (m). 0이면 늘 중간.</summary>
        public const float DefaultHeightJitter = 0.3f;

        readonly float diveDistance;   // [0.7 m] 슈터–공 거리가 이 이하면 다이브
        readonly float diveHeight;     // 다이브 높이 (m), 기본 골대 중간 1.22 m
        readonly float margin;         // 포스트에서 이만큼 안쪽까지만 (m)
        readonly float gain;           // 좌우 이동 비례 계수
        readonly float deadZone;       // 이 거리 이하 차이는 무시 (m)
        readonly float heightJitter;   // [0.3 m] 다이브 높이를 판마다 ± 이만큼 바꿈
        readonly Random rng;
        float episodeHeight;           // 이번 판 다이브 높이 (m)

        public PredictiveGoalie(float diveDistance = DefaultDiveDistance, float diveHeight = BotSpec.GoalHeight / 2f,
                                float margin = 0.5f, float gain = 1.0f, float deadZone = 0.05f,
                                float heightJitter = DefaultHeightJitter, int seed = 0)
        {
            if (diveDistance <= 0f) throw new ArgumentOutOfRangeException(nameof(diveDistance), "0보다 커야 합니다.");
            if (diveHeight < 0f || diveHeight > BotSpec.GoalHeight)
                throw new ArgumentOutOfRangeException(nameof(diveHeight), "0~2.44 m여야 합니다.");
            if (margin < 0f || margin >= BotSpec.GoalHalfWidth)
                throw new ArgumentOutOfRangeException(nameof(margin), "0 이상, 골대 반폭 미만이어야 합니다.");
            if (gain <= 0f) throw new ArgumentOutOfRangeException(nameof(gain), "0보다 커야 합니다.");
            if (deadZone < 0f) throw new ArgumentOutOfRangeException(nameof(deadZone), "0 이상이어야 합니다.");
            if (heightJitter < 0f || diveHeight - heightJitter < 0f || diveHeight + heightJitter > BotSpec.GoalHeight)
                throw new ArgumentOutOfRangeException(nameof(heightJitter), "0 이상이고, 다이브 높이 ± 이 값이 0~2.44 m 안이어야 합니다.");
            this.diveDistance = diveDistance;
            this.diveHeight = diveHeight;
            this.margin = margin;
            this.gain = gain;
            this.deadZone = deadZone;
            this.heightJitter = heightJitter;
            rng = new Random(seed);
            episodeHeight = diveHeight;
        }

        public string Name => "eval_goalie_predictive";

        /// <summary>슈터–공 거리가 이 이하면 다이브 (m). Unity 균형 맞추기에서 이 값을 먼저 조정한다.</summary>
        public float DiveDistance => diveDistance;

        /// <summary>이번 판 다이브 높이 (m). ResetEpisode마다 새로 뽑음.</summary>
        public float EpisodeDiveHeight => episodeHeight;

        public void ResetEpisode()
        {
            episodeHeight = diveHeight + (float)(rng.NextDouble() * 2.0 - 1.0) * heightJitter;
        }

        float Limit => BotSpec.GoalHalfWidth - margin;              // 좌우로 갈 수 있는 끝 (기본 3.16 m)
        float Clamp(float z) => Math.Max(-Limit, Math.Min(Limit, z));

        /// <summary>슈터 몸 방향을 공 위치에서 골라인(x = GoalLineX)까지 늘였을 때 닿는 좌우 위치.</summary>
        public float PredictZ(in GoalieView view)
        {
            float fx = view.ShooterFacing.X, fz = view.ShooterFacing.Z;
            if (fx * BotSpec.ShootDirX > 0.1f)                          // 슛 방향(골대 쪽)을 보고 있으면 직선으로 늘임
            {
                float t = (BotSpec.GoalLineX - view.BallPos.X) / fx;    // 골라인까지 가는 데 필요한 배수 (경기장: 11 / fx)
                return Clamp(view.BallPos.Z + fz * t);
            }
            if (fz > 0f) return Limit;                                  // 골대를 거의 안 보면 몸이 기운 쪽 끝
            if (fz < 0f) return -Limit;
            return 0f;
        }

        public void Decide(in GoalieView view, float[] actions)
        {
            if (actions == null || actions.Length != GoalieAct.Size)
                throw new ArgumentException($"키퍼 행동 배열은 길이 {GoalieAct.Size}여야 합니다.");

            // 다이브 방향은 매 스텝 예측해서 채움 (다이브가 시작되는 순간의 값이 쓰임)
            actions[GoalieAct.DiveY] = ActionScale.DiveHeightToAct(episodeHeight);
            actions[GoalieAct.DiveZ] = ActionScale.DiveSideToAct(PredictZ(view));

            float sx = view.ShooterPos.X - view.BallPos.X, sz = view.ShooterPos.Z - view.BallPos.Z;
            float shooterToBall = (float)Math.Sqrt(sx * sx + sz * sz);
            bool shouldDive = !view.HasDived && (shooterToBall <= diveDistance || view.BallKicked);
            actions[GoalieAct.DiveStart] = shouldDive ? 1f : -1f;

            // 좌우 이동: 다이브 전에만 공 좌우 위치를 따라감
            float lateral = 0f;
            if (!view.HasDived && !shouldDive)
            {
                float diff = Clamp(view.BallPos.Z) - view.SelfPos.Z;
                lateral = Math.Abs(diff) <= deadZone ? 0f : diff * gain;
            }
            actions[GoalieAct.Lateral] = Math.Max(-1f, Math.Min(1f, lateral));
        }
    }
}
