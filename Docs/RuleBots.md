# 규칙 봇 (Rule Bots)

학습하지 않고 정해진 규칙대로만 움직이는 상대입니다. 1·2단계 학습의 상대(학습용)와 성장을 재는 시험 상대(평가용)로 쓰입니다.

## 1. 폴더 구성

| 경로 | 어셈블리 | 내용 |
|---|---|---|
| `Assets/Scripts/Bots/Core/` | PenaltyKick.Bots | 규격·몸 한계(`BotSpec`), 행동 자리(`ShooterAct`, `GoalieAct`), 값 변환(`ActionScale`), 관측(`ShooterView`, `GoalieView`), 인터페이스(`IShooterBot`, `IGoalieBot`), 공 발사 계산(`ShotLaunch`, [문서](ShotLaunch.md)) |
| `Assets/Scripts/Bots/Training/` | PenaltyKick.Bots | 학습용 봇 6종, 선택기(`TrainingBotPicker`), 섞기 포장(`PickingGoalie`, `PickingShooter`) |
| `Assets/Scripts/Bots/Evaluation/` | PenaltyKick.Bots | 평가용 '어려움' 봇 2종 |
| `Assets/Scripts/Bots/Setup/` | PenaltyKick.Bots | `BotFactory`: 인스펙터 enum → 봇 객체 |
| `Assets/Scripts/Bots/Unity/` | PenaltyKick.Bots.Unity | `BotBridge`: Vector3 → Vec3, 봇 행동 → ML-Agents 행동 버퍼 |
| `Assets/Tests/EditMode/` | PenaltyKick.Bots.Tests | 단위 테스트 (Test Runner → EditMode) |

`PenaltyKick.Bots`는 **No Engine References**가 켜져 있어 Unity에 의존하지 않는 순수 C#입니다. 경기장·에이전트 없이 테스트할 수 있습니다.

## 1-1. 좌표와 행동값 변환 (확정)

| 항목 | 값 | 코드 |
|---|---|---|
| 골라인 | x = 0 | `BotSpec.GoalLineX` |
| 페널티 지점(공) | x = −11, z = 0 | `BotSpec.PenaltySpotX` |
| 슛 방향 | +X (슈터 → 골대). 공 뒤 = −X 쪽 | `BotSpec.ShootDirX = 1` |
| 좌우 | 왼쪽 −Z, 오른쪽 +Z (월드 좌표) | |
| 이동 (MoveX·MoveZ·Lateral) | 월드 좌표 축 방향, −1~1 → 최대 속도의 −100~100% | `ActToRunSpeed`, `ActToLateralSpeed` |
| 슛 목표 (AimY·AimZ) | 높이 0~3.0 m, 좌우 ±4.5 m (골대 밖도 가능) | `AimHeightToAct` / `ActToAimHeight`, `AimSideToAct` / `ActToAimSide` |
| 다이브 목표 (DiveY·DiveZ) | 높이 0~2.44 m, 좌우 ±3.66 m (골대 크기) | `DiveHeightToAct` / `ActToDiveHeight`, `DiveSideToAct` / `ActToDiveSide` |
| 슛 세기 (Power) | 0~27 m/s | `SpeedToAct` / `ActToSpeed` |
| 슈터 최대 달리기 속도 | **J3에서 결정** (지금 0) | `BotSpec.ShooterMaxRunSpeed` |
| 키퍼 최대 좌우 속도 | **J3에서 결정** (지금 0) | `BotSpec.GoalieMaxLateralSpeed` |
| 킥 | 공 0.3 m 안에서 그때의 목표·세기로 확정, 0.12초 뒤 발사 (J4 구현) | `BotSpec.KickReach` |
| 키퍼 관측 지연 | 6결정(0.24초) 전 스냅샷. 관측 후 발사하므로 실제 발사 인지는 다음 결정 간격 포함 약 0.28초 (BallKicked 포함) | `BotSpec.GoalieDelaySteps` |

에이전트도 같은 `ActionScale`을 써서 행동값을 실제 값으로 바꿉니다. 봇과 에이전트의 변환이 어긋날 일이 없도록 숫자는 `BotSpec`에서만 고칩니다.

