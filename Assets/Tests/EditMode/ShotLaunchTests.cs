using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Evaluation;

public class ShotLaunchTests
{
    // 공 시작 중심 (A1 경기장): (−11, 0.11, 0)
    static readonly Vec3 Ball = new Vec3(BotSpec.PenaltySpotX, BotSpec.BallRadius, 0f);
    const float Hit = 0.01f;   // 골라인에서 1 cm 안이면 "닿음"

    /// <summary>
    /// 테스트 전용으로 따로 쓴 Unity식 스텝 시뮬레이션 (ShotLaunch 코드를 쓰지 않음).
    /// 스텝마다: 속도에 중력 → 감쇠 → 위치 += 속도 × dt. 골라인을 지나는 순간을 직선 보간.
    /// </summary>
    static bool FlyToGoalLine(Vec3 p0, Vec3 v0, float damping, float dt, out double y, out double z)
    {
        double x = p0.X, py = p0.Y, pz = p0.Z, vx = v0.X, vy = v0.Y, vz = v0.Z;
        for (int i = 0; i < 1000; i++)
        {
            vy -= 9.81 * dt;
            double k = Math.Max(0, 1 - damping * dt);
            vx *= k; vy *= k; vz *= k;
            double nx = x + vx * dt, ny = py + vy * dt, nz = pz + vz * dt;
            if (x < 0 && nx >= 0)
            {
                double f = (0 - x) / (nx - x);
                y = py + (ny - py) * f; z = pz + (nz - pz) * f;
                return true;
            }
            x = nx; py = ny; pz = nz;
        }
        y = z = double.NaN;
        return false;
    }

