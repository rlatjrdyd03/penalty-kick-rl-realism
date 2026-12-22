namespace PenaltyKick.Bots.Training
{
    /// <summary>학습용 슈터 봇 · 쉬움: 공에 다가가 항상 골대 한가운데(높이 1.0 m, 좌우 0 m)로 찬다.</summary>
    public sealed class CenterShooter : IShooterBot
    {
        const float AimY = 1.0f;            // 노릴 높이 (m)
        const float AimZ = 0f;              // 노릴 좌우 (m)
        const float PowerFraction = 0.7f;   // 세기: 최대의 70%
        readonly float speedFraction;

        public CenterShooter(float speedFraction = 0.7f) { this.speedFraction = speedFraction; }

        public string Name => "train_shooter_center";

        public void ResetEpisode() { }

        public void Decide(in ShooterView view, float[] actions) =>
            ShooterApproach.Fill(view, actions, AimY, AimZ, PowerFraction, speedFraction);
    }
}