## 2. 봇 목록

### 학습용 (1·2단계에서만 사용)

| 종류 (`BotFactory` enum) | Name | 난이도 | 규칙 |
|---|---|---|---|
| `GoalieBotKind.TrainStandStill` | train_goalie_standstill | 쉬움 | 가운데 서 있음, 다이브 안 함 |
| `GoalieBotKind.TrainRandomDive` | train_goalie_random_dive | 쉬움 | 판마다 골대 안 무작위 지점을 골라 두고, 킥을 보면 그쪽으로 다이브 |
| `GoalieBotKind.TrainFollowBall` | train_goalie_follow_ball | 보통 | 공 좌우 위치를 따라 좌우로만 이동 (포스트에서 0.5 m 안쪽까지), 다이브 안 함 |
| `GoalieBotKind.TrainMix` | train_goalie_mix | 섞기 | 판마다 위 3종 중 하나. 보통 비율이 진행률 0 → 1에서 20% → 60% |
| `ShooterBotKind.TrainCenter` | train_shooter_center | 쉬움 | 높이 1.0 m, 좌우 0 m, 세기 70% |
| `ShooterBotKind.TrainFixedCorner` | train_shooter_fixed_corner | 쉬움 | 정해 둔 구석 하나 (포스트·바닥·크로스바에서 0.5 m 안쪽), 세기 80% |
| `ShooterBotKind.TrainRandomCorner` | train_shooter_random_corner | 보통 | 판마다 네 구석 중 하나, 세기 80% |
| `ShooterBotKind.TrainMix` | train_shooter_mix | 섞기 | 판마다 위 3종 중 하나. 보통 비율 20% → 60% |

학습용 슈터는 모두 공을 향해(공 뒤 −X 쪽에서 +X 방향으로) 최대 이동 속도의 70%로 다가가고, 공 0.3 m 안에서 멈춰 에이전트의 킥 확정을 기다립니다. 슛목표·세기는 접근 중 매 스텝 같은 값입니다.

### 평가용 '어려움' (학습에 절대 쓰지 않음)

| 종류 | Name | 규칙 | 조정값 (기본) |
|---|---|---|---|
| `GoalieBotKind.EvalPredictive` | eval_goalie_predictive | 다이브 전 공 좌우 위치를 따라 이동 → 슈터 몸 방향(+X 쪽)을 공에서 골라인(x = 0)까지 늘여 슛 방향 예측 → 슈터–공 거리 ≤ 다이브 거리(또는 킥을 봄)면 예측 쪽으로 다이브 | 다이브 거리 0.7 m (`PredictiveGoalie.DefaultDiveDistance`, 시뮬레이션 추천), 다이브 높이 1.22 ± 0.3 m (판마다 무작위, `DefaultHeightJitter`, 시드 고정) |
| `ShooterBotKind.EvalGap` | eval_shooter_gap | 공 뒤(−X) 비스듬한 경유 지점을 거쳐 사선 접근 (들어오는 쪽 +Z/−Z는 판마다 무작위) → 공 0.3 m 안 첫 순간 키퍼가 움직인 반대쪽 낮은 구석으로 결정·고정 (키퍼 좌우 속도 < 0.1 m/s면 판마다 뽑아 둔 무작위 쪽) | 포스트 안쪽 0.5 m, 높이 0.5 m, 세기 87.5%, 접근 각도 ±30°(판마다 무작위) |

## 3. 분리 원칙

1. 평가용 봇(`Evaluation`)은 학습 설정에서 **절대** 쓰지 않습니다. 미리 연습하면 성장 곡선이 부풀려집니다.
2. `Evaluation` 코드는 `Training` 코드를 참조하지 않습니다. 둘을 모두 아는 곳은 `Setup/BotFactory`뿐입니다.
3. 학습 중 에이전트 인스펙터에서는 `Train*` 종류만 고릅니다. 평가 씬에서만 `Eval*`을 고릅니다.

## 4. 에이전트 연결 방법

