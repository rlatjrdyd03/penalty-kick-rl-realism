namespace PenaltyKick.Bots
{
    /// <summary>슈터 규칙 봇. actions 길이는 ShooterAct.Size(5).</summary>
    public interface IShooterBot
    {
        string Name { get; }
        void ResetEpisode();                        // 판이 시작될 때 한 번 (예: 이번 판에 찰 구석 정하기)
        void Decide(in ShooterView view, float[] actions);
    }

    /// <summary>키퍼 규칙 봇. actions 길이는 GoalieAct.Size(4).</summary>
    public interface IGoalieBot
    {
        string Name { get; }
        void ResetEpisode();
        void Decide(in GoalieView view, float[] actions);
    }
}
