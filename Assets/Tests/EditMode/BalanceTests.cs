using System;
using NUnit.Framework;
using PenaltyKick.Bots;

/// <summary>11/29 균형 수정: 슛 실행 오차, 다이브 도달 거리, 키퍼 터치 시 골라인 예측.</summary>
public class BalanceTests
{
    // ── 슛 오차 ──
    [Test]
    public void SideSigma_MatchesStudyCalibration()
    {
        Assert.AreEqual(0.40f, ShotNoise.SideSigma(18f), 1e-4f);               // 기준
        Assert.AreEqual(0.72f, ShotNoise.SideSigma(30f), 0.03f);               // 30 m/s ≈ 0.7 m
        Assert.AreEqual(0f, ShotNoise.SideSigma(0f));
    }

    [Test]
    public void HeightSigma_GrowsFasterThanSide()
    {
        float lo = ShotNoise.HeightSigma(18f), hi = ShotNoise.HeightSigma(27f);
        Assert.AreEqual(0.15f, lo, 1e-4f);
        Assert.Greater(hi / lo, ShotNoise.SideSigma(27f) / ShotNoise.SideSigma(18f));
    }

    [Test]
    public void Apply_IsUnbiased_WithExpectedSpread_AndNeverBelowGround()
    {
        var rng = new Random(7);
        const int n = 20000;
        double sumZ = 0, sumZ2 = 0;
        for (int i = 0; i < n; i++)
        {
            ShotNoise.Apply(0.11f, 2.5f, 27f, rng, out float y, out float z);
            Assert.GreaterOrEqual(y, 0f);
            sumZ += z; sumZ2 += z * z;
        }
        double mean = sumZ / n, sd = Math.Sqrt(sumZ2 / n - mean * mean);
        Assert.AreEqual(2.5, mean, 0.02);
        Assert.AreEqual(ShotNoise.SideSigma(27f), sd, 0.02);
    }

    [Test]
    public void SameSeed_SameNoise()
    {
        var a = new Random(3); var b = new Random(3);
        ShotNoise.Apply(1f, 1f, 20f, a, out float y1, out float z1);
        ShotNoise.Apply(1f, 1f, 20f, b, out float y2, out float z2);
        Assert.AreEqual(y1, y2); Assert.AreEqual(z1, z2);
    }

    // ── 다이브 ──
    // 골대 중앙에서 옆으로 뛸 때 판정이 닿는 거리 = 몸 이동 + 판정 구 반지름(1 m) + 팔
    static float Reach(float t) => DiveProfile.BodyTravel(t, 10f) + 1f + DiveProfile.ArmExtension(t);

    [Test]
    public void Reach_MatchesStudy_LateAndEarlyDive()
    {
        Assert.That(Reach(0.5f), Is.InRange(2.6f, 2.9f));     // 킥 후 다이브 (실제 2.6~2.9 m)
        Assert.That(Reach(1.0f), Is.InRange(3.0f, 3.2f));     // 킥 전 다이브 (실제 3.0~3.2 m)
        Assert.AreEqual(1f, Reach(0f), 1e-5f);                // 시작 순간은 판정 구 그대로
    }

    [Test]
    public void Reach_AfterReactionOnly_CannotCoverCorner()
    {
        // 발사 0.28초 뒤 반응, 공은 0.5초에 도착 → 0.22초 다이브: 구석(약 3.0 m)에 못 닿음
        Assert.Less(Reach(0.22f), 2.5f);
    }

    [Test]
    public void BodyTravel_StopsAtTarget()
    {
        Assert.AreEqual(0.5f, DiveProfile.BodyTravel(1f, 0.5f), 1e-5f);
        Assert.AreEqual(BotSpec.DiveBodyMax, DiveProfile.BodyTravel(1f, 5f), 1e-5f);
    }

    // ── 키퍼 터치 시 골라인 예측 ──
    [Test]
    public void Predict_StraightShot()
    {
        Assert.IsTrue(GoalLinePredict.Cross(new Vec3(-1f, 1f, 2f), new Vec3(20f, 0f, 4f), out float y, out float z));
        Assert.AreEqual(2.2f, z, 1e-4f);                                     // 0.05초 동안 z +0.2
        Assert.AreEqual(1f - 0.5f * BotSpec.Gravity * 0.05f * 0.05f, y, 1e-4f);
        Assert.IsTrue(GoalLinePredict.Inside(y, z));
    }

    [Test]
    public void Predict_WideShot_IsOutside()
    {
        Assert.IsTrue(GoalLinePredict.Cross(new Vec3(-1f, 0.5f, 3.4f), new Vec3(20f, 0f, 8f), out float y, out float z));
        Assert.Greater(z, BotSpec.GoalHalfWidth);
        Assert.IsFalse(GoalLinePredict.Inside(y, z));
    }

    [Test]
    public void Predict_MovingAway_ReturnsFalse()
    {
        Assert.IsFalse(GoalLinePredict.Cross(new Vec3(-1f, 1f, 0f), new Vec3(-5f, 0f, 0f), out _, out _));
        Assert.IsFalse(GoalLinePredict.Cross(new Vec3(0.5f, 1f, 0f), new Vec3(5f, 0f, 0f), out _, out _));
    }

    [Test]
    public void Predict_GroundBall_ClampedToRadius()
    {
        GoalLinePredict.Cross(new Vec3(-5f, 0.11f, 0f), new Vec3(10f, 0f, 0f), out float y, out _);
        Assert.AreEqual(BotSpec.BallRadius, y, 1e-5f);
    }
}
