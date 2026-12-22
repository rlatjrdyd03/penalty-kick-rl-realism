"""
교차 대결(슈터 시점 × 키퍼 시점) 결과 → 발표용 그림 2개 + 표.

입력: 교차 대결 폴더. 안에 S<슈터>_G<키퍼>/episodes.csv (예: S1.2M_G1.9M). crossplay-summary.csv가 있으면
      "키퍼 킥 전 다이브와 같은 쪽으로 찬 비율"도 표에 붙인다 (석용 run_s2b_crossplay.py 출력).
출력 (--out, 기본 LocalVerification/Analysis/crossplay):
  crossplay_goal_rate.png   4×4 득점률 히트맵. 못 찬 판(시간 초과)이 20판 이상이면 칸에 따로 적는다
  crossplay_vs_real.png     골 / 선방 / 실제 골대 밖 / 못 참 비율 (대표 짝 + 실제 페널티 통계, 전체 킥 기준)
  crossplay_table.csv       조합별 숫자 전부

Miss를 둘로 나눈다: shot_z가 빈칸 = 못 참(KickTimeout), 아니면 = 골대 밖(키퍼에 닿고 밖으로 간 공 포함).
실제 통계(전체 킥 기준): 골 77.9% / 선방 15.7% / 밖 6.5% — 선방 16.8%는 유효 슈팅 기준이라 다시 나눈 값.
"""
import argparse
import csv
import re
import sys
from pathlib import Path

import numpy as np

REAL = {"label": "실제 페널티킥\n(전체 킥 기준)", "goal": 0.779, "save": 0.157, "out": 0.065, "nokick": 0.0}

SURFACE, INK, INK2, GRID = "#ffffff", "#191919", "#666666", "#e6e6e6"
SEQ = ["#cce3fd", "#9dc8f7", "#6aabf1", "#338ced", "#2370cd", "#1757ac", "#0e3d7e"]   # 파랑 100→700
CAT = {"goal": "#257de0", "save": "#f47230", "out": "#00b894", "nokick": "#f2a600"}   # 고정 순서
NAMES = {"goal": "골", "save": "선방", "out": "골대 밖", "nokick": "못 참(시간 초과)"}


def stage_key(s):
    m = re.match(r"([\d.]+)M", s)
    return float(m.group(1)) if m else float("inf")


def read_pair(folder):
    with (folder / "episodes.csv").open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    n = len(rows)
    goal = sum(r["result"] == "Goal" for r in rows)
    save = sum(r["result"] == "Save" for r in rows)
    nokick = sum(r["result"] == "Miss" and not r["shot_z"].strip() for r in rows)
    out = sum(r["result"] == "Miss" for r in rows) - nokick
    return dict(n=n, goal=goal, save=save, out=out, nokick=nokick)


def setup_fonts(plt):
    from matplotlib import font_manager
    for name in ["Noto Sans CJK KR", "Noto Sans KR", "Malgun Gothic", "Apple SD Gothic Neo", "NanumGothic", "Noto Sans CJK TC"]:
        if any(name == f.name for f in font_manager.fontManager.ttflist):
            plt.rcParams["font.family"] = name
            break
    plt.rcParams["axes.unicode_minus"] = False


def text_on(hex_color):
    r, g, b = (int(hex_color[i:i + 2], 16) / 255 for i in (1, 3, 5))
    lum = 0.2126 * r + 0.7152 * g + 0.0722 * b
    return INK if lum > 0.5 else "#ffffff"


