using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Training;

public class ShooterBotsTests
{
    // 경기장 좌표: 공 x = −11, 슛 방향 +X → 공 뒤는 −X 쪽
    static readonly Vec3 Ball = new Vec3(BotSpec.PenaltySpotX, 0.11f, 0f);

    // 공 뒤로 back m, 좌우 z m 떨어진 슈터
    static ShooterView Behind(float back, float z) => new ShooterView
    {
        SelfPos = new Vec3(BotSpec.PenaltySpotX - BotSpec.ShootDirX * back, 0f, z),
        BallPos = Ball,
    };

    static float[] Run(IShooterBot bot, ShooterView v)
    {
        var a = new float[ShooterAct.Size];
        bot.Decide(v, a);
        return a;
    }

    [Test]
    public void MovesTowardBall()
    {
        var bot = new CenterShooter();
        float[][] starts = { new[] { 3f, 0f }, new[] { 2f, 2f }, new[] { 1.5f, -1.5f } };   // (뒤로 몇 m, 좌우)
        foreach (var p in starts)
        {
            var v = Behind(p[0], p[1]);
            var a = Run(bot, v);
            float toBallX = Ball.X - v.SelfPos.X, toBallZ = Ball.Z - v.SelfPos.Z;
            float dot = a[ShooterAct.MoveX] * toBallX + a[ShooterAct.MoveZ] * toBallZ;
            Assert.That(dot, Is.GreaterThan(0f), $"공 뒤 {p[0]} m, 좌우 {p[1]} m에서 공 쪽으로 가야 함");
            Assert.That(a[ShooterAct.MoveX] * BotSpec.ShootDirX, Is.GreaterThan(0f), "공 뒤에서 출발하면 슛 방향(+X)으로 감");

            float speed = (float)Math.Sqrt(a[ShooterAct.MoveX] * a[ShooterAct.MoveX] + a[ShooterAct.MoveZ] * a[ShooterAct.MoveZ]);
            Assert.That(speed, Is.EqualTo(0.7f).Within(1e-4f), "속도 비율 0.7");
        }
    }

    [Test]
    public void StopsWithinKickReach()
    {
        var a = Run(new CenterShooter(), Behind(0.2f, 0.1f));   // 공에서 약 0.22 m
        Assert.That(a[ShooterAct.MoveX], Is.EqualTo(0f));
        Assert.That(a[ShooterAct.MoveZ], Is.EqualTo(0f));
    }

    [Test]
    public void CenterShooter_AimsCenter()
    {
        var a = Run(new CenterShooter(), Behind(3f, 0f));
        Assert.That(ActionScale.ActToAimHeight(a[ShooterAct.AimY]), Is.EqualTo(1.0f).Within(1e-4f));
        Assert.That(ActionScale.ActToAimSide(a[ShooterAct.AimZ]), Is.EqualTo(0f).Within(1e-4f));
        Assert.That(ActionScale.ActToSpeed(a[ShooterAct.Power]), Is.EqualTo(0.7f * BotSpec.MaxShotSpeed).Within(1e-3f));
    }

    [Test]
    public void FixedCorner_AimsInsideCorrectCorner()
    {
        foreach (Corner c in Enum.GetValues(typeof(Corner)))
        {
            var a = Run(new FixedCornerShooter(c), Behind(3f, 0f));
            float y = ActionScale.ActToAimHeight(a[ShooterAct.AimY]);
            float z = ActionScale.ActToAimSide(a[ShooterAct.AimZ]);

            Assert.That(y, Is.InRange(0f, BotSpec.GoalHeight), $"{c}: 높이가 골대 안");
            Assert.That(z, Is.InRange(-BotSpec.GoalHalfWidth, BotSpec.GoalHalfWidth), $"{c}: 좌우가 골대 안");

            bool top = c == Corner.TopLeft || c == Corner.TopRight;
            bool right = c == Corner.TopRight || c == Corner.BottomRight;
            if (top) Assert.That(y, Is.GreaterThan(BotSpec.GoalHeight / 2f), $"{c}: 위쪽");
            else Assert.That(y, Is.LessThan(BotSpec.GoalHeight / 2f), $"{c}: 아래쪽");
            if (right) Assert.That(z, Is.GreaterThan(0f), $"{c}: 오른쪽(+Z)");
            else Assert.That(z, Is.LessThan(0f), $"{c}: 왼쪽(−Z)");

            Assert.That(ActionScale.ActToSpeed(a[ShooterAct.Power]), Is.EqualTo(0.8f * BotSpec.MaxShotSpeed).Within(1e-3f));
        }
        // 0.5 m 안쪽: 오른쪽 위 구석 = 높이 1.94 m, 좌우 3.16 m
        var tr = Run(new FixedCornerShooter(Corner.TopRight), Behind(3f, 0f));
        Assert.That(ActionScale.ActToAimHeight(tr[ShooterAct.AimY]), Is.EqualTo(1.94f).Within(1e-3f));
        Assert.That(ActionScale.ActToAimSide(tr[ShooterAct.AimZ]), Is.EqualTo(3.16f).Within(1e-3f));
    }

    [Test]
    public void AimAndPower_StayTheSame_WhileApproaching()
    {
        IShooterBot[] bots = { new CenterShooter(), new FixedCornerShooter(Corner.BottomLeft) };
        foreach (var bot in bots)
        {
            var first = Run(bot, Behind(4f, 1.5f));
            // 공에 가까워지는 여러 위치 (마지막은 0.3 m 안)
            float[][] path = { new[] { 3f, 1f }, new[] { 1.5f, 0.5f }, new[] { 0.8f, 0.2f }, new[] { 0.1f, 0f } };
            foreach (var p in path)
            {
                var a = Run(bot, Behind(p[0], p[1]));
                Assert.That(a[ShooterAct.AimY], Is.EqualTo(first[ShooterAct.AimY]), $"{bot.Name}: 높이 목표가 바뀌면 안 됨");
                Assert.That(a[ShooterAct.AimZ], Is.EqualTo(first[ShooterAct.AimZ]), $"{bot.Name}: 좌우 목표가 바뀌면 안 됨");
                Assert.That(a[ShooterAct.Power], Is.EqualTo(first[ShooterAct.Power]), $"{bot.Name}: 세기가 바뀌면 안 됨");
            }
        }
    }

    [Test]
    public void OutputsInRange_AndWrongLengthThrows()
    {
        var r = new Random(9);
        IShooterBot[] bots = { new CenterShooter(), new FixedCornerShooter(Corner.TopLeft), new FixedCornerShooter(Corner.BottomRight) };
        foreach (var bot in bots)
        {
            for (int i = 0; i < 500; i++)
            {
                var a = Run(bot, Behind((float)(r.NextDouble() * 10 - 3), (float)(r.NextDouble() * 10 - 5)));
                foreach (var v in a) Assert.That(v, Is.InRange(-1f, 1f), bot.Name);
            }
            Assert.Throws<ArgumentException>(() => bot.Decide(new ShooterView(), new float[4]));
        }
    }

    [Test]
    public void InvalidSettings_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FixedCornerShooter(Corner.TopLeft, margin: 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FixedCornerShooter(Corner.TopLeft, powerFraction: 1.2f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CenterShooter(speedFraction: 0f).Decide(Behind(3f, 0f), new float[ShooterAct.Size]));
    }
}
