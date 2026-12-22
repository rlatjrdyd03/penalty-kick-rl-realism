# A7: 에피소드 CSV 기록기

한 판이 끝났을 때 결과 한 줄을 저장한다. 현재는 **기록기와 예시 데이터 검사**까지이며,
MatchManager의 Goal/Save/Miss 이벤트와는 아직 연결하지 않았다. 평가 요약 CSV(A6)는 다음 작업이다.

2026-11-18: Unity 6000.0.85f2에서 컴파일과 예시 저장 검사를 통과했다.
Python 표준 csv 모듈로도 예시 3판·10열과 한글·따옴표·줄바꿈·빈값·음수 시간을 독립적으로 재확인했다.
결과는 `LocalVerification/A7-validation.txt`, `LocalVerification/A7-python-validation.txt`에 있다.
이 작업은 A7 전용 브랜치에서 검토하며, MatchManager 이벤트 연결은 후속 작업이다.

2026-11-19: 팀 main `9e2d62f`(규칙 봇 리뷰 반영 포함)과 함께 컴파일하고 팀 EditMode 테스트 46개 전부 통과. A5·A7 자체 검증 및 좌표 계약 검사도 통과했다.

## 팀 형식

```text
checkpoint,role,opponent,episode,shot_y,shot_z,dive_y,dive_z,dive_start_time,result,keeper_z_at_kick,hit_y,hit_z,ground_touched,frame_touched,keeper_touched,actual_shot_y,actual_shot_z
```

- `checkpoint`: 모델·학습 단계 이름. 예시 파일은 `SAMPLE-only`로 표시한다.
- `role`: 평가받는 쪽인 `Shooter` 또는 `Goalie`.
- `opponent`: 상대 이름. 한글·쉼표·따옴표·줄바꿈도 저장할 수 있다.
- `episode`: 1부터 시작하는 경기 번호.
- `shot_y`, `shot_z`: 잠긴 슛 목표점의 경기장 좌표(m)를 전달하는 것으로 가정한다. 행동의 -1~1 값을 그대로 넣지 않는다.
- `dive_y`, `dive_z`: 다이브 목표점의 경기장 좌표(m)를 전달하는 것으로 가정한다.
- `dive_start_time`: **공 발사 순간을 0초**로 둔 다이브 시작 시각(s)이다(팀 확정). 발사 전 시작이면 음수다. 킥 확정 순간과는 다르다.
- `result`: 슈터 기준 경기 결과 `Goal`, `Save`, `Miss`. 평가 역할에 따라 결과 이름을 뒤집지 않는다.
- `keeper_z_at_kick`: 공이 실제로 발사된 순간 키퍼 중심의 골대 기준 Z 좌표(m). 슛이 없으면 빈칸이다. 이 열이 없는 예전 CSV도 읽을 수 있다.

좌표의 의미는 MatchManager 연결 전 진성과 B에게 맞춰야 한다. 시간 기준은 공 발사 순간으로 확정했다. 기록기는 들어온 값을 임의로 보정하지 않는다.
방향 기록을 목표점이 아닌 벡터로 하기로 결정한다면 B의 히트맵 코드도 같은 의미로 맞춰야 한다.
다이브를 안 하면 좌표·시간 모두 `null`로 전달해 빈칸으로 저장한다.
공 발사가 없거나 상대 시간 미측정이면 시간은 `null`이다. 좌표 Y/Z는 둘 다 주거나 둘 다 비운다.
골대 밖으로 향한 슛도 분석해야 하므로 목표 좌표를 골대 안으로 잘라내지 않는다.

### 발사 기준 시간 계산 (2026-11-19 팀 합의)

```csharp
record.DiveStartTime = diveTime.HasValue && env.Kicked
    ? diveTime.Value - env.KickTime : (float?)null;
```

이 예시는 판 종료 시 기록할 코드의 형태다. `env`는 PenaltyEnv, `record`는 EpisodeRecord이며,
`diveTime`은 실제 다이브 시작 때 `env.Now`를 저장한 `float?` 필드다.

