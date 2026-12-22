# A2 첫 조각: 공 프리팹

이 문서는 공 프리팹과 낙하 확인 장면을 설명한다. 이 낙하 장면은 킥·판정 없이 공 물리만 확인한다.
별도 발사·판정 장면은 `Docs/A2-automatic-shots.md`에 설명한다. A2 전용 브랜치에서 검토하는 작업이다.

2026-11-19: Unity 6000.0.85f2에서 컴파일·프리팹 구조 검사와 Play 모드의 아래 물리 검사를 모두 통과했다.
검증 프로젝트는 팀 main `9e2d62f`의 경기장·규칙 봇과 동일한 코드를 사용했다.

## 구조와 값

`Assets/PenaltyArena/Prefabs/PenaltyBall.prefab`

```text
PenaltyBall: scale (1,1,1), Rigidbody + SphereCollider
  BallVisual: scale (0.22,0.22,0.22), MeshRenderer, Collider 없음
```

- 공의 피벗은 중심. 지면 위 시작 중심은 `(-11, 0.11, 0)`.
- Collider 반지름 **0.11m**, 질량 **0.43kg**.
- 중력 적용, 동적 Rigidbody, 회전은 모든 축 고정. 이동 축은 잠그지 않는다.
- 충돌은 Continuous Dynamic, 보간은 Interpolate.
- URP의 기존 Ball 재질을 재사용한다.
- 현재 linearDamping=0, angularDamping=0으로 저항 없는 기본 상태다.
  PDF의 약한 공기저항은 AutoKicker의 초기 속도 역산과 함께 값을 정해 추가할 항목이다.
  공기저항이나 반발·마찰을 실측 축구공에 맞춰 보정한 모델은 아니다.
- 중력 -9.81과 Fixed Timestep 0.02는 팀 ProjectSettings를 사용하고 생성 코드가 변경하지 않는다.

루트 크기를 1로 유지하고 표시용 구체만 줄였기 때문에 Collider 반지름을 읽으면 곧 실제 반지름이다.
공을 배치할 부모도 scale=1을 유지해야 한다. 부모를 확대하면 실제 충돌 크기도 달라진다.

## 코드와 줄별 의미

생성 코드: `Assets/PenaltyArena/Editor/BallPrefabTools.cs`

```csharp
collider.radius = .11f;
body.mass = .43f;
body.useGravity = true;
body.constraints = RigidbodyConstraints.FreezeRotation;
body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
```

1. 공 충돌 구의 반지름을 11cm로 설정한다.
2. 공 무게를 0.43kg으로 설정한다.
3. Unity 프로젝트의 중력을 받게 한다.
4. 회전만 막는다. 떨어지고 날아가는 이동은 가능하다.
5. 빠른 이동 중 충돌을 더 잘 감지하도록 연속 충돌 검사를 사용한다.
   모든 상황에서 관통이 절대 없다는 보장은 아니므로 실제 속도와 물리 주기로 검증한다.

## 직접 보기

사용자 메뉴 `Penalty > A2 > Open Ball Drop Preview`를 실행한다.
Play를 누르면 높이 2m에서 공이 떨어져 지면에 멈춘다.
WASD/QE/휠/우클릭 카메라는 A1과 같은 방식이다. R은 카메라 구도 복귀이며 공 리셋 버튼이 아니다.
다시 떨어뜨리려면 Play를 끄고 다시 켠다.

확인 장면: `Assets/PenaltyArena/Scenes/BallDropPreview.unity`.
기존 A1 장면과 경기장 프리팹은 수정하지 않고 별도의 장면으로 저장했다.

## 검증

`Penalty > A2 > Validate Ball Prefab`은 편집 모드에서 값과 구조를 검사한다.
Play 상태에서는 별도의 물리 장면을 만들어 다음 검사도 실행한다.

- 0.2초 자유낙하가 중력 계산에 가까운지
- 3회 낙하 후 바닥 높이와 정지 위치가 비슷한지, 회전하지 않는지
- 좌우 골대 기둥에 10/20/27m/s로 충돌해 관통하지 않는지
- 크로스바에 27m/s로 충돌해 관통하지 않는지
- 골문 가운데는 통과하는지 (막혀 있으면 안 됨)
- 27m/s 아래 방향 이동 때도 바닥에 충돌하는지

물리 주기 0.02초, 기둥 두께 0.12m, 구 반지름 0.11m 조건이다.
27m/s이면 한 물리 스텝에서 0.54m 움직이므로 얇은 기둥 충돌 확인이 중요하다.
물리 검사는 Play 모드에서만 수행한다. 검사 도중 독립 장면을 사용해 현재 경기의 공을 움직이지 않는다.
최종 상태는 Console의 `A2_BALL_VALIDATION_PASS`와 로컬 `LocalVerification/A2-ball-validation.txt`에서 확인한다.

생성 메뉴 `Penalty > A2 > Create Ball Prefab and Drop Preview`는 기존 장면 저장 여부를 묻고
이 전용 프리팹·장면을 다시 만든다. 수동으로 수정한 뒤에는 재실행 전 변경을 보관한다.

## 공식 문서

- [Unity 6.0 Rigidbody 충돌 감지](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Rigidbody-collisionDetectionMode.html)
- [Unity 6.0 FreezeRotation](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/RigidbodyConstraints.FreezeRotation.html)

메뉴의 Penalty/A2는 이 코드에서 추가한 사용자 메뉴다.