def plot_heatmap(plt, shooters, goalies, cells, path):
    from matplotlib.colors import LinearSegmentedColormap
    cmap = LinearSegmentedColormap.from_list("seq", SEQ)
    M = np.array([[cells[(s, g)]["goal"] / cells[(s, g)]["n"] for g in goalies] for s in shooters])
    fig, ax = plt.subplots(figsize=(7.2, 5.6), facecolor=SURFACE)
    ax.imshow(M, cmap=cmap, vmin=0, vmax=1)
    for i, s in enumerate(shooters):
        for j, g in enumerate(goalies):
            c = cells[(s, g)]
            col = text_on("#%02x%02x%02x" % tuple(int(v * 255) for v in cmap(M[i, j])[:3]))
            ax.text(j, i - (0.22 if c["nokick"] >= 20 else 0), f"{M[i, j]:.1%}", ha="center", va="center",
                    fontsize=13, fontweight="bold", color=col)
            if c["nokick"] >= 20:
                kicked = c["n"] - c["nokick"]
                ax.text(j, i + 0.17, f"못 참 {c['nokick']}판\n찬 {kicked}판 중\n골 {c['goal'] / kicked:.0%} · 선방 {c['save'] / kicked:.0%}",
                        ha="center", va="center",
                        fontsize=8, color=col, linespacing=1.2)
    ax.set_xticks(range(len(goalies)), [f"키퍼 {g}" for g in goalies])
    ax.set_yticks(range(len(shooters)), [f"슈터 {s}" for s in shooters])
    ax.tick_params(length=0, colors=INK2, labelsize=10)
    ax.xaxis.tick_top()
    for sp in ax.spines.values():
        sp.set_visible(False)
    ax.set_xticks(np.arange(-.5, len(goalies)), minor=True)
    ax.set_yticks(np.arange(-.5, len(shooters)), minor=True)
    ax.grid(which="minor", color=SURFACE, linewidth=3)
    ax.tick_params(which="minor", length=0)
    n = cells[(shooters[0], goalies[0])]["n"]
    fig.suptitle("교차 대결: 슈터 득점률 (행 = 슈터 시점, 열 = 키퍼 시점)", x=0.02, ha="left", fontsize=13, color=INK, y=0.99)
    fig.text(0.02, 0.025, f"조합마다 {n:,}판 · 득점률 = 골 ÷ 전체 판 · 못 찬 판(시간 초과)은 Miss로 들어가 득점률을 낮춘다",
             fontsize=8.5, color=INK2)
    fig.tight_layout(rect=(0, 0.04, 1, 0.95))
    fig.savefig(path, dpi=180, facecolor=SURFACE)
    plt.close(fig)


def plot_vs_real(plt, bars, path):
    keys = ["goal", "save", "out", "nokick"]
    fig, ax = plt.subplots(figsize=(8.2, 1.5 + 0.85 * len(bars)), facecolor=SURFACE)
    for i, b in enumerate(bars):
        left = 0
        for k in keys:
            w = b[k]
            if w <= 0:
                continue
            ax.barh(i, w, left=left, color=CAT[k], height=0.55, edgecolor=SURFACE, linewidth=2)
            label = f"{w:.1%}" if w < 0.1 else f"{w:.0%}"
            if w >= 0.08:
                ax.text(left + w / 2, i, label, ha="center", va="center", fontsize=9.5, color=text_on(CAT[k]))
            elif w >= 0.01:                  # 좁은 칸은 막대 위에 (글자는 잉크 색)
                ax.text(left + w / 2, i - 0.34, label, ha="center", va="bottom", fontsize=8.5, color=INK)
            left += w
    ax.set_yticks(range(len(bars)), [b["label"] for b in bars])
    ax.invert_yaxis()
    ax.set_xlim(0, 1)
    ax.xaxis.set_major_formatter(plt.FuncFormatter(lambda v, _: f"{v:.0%}"))
    ax.tick_params(length=0, colors=INK2, labelsize=9.5)
    for sp in ["top", "right", "left"]:
        ax.spines[sp].set_visible(False)
    ax.spines["bottom"].set_color(GRID)
    handles = [plt.Rectangle((0, 0), 1, 1, color=CAT[k]) for k in keys]
    ax.legend(handles, [NAMES[k] for k in keys], ncol=4, frameon=False, fontsize=9, loc="lower left",
              bbox_to_anchor=(0, 1.0), labelcolor=INK2)
    small = [f"{NAMES[k]} {b[k]:.1%}" for b in bars for k in keys if 0 < b[k] < 0.01]
    if small:
        fig.text(0.02, 0.02, "1% 미만(막대에 숫자 없음): " + ", ".join(small), fontsize=8, color=INK2)
    fig.suptitle("대표 짝 결과와 실제 페널티킥 비교 (전체 킥 기준)", x=0.02, ha="left", fontsize=12.5, color=INK, y=0.99)
    fig.tight_layout(rect=(0, 0.05, 1, 0.9))
    fig.savefig(path, dpi=180, facecolor=SURFACE)
    plt.close(fig)


