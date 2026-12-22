using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>
    /// 학습용 키퍼 봇 · 쉬움: 가운데 서 있다가, 공이 차인 걸 보면 이번 판에 미리 정한 무작위 지점으로 다이브한다.
    /// 키퍼는 0.24초 늦게 보므로 실제로는 킥보다 늦게 뛴다 (쉬운 봇이라 의도된 동작).
    /// </summary>
    public sealed class RandomDiveGoalie : IGoalieBot
    {
        readonly Random rng;            // 시드를 받은 난수 → 같은 시드면 같은 다이브 순서
        float targetY, targetZ;         // 이번 판의 다이브 목표 (실제 값, m)

        public RandomDiveGoalie(int seed)
        {
            rng = new Random(seed);
            ResetEpisode();
        }

        public string Name => "train_goalie_random_dive";

        public void ResetEpisode()
        {
            // 판마다 골대 안 아무 지점이나 하나 고른다 (좌우·높이 모두 고르게)
            targetZ = (float)(rng.NextDouble() * 2.0 - 1.0) * BotSpec.GoalHalfWidth;
            targetY = (float)rng.NextDouble() * BotSpec.GoalHeight;
        }

        public void Decide(in GoalieView view, float[] actions)
        {
            if (actions == null || actions.Length != GoalieAct.Size)
                throw new ArgumentException($"키퍼 행동 배열은 길이 {GoalieAct.Size}여야 합니다.");

            actions[GoalieAct.Lateral] = 0f;                              // 좌우로는 안 움직임
            actions[GoalieAct.DiveY] = ActionScale.DiveHeightToAct(targetY);  // 다이브 방향은 늘 이번 판 목표
            actions[GoalieAct.DiveZ] = ActionScale.DiveSideToAct(targetZ);

            bool shouldDive = view.BallKicked && !view.HasDived;          // 킥을 봤고 아직 안 뛰었으면
            actions[GoalieAct.DiveStart] = shouldDive ? 1f : -1f;
        }
    }
}
