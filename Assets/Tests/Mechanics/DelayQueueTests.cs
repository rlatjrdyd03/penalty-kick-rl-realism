using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Mechanics;

public class DelayQueueTests
{
    [Test]
    public void ReturnsValueFromSixStepsAgo()
    {
        var q = new DelayQueue<int>(BotSpec.GoalieDelaySteps);   // 6
        q.Reset(-1);
        for (int step = 0; step < 6; step++)
            Assert.That(q.Push(step), Is.EqualTo(-1), $"{step}스텝: 아직 시작 값");
        Assert.That(q.Push(6), Is.EqualTo(0), "6스텝째에 0스텝 값이 보임");
        Assert.That(q.Push(7), Is.EqualTo(1));
        Assert.That(q.Delayed, Is.EqualTo(1), "Delayed = 마지막으로 돌려준 값");
    }

    [Test]
    public void ZeroDelay_ReturnsCurrent()
    {
        var q = new DelayQueue<int>(0);
        q.Reset(-1);
        Assert.That(q.Push(5), Is.EqualTo(5));
        Assert.That(q.Push(9), Is.EqualTo(9));
    }

    [Test]
    public void Reset_ClearsHistory()
    {
        var q = new DelayQueue<int>(3);
        q.Reset(0);
        for (int i = 1; i <= 10; i++) q.Push(i);
        q.Reset(100);
        Assert.That(q.Push(11), Is.EqualTo(100), "리셋 후에는 지난 판 값이 안 보임");
        Assert.That(q.Push(12), Is.EqualTo(100));
        Assert.That(q.Push(13), Is.EqualTo(100));
        Assert.That(q.Push(14), Is.EqualTo(11));
    }

    [Test]
    public void GoalieSeesKick_024SecondsLate()
    {
        // 키퍼 관측 전체(GoalieView)를 그대로 넣는 사용법
        var q = new DelayQueue<GoalieView>(BotSpec.GoalieDelaySteps);
        q.Reset(new GoalieView { BallKicked = false });
        const int kickStep = 10;
        int seenAt = -1;
        for (int step = 0; step < 30; step++)
        {
            var now = new GoalieView { BallKicked = step >= kickStep };
            if (q.Push(now).BallKicked && seenAt < 0) seenAt = step;
        }
        Assert.That(seenAt - kickStep, Is.EqualTo(BotSpec.GoalieDelaySteps), "6스텝 늦게 봄");
        Assert.That((seenAt - kickStep) / (float)BotSpec.DecisionHz, Is.EqualTo(0.24f).Within(1e-4f), "= 0.24초");
    }

    [Test]
    public void NegativeDelay_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DelayQueue<int>(-1));
    }
}
