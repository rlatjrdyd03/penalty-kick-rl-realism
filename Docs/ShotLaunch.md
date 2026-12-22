# 공 발사 계산 (ShotLaunch, A2·J4 공용)

슛 목표(골라인 위 높이 y, 좌우 z)와 세기(m/s)를 받아 **공에 줄 초기 속도 벡터**를 돌려준다.
킥 상태 머신(J4)이 발사 순간에 부르고, 공(A2)은 그 속도를 Rigidbody에 넣기만 하면 된다.

- 코드: `Assets/Scripts/Bots/Core/ShotLaunch.cs` (PenaltyKick.Bots, Unity 의존 없음)
- 테스트: `Assets/Tests/EditMode/ShotLaunchTests.cs` (13개)
- 숫자: `BotSpec.BallRadius`(0.11 m), `Gravity`(9.81), `PhysicsDt`(0.02 s), `BallLinearDamping`(0)

## 약속

| 항목 | 정한 내용 |
|---|---|
| "목표에 닿는다" | 공 **중심**이 골라인(x = 0)을 지날 때 높이·좌우가 목표와 같다 (오차 1 cm 안) |
| 세기 | 초기 속력 \|v\| (m/s). 방향만 계산한다 |
| 각도 두 개 | 같은 세기로 닿는 각도가 둘이면 **낮은(빠른) 쪽**. 로브 슛은 없다 |
| 목표 높이 | 공 반지름(0.11 m)보다 낮으면 0.11 m로 올린다 (공 중심이 땅 아래로 갈 수 없으니) |
| 골대 밖 목표 | 자르지 않고 그대로 노린다 (Miss 분석용) |
| 세기 부족 | `Reachable = false`. 그 거리에서 가장 높이 가는 각도로 차고, 공은 짧게 떨어진다 |
| 세기 0 | 속도 0, `Reachable = false` |
| 없다고 보는 것 | 공기 저항·회전(커브)·잔디 마찰. Linear Damping은 `BotSpec.BallLinearDamping`으로 반영 가능 |

### Unity 물리 스텝 보정

교과서 포물선 공식만 쓰면 Unity(0.02초 스텝, 속도를 먼저 바꾸고 위치를 옮김)에서는
공이 목표보다 **몇 cm 낮게** 간다. 평가용 슈터의 낮은 구석 슛(0.5 m, 23.6 m/s)은 약 5 cm 아래(0.45 m)로 간다.
그래서 포물선으로 첫 답을 구한 뒤, 같은 스텝 방식으로 굴려 보고 빗나간 만큼 노리는 점을 옮겨 다시 푼다(최대 12번, 보통 2~3번).
테스트 `StepCorrection_Matters`가 이 차이를 확인한다.

## 작은 조각: 킥 발사 (J4)

```csharp
using PenaltyKick.Bots;
using PenaltyKick.Bots.UnityBridge;

var shot = ShotLaunch.FromActions(ballRb.position.ToVec3(), lockedAimY, lockedAimZ, lockedPower);
ballRb.linearVelocity = shot.Velocity.ToVector3();
lastShotTarget = (shot.TargetY, shot.TargetZ);   // A7 CSV의 shot_y, shot_z
```

줄별 의미:

1~2. 순수 C# 계산과 Vector3 변환 함수를 쓴다.
4. 0.12초 전에 고정해 둔 행동값(−1~1) 세 개와 **발사 순간** 공 위치로 초기 속도를 구한다.
5. 공 Rigidbody에 그 속도를 넣는다. `AddForce`를 쓰면 질량에 따라 달라지므로 속도를 직접 넣는다.
6. 실제로 노린 점(높이를 0.11 m로 올렸을 수도 있음)을 기록용으로 남긴다.

실제 값(m, m/s)을 이미 갖고 있으면 `ShotLaunch.Solve(ballPos, y, z, speed)`를 쓴다.

## 확인 방법

1. Test Runner → EditMode → `ShotLaunchTests` 13개 통과.
   테스트 안에 ShotLaunch 코드를 쓰지 않는 별도 스텝 시뮬레이션이 있어서, 계산한 속도로 실제 굴렸을 때 목표 1 cm 안에 닿는지 본다
   (높이 6 × 좌우 7 × 세기 4 = 168개 조합, 감쇠 있을 때, 공이 페널티 지점에서 조금 밀렸을 때 포함).
2. Unity에서: 공 Rigidbody의 Interpolate·Collision Detection과 상관없이, **Use Gravity 켬, Linear Damping = BotSpec 값,
   Fixed Timestep = 0.02**인지 확인한다. 셋 중 하나라도 다르면 BotSpec 값을 같이 고친다.
3. 공을 (−11, 0.11, 0)에 두고 `Solve(…, 1.0, 0, 18.9)`로 차서 골라인을 지날 때 Scene 뷰에서 높이 1 m, 가운데인지 본다.

## 아직 확인할 것 (A2·J4와 함께)

- PhysX의 Linear Damping 적용식은 `v × max(0, 1 − damping × dt)`로 가정했다. 감쇠를 0이 아닌 값으로 쓰게 되면 3번 확인을 꼭 한다.
- 공에 회전을 주거나 공기 저항을 따로 넣으면 이 계산이 맞지 않는다.