    static double Len(Vec3 v) => Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);

    static void AssertHits(Vec3 ball, float ty, float tz, float speed, float damping = 0f, float dt = 0.02f)
    {
        var r = ShotLaunch.Solve(ball, ty, tz, speed, damping, dt);
        Assert.That(r.Reachable, Is.True, $"({ty}, {tz}) @ {speed} m/s 닿아야 함");
        Assert.That(FlyToGoalLine(ball, r.Velocity, damping, dt, out double y, out double z), Is.True, "골라인까지 가야 함");
        Assert.That(y, Is.EqualTo(ty).Within(Hit), $"높이 ({ty}, {tz}) @ {speed}");
        Assert.That(z, Is.EqualTo(tz).Within(Hit), $"좌우 ({ty}, {tz}) @ {speed}");
        Assert.That(Len(r.Velocity), Is.EqualTo(speed).Within(1e-3), "속력 = 세기");
    }

    [Test]
    public void Center_HitsTarget()
    {
        AssertHits(Ball, 1.0f, 0f, 0.7f * BotSpec.MaxShotSpeed);
    }

    [Test]
    public void CornersAndOutside_HitTarget_AtManySpeeds()
    {
        float[] ys = { BotSpec.BallRadius, 0.5f, 1.22f, 1.94f, 2.5f, BotSpec.AimMaxHeight };
        float[] zs = { -BotSpec.AimHalfWidth, -3.16f, -1.5f, 0f, 1.5f, 3.16f, BotSpec.AimHalfWidth };
        float[] speeds = { 14f, 18.9f, 23.625f, BotSpec.MaxShotSpeed };
        foreach (var s in speeds) foreach (var y in ys) foreach (var z in zs) AssertHits(Ball, y, z, s);
    }

    [Test]
    public void ChoosesLowFastArc_NotLob()
    {
        float s = 18.9f;
        var r = ShotLaunch.Solve(Ball, 1.0f, 0f, s);
        double horizontal = Math.Sqrt(r.Velocity.X * r.Velocity.X + r.Velocity.Z * r.Velocity.Z);
        Assert.That(Math.Atan2(r.Velocity.Y, horizontal) * 180 / Math.PI, Is.LessThan(15.0), "낮은 각도");
        Assert.That(r.FlightTime, Is.InRange(11f / s, 11f / s * 1.05f), "거의 직선으로 날아가는 시간");
        Assert.That(r.Velocity.X, Is.GreaterThan(0f), "골대 쪽(+X)으로");
    }

    [Test]
    public void StepCorrection_Matters()
    {
        // 이상적인 포물선 답(dt = 0)을 Unity식 0.02초 스텝으로 굴리면 아래로 빗나간다 → 보정한 답은 닿는다
        float s = 12f;
        var ideal = ShotLaunch.Solve(Ball, 1.5f, 0f, s, 0f, 0f);
        FlyToGoalLine(Ball, ideal.Velocity, 0f, 0.02f, out double y, out _);
        Assert.That(1.5 - y, Is.GreaterThan(0.03), "보정 없으면 몇 cm 낮게 감");
        AssertHits(Ball, 1.5f, 0f, s);
    }

    [Test]
    public void Continuous_MatchesTextbookParabola()
    {
        var r = ShotLaunch.Solve(Ball, 2.0f, 2.0f, 20f, 0f, 0f);
        double t = r.FlightTime;
        double y = Ball.Y + r.Velocity.Y * t - 0.5 * 9.81 * t * t;
        double x = Ball.X + r.Velocity.X * t, z = Ball.Z + r.Velocity.Z * t;
        Assert.That(x, Is.EqualTo(0.0).Within(1e-4));
        Assert.That(y, Is.EqualTo(2.0).Within(1e-4));
        Assert.That(z, Is.EqualTo(2.0).Within(1e-4));
    }

    [Test]
    public void WithDamping_StillHitsTarget()
    {
        AssertHits(Ball, 0.5f, 3.16f, 23.625f, damping: 0.1f);
        AssertHits(Ball, 2.2f, -3.0f, 18f, damping: 0.3f);
    }

    [Test]
    public void BallNotOnSpot_StillHitsTarget()
    {
        AssertHits(new Vec3(-10.8f, BotSpec.BallRadius, 0.25f), 0.5f, -3.16f, 20f);
    }

    [Test]
    public void TooWeak_NotReachable_NoNaN()
    {
        var r = ShotLaunch.Solve(Ball, 2.0f, 0f, 6f);       // 6 m/s로는 11 m 앞 2 m 높이에 못 닿음
        Assert.That(r.Reachable, Is.EqualTo(false));
        Assert.That(float.IsNaN(r.FlightTime), Is.True);
        Assert.That(float.IsNaN(r.Velocity.X) || float.IsNaN(r.Velocity.Y) || float.IsNaN(r.Velocity.Z), Is.EqualTo(false));
        Assert.That(Len(r.Velocity), Is.EqualTo(6.0).Within(1e-3), "그래도 세기만큼은 참");
        Assert.That(r.Velocity.X, Is.GreaterThan(0f), "골대 쪽으로");
    }

    [Test]
    public void ZeroPower_ZeroVelocity()
    {
        var r = ShotLaunch.FromActions(Ball, 0f, 0f, -1f);    // Power −1 → 0 m/s
        Assert.That(r.Reachable, Is.EqualTo(false));
        Assert.That(Len(r.Velocity), Is.EqualTo(0.0));
    }

    [Test]
    public void TargetBelowBall_RaisedToRadius()
    {
        var r = ShotLaunch.Solve(Ball, 0f, 1f, 20f);
        Assert.That(r.TargetY, Is.EqualTo(BotSpec.BallRadius));
        AssertHits(Ball, BotSpec.BallRadius, 1f, 20f);
    }

    [Test]
    public void FromActions_SameAsSolve()
    {
        float ay = ActionScale.AimHeightToAct(0.5f), az = ActionScale.AimSideToAct(-3.16f);
        float ap = ActionScale.SpeedToAct(0.875f * BotSpec.MaxShotSpeed);
        var a = ShotLaunch.FromActions(Ball, ay, az, ap);
        var b = ShotLaunch.Solve(Ball, 0.5f, -3.16f, 0.875f * BotSpec.MaxShotSpeed);
        Assert.That(a.Velocity.X, Is.EqualTo(b.Velocity.X).Within(1e-4));
        Assert.That(a.Velocity.Y, Is.EqualTo(b.Velocity.Y).Within(1e-4));
        Assert.That(a.Velocity.Z, Is.EqualTo(b.Velocity.Z).Within(1e-4));
    }

    [Test]
    public void GapShooterActions_HitLowCorner()
    {
        // 평가용 슈터가 공 앞에서 낸 행동값 그대로 → 낮은 구석(0.5 m, ±(3.66 − 여유) m)에 닿는지 (오차 없는 발사 계산)
        var bot = new GapShooter(seed: 3);
        var act = new float[ShooterAct.Size];
        bot.Decide(new ShooterView { SelfPos = new Vec3(Ball.X - 0.2f, 0f, 0f), BallPos = Ball }, act);
        var r = ShotLaunch.FromActions(Ball, act[ShooterAct.AimY], act[ShooterAct.AimZ], act[ShooterAct.Power]);
        FlyToGoalLine(Ball, r.Velocity, 0f, 0.02f, out double y, out double z);
        Assert.That(y, Is.EqualTo(0.5).Within(Hit));
        Assert.That(Math.Abs(z), Is.EqualTo(BotSpec.GoalHalfWidth - GapShooter.DefaultMargin).Within(Hit));
    }

    [Test]
    public void BallPastGoalLine_Throws()
    {
        Assert.Throws<ArgumentException>(() => ShotLaunch.Solve(new Vec3(0.5f, 0.11f, 0f), 1f, 0f, 20f));
    }
}
