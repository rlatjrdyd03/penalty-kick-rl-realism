using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Evaluation;

public class EvaluationBotsTests
{
    // 경기장 좌표: 골라인 x = 0, 공 x = −11, 슛 방향 +X → 공 뒤는 −X 쪽
    static readonly Vec3 Ball = new Vec3(BotSpec.PenaltySpotX, 0.11f, 0f);

    static float BehindBallX(float back) => BotSpec.PenaltySpotX - BotSpec.ShootDirX * back;

    // ---------- 예측형 키퍼 ----------

    // 슈터가 공 뒤 dist m에 있고, 몸 방향 = (골대 쪽 성분 towardGoal, 좌우 성분 side)
    static GoalieView GView(float dist, float towardGoal, float side, float selfZ = 0f, float ballZ = 0f,
                            bool kicked = false, bool dived = false)
    {
        float fx = towardGoal * BotSpec.ShootDirX;
        float len = (float)Math.Sqrt(fx * fx + side * side);
        return new GoalieView
        {
            SelfPos = new Vec3(BotSpec.GoalLineX, 0f, selfZ),
            BallPos = new Vec3(Ball.X, Ball.Y, ballZ),
            ShooterPos = new Vec3(BehindBallX(dist), 0f, ballZ),
            ShooterFacing = new Vec3(fx / len, 0f, side / len),
            BallKicked = kicked, HasDived = dived,
        };
    }

    static float[] RunG(PredictiveGoalie bot, GoalieView v)
    {
        var a = new float[GoalieAct.Size];
        bot.Decide(v, a);
        return a;
    }

    [Test]
    public void Predictive_DivesTowardFacingSide_WhenClose()
    {
        var bot = new PredictiveGoalie(heightJitter: 0f);
        var right = RunG(bot, GView(dist: 0.4f, towardGoal: 1f, side: 0.3f));
        Assert.That(right[GoalieAct.DiveStart], Is.GreaterThan(0f), "다이브 거리(0.7 m) 안이면 다이브");
        Assert.That(ActionScale.ActToDiveSide(right[GoalieAct.DiveZ]), Is.GreaterThan(0f), "몸이 오른쪽 → 오른쪽으로");

        var left = RunG(bot, GView(dist: 0.4f, towardGoal: 1f, side: -0.3f));
        Assert.That(ActionScale.ActToDiveSide(left[GoalieAct.DiveZ]), Is.LessThan(0f), "몸이 왼쪽 → 왼쪽으로");

        Assert.That(ActionScale.ActToDiveHeight(right[GoalieAct.DiveY]), Is.EqualTo(1.22f).Within(1e-3f), "높이는 중간");
    }

    [Test]
    public void Predictive_ExtendsFacingToGoalLine()
    {
        var bot = new PredictiveGoalie();
        // 정면(+X)을 보면 가운데
        Assert.That(bot.PredictZ(GView(0.4f, towardGoal: 1f, side: 0f)), Is.EqualTo(0f).Within(1e-4f));
        // 좌우 성분 0.1이면 11 m 앞에서 약 1.09 m (0.1/√1.01 × 11 ÷ (1/√1.01))
        Assert.That(bot.PredictZ(GView(0.4f, towardGoal: 1f, side: 0.1f)), Is.EqualTo(1.1f).Within(1e-3f));
        // 많이 틀어도 골대 안쪽 끝(3.16 m)까지만
        Assert.That(bot.PredictZ(GView(0.4f, towardGoal: 1f, side: 0.9f)), Is.EqualTo(3.16f).Within(1e-3f));
    }

