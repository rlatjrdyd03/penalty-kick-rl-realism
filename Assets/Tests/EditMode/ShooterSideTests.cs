using NUnit.Framework;
using PenaltyKick.Bots;

/// <summary>3단계(A) 슈터 좌우 이산 행동 ↔ 부호 있는 AimZ 변환.</summary>
public class ShooterSideTests
{
    const float Eps = 1e-6f;

    [TestCase(-1f, 0f)] [TestCase(0f, 0.5f)] [TestCase(1f, 1f)] [TestCase(3f, 1f)] [TestCase(-3f, 0f)]
    public void Magnitude_maps_to_center_through_post(float magnitudeAct, float expected)
    {
        Assert.AreEqual(expected, ShooterSide.ToSignedAim(ShooterSide.PositiveZ, magnitudeAct), Eps);
        Assert.AreEqual(-expected, ShooterSide.ToSignedAim(ShooterSide.NegativeZ, magnitudeAct), Eps);
    }

    [Test]
    public void Side_decides_sign_and_both_sides_reach_full_aim_range()
    {
        Assert.AreEqual(BotSpec.AimHalfWidth, ActionScale.ActToAimSide(ShooterSide.ToSignedAim(ShooterSide.PositiveZ, 1f)), Eps);
        Assert.AreEqual(-BotSpec.AimHalfWidth, ActionScale.ActToAimSide(ShooterSide.ToSignedAim(ShooterSide.NegativeZ, 1f)), Eps);
        Assert.AreEqual(0f, ActionScale.ActToAimSide(ShooterSide.ToSignedAim(ShooterSide.NegativeZ, -1f)), Eps);
    }

    [Test]
    public void Bot_aim_round_trips_through_side_and_magnitude()
    {
        for (float z = -1f; z <= 1f; z += 0.125f)
        {
            int side = ShooterSide.SideOf(z);
            float back = ShooterSide.ToSignedAim(side, ShooterSide.MagnitudeActOf(z));
            Assert.AreEqual(z, back, Eps, $"z={z}");
            Assert.AreEqual(z >= 0f ? ShooterSide.PositiveZ : ShooterSide.NegativeZ, side);
        }
    }

    [Test]
    public void Out_of_range_bot_aim_is_clamped()
    {
        Assert.AreEqual(1f, ShooterSide.ToSignedAim(ShooterSide.SideOf(2f), ShooterSide.MagnitudeActOf(2f)), Eps);
        Assert.AreEqual(-1f, ShooterSide.ToSignedAim(ShooterSide.SideOf(-2f), ShooterSide.MagnitudeActOf(-2f)), Eps);
    }
}
