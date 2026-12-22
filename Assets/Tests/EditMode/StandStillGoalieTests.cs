using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Training;

// Assert.That(값, Is.~) 형식만 써서 Unity(NUnit 3)와 일반 .NET(NUnit 4) 양쪽에서 돌아가게 함
public class StandStillGoalieTests
{
    // 아무 값이나 들어간 관측을 만든다 (봇이 입력에 상관없이 똑같이 행동하는지 보려고)
    static Vec3 RandomVec(Random r) =>
        new Vec3((float)(r.NextDouble() * 20 - 10), (float)(r.NextDouble() * 3), (float)(r.NextDouble() * 8 - 4));

    static GoalieView RandomView(Random r) => new GoalieView
    {
        SelfPos = RandomVec(r), SelfVel = RandomVec(r),
        ShooterPos = RandomVec(r), ShooterVel = RandomVec(r), ShooterFacing = RandomVec(r),
        BallPos = RandomVec(r), BallVel = RandomVec(r),
        BallKicked = r.Next(2) == 0, HasDived = false,
    };

    [Test]
    public void NeverDives_AndNeverMoves()
    {
        var bot = new StandStillGoalie();
        var r = new Random(1);                       // 시드 고정 → 매번 같은 1,000개 입력
        var a = new float[GoalieAct.Size];
        for (int i = 0; i < 1000; i++)
        {
            bot.Decide(RandomView(r), a);
            Assert.That(a[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "다이브하면 안 됨");
            Assert.That(a[GoalieAct.Lateral], Is.EqualTo(0f), "움직이면 안 됨");
        }
    }

    [Test]
    public void AllOutputsInRange()
    {
        var bot = new StandStillGoalie();
        var a = new float[GoalieAct.Size];
        bot.Decide(new GoalieView(), a);
        foreach (var v in a) Assert.That(v, Is.InRange(-1f, 1f));
    }

    [Test]
    public void WrongArrayLength_Throws()
    {
        var bot = new StandStillGoalie();
        Assert.Throws<ArgumentException>(() => bot.Decide(new GoalieView(), new float[5]));
    }

    [Test]
    public void ActionScale_RoundTrip()
    {
        // 슛 목표: 골대보다 넓게 (좌우 ±4.5 m, 높이 0~3.0 m)
        Assert.That(ActionScale.ActToAimHeight(ActionScale.AimHeightToAct(2.7f)), Is.EqualTo(2.7f).Within(1e-4f), "크로스바 위도 가능");
        Assert.That(ActionScale.ActToAimSide(ActionScale.AimSideToAct(-4.0f)), Is.EqualTo(-4.0f).Within(1e-4f), "포스트 밖도 가능");
        Assert.That(ActionScale.AimSideToAct(10f), Is.EqualTo(1f), "4.5 m 넘으면 1로 잘림");
        Assert.That(ActionScale.AimHeightToAct(3.0f), Is.EqualTo(1f));

        // 다이브 목표: 골대 크기 (좌우 ±3.66 m, 높이 0~2.44 m)
        Assert.That(ActionScale.ActToDiveHeight(ActionScale.DiveHeightToAct(1.22f)), Is.EqualTo(1.22f).Within(1e-4f));
        Assert.That(ActionScale.ActToDiveSide(ActionScale.DiveSideToAct(-2.5f)), Is.EqualTo(-2.5f).Within(1e-4f));
        Assert.That(ActionScale.DiveSideToAct(4.0f), Is.EqualTo(1f), "다이브는 골대 밖으로 못 감");

        Assert.That(ActionScale.ActToSpeed(ActionScale.SpeedToAct(20f)), Is.EqualTo(20f).Within(1e-4f));
    }

    [Test]
    public void FieldCoordinates_MatchArena()
    {
        // 경기장(A1): 골라인 x = 0, 공 x = −11, 슛 방향 +X → 공에서 슛 방향으로 11 m 가면 골라인
        Assert.That(BotSpec.PenaltySpotX + BotSpec.ShootDirX * 11f, Is.EqualTo(BotSpec.GoalLineX).Within(1e-4f));
        Assert.That(BotSpec.ShootDirX, Is.EqualTo(1f));
    }
}
