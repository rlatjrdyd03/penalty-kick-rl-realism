# A6 고정 조건 평가 실행기

2026-11-21: #22 기준으로 장면을 갱신했다. JudgeTest의 Reach 구를 재사용하고,
Body Half Width=0, 이산 행동=0을 명시한다. 재생성 시에도 같은 계약을 검사한다.
갱신한 장면으로 1,000판 재실행: Goal 511 / Save 489 / Miss 0.
에피소드 CSV와 실제 시작 좌표 2,000건의 독립 검사도 통과했다.
이번 최신 main 기준 전체 EditMode 테스트는 78개 통과, 실패 0이다.

Unity 6000.0.85f2 / ML-Agents 4.0.3. A5 시작 위치와 A7 기록기를 실제 J3 Agent에 연결한다.
원본 JudgeTest 장면과 학습 시 랜덤 시작 경로는 유지한다. 평가 중에는 A5의 발 위치를 순서대로 적용한다.
키퍼는 중심을 제어하므로 A5 키퍼 발 위치에 높이 1m를 더한다.

## 첫 실행 조각

1. 이 프로젝트에서 추가한 메뉴 `Penalty > A6 > Open Evaluation Scene`을 연다.
2. EvaluationRunner 오브젝트의 Mode를 Rule Bots, Episodes를 1000으로 두고 Play한다.
3. 완료 후 출력 경로의 episodes.csv와 evaluation.csv를 확인한다.

장면이 없으면 `Penalty > A6 > Create Evaluation Scene`으로 생성한다.
재생성은 A6 전용 장면을 덮어쓰므로 설정을 바꾼 뒤에는 기존 장면을 연다.
기본은 EvalGap 대 EvalPredictive이며 키퍼 다이브 거리를 0.7m로 명시한다.
PR #19도 main에 병합됐으며 A6는 생성 인자로 0.7m를 명시한다.
판정은 중심 높이 1m·반지름 1m 구, 자식 Keeper 태그, Trigger 꺼짐, Kinematic이다.
난이도 값과 몸 조건을 확정하기 전의 결과는 임시 기준선으로 취급한다.

## 모델 평가

1. 진성이 제공한 ONNX를 프로젝트에 가져온 뒤 EvaluationRunner의 Model에 할당한다.
2. Mode를 Shooter Model 또는 Goalie Model로 선택한다.
3. Checkpoint에 실제 체크포인트 이름을 적는다. BOTS로 시작하는 이름은 모델 모드에서 거부한다.
4. `Penalty > A6 > Apply Evaluation Configuration`을 실행하고 장면을 저장한다.
5. Play한다. 설정이 틀리거나 모델이 없으면 실패로 종료하며 완성된 평가 요약을 만들지 않는다.

평가 대상만 Inference Only, 상대는 Heuristic Only다.
추론 장치는 `Burst`(CPU), Deterministic Inference는 꺼서 확률적 행동을 유지한다.
관측/행동 차원은 J3 계약인 슈터 10/5, 키퍼 17/4에 맞는 모델이어야 한다.
모델의 입출력 불일치나 추론 오류가 발생하면 실패 상태를 저장한다.
실제 팀 체크포인트가 아직 없어 모델 추론 완료 검증은 후속 작업이다.

## 저장되는 것

에디터는 `LocalVerification/Evaluation/<고유 실행 ID>/`, 빌드는 persistentDataPath 아래에 저장한다.

| 파일 | 의미 |
|---|---|
| episodes.csv | A7의 10열. 판당 한 줄, role과 관계없이 result는 슈터 기준 Goal/Save/Miss |
| evaluation.csv | checkpoint,role,opponent,episodes,goals,saves,misses,rate. 전 판 완료 때만 생성 |
| starts-audit.csv | 실제 리셋 직후 배치 좌표. 판마다 슈터·키퍼 각 한 줄 |
| settings.json | seed·기준 코드·모델 이름·원본 A5 데이터·물리 조건 관련 실행 정보 |
| status.txt | COMPLETE 또는 FAILED, 완료 판 수와 원인 |

rate는 Shooter면 goals / episodes, Goalie면 (saves + misses) / episodes로 정의했다.
즉 키퍼 rate는 선방만의 비율이 아니라 실점하지 않은 비율이다. 선방률은 saves / episodes로 별도 계산한다.
Rule Bots 모드의 Rule Bot Role로 어느 역할의 기준선을 기록할지 선택할 수 있다.
Rule Bots는 모델 결과와 혼동하지 않도록 기본 checkpoint가 BOTS-baseline이다.
실행마다 새 폴더를 사용하며 중단한 실행을 자동 이어 쓰지 않는다.

## 코드 조각과 의미

```csharp
shooter.EvaluationStartProvider = CurrentStart;
goalie.EvaluationStartProvider = CurrentStart;
```

1행: 슈터가 판을 시작할 때 현재 A5 행을 사용하도록 연결한다.
2행: 키퍼도 같은 행을 사용하도록 연결한다.
이 콜백이 없으면 기존 J3의 랜덤/기본 리셋이 실행된다.
위치 적용 후 콜백으로 실제 좌표를 검사하고 starts-audit.csv에 남긴다.

```csharp
DiveStartTime = goalie.HasDived && env.Kicked
    ? (float?)(goalie.DiveTime - env.KickTime) : null;
```

