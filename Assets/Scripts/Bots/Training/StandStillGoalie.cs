using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>학습용 키퍼 봇 · 쉬움: 가운데 서서 움직이지 않고, 다이브도 하지 않는다.</summary>
    public sealed class StandStillGoalie : IGoalieBot
    {
        public string Name => "train_goalie_standstill";

        public void ResetEpisode() { }              // 기억할 것이 없음

        public void Decide(in GoalieView view, float[] actions)
        {
            if (actions == null || actions.Length != GoalieAct.Size)
                throw new ArgumentException($"키퍼 행동 배열은 길이 {GoalieAct.Size}여야 합니다.");

            actions[GoalieAct.Lateral] = 0f;        // 좌우 이동 없음
            actions[GoalieAct.DiveY] = 0f;          // 다이브 안 하므로 의미 없음, 0으로 둠
            actions[GoalieAct.DiveZ] = 0f;
            actions[GoalieAct.DiveStart] = -1f;     // 0 이하 → 다이브 시작 안 함
        }
    }
}
