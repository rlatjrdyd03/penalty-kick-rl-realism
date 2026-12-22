using System;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Mechanics;

public class KickControllerTests
{
    const float Far = 2f, Near = 0.2f;     // 공에서 2 m(멀리), 0.2 m(킥 확정 거리 안)

    [Test]
    public void DefaultTiming_Is3StepsDelay_40StepsLimit()
    {
        var k = new KickController();
        Assert.That(k.FireDelaySteps, Is.EqualTo(3), "0.12초 × 25 Hz");
        Assert.That(k.MaxApproachSteps, Is.EqualTo(40), "1.6초 × 25 Hz");
    }

    [Test]
    public void Approaching_UntilWithinReach()
    {
        var k = new KickController();
        for (int i = 0; i < 5; i++)
        {
            Assert.That(k.Update(Far, 0.1f, 0.2f, 0.3f) == KickPhase.Approaching, Is.True);
            Assert.That(k.MovementAllowed, Is.True, "확정 전에는 이동 가능");
        }
        Assert.That(k.Update(Near, 0.1f, 0.2f, 0.3f) == KickPhase.Locked, Is.True, "0.3 m 안이면 확정");
        Assert.That(k.MovementAllowed, Is.False, "확정 후에는 이동 멈춤");
    }

    [Test]
    public void LocksValuesAtFirstStepInReach_AndIgnoresLaterValues()
    {
        var k = new KickController();
        k.Update(Near, 0.5f, -0.4f, 0.8f);                 // 확정
        k.Update(Near, -1f, 1f, -1f);                      // 이후 값은 무시돼야 함
        k.Update(Far, 0f, 0f, 0f);
        Assert.That(k.LockedAimY, Is.EqualTo(0.5f));
        Assert.That(k.LockedAimZ, Is.EqualTo(-0.4f));
        Assert.That(k.LockedPower, Is.EqualTo(0.8f));
        Assert.That(k.LockedAimSide, Is.EqualTo(ActionScale.ActToAimSide(-0.4f)).Within(1e-5f), "실제 값 변환");
        Assert.That(k.LockedShotSpeed, Is.EqualTo(ActionScale.ActToSpeed(0.8f)).Within(1e-5f));
    }

    [Test]
    public void FiresExactly3StepsAfterLock_OnlyOnce()
    {
        var k = new KickController();
        k.Update(Far, 0, 0, 0);
        int lockStep = 1;
        Assert.That(k.Update(Near, 0, 0, 0) == KickPhase.Locked, Is.True);   // 1번 스텝에 확정

        int fireCount = 0, fireStep = -1;
        for (int step = lockStep + 1; step < 15; step++)
        {
            if (k.Update(Near, 0, 0, 0) == KickPhase.FireNow) { fireCount++; fireStep = step; }
        }
        Assert.That(fireCount, Is.EqualTo(1), "발사는 한 번만");
        Assert.That(fireStep - lockStep, Is.EqualTo(3), "확정 3스텝 뒤 발사");
        Assert.That((fireStep - lockStep) / (float)BotSpec.DecisionHz, Is.EqualTo(0.12f).Within(1e-4f), "= 0.12초");
        Assert.That(k.Phase == KickPhase.Done, Is.True);
    }

    [Test]
    public void TimesOut_After40StepsWithoutReachingBall()
    {
        var k = new KickController();
        for (int i = 0; i < 39; i++) Assert.That(k.Update(Far, 0, 0, 0) == KickPhase.Approaching, Is.True, $"{i + 1}스텝");
        Assert.That(k.Update(Far, 0, 0, 0) == KickPhase.TimedOut, Is.True, "40스텝(1.6초)째 시간 초과");
        Assert.That(k.Update(Near, 0, 0, 0) == KickPhase.TimedOut, Is.True, "시간 초과 뒤에는 킥 안 됨");
    }

    [Test]
    public void LockingBeforeLimit_DoesNotTimeOut()
    {
        var k = new KickController();
        for (int i = 0; i < 38; i++) k.Update(Far, 0, 0, 0);
        Assert.That(k.Update(Near, 0, 0, 0) == KickPhase.Locked, Is.True, "39스텝째 확정");
        for (int i = 0; i < 10; i++)
        {
            k.Update(Near, 0, 0, 0);
            Assert.That(k.Phase != KickPhase.TimedOut, Is.True, "확정 뒤에는 40스텝이 지나도 시간 초과 아님");
        }
        Assert.That(k.Phase == KickPhase.Done, Is.True, "발사까지 끝남");
    }

    [Test]
    public void Reset_StartsOver()
    {
        var k = new KickController();
        k.Update(Near, 0.5f, 0.5f, 0.5f);
        k.Reset();
        Assert.That(k.Phase == KickPhase.Approaching, Is.True);
        Assert.That(k.StepsElapsed, Is.EqualTo(0));
        Assert.That(k.LockedAimY, Is.EqualTo(0f));
    }

    [Test]
    public void ZeroDelay_FiresImmediately_AndNoLimitWhenZero()
    {
        var k = new KickController(fireDelaySeconds: 0f, maxApproachSeconds: 0f);
        for (int i = 0; i < 100; i++) k.Update(Far, 0, 0, 0);
        Assert.That(k.Phase == KickPhase.Approaching, Is.True, "제한 0이면 시간 초과 없음");
        Assert.That(k.Update(Near, 0, 0, 0) == KickPhase.FireNow, Is.True, "지연 0이면 확정 즉시 발사");
    }

    [Test]
    public void InvalidSettings_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new KickController(reach: 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new KickController(fireDelaySeconds: -0.1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new KickController(maxApproachSeconds: -1f));
    }
}
