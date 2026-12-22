using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>
    /// 선택기를 "봇 하나"처럼 쓰게 해 주는 포장. 판이 시작될 때(ResetEpisode)마다 선택기로 봇을 새로 뽑고,
    /// Decide는 뽑힌 봇에게 넘긴다. 에이전트는 봇 하나를 들고 있는 것과 똑같이 쓰면 된다.
    /// </summary>
    public sealed class PickingGoalie : IGoalieBot
    {
        readonly TrainingBotPicker<IGoalieBot> picker;
        readonly Func<float> progress;      // 학습 진행률(0~1)을 알려 주는 함수
        IGoalieBot current;

        public PickingGoalie(TrainingBotPicker<IGoalieBot> picker, Func<float> progress)
        {
            this.picker = picker ?? throw new ArgumentNullException(nameof(picker));
            this.progress = progress ?? (() => 0f);
            ResetEpisode();
        }

        public string Name => "train_goalie_mix";
        public IGoalieBot Current => current;           // 이번 판에 뽑힌 봇 (기록용)
        public void ResetEpisode() { current = picker.Pick(progress()); }
        public void Decide(in GoalieView view, float[] actions) => current.Decide(view, actions);
    }

    public sealed class PickingShooter : IShooterBot
    {
        readonly TrainingBotPicker<IShooterBot> picker;
        readonly Func<float> progress;
        IShooterBot current;

        public PickingShooter(TrainingBotPicker<IShooterBot> picker, Func<float> progress)
        {
            this.picker = picker ?? throw new ArgumentNullException(nameof(picker));
            this.progress = progress ?? (() => 0f);
            ResetEpisode();
        }

        public string Name => "train_shooter_mix";
        public IShooterBot Current => current;
        public void ResetEpisode() { current = picker.Pick(progress()); }
        public void Decide(in ShooterView view, float[] actions) => current.Decide(view, actions);
    }
}