에이전트의 `Heuristic(in ActionBuffers actionsOut)`에서 **View 만들기 → `bot.Decide(view, buf)` → `BotBridge.CopyTo(buf, actionsOut)`** 순서로 부릅니다. 규칙 봇을 쓰는 쪽은 Behavior Parameters의 Behavior Type을 **Heuristic Only**로 둡니다.

에이전트 스크립트가 별도 `.asmdef`에 있으면 그 참조에 `PenaltyKick.Bots`, `PenaltyKick.Bots.Unity`를 추가합니다. 없으면 자동으로 보입니다.

### 키퍼 에이전트 (제안, 실제 필드 이름은 에이전트 코드에 맞출 것)

```csharp
using PenaltyKick.Bots;
using PenaltyKick.Bots.Setup;
using PenaltyKick.Bots.UnityBridge;

[SerializeField] GoalieBotKind heuristicBot = GoalieBotKind.TrainMix;
[SerializeField] int botSeed = 1;
IGoalieBot bot;
readonly float[] botActions = new float[GoalieAct.Size];

public override void Initialize()
{
    // 기존 초기화 코드 …
    bot = BotFactory.CreateGoalie(heuristicBot, botSeed, () => TrainingProgress());
}

public override void OnEpisodeBegin()
{
    // 기존 리셋 코드 …
    bot.ResetEpisode();                      // TrainMix면 여기서 이번 판 봇을 새로 뽑음
}

public override void Heuristic(in ActionBuffers actionsOut)
{
    var d = delayedSnapshot;                 // 6스텝(0.24초) 전 관측 (박진성의 지연 큐)
    var view = new GoalieView
    {
        SelfPos = d.selfPos.ToVec3(),        SelfVel = d.selfVel.ToVec3(),
        ShooterPos = d.shooterPos.ToVec3(),  ShooterVel = d.shooterVel.ToVec3(),
        ShooterFacing = d.shooterForward.ToVec3(),
        BallPos = d.ballPos.ToVec3(),        BallVel = d.ballVel.ToVec3(),
        BallKicked = d.ballKicked,           // 이것도 지연된 값
        HasDived = hasDived,                 // 내 상태는 지연 없이
    };
    bot.Decide(view, botActions);
    BotBridge.CopyTo(botActions, actionsOut);
}
```

### 슈터 에이전트 (제안)

```csharp
[SerializeField] ShooterBotKind heuristicBot = ShooterBotKind.TrainMix;
[SerializeField] int botSeed = 1;
IShooterBot bot;
readonly float[] botActions = new float[ShooterAct.Size];

// Initialize: bot = BotFactory.CreateShooter(heuristicBot, botSeed, () => TrainingProgress());
// OnEpisodeBegin: bot.ResetEpisode();

public override void Heuristic(in ActionBuffers actionsOut)
{
    var view = new ShooterView               // 슈터는 지연 없음
    {
        SelfPos = transform.position.ToVec3(),  SelfVel = rb.linearVelocity.ToVec3(),
        BallPos = ball.position.ToVec3(),
        GoaliePos = goalie.position.ToVec3(),   GoalieVel = goalieRb.linearVelocity.ToVec3(),
        GoalieDived = goalieAgent.HasDived,
        StepsLeft = MaxStep - StepCount,
    };
    bot.Decide(view, botActions);
    BotBridge.CopyTo(botActions, actionsOut);
}
```

`TrainingProgress()`는 1·2단계 학습 진행률(0~1)을 돌려주는 함수입니다. 예: 현재 학습 스텝 ÷ 그 단계 총 스텝. 어떻게 얻을지는 학습 설정과 함께 정합니다(아래 7번).

## 5. 확인 방법

