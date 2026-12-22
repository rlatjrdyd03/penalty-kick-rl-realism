# B2·B3 분석: 성장 곡선 · 3×3 히트맵 · 영상 자막

A6 평가 결과(체크포인트마다 1,000판)를 모아 발표용 그림과 원테이크 영상 자막 표를 만든다.

- 코드: `Tools/Analysis/analyze_evaluations.py` (필요: Python 3, numpy, matplotlib)
- 입력: A6 실행 폴더들 (`episodes.csv`, `status.txt`). 기본 위치 `LocalVerification/Evaluation`
- 출력: `LocalVerification/Analysis/` (git이 무시하는 폴더)

## 실행

```powershell
python Tools/Analysis/analyze_evaluations.py
```

자기 대전(2단계)은 `--initialize-from`으로 새 실행이 되어 스텝이 0부터 다시 센다.
A6 Checkpoint 이름을 `selfplay/Shooter-200000`처럼 실행 이름을 앞에 붙여 적고, 1단계 마지막 스텝만큼 더한다.

```powershell
python Tools/Analysis/analyze_evaluations.py --offset selfplay/=3000000
```

## A6 Checkpoint 이름 규칙 (석용·진성)

스크립트는 **이름의 마지막 숫자를 학습 스텝**으로 읽는다.

| 체크포인트 | A6 Checkpoint 칸에 적을 이름 | 읽는 스텝 |
|---|---|---|
| 1단계 슈터 `Shooter-199988.onnx` | `trial02/Shooter-199988` | 199,988 |
| 학습 전 초기 모델 | `trial02/Shooter-init` | 0 (`init`이 들어가면 0) |
| 마지막 `Shooter.onnx`(숫자 없음) | `trial02/Shooter-3000000`처럼 숫자를 붙이거나 `--name-step "trial02/Shooter=3000000"` | 지정값 |
| 자기 대전 | `selfplay/Shooter-200000` + `--offset selfplay/=3000000` | 3,200,000 |

`BOTS`로 시작하는 실행(규칙 봇끼리)은 성장 곡선이 아니라 **기준선**(점선)으로 쓴다.

## 만들어지는 것 (역할별: Shooter / Goalie)

| 파일 | 내용 |
|---|---|
| `growth_<역할>.png` | 위: 스텝별 득점률(키퍼는 선방률, 골대 밖 포함) + 95% 신뢰구간(Wilson) + 규칙 봇 기준선 + 자기 대전 시작선. 큰 점 = 영상에 쓰는 체크포인트. 아래: 정규화 엔트로피 |
| `heatmaps_<역할>.png` | 영상용 체크포인트의 3×3 분포. 슈터 = 슛 목표, 키퍼 = 다이브 목표. 제목에 엔트로피·골대 밖·못 참(안 뜀) 비율 |
| `growth_<역할>.csv` | 체크포인트별 숫자 전부 (판 수, 골·선방·밖, 비율, 신뢰구간, 엔트로피, 9칸 개수, 영상 사용 여부) |
| `subtitles_<역할>.csv` | 원테이크 영상 자막: `학습 200,000 스텝 · 평가 득점률 34% (1,000판)`. GrowthReplay가 읽음 |

## 정의

- **득점률** = Goal / 전체 판. **선방률** = (Save + Miss) / 전체 판 (A6 `evaluation.csv`의 rate와 같음)
- **3×3 칸**: 골대 안을 좌우 3등분(±1.22 m 경계) × 높이 3등분(0.81 m, 1.63 m 경계). 그림의 가로는 −Z → +Z
  - 골대 밖을 노린 슛은 칸에 넣지 않고 "밖"으로 따로 센다. 시간 초과로 못 찬 판은 "못 참", 다이브 안 한 키퍼는 "안 뜀"
