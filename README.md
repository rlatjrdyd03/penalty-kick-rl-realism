# penalty-kick-rl-psro

팀 프로젝트([jinseongbag3/penalty-kick-rl](https://github.com/jinseongbag3/penalty-kick-rl))에서 향후 과제로 남았던 **PSRO (Policy-Space Response Oracles)**를 원본 팀 환경 그대로에 직접 구현·검증한 1단계 포크 저장소입니다.

## 왜 만들었나

기존 팀 프로젝트에서는 기본 ML-Agents PPO Self-Play(최신 50%, 최근 15개 스냅샷 50%)로 3M 스텝을 돌렸는데, `reserved_dive=1`을 넣어도 좌/우 방향이 가위바위보처럼 순환하면서 단일 최신 모델(3M/3M) 선방률이 3.1%까지 떨어졌습니다. 저장해 둔 체크포인트 4개를 사후에 묶어 내시 균형을 구해 보니 66.8% 골 / 28.3% 선방까지는 나왔지만, 보수표 밖 체크포인트로 32,000판 홀드아웃을 돌렸을 때 14/16 PASS(종합 FAIL)로 후기 슈터에게 공략당했습니다.

그래서 최종 발표 때 "동시 제로섬 게임에서는 PSRO 같은 모집단 기반 학습이 필요하다"고 결론만 내리고 끝냈는데, 실제로 원본 팀 환경에 PSRO를 붙여보면 결과가 어떻게 나오는지 확인하기 위해 작업했습니다.

## 추가한 내용

원본 환경 규칙(`reserved_dive=1.0`, `approach_reward=0.1`, 슈터/키퍼 관측·행동 구조)은 그대로 두고 두 가지만 추가했습니다.

- **16-아레나 병렬 씬 & 빌드 스크립트** ([PsroTrainSceneTools.cs](Assets/PenaltyArena/Editor/PsroTrainSceneTools.cs), [PsroTrain16.unity](Assets/PenaltyArena/Scenes/PsroTrain16.unity))
  - 기존 `JudgeTest.unity`는 경기장이 1개뿐이라 학습 시간이 너무 길었습니다. `PenaltyEnv`가 이미 `ToGoal` / `FromGoal` 로컬 좌표계로 짜여 있어서, 경기장을 4×4 그리드(60m 간격) 16개로 복제해 헤드리스 실행 파일(`Builds/TeamPenaltyEnv.exe`)로 빌드하게 만들었습니다.
- **PSRO 학습 스크립트** ([psro_team_train.py](psro_team_train.py))
  - `mlagents_envs`로 16개 경기장을 직접 제어하며 매 라운드 전수 보수표 평가(`StatsSideChannel`) → PRD 메타 내시 균형 계산 → 상대 내시 혼합 대상 Best-Response PPO 학습(256×2 MLP) → `.pt`/`.onnx` 풀 확장을 반복합니다.
- **실험 기록 및 모델** ([PSRO_Results/PSRO_team_v1/](PSRO_Results/PSRO_team_v1/))
  - 6라운드 완주 기록(`psro_summary.json`), 분석 차트(`psro_team_v1_analysis.png`), 최종 내시 가중치가 가장 높은 `.onnx` 2개를 함께 올려뒀습니다.

## 실험 결과 (`PSRO_team_v1`)

규칙 봇 사전학습 없이 완전 무작위 가중치에서 시작해 6라운드(라운드당 양쪽 250,000 스텝, 총 300만 스텝, 셀당 160판 평가, `seed=20261222`)를 돌렸습니다. 16개 병렬 경기장 덕분에 전체 실행에 25분 43초 걸렸습니다.

![PSRO_team_v1 결과 및 7x7 보수표](PSRO_Results/PSRO_team_v1/psro_team_v1_analysis.png)

| 라운드 | 풀 크기 | 내시 골률 | 내시 선방률 | 내시 실축률 | 주요 혼합 비율 (슈터 / 키퍼) |
| :---: | :---: | ---: | ---: | ---: | :--- |
| 0 | 1×1 | 0.0% | 0.0% | 100.0% | 초기 랜덤 |
| 1 | 2×2 | 75.6% | 14.3% | 10.0% | S: iter1(100%) / K: iter0(99%) |
| 2 | 3×3 | 47.5% | 40.0% | 12.5% | S: iter1(99.7%) / K: iter2(99.9%) |
| 3 | 4×4 | 79.0% | 14.7% | 6.2% | S: iter2(80.8%) + iter3(18.3%) / K: iter0(95.8%) |
| 4 | 5×5 | 74.5% | 14.3% | 11.2% | S: iter3(55.6%) + iter4(32.4%) + iter2(11.4%) |
| 5 | 6×6 | 63.1% | 21.7% | 15.3% | S: iter5(47.8%) + iter1(42.4%) / K: iter4(54.6%) + iter5(45.0%) |
| 6 | 7×7 | 74.8% | 16.3% | 8.9% | S: iter6(87.1%) + iter2(8.8%) + iter4(3.7%) / K: iter5(69.7%) + iter4(30.2%) |

### 결과 분석

1. **초반 출렁임(Iter 1 → 2 → 3)은 순환이 아니라 카운터 학습 과정**
   - Iter 0에서는 둘 다 무작위라 슈터가 공을 못 차 실축 100%로 시작했습니다.
   - Iter 1에서 `Shooter_1`이 먼저 공 차는 법을 익혀 골 75.6%까지 올리자, Iter 2에서 `Goalie_2`가 그 패턴을 집중 공략하면서 선방률이 40.0%까지 튀었습니다.
   - 이어서 Iter 3–4에서 슈터가 다시 `Goalie_2`의 빈틈을 뚫는 새 전략을 찾으며 골 74–79% 구간으로 되돌아왔습니다.
2. **7×7 보수표에 그대로 드러난 가위바위보 상성**
   - 최종 보수표([psro_summary.json](PSRO_Results/PSRO_team_v1/psro_summary.json))에서 `S4 vs K4`는 골 27.5%(선방 71.3%)지만 `S4 vs K5`는 골 78.8%로 역전되고, `S3`는 `K4`에게 97.5%를 넣지만 `K5`에게는 8.8%밖에 못 넣습니다.
   - 최신 단일 모델끼리(`S6 vs K6`)만 붙이면 골 100.0% / 선방 0.0%로 엇갈리며, 기존 팀 발표에서 단일 3M/3M 모델 선방률이 3.1%로 무너졌던 현상과 같은 구조입니다.
3. **단일 모델은 뚫려도 메타 내시 혼합은 균형을 유지**
   - 서로 다른 패턴을 막는 `K5`(69.7%)와 `K4`(30.2%)를 섞어 쓰면서, 최종 내시 균형에서는 골 74.8% / 선방 16.3% / 실축 8.9%로 실제 페널티킥 통계에 가까운 균형이 잡혔습니다.

## 다음 단계 (2단계 환경 리얼리티 확장)

1단계에서 PSRO로 알고리즘 순환 문제는 해결했지만, 원본 팀 환경 자체는 키퍼 판정이 반경 1.0m 구체(`Reach`) 하나이고 공 회전(마그누스)과 슈터 독립 페인트·키퍼 생체역학 팔 제어가 빠져 있습니다.

이 위에서 물리·판정·에이전트·관전 HUD까지 현실화한 후속 저장소가 **[rlatjrdyd03/penalty-kick-rl-realism](https://github.com/rlatjrdyd03/penalty-kick-rl-realism)**입니다.

## 실행 방법

1. Unity 6에서 `Penalty -> PSRO -> 2. Build Headless Training Player` 실행 또는 배치모드 빌드:
```powershell
Unity.exe -batchmode -nographics -quit -projectPath . `
  -executeMethod PenaltyKickRL.EditorTools.PsroTrainSceneTools.BuildHeadlessPlayer `
  -logFile unity_psro_build.log
```

2. Python 3.10 환경(`mlagents==1.1.0`, `torch`, `onnx`)에서 PSRO 실행:
```powershell
python psro_team_train.py `
  --run-id PSRO_team_v1 `
  --iterations 6 `
  --oracle-steps 250000 `
  --eval-episodes 160
```