1. **단위 테스트:** Window > General > Test Runner → EditMode → Run All (59개).
2. **봇끼리 100판:** 슈터 `TrainCenter` 또는 `EvalGap`, 키퍼 `TrainFollowBall` 또는 `EvalPredictive`로 양쪽 Heuristic Only → 100판 실행 → 에피소드가 끝까지 돌고 Goal / Save / Miss 판정이 화면과 일치하는지 확인.
3. **평가용 봇 난이도 균형:** `EvalGap` vs `EvalPredictive` 1,000판 → 득점률이 20~80%인지 확인. 벗어나면 아래 순서로 조정.
   - Unity 밖 단순 시뮬레이션으로 미리 본 결과와 추천 시작값(다이브 거리 0.7 m): [EvalBalanceSim.md](EvalBalanceSim.md)
   - 득점률이 너무 높음(키퍼가 약함): 키퍼 다이브 거리 늘리기(0.5 → 0.7 m), 슈터 세기 낮추기(87.5% → 85%)
   - 득점률이 너무 낮음(키퍼가 강함): 다이브 거리 줄이기(0.5 → 0.3 m), 슈터 높이 낮추기·포스트 쪽으로(여유 0.5 → 0.4 m)

## 6. 최종 조정값 (난이도 균형 후 기록)

| 항목 | 기본값 | 최종값 | 1,000판 결과 |
|---|---|---|---|
| 예측형 키퍼 다이브 거리 | 0.7 m | **0.7 m** (확정) | 득점률 **51.1%** (Goal 511) |
| 빈 곳 슈터 포스트 여유 | 0.5 m | **0.5 m** (그대로) | 선방률 **48.9%** (Save 489) |
| 빈 곳 슈터 높이 | 0.5 m | **0.5 m** (그대로) | 골대 밖 **0.0%** (Miss 0) |
| 빈 곳 슈터 세기 | 87.5% | **87.5%** (그대로) | |
| 조정 날짜 · 담당 | | 2026-11-21 측정(석용, A6 실행기) · 2026-11-24 기록·확정(동현, 팀 회의) | |

측정 조건 (이 조건이 바뀌면 1,000판을 다시 돌린다):

