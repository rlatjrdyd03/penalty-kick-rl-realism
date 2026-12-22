# A2: 발사 → 판정 → 다음 판

별도 장면에서 공 프리팹, BallLauncher, 진성의 PenaltyEnv를 연결했다.
진성의 `Assets/Scenes/JudgeTest.unity`, `AutoKicker.cs`, `PenaltyEnv.cs`는 수정하지 않는다.
학습·규칙 봇·키퍼 이동/다이브·J4 킥 지연은 아직 연결하지 않았다.
공 발사 계산은 PR #7의 공용 `ShotLaunch`를 사용하며, 정지 Keeper 캡슐로 실제 접촉 Save를 확인하는 별도 장면도 제공한다.

2026-11-19: Unity 6000.0.85f2에서 컴파일 및 다음 검증을 완료했다.

| 조건 | 판 수 | 결과 이벤트 | Goal / Save / Miss | 최대 통과 높이 차이 |
|---|---:|---:|---:|---:|
| 원점, 키퍼 없음, 25m/s | 100 | 100 | 64 / 0 / 36 | 약 0.000093m |
| 이동·Y축 37도 회전, 키퍼 없음, 27m/s | 100 | 100 | 64 / 0 / 36 | 약 0.000055m |
| 원점, 정지 Keeper, 25m/s | 100 | 100 | 51 / 13 / 36 | 약 0.000093m |
| 이동·Y축 37도 회전, 정지 Keeper, 27m/s | 100 | 100 | 51 / 13 / 36 | 약 0.000055m |

이동 좌표는 (30,0,-20)이다. 높이 차이는 Save 접촉점을 제외한 실제 골라인 통과점에서 측정했다.
54개 좌표 변환/발사 조건도 통과했다. 400판에서 Goal/Miss는 골라인 통과로, Save는 실제 Collider 접촉으로 발생했고,
한 판당 결과 이벤트 한 번, 초기 속도 상한, 재시작 루프를 확인했다.
위 오차는 이번에 고른 목표에서 측정한 수치이고 모든 슛의 오차를 보장하지 않는다.
정해진 목표를 반복한 테스트 수치이며 모델 성능 지표가 아니다.
최신 공용 코드의 EditMode 테스트 73개도 모두 통과했다(실패/건너뜀 0).
EditMode 재검증 기준 main은 PR #11 병합 커밋 `60638c4`이며 Unity 버전은 6000.0.85f2다.
위 400판 물리 검증은 PR #7 병합 후 수행했으며, 이후 main 변경은 발사 계산과 검증 장면을 변경하지 않았다.
A2 전용 브랜치에서 검토하는 작업본이다. 실제 키퍼 이동·다이브와 J4 연결은 후속 작업이다.

## 직접 보기

Unity 6000.0.85f2로 이 프로젝트를 열고 사용자 메뉴
**Penalty > A2 > Open Automatic Shot Preview**를 실행한다.
Play를 누르면 중앙·좌우 구석·골대 밖 목표를 순서대로 차고,
Goal/Miss 결과와 궤적을 잠시 보여준 뒤 공을 초기화한다. 기본 100판 뒤 정지한다.
다시 보려면 Play를 끄고 켠다.

**Penalty > A2 > Open Stationary Save Preview**는 정지 Keeper 캡슐이 있는 장면이다.
중앙 슛은 캡슐 접촉으로 Save가 되고, 좌우 구석·골대 밖 슛은 기존 Goal/Miss로 판정한다.
Save는 화면 통계에 별도로 센다. 이 캡슐은 접촉 확인용으로, 실제 키퍼 에이전트나 다이브 구현이 아니다.

- 장면: `Assets/PenaltyArena/Scenes/AutomaticShotPreview.unity`
- 공: `PenaltyBall.prefab`의 인스턴스
- 환경: `PenaltyEnvironment`의 PenaltyEnv
- 발사: 공 인스턴스의 BallLauncher
- 접촉: 공 인스턴스의 BallContact → PenaltyEnv.NotifyKeeperTouch()
- 반복·궤적·화면 숫자: AutomaticShotPreview
- 접촉 확인 장면: `Assets/PenaltyArena/Scenes/StationarySavePreview.unity`

자동 반복은 AutomaticShotPreview가 담당한다. 여기에 AutoKicker까지 붙이면 두 코드가 발사하므로,
테스트할 때 반복 실행 스크립트는 한 개만 사용한다.
연속 100판은 학습 모델의 성능 평가가 아닌 정해진 목표의 경기 루프 테스트다.

## 첫 코드 조각

```csharp
env.ball.isKinematic = false;
env.ResetEpisode();
bool launched = launcher.Launch(1.2f, 0f, 25f);
if (launched) env.NotifyKick();
```

1. 결과 표시를 위해 멈춰 둔 공을 동적 상태로 돌린다.
2. 기존 PenaltyEnv가 공 위치·속도와 에피소드 타이머를 초기화한다.
3. 골대 기준 높이 1.2m, 좌우 0m 지점으로 **전체 초기 속도 25m/s**의 공을 발사한다.
   돌아온 값이 false이면 요청/설정이 잘못된 것이며 `launcher.LastFailure`에서 이유를 읽는다.
   true는 속도를 적용했다는 뜻이다. 목표 도달 가능 여부는 `launcher.LastReachable`로 구분한다.
