"""분석 스크립트 시험용 가짜 A6 실행 폴더 만들기. 실제 결과 아님 (체크포인트 이름이 DEMO/로 시작, 그림에 [DEMO] 표시).

사용: python Tools/Analysis/make_demo_runs.py
      python Tools/Analysis/analyze_evaluations.py LocalVerification/DemoRuns --out LocalVerification/DemoAnalysis
"""
import csv
import math
import random
import sys
from pathlib import Path

HEADER = ["checkpoint", "role", "opponent", "episode", "shot_y", "shot_z", "dive_y", "dive_z", "dive_start_time", "result"]


def logistic(x, mid, width):
    return 1 / (1 + math.exp(-(x - mid) / width))


def make(root, steps=range(0, 3_000_001, 50_000), episodes=1000, seed=7):
    rnd = random.Random(seed)
    for step in steps:
        learn = logistic(step, 350_000, 120_000)          # 0 → 1
        timeout = 0.95 * (1 - logistic(step, 120_000, 40_000))
        folder = Path(root) / f"demo-{step:07d}"
        folder.mkdir(parents=True, exist_ok=True)
        with (folder / "episodes.csv").open("w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f)
            w.writerow(HEADER)
            for ep in range(1, episodes + 1):
                dive_z = rnd.choice([-3.16, 3.16])
                if rnd.random() < timeout:
                    w.writerow([f"DEMO/Shooter-{step}", "Shooter", "eval_goalie_predictive", ep, "", "", 1.22, dive_z, "", "Miss"])
                    continue
                if rnd.random() < learn:                       # 배운 정책: 구석 위주, 좌우 섞기
                    y = rnd.choice([0.5, 0.5, 1.9]) + rnd.gauss(0, 0.15)
                    z = rnd.choice([-1, 1]) * (3.1 + rnd.gauss(0, 0.2))
                    if rnd.random() < 0.15:
                        z = rnd.gauss(0, 0.8)
                else:                                          # 무작위 정책: 조준 범위 전체
                    y, z = rnd.uniform(0, 3.0), rnd.uniform(-4.5, 4.5)
                inside = abs(z) < 3.55 and 0.11 <= y < 2.33
                if not inside:
                    res = "Miss"
                else:
                    same_side = (z > 0) == (dive_z > 0) and abs(z) > 1.5
                    res = "Save" if (same_side and rnd.random() < 0.9) or (abs(z) < 1.2 and rnd.random() < 0.6) else "Goal"
                w.writerow([f"DEMO/Shooter-{step}", "Shooter", "eval_goalie_predictive", ep,
                            f"{max(y, 0.11):.3f}", f"{z:.3f}", 1.22, dive_z, "0", res])
        (folder / "status.txt").write_text("COMPLETE\n", encoding="utf-8")
    print(f"가짜 A6 폴더 {len(list(steps))}개 → {Path(root).resolve()}")


if __name__ == "__main__":
    make(sys.argv[1] if len(sys.argv) > 1 else "LocalVerification/DemoRuns")