- **정규화 엔트로피** = H / log 9 (골대 안 선택만). 1 = 9칸 고르게(예측 불가), 0 = 한 칸만(완전히 읽힘)
  - 무작위 정책도 1에 가깝다. 엔트로피는 **득점률과 같이** 봐야 한다: "득점률이 오르면서 엔트로피가 적당히 유지" = 잘 차면서도 읽히지 않는 혼합 전략
- **영상용 체크포인트**: 목표 스텝(0, 5만, 10만, 15만, 20만, 30만, 50만, 80만, 120만, 200만, 300만)마다 가장 가까운 체크포인트. `--video-steps`로 바꿀 수 있다. 미리 정한 규칙으로 고르므로 "잘 나온 것만 골랐다"는 의심이 없다

## 표본이 작을 때 (키퍼 1단계 결과 반영, 11/26)

- 성장 곡선 아래 칸에 **선택한 판 비율**(슈터 = 찬 판, 키퍼 = 다이브한 판)을 같이 그린다. 키퍼가 다이브를 그만두면 선방률보다 이 선이 먼저 원인을 보여 준다.
- 골대 안 선택이 **50회 미만**(`MIN_ENTROPY_N`)인 체크포인트는 엔트로피를 선에서 빼고, 히트맵도 흐리게 + 제목에 `n=… 참고용`으로 표시한다. 색 척도도 50회 이상인 칸만으로 정한다.
- 비율이 모두 10% 미만이면 본 축(0~100%)은 그대로 두고 0~2% 같은 **확대 그림**을 안에 넣는다. 기준선과 비교하는 의미는 유지하면서 변화가 보이게 하려는 것.
- `growth_<역할>.csv`에 `in_goal_choices`(골대 안 선택 수) 열이 있다.

## 교차 대결 그림 (s2B부터)

```powershell
python Tools/Analysis/crossplay_figures.py <교차 대결 폴더> --rep 3M/3M
```

- 입력: `S<슈터>_G<키퍼>/episodes.csv` (예: `S1.2M_G1.9M`). `crossplay-summary.csv`가 있으면 같은 쪽 비율도 표에 붙인다
- `crossplay_goal_rate.png`: 슈터 득점률 4×4. 못 찬 판이 20판 이상이면 칸에 "찬 판 중 골·선방"을 따로 적는다
- `crossplay_vs_real.png`: 대표 짝의 골 / 선방 / 골대 밖 / 못 참과 실제 통계(전체 킥 기준)
- `crossplay_table.csv`: 조합별 숫자 전부

## 지표 해석 주의 (s2B 교차 대결에서)

- A6의 Miss에는 **못 찬 판**(KickTimeout)과 **골대 밖**이 섞여 있다. 득점률·선방률을 실제 페널티 통계와 비교할 때는 `shot_z`가 빈칸인 판(못 참)을 따로 센다.
- 실제 통계(전체 킥 기준): 골 77.9% / 선방 15.7% / 밖 6.5%. 선방 16.8%는 유효 슈팅 기준이라 우리 Save ÷ 전체 판과 바로 비교하지 않는다.

## 확인할 것 (자동 경고)

- 체크포인트마다 상대가 다르면 경고 → 성장 곡선은 같은 평가 봇 상대여야 한다
- 판 수가 다르면 경고 → 신뢰구간 폭이 달라짐
- 같은 스텝이 두 번 → 2단계 체크포인트에 `--offset`을 빠뜨린 것
- 같은 체크포인트를 두 번 평가했으면 판을 합쳐서 계산

## 시험용 가짜 데이터

실제 체크포인트가 쌓이기 전에 그림 모양을 보려면:

```powershell
python Tools/Analysis/make_demo_runs.py
python Tools/Analysis/analyze_evaluations.py LocalVerification/DemoRuns --out LocalVerification/DemoAnalysis
```

가짜 데이터는 체크포인트 이름이 `DEMO/`로 시작하고 그림 제목에 **[DEMO 데이터]**가 붙는다. 발표에 쓰지 않는다.