4. 성공한 발사를 환경에 알려 발사 시각과 발사 후 시간 제한을 시작한다.

공용 계산을 연결하는 핵심은 다음과 같다.

```csharp
var localPosition = goalCenter.InverseTransformPoint(body.position);
var shot = ShotLaunch.Solve(localPosition.ToVec3(), aimHeight, aimSide, speed);
body.linearVelocity = goalCenter.TransformDirection(shot.Velocity.ToVector3());
```

1행: 이동·회전한 경기장에서도 공의 현재 위치를 골대 기준으로 읽는다.
2행: 팀의 공용 계산으로 높이·좌우·전체 속력을 초기 속도로 바꾼다.
3행: 계산 결과를 월드 방향으로 회전해 공 Rigidbody에 적용한다.

목표는 미터 단위다. J4에서는 `LockedAimHeight`, `LockedAimSide`, `LockedShotSpeed`를 그대로 전달할 수 있다.
BallLauncher는 킥 확정·0.12초 대기·경기 리셋을 수행하지 않는다. 발사 시점은 J4가 결정한다.

## 속도 계산

자체 포물선 계산은 제거했다. 팀 공용 `ShotLaunch.Solve`의 스텝 보정 결과를 Rigidbody.linearVelocity에 한 번 대입한다.
주는 속도는 **전체 초기 속도**다. 공의 현재 월드 위치를 골대 로컬 좌표로 변환해서 계산하고,
결과 속도를 다시 월드 방향으로 회전한다. 경기장 이동·Y축 회전을 지원하며 확대/축소·기울어진 경기장은 거부한다.

- 음수, 27m/s 초과, NaN/무한대 속도는 요청을 거부한다.
- 0m/s는 공용 규칙대로 속도 0을 적용하고 LastReachable=false로 기록한다.
- 도달 불가능한 양수 속도도 공용 계산의 대체 궤적으로 발사한다. 속도를 임의로 높이지 않고 LastReachable=false로 남긴다.
- 슛 목표는 팀 약속대로 높이 0~3m, 좌우 ±4.5m.
- 높이 0~0.11m는 ShotLaunch에서 공 중심 0.11m로 올리며, LastTargetLocal은 이 실제 목표를 기록한다.
- 중력·Fixed Timestep·Linear Damping은 BotSpec과 일치해야 한다. 다른 설정은 발사를 거부한다.
- 공기저항/회전을 따로 추가하면 계산을 재검증해야 한다. 실제 통과점은 PhysX 이벤트로 확인한다.

예시의 `shotSpeed`는 실행 확인용 고정값이다. 이후 Agent를 연결하면 매 판 정책이 선택한 속도를 사용한다.

## 결과 이벤트의 의미

`PenaltyEnv.EpisodeEnded`의 hitLocal은 **실제 골라인 통과점**이다.
launcher.LastTargetLocal은 **발사할 때 정한 목표점**이다. A7의 목표 기록과 혼동하지 않는다.
이벤트의 time은 판 시작부터 판정까지 걸린 시간이며 다이브 시작 시간이 아니다.
이 단계에서는 A7에 실험 CSV를 저장하지 않는다.

발사 성공 직후 `env.NotifyKick()`을 호출해 실제 발사 시각을 환경에 알린다.
그러면 `env.KickTime`에 에피소드 시계 기준 시각이 기록되고 발사 후 3초 제한이 적용된다.
호출이 없으면 미발사 상태로 남아 5초 안전장치가 적용된다.
A7은 실제 다이브 시작 때의 `env.Now`에서 `env.KickTime`을 빼서 기록한다.
발사 전 다이브는 시작 시각을 저장한 뒤 발사 후 계산한다. 자세한 예시는 `Docs/A7-episode-csv.md`를 따른다.
`launcher.LastLaunchTime`은 별도의 물리 시계 값이므로 환경 시계와 섞거나 A7 계산에 사용하지 않는다.
킥 확정 시각이나 종료 이벤트 time을 대신 넣지 않는다.

## 검증 도구

사용자 메뉴 **Penalty > A2 > Validate ShotLaunch Adapter**:
20/25/27m/s × 높이 3종 × 좌우 3종 × 원점/이동·회전 환경의 54가지 연결 조건을 확인한다.
전체 초기 속도 크기, 로컬/월드 변환, 공 반지름 높이 보정, 발사 시각,
0속도/도달 불가 규칙, 잘못된 입력·스케일·Kinematic 거부를 검사한다.

반복 실행 검증에서는 실제 PenaltyEnv 이벤트 수, Goal/Miss, 목표와 실제 통과점의 차이,
초기 속도 상한, 타임아웃 없이 다음 판으로 넘어가는지 확인한다.
결과는 `LocalVerification/A2-shot-loop-*-open.txt`, `A2-shot-loop-*-save.txt`, `A2-shotlaunch-adapter.txt`에 보관한다.

## 공식 문서

- [Unity 6.0 Rigidbody.linearVelocity](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Rigidbody-linearVelocity.html)
- [Unity 6.0 Physics.gravity](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Physics-gravity.html)
- [Unity 6.0 좌표 방향 변환](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Transform.InverseTransformDirection.html)
- [Unity 6.0 fixedTimeAsDouble](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Time-fixedTimeAsDouble.html)

Penalty/A2 메뉴는 이번 코드에서 추가했다. 패키지와 팀 ProjectSettings는 변경하지 않는다.