1행: 이번 판에 다이브와 실제 공 발사가 모두 있었는지 확인한다.
2행: 다이브 시작 시각에서 실제 발사 시각을 빼고, 하나라도 없으면 빈칸으로 둔다.
실제 다이브 시작 순간에 이미 발사됐다면 `env.Now - env.KickTime`으로 바로 계산할 수도 있다.
발사 전 다이브라면 `diveTime = env.Now`를 먼저 저장한 뒤, 발사 후 또는 판 종료 시 위 코드로 계산한다.
판 시작마다 `diveTime = null`로 초기화한다. CSV 기록은 `env.ResetEpisode()`보다 먼저 수행한다.
발사 성공 직후 `env.NotifyKick()`을 호출해야 `KickTime`이 기록된다.
`env.Now`와 `env.KickTime`은 리셋 시 초기화되는 동일한 에피소드 시계다.
`launcher.LastLaunchTime`이나 `Time.fixedTimeAsDouble`을 이 시계와 섞어서 빼지 않는다.
예를 들어 킥 확정 1.00초, 다이브 시작 1.06초, 발사 1.12초라면 기록값은 **-0.06초**다.
이미 발사 기준으로 기록한 데이터에 0.12초를 다시 빼면 안 된다. 기존 데이터는 원래 기준을 확인한 뒤 변환한다.

1.6초 킥 확정 제한을 넘겨 Miss로 끝나서 발사 자체가 없었다면 `dive_start_time`은 빈칸이다.
PenaltyEnv 이벤트의 `time`(판 시작부터 종료까지)은 이 열의 값으로 직접 쓰지 않는다.

## 첫 조각: 예시 한 판 저장

```csharp
using PenaltyKickRL.Evaluation;
using (var csv = new EpisodeCsvWriter(outputPath))
{
    csv.Write(new EpisodeRecord {
        Checkpoint = "shooter-step100000", Role = EpisodeRole.Shooter,
        Opponent = "중앙 키퍼", Episode = 1,
        ShotY = 1.25f, ShotZ = -2.5f, Result = EpisodeOutcome.Goal
    });
}
```

줄별 의미:

1. 기록기와 경기 결과 자료형을 사용할 수 있게 한다.
2. `outputPath` 위치에 파일을 열고, 블록이 끝나면 파일을 닫는다. 새 파일에는 제목 줄을 한 번 쓴다.
3. 중괄호는 파일을 사용하는 범위다.
4. 한 경기의 기록을 만들어 저장한다.
5. 평가 모델 이름과 평가 역할을 적는다.
6. 상대 이름과 경기 번호를 적는다.
7. 슛 목표의 높이·좌우 좌표와 결과를 적는다. 다이브 값은 생략했으므로 빈칸이다.
8~9. 기록 생성과 파일 사용을 끝낸다.

한 번의 평가 실행에서는 파일을 한 번 열어 두고 판마다 `Write`를 호출하는 방식이 좋다.
이벤트를 받을 때마다 `using` 블록을 새로 만드는 방식도 이어 쓰기는 되지만 불필요한 파일 열기가 늘어난다.
각 행은 즉시 Flush하므로 앱이 정상 종료되지 않아도 이미 쓴 행은 파일에 전달되어 있다.
디스크 오류·프로세스 강제 종료 시 완전한 복구까지 보장하는 방식은 아니다.

빌드된 앱에서 저장할 경로가 필요하면 다음처럼 Unity의 저장 폴더를 사용할 수 있다.

```csharp
string outputPath = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath,
    "Evaluation", "run-001", "episodes.csv");
```

첫 줄은 앱의 저장 폴더 아래 경로를 결합한다. 둘째 줄은 하위 폴더와 파일 이름이다.
서로 다른 평가 실행은 다른 run 폴더로 구분한다. 파일이 이미 있으면 덮어쓰지 않고 이어 쓴다.

## 확인 방법

추가한 메뉴 **Penalty > A7 > Create and Validate Sample CSV**를 실행한다.
Console의 `A7_VALIDATION_PASS` 뒤에 예시 CSV의 전체 경로가 나온다.
예시 파일은 `LocalVerification/A7/<실행시각>/episodes-SAMPLE.csv`에 생긴다.
세 판은 실제 실험 결과가 아닌 만들어 낸 예시이며 이름과 checkpoint에 SAMPLE을 표시했다.

