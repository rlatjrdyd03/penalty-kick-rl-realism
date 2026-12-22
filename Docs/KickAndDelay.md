# 킥 규칙과 관측 지연 (J4용 부품)

경기 규칙 중 순수 계산 부분입니다. 에이전트(J3·J4)는 이 두 클래스를 불러 쓰고, Unity 쪽 일(공에 힘 주기, 이동 멈추기)만 하면 됩니다.

- 위치: `Assets/Scripts/Mechanics/` (어셈블리 `PenaltyKick.Mechanics`, 순수 C#, `PenaltyKick.Bots` 참조)
- 테스트: `Assets/Tests/Mechanics/` (14개)
- 에이전트 스크립트가 별도 `.asmdef`에 있으면 참조에 `PenaltyKick.Mechanics` 추가

## 1. KickController (킥 규칙, 팀 확정)

슈터가 공 **0.3 m 안**에 들어온 **첫 결정 스텝**의 AimY·AimZ·Power로 킥을 확정하고, **0.12초(3스텝) 뒤** 발사합니다. **1.6초(40스텝)** 안에 확정하지 못하면 시간 초과입니다.

| 단계 (`KickPhase`) | 뜻 | 에이전트가 할 일 |
|---|---|---|
| `Approaching` | 다가가는 중 | MoveX·MoveZ대로 이동 |
| `Locked` | 확정, 발사 대기 | 이동 멈춤 (`MovementAllowed == false`) |
| `FireNow` | 이번 스텝에 발사 (한 번만) | `LockedAimHeight`, `LockedAimSide`, `LockedShotSpeed`로 공 발사 |
| `Done` | 발사 끝 | 판정 기다림 |
| `TimedOut` | 1.6초 안에 공에 못 닿음 | 판정 관리자에 알림 (Miss로 셀지 따로 둘지는 팀 결정) |

```csharp
using PenaltyKick.Mechanics;

readonly KickController kick = new KickController();   // 기본: 0.3 m, 0.12초, 1.6초

public override void OnEpisodeBegin() { kick.Reset(); /* … */ }

public override void OnActionReceived(ActionBuffers actions)
{
    var a = actions.ContinuousActions;
    float dist = /* 슈터–공 x-z 평면 거리 */;
    var phase = kick.Update(dist, a[ShooterAct.AimY], a[ShooterAct.AimZ], a[ShooterAct.Power]);

    if (kick.MovementAllowed)
        Move(ActionScale.ActToRunSpeed(a[ShooterAct.MoveX]), ActionScale.ActToRunSpeed(a[ShooterAct.MoveZ]));
    else
        Stop();

    if (phase == KickPhase.FireNow)
        ball.Launch(kick.LockedAimHeight, kick.LockedAimSide, kick.LockedShotSpeed);   // A2의 발사 함수
    else if (phase == KickPhase.TimedOut)
        match.ReportTimeout();                                                         // J2 판정 관리자
}
```

`Update`는 **결정 스텝마다 한 번**(OnActionReceived) 부릅니다. Decision Period 2(25 Hz) 기준이라, 물리 스텝마다 부르면 0.12초·1.6초가 맞지 않습니다.

**Decision Requester의 Take Actions Between Decisions를 끄거나, 결정 스텝에서만 `kick.Update`를 부릅니다.** 기본값(켜짐)이면 `OnActionReceived`가 물리 스텝(0.02초)마다 불려서 0.12초가 0.06초, 1.6초가 0.8초가 됩니다.

## 2. DelayQueue (키퍼 관측 지연)

결정 스텝마다 지금 값을 넣으면 6스텝(0.24초) 전 값을 돌려줍니다. 판 시작 후 처음 6스텝은 시작 장면을 돌려줍니다.

`GoalieView`를 통째로 넣는 방식을 추천합니다. 관찰(CollectObservations)과 규칙 봇(Heuristic)이 같은 지연 값을 보게 됩니다.

```csharp
using PenaltyKick.Mechanics;

readonly DelayQueue<GoalieView> delayed = new DelayQueue<GoalieView>(BotSpec.GoalieDelaySteps);   // 6

public override void OnEpisodeBegin() { delayed.Reset(CurrentView()); /* … */ }

public override void CollectObservations(VectorSensor sensor)
{
    GoalieView v = delayed.Push(CurrentView());   // 결정 스텝마다 한 번
    v.HasDived = hasDived;                        // 내 상태는 지연 없이
    // v의 값으로 관찰 추가 (공·슈터 정보는 0.24초 전 값)
    lastView = v;                                 // Heuristic()에서 규칙 봇에 그대로 넘김
}

GoalieView CurrentView() => new GoalieView
{
    SelfPos = transform.position.ToVec3(),   SelfVel = rb.linearVelocity.ToVec3(),
    ShooterPos = shooter.position.ToVec3(),  ShooterVel = shooterRb.linearVelocity.ToVec3(),
    ShooterFacing = shooter.forward.ToVec3(),
    BallPos = ball.position.ToVec3(),        BallVel = ballRb.linearVelocity.ToVec3(),
    BallKicked = ballKicked,
};
```

ML-Agents에서 `CollectObservations`는 결정 스텝마다 한 번 불리므로 여기서 `Push`하면 지연이 정확히 6스텝이 됩니다. 다른 곳에서 한 번 더 `Push`하지 않도록 주의합니다.

## 3. 테스트로 확인한 것

- 지연 큐: 6결정(0.24초) 전 스냅샷, 처음 6결정은 시작 값, 리셋하면 지난 판 기록이 사라짐. 관측 수집 후 발사하므로 발사 인지는 다음 결정 간격을 포함해 약 0.28초 (2026-11-21 팀 계약)
- 킥: 기본 3스텝 지연·40스텝 제한, 0.3 m 안 첫 스텝에 확정, 확정 후 행동값 무시, 확정 3스텝(0.12초) 뒤 딱 한 번 발사, 40스텝째 시간 초과, 39스텝째 확정하면 시간 초과 안 됨, 리셋

## 4. 팀에서 정한 것 (2026-11-19)

1. 시간 초과(`TimedOut`, 1.6초 안에 킥 확정 못 함)는 **바로 Miss로 판 종료**. 판 전체 3초 제한은 안전장치로 따로 둠 (`PenaltyEnv`, 진성)
2. 공 발사는 **`ShotLaunch`로 통일** (`Docs/ShotLaunch.md`). 위 예시의 `ball.Launch(...)` 자리에 그 계산을 씀
3. 결과 CSV의 `dive_start_time`은 **공 발사 순간(`FireNow`)이 0초**. 킥 확정(`Locked`)보다 0.12초 뒤
4. 아직 남은 것: 확정 후 슈터를 완전히 멈출지, 감속만 할지 (`MovementAllowed`가 false일 때)
