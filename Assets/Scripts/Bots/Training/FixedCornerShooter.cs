using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>학습용 슈터 봇 · 쉬움: 공에 다가가 항상 정해 둔 같은 구석으로 찬다.</summary>
    public sealed class FixedCornerShooter : IShooterBot
    {
        readonly float aimY, aimZ;          // 노릴 지점 (m), 생성할 때 한 번 계산
        readonly float powerFraction;
        readonly float speedFraction;

        public FixedCornerShooter(Corner corner, float margin = 0.5f, float powerFraction = 0.8f, float speedFraction = 0.7f)
        {
            if (powerFraction < 0f || powerFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(powerFraction), "0 이상 1 이하여야 합니다.");
            CornerAim.Target(corner, margin, out aimY, out aimZ);   // 구석 → 지점 (margin 검사 포함)
            Corner = corner;
            this.powerFraction = powerFraction;
            this.speedFraction = speedFraction;
        }

        public Corner Corner { get; }       // 어느 구석으로 차는지 (기록·확인용)

        public string Name => "train_shooter_fixed_corner";

        public void ResetEpisode() { }      // 늘 같은 구석이라 판마다 바꿀 것이 없음

        public void Decide(in ShooterView view, float[] actions) =>
            ShooterApproach.Fill(view, actions, aimY, aimZ, powerFraction, speedFraction);
    }
}