1행: 이번 판에 다이브와 발사가 있었는지 확인한다.
2행: 같은 에피소드 시계끼리 빼서 발사 기준 초를 저장한다. 발사 전 다이브는 음수이고 미발사는 빈칸이다.
종료 이벤트는 Agent 리셋보다 먼저 구독해 저장하며, 행을 쓴 뒤 다음 A5 행으로 진행한다.

## 검증 범위와 현재 제약

2026-11-20, main `e2c3bd3` + A6 구현으로 실제 Unity 두 실행을 완료했다.

| 기록 역할 | 판 수 | Goal | Save | Miss | rate |
|---|---:|---:|---:|---:|---:|
| Shooter (봇 기준선) | 1,000 | 511 | 489 | 0 | 0.511 |
| Goalie (봇 기준선) | 1,000 | 511 | 489 | 0 | 0.489 |

두 번째 실행에서는 실제 리셋 좌표 2,000건을 원본 A5 행과 대조해 일치를 확인했다.
최종 코드로 전체 EditMode 테스트 76개 통과, 실패 0을 확인했다.
`Tools/ValidateEvaluationRun.py <실행 폴더>`로 CSV 행 수·에피소드 순서·결과 합계·비율·실제 시작 위치를 독립 검사한다.
모델 미지정 시험은 0판에서 FAILED로 종료했으며 완성된 요약 CSV를 생성하지 않았다.
이는 규칙 봇 검증이다. 실제 체크포인트의 ONNX 추론은 아직 검증하지 않았다.

키퍼의 현재 6결정 관측 큐는 발사 행동과 관측 수집 순서 때문에 실제 발사 인지가 약 0.28초다.
A6는 이 로직을 바꾸지 않았다. 2026-11-21 팀 계약은 “6결정(0.24초) 전 스냅샷, 실제 발사 인지 약 0.28초”이며 추가 지연 수정은 하지 않는다.
규칙 봇 결과로 모델이 학습됐거나 성장했다고 해석하지 않는다.
결과 파일에는 난이도 균형의 최종 확정 여부가 포함되지 않으므로 팀 합의와 함께 관리한다.

## 다중 체크포인트 일괄 평가 (배치 실행)

`Tools/RunBatchEvaluation.py`로 체크포인트 폴더 또는 매니페스트 CSV의 여러 `.onnx` 모델을 순서대로 1,000판씩 평가하고 결과를 한곳에 모은다.
Python 표준 라이브러리만 사용하며, 체크포인트마다 `Tools/ValidateEvaluationRun.py` 독립 검사를 자동 수행한다.

```powershell
# 1) 폴더 내 모든 .onnx를 스텝 오름차순으로 1,000판씩 평가
python Tools/RunBatchEvaluation.py --onnx-dir <ONNX 폴더> --role Shooter --stage stage1_shooter --episodes 1000

# 2) 2단계 자기 대전(스텝이 0부터 다시 시작할 때 누적 스텝과 접두사 지정)
python Tools/RunBatchEvaluation.py --onnx-dir <2단계 ONNX 폴더> --role Shooter --stage stage2_selfplay --step-offset 3000000 --checkpoint-prefix S2- --episodes 1000

# 3) 중단 후 이어서 실행 (--out 폴더의 이미 COMPLETE된 체크포인트는 자동 건너뜀)
python Tools/RunBatchEvaluation.py --onnx-dir <ONNX 폴더> --role Shooter --out <기존 출력 폴더> --resume
```

- `--manifest <CSV>`: `checkpoint,onnx_path,role,stage,step,cumulative_steps` 형식의 목록을 직접 지정할 수도 있다.
- `--dry-run`: Unity를 실행하지 않고 정렬된 체크포인트 실행 계획만 먼저 출력한다.
- `--project <경로>` / `--unity <경로>`: 별도 Unity 프로젝트 캐시 폴더나 Unity 실행 파일을 지정할 때 사용한다.

출력 폴더(`LocalVerification/A6Batch/<시각>` 또는 `--out`)에는 다음 파일이 생성된다.

| 파일 | 내용 |
|---|---|
| `runs/<순번>_<체크포인트>/` | 체크포인트별 개별 A6 출력(`episodes.csv`, `evaluation.csv`, `starts-audit.csv`, `settings.json`, `status.txt`) |
| `evaluation.csv` | 완료된 모든 체크포인트의 요약 행을 스텝 순으로 합친 A6 표준 요약 CSV |
| `episodes.csv` | 완료된 모든 체크포인트의 경기별 기록을 합친 A6 표준 10열 CSV |
| `batch-manifest.csv` | 단계(`stage`), `step`, 누적 스텝(`cumulative_steps`), 파일명, 실행 상태, 요약 수치를 담은 통합 메타표 |

## 공식 API

- [BehaviorParameters 4.0.3](https://docs.unity3d.com/Packages/com.unity.ml-agents@4.0/api/Unity.MLAgents.Policies.BehaviorParameters.html)
- [InferenceDevice.Burst는 CPU 추론](https://docs.unity3d.com/Packages/com.unity.ml-agents@4.0/api/Unity.MLAgents.Policies.InferenceDevice.html)

모델·Behavior 설정은 Play 전에 적용하고, 실행 중에는 검증만 수행한다.
