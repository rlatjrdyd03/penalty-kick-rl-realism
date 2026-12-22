# J3 통합 검증 (2026-11-20)

2026-11-21 갱신: #22의 JudgeTest Reach/Body 구조를 두 재생성 도구에서 그대로 사용한다.
Body Half Width=0, 이산 행동=0을 명시하며 별도 판정 구를 중복 생성하지 않는다.
갱신 후 중앙 슈터/정지 키퍼 100판은 모두 충돌 Save로 종료했다.

기준 main: `e2c3bd3`. Unity 6000.0.85f2, ML-Agents 4.0.3.
기존 ShooterAgent·GoalieAgent를 Heuristic Only로 실행했다. 각 Behavior는 Shooter/0, Goalie/1,
Decision Period 2, Take Actions Between Decisions 꺼짐이다. Agent 동작 코드는 변경하지 않았다.
평가 키퍼 0.7m 변경(PR #19)은 아직 main에 없으므로 이 검증에 포함하지 않았다.

## 재현

`Penalty > Integration > Open Agent Run Scene`으로 별도 장면을 열고 Play한다.
이는 프로젝트에서 추가한 메뉴다. 기본 장면은 무작위 구석 슈터와 무작위 다이브 키퍼로 100판 실행한다.
끝나면 시간 배율을 0으로 두어 멈춘다. Play를 껐다 다시 켜면 새 실행이다.
`Create Agent Run Scene`은 진성의 JudgeTest를 읽어 별도 경로에 다시 생성하므로,
통합 장면을 수동 수정한 후에는 재생성하지 않는다. JudgeTest 원본에는 저장하지 않는다.

키퍼 판정은 Kinematic Rigidbody 중심 높이 1m, 자식 SphereCollider 반지름 1m,
자식 Keeper 태그, Trigger 꺼짐이다. 현재 장면은 JudgeTest의 Reach를 재사용하고 Body에는 Collider가 없다.
이것은 팀의 시뮬레이션 비교용 판정이며 실제 사람 몸의 형태를 검증한 것은 아니다.

배치 실행 예시:

```text
Unity.exe -batchmode -projectPath <검증 프로젝트> -executeMethod PenaltyKickRL.EditorTools.AgentIntegrationRunTools.RunBatch -logFile <로그>
```

`-centerCase`를 더하면 중앙 슈터/정지 키퍼, `-timeoutCase`를 더하면 검증 전용 무이동 슈터다.
시간 초과 시험은 실제 ShooterAgent의 봇 입력만 0으로 주고 킥 상태 머신과 환경의 Miss 처리를 그대로 사용한다.

## 결과

| 조건 | 판 수 | Goal | Save | Miss |
|---|---:|---:|---:|---:|
| 무작위 구석 슈터 / 무작위 다이브 키퍼 | 100 | 100 | 0 | 0 |
| 중앙 슈터 / 정지 키퍼 | 100 | 0 | 100 | 0 |
| 무이동 슈터 / 무작위 다이브 키퍼 | 100 | 0 | 0 | 100 |

중앙 조합은 BallContact 충돌로 Save가 발생했다.
무이동 조합은 미발사 상태에서 KickController.TimedOut을 통해 약 1.6초에 Miss로 종료했다.
전체 EditMode 테스트는 76개 통과, 실패 0이다.
최종 무작위 구석 조합은 다이브 속도 최대 6.700004m/s(부동소수점 오차 포함),
킥 간격 0.119995~0.120011초, 발사 인지 0.279999~0.280014초였다.
세 실행 CSV는 각각 100줄·10열, episode 1~100 순서, 결과 합계와 이벤트 수 일치를 확인했다.
모두 골인 무작위 조합만으로 균형을 판단하지 않는다. 쉬운 무작위 다이브 봇은 발사를 본 뒤 늦게 뛰기 때문이다.

로컬 실행 ID: 중앙 `20261120-055717`, 시간 초과 `20261120-055759`, 무작위 `20261120-055940`.
이 ID는 UTC로 생성된 파일 식별자다. 검증 로그/CSV는 Git에서 제외한 LocalVerification에 보관한다.

## 시간 측정에서 확인한 차이

킥 확정부터 발사까지 물리 스텝 후 표본으로 측정한 간격은 약 0.120초다.
키퍼 큐는 6개의 결정 전 관측을 돌려주지만 **발사 신호를 실제 처음 인지하는 시간은 약 0.280초**였다.
이유는 같은 결정에서 관측 수집이 먼저, 슈터의 발사 행동이 나중에 실행되기 때문이다.
발사 신호가 다음 결정에서 큐에 들어가 0.04초가 추가된다.
검증기의 정상 실행 범위는 이 결정 단계 차이를 포함한다. 따라서 report의 PASS는 정확히 0.24초 인지까지 보장하지 않는다.
2026-11-21 팀 계약: 키퍼는 6결정(0.24초) 전 스냅샷을 본다. 발사 인지는 다음 스냅샷까지의 결정 간격을 포함해 약 0.28초다.
단순히 큐 길이를 5로 줄이면 모든 관측의 지연 계약이 바뀌므로 여기서는 변경하지 않았다.

## CSV와 리셋 순서

기록은 `LocalVerification/Integration/<실행 ID>/episodes.csv`, 요약은 같은 폴더 `report.txt`다.
checkpoint는 `INTEGRATION-only`로 실제 모델 평가와 구분한다.
검증기는 Agent 종료 핸들러보다 먼저 EpisodeEnded를 구독해 리셋 전 값으로 저장한다.
이는 ShooterAgent의 EndEpisode가 즉시 OnEpisodeBegin을 호출해 환경 시계를 초기화하기 때문이다.
일반 CSV 연결을 나중 순서로 구독하면 이전 판의 슛·다이브·KickTime을 잃을 수 있다.

핵심 코드:

```csharp
DiveStartTime = keeper.HasDived && env.Kicked
    ? (float?)(keeper.DiveTime - env.KickTime) : null;
```

1행: 이번 판에 다이브와 발사가 모두 있었는지 확인한다.
2행: 동일한 환경 시계끼리 빼고, 둘 중 하나가 없으면 빈칸으로 저장한다.
판정 이벤트 안에서 이 값을 기록한 뒤 Agent의 다음 판 초기화가 진행된다.

이 실행은 고정 seed의 통합 점검이다. A5 1,000개 시작 위치를 적용한 정식 평가, 어려움 봇 난이도 균형,
학습 모델 성능 평가, 사람의 화면 대조는 별도 확인이 필요하다.

## 공식 문서

- [DecisionRequester 4.0.3](https://docs.unity3d.com/Packages/com.unity.ml-agents@4.0/api/Unity.MLAgents.DecisionRequester.html)
- [BehaviorParameters 4.0.3](https://docs.unity3d.com/Packages/com.unity.ml-agents@4.0/api/Unity.MLAgents.Policies.BehaviorParameters.html)
- [Kinematic에서 사용 가능한 ContinuousSpeculative](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/CollisionDetectionMode.ContinuousSpeculative.html)
