"""시뮬레이션 결과(results/sweep.csv) 요약 + 히트맵.
사용: python analyze.py [results 폴더]
출력: results/goal-rate-heatmap.png, 콘솔에 요약 표
"""
import sys
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.colors import LinearSegmentedColormap
import pandas as pd

out = Path(sys.argv[1] if len(sys.argv) > 1 else "results")
s = pd.read_csv(out / "sweep.csv")

BAND = (0.2, 0.8)                     # RuleBots.md 5-3: 득점률 20~80%
DEFAULTS = dict(lateral_speed=2.5, margin=0.5, aim_height=0.5, power=0.875)

# ---- 콘솔 요약 ----
print(f"조합 {len(s)}개 × {int(s.episodes.iloc[0])}판")
print(f"득점률 범위 {s.goal_rate.min():.1%} ~ {s.goal_rate.max():.1%}, "
      f"20~80% 밖 {((s.goal_rate < BAND[0]) | (s.goal_rate > BAND[1])).sum()}개")
for col in ["dive_distance", "run_speed", "reach", "lateral_speed", "margin", "aim_height", "power"]:
    g = s.groupby(col).goal_rate.agg(["mean", "min", "max"])
    print(f"\n[{col}]\n" + (g * 100).round(1).to_string())

# ---- 히트맵: 기본 조정값에서 다이브 거리 × 슈터 달리기 속도, 키퍼 손 닿는 거리별 ----
d = s
for k, v in DEFAULTS.items():
    d = d[(d[k] - v).abs() < 1e-6]
reaches = sorted(d.reach.unique())
blue = LinearSegmentedColormap.from_list("seq_blue", ["#cde2fb", "#6da7ec", "#256abf", "#0d366b"])
ink, muted, surface = "#1f1f1e", "#6b6a66", "#fcfcfb"

fig, axes = plt.subplots(1, len(reaches), figsize=(4.2 * len(reaches), 3.8), facecolor=surface)
for ax, rc in zip(axes, reaches):
    p = d[(d.reach - rc).abs() < 1e-6].pivot_table(index="run_speed", columns="dive_distance", values="goal_rate")
    ax.imshow(p.values, cmap=blue, vmin=0.2, vmax=1.0, aspect="auto")
    for (i, j), v in pd.DataFrame(p.values).stack().items():
        out_of_band = v < BAND[0] or v > BAND[1]
        ax.text(j, i, f"{v:.0%}" + (" !" if out_of_band else ""), ha="center", va="center", fontsize=10,
                color="white" if v > 0.75 else ink, fontweight="bold" if out_of_band else "normal")
    ax.set_xticks(range(len(p.columns)), [f"{c:g} m" for c in p.columns], color=muted)
    ax.set_yticks(range(len(p.index)), [f"{r:g} m/s" for r in p.index], color=muted)
    ax.set_xlabel("dive distance", color=muted)
    ax.set_title(f"goalie reach {rc:g} m", color=ink, fontsize=11)
    for sp in ax.spines.values():
        sp.set_visible(False)
    ax.set_facecolor(surface)
axes[0].set_ylabel("shooter run speed", color=muted)
fig.suptitle("EvalGap vs EvalPredictive goal rate (1,000 starts, '!' = outside 20-80%)", color=ink, fontsize=12)
fig.tight_layout()
fig.savefig(out / "goal-rate-heatmap.png", dpi=150, facecolor=surface)
print(f"\n저장: {out / 'goal-rate-heatmap.png'}")
