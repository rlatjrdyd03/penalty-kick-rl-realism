using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Training;

public class FollowBallGoalieTests
{
    // 키퍼는 골라인(x = 0)에, 공은 페널티 지점 쪽에 있다고 보고 좌우(Z)만 바꿔 가며 시험
    static GoalieView View(float selfZ, float ballZ) => new GoalieView
    {
        SelfPos = new Vec3(0f, 0f, selfZ),
        BallPos = new Vec3(BotSpec.PenaltySpotX, 0.11f, ballZ),
    };

    static float Lateral(FollowBallGoalie bot, float selfZ, float ballZ)
    {
        var a = new float[GoalieAct.Size];
        bot.Decide(View(selfZ, ballZ), a);
        return a[GoalieAct.Lateral];
    }

    [Test]
    public void MovesTowardBallSide()
    {
        var bot = new FollowBallGoalie();
        Assert.That(Lateral(bot, selfZ: 0f, ballZ: 2f), Is.GreaterThan(0f), "공이 오른쪽이면 오른쪽으로");
        Assert.That(Lateral(bot, selfZ: 0f, ballZ: -2f), Is.LessThan(0f), "공이 왼쪽이면 왼쪽으로");
    }

    [Test]
    public void StopsWhenAligned_OrWithinDeadZone()
    {
        var bot = new FollowBallGoalie();
        Assert.That(Lateral(bot, selfZ: 1f, ballZ: 1f), Is.EqualTo(0f), "같은 위치면 멈춤");
        Assert.That(Lateral(bot, selfZ: 1f, ballZ: 1.04f), Is.EqualTo(0f), "0.05 m 이하 차이는 무시");
    }

    [Test]
    public void TargetClampedInsideGoal()
    {
        var bot = new FollowBallGoalie();
        float limit = BotSpec.GoalHalfWidth - 0.5f;                      // 3.16 m
        Assert.That(Lateral(bot, selfZ: limit, ballZ: 10f), Is.EqualTo(0f), "골대 안쪽 끝에 있으면 더 안 감");
        Assert.That(Lateral(bot, selfZ: -limit, ballZ: -10f), Is.EqualTo(0f), "반대쪽도 마찬가지");
        Assert.That(Lateral(bot, selfZ: 0f, ballZ: 10f), Is.GreaterThan(0f), "가운데에서는 그쪽으로 감");
    }

    [Test]
    public void NeverDives_AndAllOutputsInRange()
    {
        var bot = new FollowBallGoalie();
        var r = new Random(5);
        var a = new float[GoalieAct.Size];
        for (int i = 0; i < 1000; i++)
        {
            var v = new GoalieView
            {
                SelfPos = new Vec3(0f, 0f, (float)(r.NextDouble() * 8 - 4)),
                BallPos = new Vec3((float)(r.NextDouble() * 12), (float)(r.NextDouble() * 3), (float)(r.NextDouble() * 30 - 15)),
                BallKicked = r.Next(2) == 0,
            };
            bot.Decide(v, a);
            Assert.That(a[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "다이브하면 안 됨");
            foreach (var x in a) Assert.That(x, Is.InRange(-1f, 1f));
        }
    }

    [Test]
    public void WrongArrayLength_Throws()
    {
        var bot = new FollowBallGoalie();
        Assert.Throws<ArgumentException>(() => bot.Decide(new GoalieView(), new float[3]));
    }

    [Test]
    public void InvalidSettings_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FollowBallGoalie(gain: 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FollowBallGoalie(margin: 4f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FollowBallGoalie(deadZone: -0.1f));
    }
}
