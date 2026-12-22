# penalty-kick-rl-realism

팀 프로젝트([jinseongbag3/penalty-kick-rl](https://github.com/jinseongbag3/penalty-kick-rl))와 1단계 PSRO 확장([rlatjrdyd03/penalty-kick-rl-psro](https://github.com/rlatjrdyd03/penalty-kick-rl-psro))에 이어, 물리·판정·생체역학·관전 HUD까지 현실화한 2단계 저장소입니다.

![리얼리즘 환경 및 관전 HUD](Docs/realism_showcase_side.png)

## 진행 흐름

1. **원본 팀 프로젝트 ([jinseongbag3/penalty-kick-rl](https://github.com/jinseongbag3/penalty-kick-rl))** — 기본 PPO Self-Play 좌/우 순환(단일 3M/3M 선방 3.1%) 및 사후 4×4 Nash 홀드아웃 한계 확인
2. **1단계 알고리즘 개선 ([rlatjrdyd03/penalty-kick-rl-psro](https://github.com/rlatjrdyd03/penalty-kick-rl-psro))** — 원본 팀 환경 그대로 16-아레나 병렬화 + `PSRO_team_v1` 적용(골 74.8% / 선방 16.3%)
3. **2단계 환경 리얼리티 확장 (현재 저장소)** — 1단계 코드 위에 `realism_env=1` 옵션으로 FIFA 3D 공기역학, 5-서브스텝 1:1 인체 스윕 판정, 하이브리드 키퍼, 독립 페인트, 관전용 HUD를 구현하고 10라운드(`11×11`) PSRO 실행

## 팀 코드 위에 직접 추가한 환경 개선 (`realism_env=1`)

기존 팀 코드의 환경 옵션 패턴(`reserved_dive=1`)을 그대로 따라 구현했기 때문에, `realism_env=0`이면 1단계 환경 및 기존 팀 테스트와 동일하게 동작합니다.

- **FIFA 3D 공기역학 + 5-서브스텝 1:1 인체 스윕 충돌** ([PenaltyEnv.cs](Assets/Scripts/Env/PenaltyEnv.cs), [GoalieAgent.cs](Assets/Scripts/Agents/GoalieAgent.cs))
  - 공 질량 `0.43kg`, 반경 `0.11m`, 2차 공기저항(`DragFactor=0.0062`)과 3D 마그누스 양력(`MagnusFactor=0.00195`, 사이드스핀·탑스핀 모두 지원)을 매 물리 스텝 적용했습니다.
  - 기존 반경 `1.0m` 단일 구체(`Reach`) 대신 5-서브스텝 연속 스윕 검사로 실제 인체 비율 분절(몸통 `0.22m`, 하체 `0.20m`, 팔 `0.09m`, 장갑 `0.14m`)과 공의 충돌을 판정합니다.
- **하이브리드 골키퍼 + 생체역학 파워스텝 다이브** ([GoalieAgent.cs](Assets/Scripts/Agents/GoalieAgent.cs))
  - 순수 연속 4차원 대신 하이브리드 행동 공간(`Discrete [3방향, 2커밋] + Continuous 4`)을 쓰고, 대기 중 좌우 팔 뻗기(`±0.65m`)와 `140ms` 인간 시각 반응 지연(3 결정 스텝)을 적용했습니다.
  - 다이브 시 `MaxHorizontalPushAccel = 17.5 m/s²`, `MaxTakeoffSpeed = 4.65 m/s`, `PushOffDuration = 0.26s`, 팔 뻗기 `1.15m`의 생체역학 제약을 따르며, 관측은 공 사이드스핀·탑스핀·팔 뻗기를 포함한 `20`차원입니다.
- **슈터 독립 상체 페인트 + 2D 스핀 제어** ([ShooterAgent.cs](Assets/Scripts/Agents/ShooterAgent.cs))
  - 이동 방향(`velLocal`)에 종속돼 있던 몸 방향에 독립 페인트 각도(`±45°`)를 추가하고, 사이드스핀(`±22 rad/s`)·탑스핀(`±14 rad/s`)을 제어할 수 있게 확장했습니다(`Continuous 8 + Discrete [2]`, 반응 지연 `160ms`).
- **관전용 브로드캐스트 HUD & 쇼케이스** ([RealismBroadcastHUD.cs](Assets/PenaltyArena/Preview/RealismBroadcastHUD.cs), [PsroTrainSceneTools.cs](Assets/PenaltyArena/Editor/PsroTrainSceneTools.cs))
  - 팀 프로젝트의 `BlockBody` 인형 비주얼 위에 스코어버그(구속 `km/h`, 회전수 `rpm`, 탄착 좌표), 최근 32슛 골문 탄착 맵, 카메라 4종(`Rear [1]` / `Side [2]` / `Keeper [3]` / `16x [4]`), 배속(`0.35x / 1.0x / 2.5x`) 컨트롤을 통합했습니다.

![후방 중계 뷰 및 16개 병렬 경기장](Docs/realism_showcase_rear.png)

## 실험 결과: 1단계(`PSRO_team_v1`) vs 2단계(`PSRO_realism_v2`, 10라운드 `11×11`)

1:1 인체 판정·스핀·페인트로 키퍼 학습 난이도가 높아진 점을 반영해, `psro_team_train.py`에 **비대칭 학습 스텝(라운드당 슈터 `200,000` / 키퍼 `400,000` 스텝)**과 **Regret Matching+ 메타 솔버**(순수 승패 보수 `2×골률 - 1` 기반)를 적용해 10라운드(`11×11` 풀, 셀당 140판 평가, `seed=20261222`)를 돌렸습니다(총 1시간 43분).

![PSRO_realism_v2 10라운드 추이 및 11x11 보수표](PSRO_Results/PSRO_realism_v2/psro_realism_11x11_analysis.png)

| 라운드 | 풀 크기 | 내시 골률 | 내시 선방률 | 내시 실축률 | `nash_conv` |
| :---: | :---: | ---: | ---: | ---: | ---: |
| 0 | 1×1 | 0.0% | 0.0% | 100.0% | 0.0000 |
| 1 | 2×2 | 82.1% | 12.9% | 5.0% | 0.0000 |
| 2 | 3×3 | 77.9% | 19.3% | 2.9% | 0.0000 |
| 3 | 4×4 | 85.0% | 14.3% | 0.7% | 0.0000 |
| 4 | 5×5 | 84.7% | 11.6% | 3.7% | 0.0003 |
| 5 | 6×6 | 87.2% | 9.7% | 3.1% | 0.0003 |
| 6 | 7×7 | 85.5% | 11.7% | 2.9% | 0.0006 |
| 7 | 8×8 | 85.0% | 11.6% | 3.3% | 0.0005 |
| 8 | 9×9 | 85.7% | 11.2% | 3.1% | 0.0003 |
| 9 | 10×10 | 85.7% | 11.4% | 3.0% | 0.0000 |
| **10** | **11×11** | **85.8%** | **11.1%** | **3.1%** | **0.0005** |

| 비교 항목 | 1단계 `PSRO_team_v1` (원본 팀 환경) | 2단계 `PSRO_realism_v2` (`realism_env=1`) |
|---|---:|---:|
| 키퍼 판정 & 행동 | 반경 1.0m 구체 / 연속 4 | 1:1 인체 스윕(0.22/0.09/0.14m) / 하이브리드 `[3,2]+4` |
| 공 물리 & 슈터 | 무회전 / 이동 종속 `facing` | 2차 항력 + 3D 마그누스(2축) / 독립 페인트(±45°) |
| 메타 솔버 & 풀 크기 | PRD / 6라운드 (`7×7`) | **Regret Matching+ / 10라운드 (`11×11`)** |
| `nash_conv_in_pool` | 0.1368 | **0.0005** |
| 최종 내시 골 / 선방 / 실축 | 74.8% / 16.3% / 8.9% | **85.8% / 11.1% / 3.1%** |
| 최신 단일 대결 (`S_last vs K_last`) | 골 100.0% / 선방 0.0% (`S6 vs K6`) | **골 83.6% / 선방 12.9% (`S10 vs K10`)** |

### 결과 분석

1. **10라운드 후반부 안정 수렴 + `nash_conv = 0.0005`**
   - Iter 6부터 Iter 10까지 5라운드 연속으로 내시 골률이 `85.0–85.8%`, 선방률이 `11.1–11.7%` 범위 안에 안정적으로 수렴했고, Regret Matching+ 도입으로 전 라운드 풀 내부 착취도(`nash_conv_in_pool`)를 `0.0006` 이하로 유지했습니다.
2. **초기 랜덤 모델(`S0`, `K0`) 완전 퇴출 & 7종 혼합 전략 형성**
   - 최종 `11×11` 내시 균형([psro_summary.json](PSRO_Results/PSRO_realism_v2/psro_summary.json))에서 초기 무작위 정책(`S0`, `K0`) 비중은 모두 `0.0%`로 사라졌고,
   - 슈터 7개 정책(`S1 28.3% + S8 22.7% + S6 16.9% + S10 15.2% + S9 8.1% + S3 6.6% + S4 2.3%`)과 키퍼 7개 정책(`K6 25.1% + K3 24.5% + K5 16.5% + K9 12.1% + K8 10.7% + K4 7.7% + K7 3.2%`)이 고르게 섞였습니다.
3. **개별 상성(가위바위보)과 단일 모델 붕괴 해소**
   - `11×11` 보수표 안에는 `S9 vs K5`(선방 `43.6%`), `S6 vs K6`(선방 `37.1%`), `S5 vs K6`(선방 `36.9%`), `S3 vs K4`(선방 `27.5%`)처럼 뚜렷한 상성 구조가 살아 있습니다.
   - 1단계에서는 최신 단일 대결(`S6 vs K6`)이 선방 `0.0%`로 엇갈렸지만, 2단계에서는 하이브리드 키퍼 + `140ms` 지연 + 2배 키퍼 스텝 덕분에 최신 단일 대결(`S10 vs K10`)에서도 **골 `83.6%` / 선방 `12.9%`**가 유지됩니다.

## 실행 방법

### 1) 16-아레나 리얼리즘 학습 빌드 & 10라운드 PSRO 실행
```powershell
# 학습용 16-아레나 플레이어 빌드
Unity.exe -batchmode -nographics -quit -projectPath . `
  -executeMethod PenaltyKickRL.EditorTools.PsroTrainSceneTools.BuildHeadlessRealismPlayer `
  -logFile unity_realism_build.log

# PSRO_realism_v2 (10라운드, 슈터 20만 / 키퍼 40만 스텝, RM+ 메타 솔버)
python psro_team_train.py `
  --run-id PSRO_realism_v2 `
  --iterations 10 `
  --oracle-steps 200000 `
  --keeper-oracle-steps 400000 `
  --eval-episodes 140 `
  --seed 20261222 `
  --realism
```

### 2) 학습된 `.onnx` 모델로 관전용 HUD 쇼케이스 빌드
```powershell
Unity.exe -batchmode -nographics -quit -projectPath . `
  -executeMethod PenaltyKickRL.EditorTools.PsroTrainSceneTools.BuildRealismShowcasePlayer `
  -logFile unity_showcase_build.log

.\Builds\TeamPenaltyRealismShowcase.exe
```
