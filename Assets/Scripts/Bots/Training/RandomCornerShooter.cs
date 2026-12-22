using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>학습용 슈터 봇 · 보통: 판마다 네 구석 중 하나를 무작위로 골라 그쪽으로 찬다.</summary>
    public sealed class RandomCornerShooter : IShooterBot
    {
        readonly Random rng;                // 시드를 받은 난수 → 같은 시드면 같은 구석 순서
        readonly float margin, powerFraction, speedFraction;
        float aimY, aimZ;                   // 이번 판에 노릴 지점 (m)

        public RandomCornerShooter(int seed, float margin = 0.5f, float powerFraction = 0.8f, float speedFraction = 0.7f)
        {
            if (powerFraction < 0f || powerFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(powerFraction), "0 이상 1 이하여야 합니다.");
            rng = new Random(seed);
            this.margin = margin;
            this.powerFraction = powerFraction;
            this.speedFraction = speedFraction;
            ResetEpisode();                 // 첫 판 구석도 바로 정해 둠 (margin 검사도 여기서 됨)
        }

        public Corner CurrentCorner { get; private set; }   // 이번 판 구석 (기록·확인용)

        public string Name => "train_shooter_random_corner";

        public void ResetEpisode()
        {
            CurrentCorner = (Corner)rng.Next(4);                            // 0~3 → 네 구석 중 하나, 고르게
            CornerAim.Target(CurrentCorner, margin, out aimY, out aimZ);    // 코너 고정 슈터와 같은 계산
        }

        public void Decide(in ShooterView view, float[] actions) =>
            ShooterApproach.Fill(view, actions, aimY, aimZ, powerFraction, speedFraction);
    }
}
