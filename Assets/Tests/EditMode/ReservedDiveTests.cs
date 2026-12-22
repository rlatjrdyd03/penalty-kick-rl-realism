using NUnit.Framework;
using PenaltyKick.Bots;

/// <summary>C안(예약 다이브): 발사 전 다이브는 예약만, 몸은 발사 순간부터. 꺼져 있으면 예전과 같음.</summary>
public class ReservedDiveTests
{
    static DiveGate Gate(bool enabled) { var g = new DiveGate { Enabled = enabled }; g.Reset(); return g; }

    [Test]
    public void Disabled_PreKickRequest_StartsImmediately()
    {
        var g = Gate(false);
        Assert.IsTrue(g.Request(kicked: false, now: 0.1f, y: 0.5f, z: 3f));
        Assert.IsTrue(g.Started);
        Assert.IsFalse(g.Reserved);
        Assert.IsFalse(g.OnLaunch(), "예약이 없으니 발사 순간에 다시 시작하지 않음");
    }

    [Test]
    public void Enabled_PreKickRequest_OnlyReserves_UntilLaunch()
    {
        var g = Gate(true);
        Assert.IsFalse(g.Request(kicked: false, now: 0.2f, y: 0.8f, z: -2.5f), "발사 전에는 몸이 안 움직임");
        Assert.IsTrue(g.Reserved);
        Assert.IsFalse(g.Started);
        Assert.AreEqual(0.2f, g.ReserveTime, 1e-6f);

        Assert.IsTrue(g.OnLaunch(), "발사 순간 예약한 다이브 시작");
        Assert.IsTrue(g.Started);
        Assert.AreEqual(0.8f, g.TargetY, 1e-6f);
        Assert.AreEqual(-2.5f, g.TargetZ, 1e-6f);
        Assert.IsFalse(g.OnLaunch(), "한 판에 한 번");
    }

    [Test]
    public void Enabled_ReservationIsFinal_LaterRequestsIgnored()
    {
        var g = Gate(true);
        g.Request(false, 0.1f, 0.5f, 3f);
        Assert.IsFalse(g.Request(false, 0.3f, 0.5f, -3f), "예약 뒤 방향 바꾸기 불가");
        Assert.IsFalse(g.Request(true, 0.9f, 0.5f, -3f), "발사 후 요청도 무시 (예약이 이미 있음)");
        g.OnLaunch();
        Assert.AreEqual(3f, g.TargetZ, 1e-6f);
    }

    [Test]
    public void Enabled_NoReservation_PostKickDiveStartsImmediately()
    {
        var g = Gate(true);
        Assert.IsFalse(g.OnLaunch(), "예약 없으면 발사 순간 아무 일 없음");
        Assert.IsTrue(g.Request(kicked: true, now: 1.0f, y: 0.3f, z: 1.5f), "발사를 보고 뛰는 다이브는 예전처럼 바로");
        Assert.IsFalse(g.Reserved);
        Assert.AreEqual(-1f, g.ReserveTime);
    }

    [Test]
    public void Reset_ClearsEverything_ButKeepsEnabled()
    {
        var g = Gate(true);
        g.Request(false, 0.1f, 0.5f, 3f);
        g.OnLaunch();
        g.Reset();
        Assert.IsFalse(g.Reserved);
        Assert.IsFalse(g.Started);
        Assert.AreEqual(-1f, g.ReserveTime);
        Assert.IsTrue(g.Enabled);
        Assert.IsFalse(g.Request(false, 0.2f, 0.5f, 1f), "새 판에서도 C안 규칙 유지");
    }
}