- 코드: main `f6e6ad5`(#22) 기준 장면, A6 평가 실행기(`EvaluationRun`) 규칙 봇 모드, 기본 설정(time_scale 20)
- 대전: `EvalGap`(접근 쪽 ±30° 판마다 무작위) vs `EvalPredictive`(다이브 거리 0.7 m), A5 시작 위치 1~1,000번
- 키퍼 판정: 몸 중심 높이 1.0 m의 반지름 1.0 m 구(자식, 태그 Keeper, Is Trigger 끔, Kinematic), 보이는 캡슐은 판정 없음
- 속도: 슈터 최대 5 m/s, 키퍼 좌우 2.5 m/s, 다이브 6.7 m/s / 킥 0.3 m 확정 · 0.12초 뒤 발사 · 1.6초 제한 / 키퍼 관측 지연 6결정(0.24초), 발사 인지 약 0.28초(발사 결정의 관측은 이미 수집돼 다음 결정에 반영)
- 시뮬레이션 예상(52%, [EvalBalanceSim.md](EvalBalanceSim.md))과 차이 0.9%p. 1,000판 표준오차(약 1.6%p) 안이라 일치로 본다
- 20~80% 범위의 가운데라 학습한 모델이 위·아래 어느 쪽으로 움직여도 성장 곡선에서 보인다

### 6-1. J6(슛 실행 오차·다이브 판정 개선) 이후 재측정

위 표는 슛 오차가 없고 슈터 몸 충돌 수정(PR #34) 전 환경의 값이므로, 수정 후 기준선과 직접 비교하지 않는다. J6(PR #35)에서 슛 실행 오차(좌우 σ = 0.40 m × (속도/18)^1.15)가 들어가면서 다시 쟀다.

| 측정 | 포스트 여유 | Goal | Save | Miss | 비고 |
|---|---|---|---|---|---|
| 2026-11-29 석용 (PR35 `8db0ea3` + A7 기록 연결) | 0.5 m | 703 | 101 | 196 | Save 중 19판은 발사 전 t=0 Save (아래 버그). 빼면 981판 기준 Goal 71.7% / Save 8.4% / Miss 20.0% |
| 예상 (위 측정의 실제 오차·다이브 기록으로 재계산, 동현) | **0.9 m** | 약 72% | 약 20% | 약 8% | 단순 계산이라 Miss를 약 4%p 높게 보는 경향 |
| **2026-11-29 석용 재측정** (t=0 버그 수정 + 여유 0.9 m) | **0.9 m** | **741** | **214** | **45** | **Goal 74.1% / Save 21.4% / Miss 4.5%** (발사 전 t=0 Save **0판**, EditMode 99/99 통과) |
| 2026-11-30 최신 #35 `7111d05` + 여유 0.9 m 재검증 | 0.9 m | 741 | 214 | 45 | 슈터 모델 지연 6결정 코드. CSV 및 A5 시작 위치 2,000건 검사 통과 |

- **Miss 20%의 원인:** 버그가 아니라 조준 위치. 실측 좌우 오차 σ = 0.556 m(식 0.546 m와 일치), 3.16 m 조준은 골대 끝(공 반지름 빼고 3.55 m)까지 0.39 m라 약 20%가 밖으로 나간다. Miss 196판은 모두 좌우로 벗어난 것이고, 높이로 벗어난 판은 0판이다.
- **변경:** 빈 곳 슈터 포스트 여유 0.5 → **0.9 m** (`GapShooter.DefaultMargin`, 중앙에서 2.76 m). 목표(성공 75~80%, 선방 15~20%, 밖 5~7%) 근처지만, 세 범위를 모두 충족한 것은 아니다. Miss에는 시간 초과·외곽 공 접촉도 포함될 수 있으므로 골대 밖 비율과 구분한다.
- **버그(고침):** 선방 직후 다음 판이 시작될 때 지난 판의 키퍼 충돌 콜백이 늦게 들어와, 발사 전 t=0에 Save로 끝나는 판이 있었다(19/1,000, 모두 바로 앞 판이 Save). 학습 중에도 생겨 키퍼에게 공짜 +1, 슈터에게 이유 없는 −1을 준다. `PenaltyEnv.NotifyKeeperTouch`가 발사 전 접촉을 무시하게 했다.
- 11/29의 741/214/45는 슈터 지연 4결정 코드의 규칙 봇 측정이며, 11/30에 최신 6결정(0.24초) 코드로 같은 결과를 확인했다. 슈터 규칙 봇의 관측 경로는 기존 방식을 유지한다. 이 기준선은 학습 모델끼리의 대결 결과가 아니다.
- s1B 및 s2B 고정 상대 평가도 EvalGap 포스트 여유 0.9 m를 사용했다. 재현 시 이 값과 평가 코드·모델 해시·A5 시작 위치·시드를 함께 고정한다. 이 변경은 학습용 구석 봇의 여유를 바꾸지 않으며, 모델끼리 교차 대결에는 EvalGap이 참여하지 않는다.
- 재측정하면 이 표에 결과를 채우고, 학습용 구석 봇(포스트 안쪽 0.5 m)의 Miss 비율도 같이 확인한다.

## 7. 결정 사항과 남은 일

### 확정 (박진성 리뷰, 11/19)
1. 좌표: 경기장(A1) 기준 골라인 x = 0, 공 x = −11, 슛 방향 +X. 왼쪽 −Z, 오른쪽 +Z
2. 슛 목표는 골대 밖도 가능: 좌우 ±4.5 m, 높이 0~3.0 m. 다이브 목표는 골대 크기
3. MoveX·MoveZ는 월드 좌표 기준
4. 킥 규칙: 공 0.3 m 안에서 확정, 0.12초 뒤 발사 (J4에서 구현)
5. View 항목은 지금 그대로. 키퍼 관측(BallKicked 포함)은 에이전트가 6스텝 전 값으로 채움

### 남은 일
1. `BotSpec.ShooterMaxRunSpeed`, `BotSpec.GoalieMaxLateralSpeed` 값 채우기 (박진성, J3)
2. `TrainingProgress()` 계산 방법 (박진성, J5 학습 설정 때)
3. 에이전트 연결 후 봇끼리 100판, 평가용 봇 난이도 균형 → 6번 표 기록

### 보류
- Core 개선(공통 부모 `IRuleBot`, 접근 방향·구석 좌표 계산을 Core로 옮기기)은 merge 이후로 미룸. 지금은 중복이 작고, 평가용이 학습용을 참조하지 않는 원칙이 이미 지켜지고 있어서 리뷰 범위를 늘리지 않기로 함
