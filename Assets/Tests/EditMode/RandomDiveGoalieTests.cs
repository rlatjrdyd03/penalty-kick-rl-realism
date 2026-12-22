using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Training;

public class RandomDiveGoalieTests
{
    static readonly GoalieView BeforeKick = new GoalieView { BallKicked = false, HasDived = false };
    static readonly GoalieView AfterKick = new GoalieView { BallKicked = true, HasDived = false };
    static readonly GoalieView AlreadyDived = new GoalieView { BallKicked = true, HasDived = true };

    [Test]
    public void NoDive_BeforeKick()
    {
        var bot = new RandomDiveGoalie(seed: 1);
        var a = new float[GoalieAct.Size];
        bot.Decide(BeforeKick, a);
        Assert.That(a[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "킥 전에 뛰면 안 됨");
    }

    [Test]
    public void Dives_AfterKick_OnlyOnce()
    {
        var bot = new RandomDiveGoalie(seed: 1);
        var a = new float[GoalieAct.Size];
        bot.Decide(AfterKick, a);
        Assert.That(a[GoalieAct.DiveStart], Is.GreaterThan(0f), "킥을 보면 뛰어야 함");
        bot.Decide(AlreadyDived, a);
        Assert.That(a[GoalieAct.DiveStart], Is.LessThanOrEqualTo(0f), "이미 뛰었으면 다시 요청 안 함");
    }

    [Test]
    public void SameSeed_SameDives()
    {
        var b1 = new RandomDiveGoalie(seed: 7);
        var b2 = new RandomDiveGoalie(seed: 7);
        var a1 = new float[GoalieAct.Size];
        var a2 = new float[GoalieAct.Size];
        for (int ep = 0; ep < 50; ep++)
        {
            b1.ResetEpisode(); b2.ResetEpisode();
            b1.Decide(AfterKick, a1); b2.Decide(AfterKick, a2);
            for (int i = 0; i < GoalieAct.Size; i++)
                Assert.That(a1[i], Is.EqualTo(a2[i]), $"{ep}번째 판이 다름");
        }
    }

    [Test]
    public void DivesBothWays_AndStaysInRange()
    {
        var bot = new RandomDiveGoalie(seed: 3);
        var a = new float[GoalieAct.Size];
        int left = 0, right = 0;
        for (int ep = 0; ep < 1000; ep++)
        {
            bot.ResetEpisode();
            bot.Decide(AfterKick, a);
            foreach (var v in a) Assert.That(v, Is.InRange(-1f, 1f));
            Assert.That(a[GoalieAct.Lateral], Is.EqualTo(0f));
            if (a[GoalieAct.DiveZ] < 0f) left++; else right++;
        }
        // 고르게 골랐다면 1,000판 중 한쪽이 300판 밑으로 떨어질 일은 거의 없음
        Assert.That((float)left, Is.GreaterThan(300f), "왼쪽 다이브가 너무 적음");
        Assert.That((float)right, Is.GreaterThan(300f), "오른쪽 다이브가 너무 적음");
    }
}
