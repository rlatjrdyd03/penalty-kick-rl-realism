using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>
    /// 학습용 키퍼 봇 · 보통: (0.24초 늦게 보이는) 공의 좌우 위치를 따라 골라인 위를 좌우로만 움직인다. 다이브는 안 한다.
    /// </summary>
    public sealed class FollowBallGoalie : IGoalieBot
    {
        readonly float gain;        // 비례 계수: 거리 1 m 차이에 좌우이동 값을 얼마나 줄지
        readonly float margin;      // 포스트에서 이만큼 안쪽까지만 따라감 (m)
        readonly float deadZone;    // 이 거리 이하 차이는 무시 (제자리 떨림 방지, m)

        public FollowBallGoalie(float gain = 1.0f, float margin = 0.5f, float deadZone = 0.05f)
        {
            if (gain <= 0f) throw new ArgumentOutOfRangeException(nameof(gain), "0보다 커야 합니다.");
            if (margin < 0f || margin >= BotSpec.GoalHalfWidth)
                throw new ArgumentOutOfRangeException(nameof(margin), "0 이상, 골대 반폭 미만이어야 합니다.");
            if (deadZone < 0f) throw new ArgumentOutOfRangeException(nameof(deadZone), "0 이상이어야 합니다.");
            this.gain = gain;
            this.margin = margin;
            this.deadZone = deadZone;
        }

        public string Name => "train_goalie_follow_ball";

        public void ResetEpisode() { }      // 판마다 기억할 것이 없음

        public void Decide(in GoalieView view, float[] actions)
        {
            if (actions == null || actions.Length != GoalieAct.Size)
                throw new ArgumentException($"키퍼 행동 배열은 길이 {GoalieAct.Size}여야 합니다.");

            float limit = BotSpec.GoalHalfWidth - margin;                 // 따라갈 수 있는 최대 좌우 위치
            float targetZ = Math.Max(-limit, Math.Min(limit, view.BallPos.Z)); // 공 좌우 위치를 골대 안쪽으로 자름
            float diff = targetZ - view.SelfPos.Z;                        // 가야 할 거리 (+면 오른쪽)

            float lateral = Math.Abs(diff) <= deadZone ? 0f : diff * gain; // 충분히 가까우면 멈춤
            actions[GoalieAct.Lateral] = Math.Max(-1f, Math.Min(1f, lateral)); // −1~1로 자름

            actions[GoalieAct.DiveY] = 0f;          // 다이브 안 하므로 의미 없음
            actions[GoalieAct.DiveZ] = 0f;
            actions[GoalieAct.DiveStart] = -1f;     // 다이브 절대 안 함
        }
    }
}