검사하는 항목:

- 새 파일의 헤더 한 번만 기록, 재개방 후 이어 쓰기
- 한글 UTF-8(BOM), 쉼표·따옴표·줄바꿈의 CSV 이스케이프
- 소수점 쉼표를 쓰는 PC 환경에서도 소수점은 `.`으로 고정
- 다이브 없음·공 발사 없음의 빈칸, 발사 전 다이브의 음수 시간
- NaN·무한대와 잘못된 좌표 쌍 거부
- 다른 헤더 또는 줄이 미완성인 파일에 이어 쓰기를 거부하고 원본 보존

이 기록기는 경기 번호 중복을 자동 제거하지 않는다. MatchManager 연결 때 **한 판에 한 번 호출**하고,
평가를 재시작할 때는 새 파일을 쓰거나 재개할 번호를 명시적으로 정해야 한다.
한 파일을 동시에 여러 프로세스에서 열어 쓰지 않는다.
아직 실제 경기·선방 판정·리셋을 실행하는 기능은 없다.

## 공식 문서

- [Unity 6.0 persistentDataPath](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Application-persistentDataPath.html)
- [Unity 6.0 MenuItem](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/MenuItem.html)

Penalty/A7는 이 코드에서 추가한 사용자 메뉴다. 파일 저장 본체는 UnityEditor를 참조하지 않으므로 빌드에서도 사용할 수 있다.


### 실제 골라인 통과 위치와 접촉 기록

- `hit_y`, `hit_z`는 공 중심이 골라인을 통과한 순간의 골대 기준 좌표(m)다. PenaltyEnv가 이전·현재 공 위치 사이를 보간한 값이다.
- 선방이나 시간 초과로 골라인 통과 전에 끝난 판은 두 열 모두 빈칸이다. EpisodeEnded의 hitLocal은 종료 원인에 따라 의미가 달라지므로 통과 여부를 별도로 확인한다.
- `ground_touched`, `frame_touched`는 실제 발사 이후 종료까지 Ground 또는 LeftPost/RightPost/Crossbar 접촉이 관측되면 1, 그렇지 않으면 0이다. 미발사 판은 빈칸이다. 이름을 바꾼 별도 경기장에서는 분류를 맞춰야 한다.
- 바닥과 계속 접촉하는 땅볼도 잡기 위해 CollisionStay를 포함한다. 접촉 여부만으로 궤적 변화의 인과관계를 확정할 수는 없다.
- 이전 CSV에 새 열이 없으면 일괄 집계에서 빈칸으로 보존한다. 과거 기록에 실제 통과 좌표를 추정해서 채우지 않는다.
- A6의 ModelVsModel 모드는 Shooter 모델을 model, Goalie 모델을 goalieModel에 넣고 양쪽을 CPU 확률적 추론으로 실행한다. 기존 단일 모델 모드의 동작도 지원한다.


### J6 환경 동기화 (PR #35 검증용)

- `shot_y/shot_z`는 슈터가 확정한 의도한 조준값이다.
- `actual_shot_y/actual_shot_z`는 슛 실행 오차를 적용한 발사 목표값이다. 미발사 판은 빈칸이다. 실제 공 통과 위치와는 구분한다.
- `hit_y/hit_z`는 골라인을 실제로 통과했을 때만 기록한다. 키퍼 접촉으로 Miss가 된 판에서 PenaltyEnv가 전달한 예측 위치는 실제 통과점으로 기록하지 않는다.
- `keeper_touched`는 종료 전 키퍼 접촉 여부다. 선방과 키퍼 접촉 후 Miss를 구분할 수 있다.
- 슈터 모델의 키퍼 상태 관측 지연은 4결정(0.16초), 키퍼의 상대·공 지연은 6결정(0.24초)이다. 규칙 봇의 관측 경로는 PR #35에서 기존 방식을 유지한다.
- 이전 데이터는 원래 환경의 평가 기록으로 보존한다. J6 새 환경의 성적과 동일 조건의 성장 곡선으로 합치지 않는다.