    [Test]
    public void Predictive_NoDive_WhenFar()
    {
        var a = RunG(new PredictiveGoalie(), GView(dist: 0.8f, towardGoal: 1f, side: 0.3f));
        Assert.That(a[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "다이브 거리(0.7 m) 밖이면 아직 안 뜀");
    }

    [Test]
    public void Predictive_DefaultDiveDistance_Is07()
    {
        // 시뮬레이션 추천값 0.7 m: 0.65 m에서는 다이브, 0.75 m에서는 아직 안 함
        Assert.That(new PredictiveGoalie().DiveDistance, Is.EqualTo(0.7f).Within(1e-6f));
        var near = RunG(new PredictiveGoalie(), GView(dist: 0.65f, towardGoal: 1f, side: 0.3f));
        Assert.That(near[GoalieAct.DiveStart], Is.GreaterThan(0f), "0.65 m면 다이브");
        var far = RunG(new PredictiveGoalie(), GView(dist: 0.75f, towardGoal: 1f, side: 0.3f));
        Assert.That(far[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "0.75 m면 아직");
    }

    [Test]
    public void Predictive_DiveHeight_VariesPerEpisode_WithinJitter()
    {
        // 기본: 판마다 1.22 ± 0.3 m 안에서 무작위, 같은 시드면 같은 순서, 다이브 행동에 그대로 들어감
        var b1 = new PredictiveGoalie();
        var b2 = new PredictiveGoalie();
        float lo = 9f, hi = -9f;
        for (int ep = 0; ep < 500; ep++)
        {
            b1.ResetEpisode(); b2.ResetEpisode();
            float h = b1.EpisodeDiveHeight;
            Assert.That(h, Is.EqualTo(b2.EpisodeDiveHeight).Within(1e-6f), "같은 시드 같은 순서");
            Assert.That(h, Is.InRange(1.22f - 0.3f - 1e-4f, 1.22f + 0.3f + 1e-4f));
            var a = RunG(b1, GView(dist: 0.4f, towardGoal: 1f, side: 0.3f));
            Assert.That(ActionScale.ActToDiveHeight(a[GoalieAct.DiveY]), Is.EqualTo(h).Within(1e-3f));
            lo = Math.Min(lo, h); hi = Math.Max(hi, h);
        }
        Assert.That(lo, Is.LessThan(1.0f), "아래쪽도 나옴");
        Assert.That(hi, Is.GreaterThan(1.44f), "위쪽도 나옴");
    }

    [Test]
    public void Predictive_HeightJitterZero_AlwaysMiddle()
    {
        var bot = new PredictiveGoalie(heightJitter: 0f);
        for (int ep = 0; ep < 50; ep++)
        {
            bot.ResetEpisode();
            Assert.That(bot.EpisodeDiveHeight, Is.EqualTo(1.22f).Within(1e-6f));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new PredictiveGoalie(heightJitter: 1.5f));
    }

    [Test]
    public void Predictive_FollowsBallZ_BeforeDive()
    {
        var bot = new PredictiveGoalie();
        Assert.That(RunG(bot, GView(3f, 1f, 0f, selfZ: 0f, ballZ: 2f))[GoalieAct.Lateral], Is.GreaterThan(0f));
        Assert.That(RunG(bot, GView(3f, 1f, 0f, selfZ: 1f, ballZ: 0f))[GoalieAct.Lateral], Is.LessThan(0f));
        Assert.That(RunG(bot, GView(3f, 1f, 0f, selfZ: 0f, ballZ: 0f))[GoalieAct.Lateral], Is.EqualTo(0f));
    }

    [Test]
    public void Predictive_DivesOnce_AndDivesIfKickSeen()
    {
        var bot = new PredictiveGoalie();
        var after = RunG(bot, GView(0.4f, 1f, 0.3f, dived: true));
        Assert.That(after[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "이미 뛰었으면 다시 안 뜀");
        Assert.That(after[GoalieAct.Lateral], Is.EqualTo(0f), "다이브 후에는 좌우 이동 없음");

        var kicked = RunG(bot, GView(2f, 1f, 0.3f, kicked: true));
        Assert.That(kicked[GoalieAct.DiveStart], Is.GreaterThan(0f), "거리 조건을 놓쳐도 킥을 보면 뜀");
    }

    // ---------- 빈 곳 노리기 슈터 ----------

    static ShooterView SView(float selfX, float selfZ, float goalieVelZ) => new ShooterView
    {
        SelfPos = new Vec3(selfX, 0f, selfZ),
        BallPos = Ball,
        GoalieVel = new Vec3(0f, 0f, goalieVelZ),
    };

    static float[] RunS(GapShooter bot, ShooterView v)
    {
        var a = new float[ShooterAct.Size];
        bot.Decide(v, a);
        return a;
    }

    static readonly float InReachX = BehindBallX(0.2f);   // 공 뒤 0.2 m = 킥 확정 거리 안

    [Test]
    public void Gap_AimsOppositeOfKeeperMovement()
    {
        var bot = new GapShooter(seed: 1);
        var a = RunS(bot, SView(InReachX, 0f, goalieVelZ: -1f));          // 키퍼가 왼쪽(−Z)으로
        Assert.That(ActionScale.ActToAimSide(a[ShooterAct.AimZ]), Is.EqualTo(BotSpec.GoalHalfWidth - GapShooter.DefaultMargin).Within(1e-3f), "오른쪽 구석");

        bot.ResetEpisode();
        a = RunS(bot, SView(InReachX, 0f, goalieVelZ: 1f));               // 키퍼가 오른쪽(+Z)으로
        Assert.That(ActionScale.ActToAimSide(a[ShooterAct.AimZ]), Is.EqualTo(-(BotSpec.GoalHalfWidth - GapShooter.DefaultMargin)).Within(1e-3f), "왼쪽 구석");

        Assert.That(ActionScale.ActToAimHeight(a[ShooterAct.AimY]), Is.EqualTo(0.5f).Within(1e-3f), "높이 0.5 m");
        Assert.That(ActionScale.ActToSpeed(a[ShooterAct.Power]), Is.EqualTo(0.875f * BotSpec.MaxShotSpeed).Within(1e-3f));
    }

    [Test]
    public void Gap_KeeperStill_SameSeedSameSide_AndBothSidesUsed()
    {
        var b1 = new GapShooter(seed: 6);
        var b2 = new GapShooter(seed: 6);
        int left = 0, right = 0;
        for (int ep = 0; ep < 1000; ep++)
        {
            b1.ResetEpisode(); b2.ResetEpisode();
            RunS(b1, SView(InReachX, 0f, goalieVelZ: 0.05f));             // 0.1 m/s 미만 = 안 움직임
            RunS(b2, SView(InReachX, 0f, goalieVelZ: 0.05f));
            Assert.That(b1.LockedSide, Is.EqualTo(b2.LockedSide), $"{ep}번째 판이 다름");
            if (b1.LockedSide < 0) left++; else right++;
        }
        Assert.That((float)left, Is.GreaterThan(300f));
        Assert.That((float)right, Is.GreaterThan(300f));
    }

    [Test]
    public void Gap_LocksSide_AtKickMoment()
    {
        var bot = new GapShooter(seed: 1);
        RunS(bot, SView(InReachX, 0f, goalieVelZ: -1f));                 // 확정: 오른쪽
        var later = RunS(bot, SView(InReachX, 0f, goalieVelZ: 1f));      // 그 뒤 키퍼가 반대로 움직여도
        Assert.That(bot.LockedSide, Is.EqualTo(1));
        Assert.That(ActionScale.ActToAimSide(later[ShooterAct.AimZ]), Is.GreaterThan(0f), "확정 후에는 안 바뀜");
    }

    [Test]
    public void Gap_ApproachesBall_AndStopsInReach()
    {
        var bot = new GapShooter(seed: 1);
        float[][] starts = { new[] { 4f, 0f }, new[] { 3f, 2f }, new[] { 1f, -1f } };   // (공 뒤 몇 m, 좌우)
        foreach (var p in starts)
        {
            float x = BehindBallX(p[0]), z = p[1];
            var a = RunS(bot, SView(x, z, 0f));
            float dot = a[ShooterAct.MoveX] * (Ball.X - x) + a[ShooterAct.MoveZ] * (Ball.Z - z);
            Assert.That(dot, Is.GreaterThan(0f), $"공 뒤 {p[0]} m, 좌우 {z} m에서 공 쪽으로 가야 함");
        }
        var stop = RunS(bot, SView(InReachX, 0f, 0f));
        Assert.That(stop[ShooterAct.MoveX], Is.EqualTo(0f));
        Assert.That(stop[ShooterAct.MoveZ], Is.EqualTo(0f));
    }

    [Test]
    public void Gap_WaypointIsBehindBall()
    {
        // 공 옆(약간 골대 쪽은 아니고 공과 같은 줄)에서 출발하면, 먼저 공 뒤(−X)의 경유 지점으로 물러나야 함
        var bot = new GapShooter(seed: 1);
        var a = RunS(bot, SView(BehindBallX(0.5f), 3f, 0f));
        Assert.That(a[ShooterAct.MoveX] * BotSpec.ShootDirX, Is.LessThan(0f), "경유 지점은 공 뒤(슛 반대 방향)");
    }

    [Test]
    public void Gap_ApproachSide_RandomPerEpisode_SameSeedSame()
    {
        // 공 바로 뒤 4 m에서 출발 → 첫 이동의 좌우(MoveZ) 부호 = 이번 판에 들어오는 쪽
        var b1 = new GapShooter(seed: 9);
        var b2 = new GapShooter(seed: 9);
        int plus = 0, minus = 0;
        for (int ep = 0; ep < 1000; ep++)
        {
            b1.ResetEpisode(); b2.ResetEpisode();
            var a = RunS(b1, SView(BehindBallX(4f), 0f, 0f));
            RunS(b2, SView(BehindBallX(4f), 0f, 0f));
            Assert.That(b1.ApproachSide, Is.EqualTo(b2.ApproachSide), $"{ep}번째 판이 다름");
            Assert.That(Math.Sign(a[ShooterAct.MoveZ]), Is.EqualTo(b1.ApproachSide), "경유 지점 쪽으로 감");
            if (b1.ApproachSide > 0) plus++; else minus++;
        }
        Assert.That((float)plus, Is.GreaterThan(400f), "+Z 쪽에서 들어오는 판");
        Assert.That((float)minus, Is.GreaterThan(400f), "−Z 쪽에서 들어오는 판");
    }

    [Test]
    public void Gap_ApproachSide_Fixed_WhenRandomOff()
    {
        var bot = new GapShooter(seed: 9, randomApproachSide: false);
        for (int ep = 0; ep < 50; ep++)
        {
            bot.ResetEpisode();
            var a = RunS(bot, SView(BehindBallX(4f), 0f, 0f));
            Assert.That(bot.ApproachSide, Is.EqualTo(1));
            Assert.That(a[ShooterAct.MoveZ], Is.GreaterThan(0f), "늘 +Z 쪽 경유 지점으로");
        }
    }

    [Test]
    public void Gap_ApproachSide_IndependentOfAimSide()
    {
        // 들어오는 쪽과 (키퍼가 가만히 있을 때) 노리는 쪽은 따로 뽑으므로 네 조합이 모두 나와야 함
        var bot = new GapShooter(seed: 4);
        var seen = new bool[4];
        for (int ep = 0; ep < 400; ep++)
        {
            bot.ResetEpisode();
            RunS(bot, SView(InReachX, 0f, goalieVelZ: 0f));
            seen[(bot.ApproachSide > 0 ? 2 : 0) + (bot.LockedSide > 0 ? 1 : 0)] = true;
        }
        foreach (var s in seen) Assert.That(s, Is.True, "들어오는 쪽 × 노리는 쪽 네 조합");
    }

    // ---------- 공통 ----------

    static float Rnd(Random r, double lo, double hi) => (float)(lo + r.NextDouble() * (hi - lo));

    [Test]
    public void AllOutputsInRange()
    {
        var r = new Random(12);
        var keeper = new PredictiveGoalie();
        var shooter = new GapShooter(seed: 3);
        var ga = new float[GoalieAct.Size];
        var sa = new float[ShooterAct.Size];
        for (int i = 0; i < 1000; i++)
        {
            var gv = GView(Rnd(r, 0, 5), Rnd(r, -0.5, 1), Rnd(r, -1, 1), selfZ: Rnd(r, -4, 4), ballZ: Rnd(r, -6, 6),
                           kicked: r.Next(2) == 0, dived: r.Next(3) == 0);
            keeper.Decide(gv, ga);
            foreach (var v in ga) Assert.That(v, Is.InRange(-1f, 1f), "키퍼");

            if (i % 20 == 0) shooter.ResetEpisode();
            shooter.Decide(SView(BehindBallX(Rnd(r, -2, 7)), Rnd(r, -5, 5), Rnd(r, -3, 3)), sa);
            foreach (var v in sa) Assert.That(v, Is.InRange(-1f, 1f), "슈터");
        }
    }

    [Test]
    public void WrongLength_AndInvalidSettings_Throw()
    {
        Assert.Throws<ArgumentException>(() => new PredictiveGoalie().Decide(new GoalieView(), new float[5]));
        Assert.Throws<ArgumentException>(() => new GapShooter(seed: 1).Decide(new ShooterView(), new float[4]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PredictiveGoalie(diveDistance: 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GapShooter(seed: 1, powerFraction: 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GapShooter(seed: 1, approachAngleDeg: 90f));
    }
}