def main(argv=None):
    try:
        sys.stdout.reconfigure(errors="replace")
    except AttributeError:
        pass
    ap = argparse.ArgumentParser(description="교차 대결 → 득점률 히트맵·현실 비교")
    ap.add_argument("folder", help="S<슈터>_G<키퍼>/episodes.csv 들이 있는 폴더")
    ap.add_argument("--out", default="LocalVerification/Analysis/crossplay")
    ap.add_argument("--rep", default="3M/3M", help="현실 비교에 쓸 대표 짝 '슈터/키퍼' (예: 3M/3M)")
    args = ap.parse_args(argv)

    root = Path(args.folder)
    cells = {}
    for d in sorted(root.iterdir()):
        m = re.fullmatch(r"S([\d.]+M)_G([\d.]+M)", d.name)   # S1.9M_G1.9M_smoke 같은 시험 폴더는 건너뜀
        if m and (d / "episodes.csv").exists():
            cells[(m.group(1), m.group(2))] = read_pair(d)
    if not cells:
        sys.exit("S<슈터>_G<키퍼>/episodes.csv 폴더를 찾지 못했어요.")
    shooters = sorted({s for s, _ in cells}, key=stage_key)
    goalies = sorted({g for _, g in cells}, key=stage_key)
    missing = [(s, g) for s in shooters for g in goalies if (s, g) not in cells]
    if missing:
        sys.exit(f"빠진 조합: {missing}")

    extra = {}
    sp = root / "crossplay-summary.csv"
    if sp.exists():
        with sp.open(encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                extra[(r["shooter_stage"], r["goalie_stage"])] = r

    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    with (out / "crossplay_table.csv").open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["shooter", "goalie", "episodes", "goal", "save", "out_of_goal", "no_kick", "goal_rate",
                    "goal_rate_kicked", "save_rate", "out_rate", "no_kick_rate", "pre_dive_n",
                    "same_side_crossing_rate", "same_side_target_rate"])
        for s in shooters:
            for g in goalies:
                c = cells[(s, g)]
                n, k = c["n"], c["n"] - c["nokick"]
                e = extra.get((s, g), {})
                w.writerow([s, g, n, c["goal"], c["save"], c["out"], c["nokick"], f"{c['goal'] / n:.4f}",
                            f"{c['goal'] / k:.4f}" if k else "", f"{c['save'] / n:.4f}", f"{c['out'] / n:.4f}",
                            f"{c['nokick'] / n:.4f}", e.get("pre_dive_n", ""),
                            e.get("same_side_crossings_rate", ""), e.get("same_side_target_rate", "")])

    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    setup_fonts(plt)
    plot_heatmap(plt, shooters, goalies, cells, out / "crossplay_goal_rate.png")

    rs, rg = args.rep.split("/")
    rep = cells[(rs, rg)]
    n = rep["n"]
    bars = [dict(label=f"대표 짝\n슈터 {rs} vs 키퍼 {rg}", **{k: rep[k] / n for k in ["goal", "save", "out", "nokick"]}), REAL]
    plot_vs_real(plt, bars, out / "crossplay_vs_real.png")

    print(f"{len(shooters)}×{len(goalies)} 조합 · 결과: {out}")
    print(f"대표 짝 {rs}/{rg}: 골 {rep['goal']} · 선방 {rep['save']} · 골대 밖 {rep['out']} · 못 참 {rep['nokick']} (전체 {n})")


if __name__ == "__main__":
    main()
