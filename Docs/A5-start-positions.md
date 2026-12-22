# A5: 같은 시험 조건 1,000개

평가할 때마다 같은 시작 위치를 사용하기 위한 **평가 전용** 데이터다.
학습에서는 이 파일을 사용하지 않고, 별도의 무작위 위치를 뽑는다.
시작 조건만 같게 만드는 것이며, 확률적 정책의 행동과 경기 결과까지 같아지는 것은 아니다.

2026-11-18: Unity 6000.0.85f2에서 컴파일·생성·검증 통과.
1,000쌍의 범위·초기 방향, 동일 시드 재현성, 다른 시드의 차이, Unity 전역 Random 비변경,
JSON 저장 후 재읽기를 확인했다. 결과는 `LocalVerification/A5-validation.txt`에 보관했다.
이 작업은 A5 전용 브랜치에서 검토하며, MatchManager의 위치 적용 연결은 후속 작업이다.

2026-11-19: 팀 main `9e2d62f`(규칙 봇 리뷰 반영 포함)과 함께 컴파일하고 팀 EditMode 테스트 46개 전부 통과. A5·A7 자체 검증 및 좌표 계약 검사도 통과했다.

## 결과물과 좌표 약속

- 생성 코드: `Assets/PenaltyArena/Evaluation/EvaluationStartPositions.cs`
- 생성·검증 메뉴: `Assets/PenaltyArena/Editor/EvaluationStartTools.cs`
- 평가 파일: `Assets/PenaltyArena/Evaluation/Data/evaluation-starts-1000.json`
- 고정 시드: `20261118`, 에피소드 번호 `1~1000`

모든 좌표는 **경기장 로컬 좌표**다. X는 공 진행 방향, Y는 높이, Z는 좌우다.
공 중심은 `(-11, 0.11, 0)`으로 고정한다.
슈터·키퍼 위치는 캡슐 중심이 아닌 **발밑 지점(Y=0)**이다.
팀에서 쓰는 선수의 중심 높이는 MatchManager가 추가해야 한다.

| 항목 | 생성 범위 |
|---|---|
| 슈터와 공 지면 기준점 사이 거리 | 2~4m |
| 공 뒤쪽 -X축 기준 접근 각도 | -15~+15도 |
| 키퍼 좌우 Z | -0.5~+0.5m |
| 키퍼 X | -0.2m 고정: 기존 A1 기준점을 따름 |
| 슈터 초기 방향 | 공 쪽: 현재 구현의 가정 |
| 키퍼 초기 방향 | -X 필드 쪽: 현재 구현의 가정 |

거리·각도·키퍼 Z는 각각 균등하게 뽑는다. 면적 전체를 균등하게 뽑는 방식과는 다르다.
팀 문서에는 초기 몸 방향과 키퍼 X가 최종 확정돼 있지 않으므로 위 값은 연결 전에 팀과 확인할 가정이다.
목록 생성기가 공이나 선수를 실제로 이동시키지는 않는다. MatchManager 연결은 아직 하지 않았다.

## 작은 조각: 위치 한 쌍 만들기

```csharp
float distance = random.Range(2f, 4f);
float angle = random.Range(-15f, 15f) * Mathf.Deg2Rad;
var shooter = ballGround + new Vector3(-distance * Mathf.Cos(angle), 0, distance * Mathf.Sin(angle));
var goalie = new Vector3(-.2f, 0, random.Range(-.5f, .5f));
```

줄별 의미:

1. 슈터가 공에서 얼마나 떨어질지 2~4m 사이에서 뽑는다.
2. 공 뒤쪽에서 좌우로 얼마나 비켜 설지 뽑고, 계산에 쓰는 라디안으로 바꾼다.
3. 공의 지면 기준점에서 뒤쪽·좌우로 이동한 슈터 발밑 위치를 계산한다.
4. 키퍼는 기존 골라인 앞 X 위치를 유지하고 좌우 위치만 뽑는다.

`random`은 코드 안의 고정 알고리즘(xorshift32)이다. Unity의 전역 Random을 건드리지 않으므로
이 파일을 생성한다고 학습 환경의 무작위 순서가 바뀌지는 않는다.

## 작은 조각: 파일로 저장하기

```csharp
var set = EvaluationStartPositions.Generate();
EvaluationStartPositions.Validate(set);
string json = JsonUtility.ToJson(set, true);
File.WriteAllText(DataPath, json + "\n", new UTF8Encoding(false));
```

1. 정해진 시드로 1,000개를 만든다.
2. 각 위치·방향·에피소드 번호가 약속에 맞는지 검사한다.
3. Unity에서 다시 읽을 수 있는 JSON 문자열로 바꾼다.
4. UTF-8 파일로 저장한다. 파일은 팀원 B의 결과 분석 CSV와는 별도다.

## 확인 방법

추가한 메뉴 `Penalty > A5 > Validate Evaluation Starts`를 실행한다.
Console에 `A5_VALIDATION_PASS`가 나오면 개수·범위·방향·동일 시드 재현성·JSON 재읽기가 통과한 것이다.

새로 만들 때는 `Penalty > A5 > Generate 1000 Evaluation Starts`를 사용한다.
기존 파일이 있으면 덮어쓰기를 확인한다. 비교 실험을 시작한 뒤에는 평가 파일과 시드를 바꾸지 않는다.
최종 모델의 일반화 확인용 새 위치 목록은 이 파일을 덮어쓰지 말고 다른 파일로 관리한다.

MatchManager 연결 때는 에피소드 `n`에 `starts[n-1]`을 쓰면 된다.
경기장을 옮겨서 쓰면 발밑 로컬 좌표에 `arena.TransformPoint(...)`를 적용하고,
캐릭터의 피벗·중심 높이를 맞춰야 한다. 지금은 자동 적용 코드를 추가하지 않았다.

공식 확인: [Unity 6.0 JsonUtility.ToJson](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/JsonUtility.ToJson.html).
Penalty/A5는 이번 코드에서 추가한 사용자 메뉴다.
