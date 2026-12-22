"""B2·B3 분석: A6 평가 결과 폴더들 → 성장 곡선, 3×3 히트맵·정규화 엔트로피, 원테이크 영상 자막 표.

입력: A6가 만든 실행 폴더들(episodes.csv, evaluation.csv, settings.json, status.txt).
      폴더를 하나씩 주거나, 상위 폴더(LocalVerification/Evaluation)를 주면 그 아래를 모두 찾는다.
체크포인트 이름 → 학습 스텝: 이름의 마지막 숫자 (예: "trial02/Shooter-199988" → 199988, "init"이 들어가면 0).
출력(역할별): growth_<역할>.csv/.png, heatmaps_<역할>.png, subtitles_<역할>.csv

사용 예:
  python Tools/Analysis/analyze_evaluations.py                       (기본: LocalVerification/Evaluation → LocalVerification/Analysis)
  python Tools/Analysis/analyze_evaluations.py --offset selfplay/=3000000
필요: numpy, matplotlib
"""
import argparse
import csv
import json
import math
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

import numpy as np

GOAL_HALF_WIDTH = 3.66
GOAL_HEIGHT = 2.44
Z_EDGES = [-GOAL_HALF_WIDTH, -GOAL_HALF_WIDTH / 3, GOAL_HALF_WIDTH / 3, GOAL_HALF_WIDTH]   # 좌우 3칸
Y_EDGES = [0.0, GOAL_HEIGHT / 3, 2 * GOAL_HEIGHT / 3, GOAL_HEIGHT]                         # 높이 3칸
DEFAULT_VIDEO_STEPS = [0, 50_000, 100_000, 150_000, 200_000, 300_000, 500_000,
                       800_000, 1_200_000, 2_000_000, 3_000_000]

# 색: 슈터 = 범주 1번(파랑), 키퍼 = 범주 2번(주황). 히트맵 = 파랑 한 색의 밝기 단계.
ROLE_COLOR = {"Shooter": "#2a78d6", "Goalie": "#eb6834"}
SEQ_BLUE = ["#cde2fb", "#9ec5f4", "#6da7ec", "#3987e5", "#256abf", "#184f95", "#0d366b"]
SURFACE, INK, INK2, GRID = "#fcfcfb", "#0b0b0b", "#52514e", "#e4e3df"
MIN_ENTROPY_N = 50   # 골대 안 선택이 이보다 적으면 엔트로피·히트맵 비율은 표본이 작아 참고용 (그래프에서 빼고 표시)


# ---------------------------------------------------------------- 읽기
def find_runs(paths):
    runs = []
    for p in paths:
        p = Path(p)
        if (p / "episodes.csv").exists():
            runs.append(p)
        else:
            runs += sorted(q.parent for q in p.rglob("episodes.csv"))
    return runs


def read_run(folder):
    status = (folder / "status.txt").read_text(encoding="utf-8").splitlines() if (folder / "status.txt").exists() else ["?"]
    if not status or not status[0].startswith("COMPLETE"):
        return None, f"완료 안 됨({status[0] if status else '?'})"
    with (folder / "episodes.csv").open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    if not rows:
        return None, "빈 episodes.csv"
    return rows, None


def parse_step(name, offsets, name_steps):
    if name in name_steps:
        return name_steps[name]
    base = 0
    for prefix, off in offsets:
        if name.startswith(prefix):
            base = off
            break
    if re.search(r"init", name, re.I):
        return base
    nums = re.findall(r"\d+", name.split("/")[-1])
    return base + int(nums[-1]) if nums else None


def num(x):
    try:
        v = float(x)
        return v if math.isfinite(v) else None
    except (TypeError, ValueError):
        return None


# ---------------------------------------------------------------- 계산
def wilson(k, n, z=1.96):
    if n == 0:
        return float("nan"), float("nan")
    p = k / n
    d = 1 + z * z / n
    c = (p + z * z / (2 * n)) / d
    h = z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return max(0.0, c - h), min(1.0, c + h)


def grid_counts(rows, role):
    """평가받는 쪽의 선택(슈터=슛 목표, 키퍼=다이브 목표)을 3×3 칸으로 센다. 행 0 = 위(높음)."""
    g = np.zeros((3, 3), dtype=int)
    outside = none = 0
    ky, kz = ("shot_y", "shot_z") if role == "Shooter" else ("dive_y", "dive_z")
    for r in rows:
        y, z = num(r[ky]), num(r[kz])
        if y is None or z is None:
            none += 1          # 슈터: 시간 초과(못 참) / 키퍼: 다이브 안 함
            continue
        if not (Z_EDGES[0] <= z <= Z_EDGES[-1] and Y_EDGES[0] <= y <= Y_EDGES[-1]):
            outside += 1       # 골대 밖을 노림 (슈터만 해당)
            continue
        ci = min(int(np.searchsorted(Z_EDGES, z, side="right")) - 1, 2)
        ri = min(int(np.searchsorted(Y_EDGES, y, side="right")) - 1, 2)
        g[2 - ri, ci] += 1
    return g, outside, none


def norm_entropy(g):
    n = g.sum()
    if n == 0:
        return float("nan")
    p = g.ravel() / n
    p = p[p > 0]
    return float(-(p * np.log(p)).sum() / math.log(9))


def summarize(rows, role):
    c = Counter(r["result"] for r in rows)
    n = len(rows)
    good = c["Goal"] if role == "Shooter" else c["Save"] + c["Miss"]
    lo, hi = wilson(good, n)
    g, outside, none = grid_counts(rows, role)
    return dict(episodes=n, goals=c["Goal"], saves=c["Save"], misses=c["Miss"], rate=good / n,
                ci_low=lo, ci_high=hi, grid=g, outside=outside, no_choice=none, entropy=norm_entropy(g))


def pick_video(steps, targets):
    """목표 스텝마다 가장 가까운 체크포인트 (중복 제거, 목표보다 너무 멀면 제외)."""
    chosen = []
    for t in targets:
        if not steps:
            break
        s = min(steps, key=lambda x: abs(x - t))
        tol = max(25_000, 0.25 * t)
        if abs(s - t) <= tol and s not in chosen:
            chosen.append(s)
    return sorted(chosen)


# ---------------------------------------------------------------- 그림
def setup_fonts():
    import matplotlib
    matplotlib.use("Agg")
    from matplotlib import font_manager
    import matplotlib.pyplot as plt
    have = {f.name for f in font_manager.fontManager.ttflist}
    for name in ("Malgun Gothic", "AppleGothic", "NanumGothic", "Noto Sans CJK KR", "Noto Sans CJK JP"):
        if name in have:
            plt.rcParams["font.family"] = name
            break
    plt.rcParams.update({"axes.unicode_minus": False, "figure.facecolor": SURFACE, "axes.facecolor": SURFACE,
                         "axes.edgecolor": GRID, "axes.labelcolor": INK2, "xtick.color": INK2, "ytick.color": INK2,
                         "text.color": INK, "axes.spines.top": False, "axes.spines.right": False,
                         "font.size": 10})
    return plt


def fmt_step(s):
    return f"{s / 1e6:.1f}M" if s >= 1_000_000 else (f"{s // 1000}k" if s >= 1000 else str(s))


def plot_growth(plt, role, pts, video, stage2, baseline, demo, path):
    steps = np.array([p["step"] for p in pts])
    rate = np.array([p["rate"] for p in pts]) * 100
    lo = np.array([p["ci_low"] for p in pts]) * 100
    hi = np.array([p["ci_high"] for p in pts]) * 100
    n_in = np.array([p["grid"].sum() for p in pts])
    ent = np.array([p["entropy"] if n >= MIN_ENTROPY_N else np.nan for p, n in zip(pts, n_in)])
    chose = np.array([1 - p["no_choice"] / p["episodes"] for p in pts])
    color = ROLE_COLOR.get(role, "#2a78d6")
    label = "득점률" if role == "Shooter" else "선방률 (골대 밖 포함)"
    opp = pts[0]["opponent"]

    fig, (ax, ax2) = plt.subplots(2, 1, figsize=(9, 6.2), sharex=True,
                                  gridspec_kw={"height_ratios": [3, 1.3], "hspace": 0.12})
    ax.fill_between(steps, lo, hi, color=color, alpha=0.15, linewidth=0, label="95% 신뢰구간")
    ax.plot(steps, rate, color=color, linewidth=2, label=label)
    ax.plot(steps, rate, "o", color=color, markersize=4, markeredgecolor=SURFACE, markeredgewidth=1)
    vid = np.isin(steps, video)
    if vid.any():
        ax.plot(steps[vid], rate[vid], "o", color=color, markersize=9, markeredgecolor=SURFACE,
                markeredgewidth=2, label="원테이크 영상에 쓰는 체크포인트")
    if baseline is not None:
        ax.axhline(baseline * 100, color=INK2, linewidth=1, linestyle=(0, (4, 3)))
        ax.annotate(f"규칙 봇끼리 {baseline:.1%}", (steps.min(), baseline * 100), xytext=(4, 4),
                    textcoords="offset points", ha="left", va="bottom", color=INK2, fontsize=9)
    for a in (ax, ax2):
        a.grid(axis="y", color=GRID, linewidth=0.8)
        if stage2 is not None:
            a.axvline(stage2, color=INK2, linewidth=1)
    if stage2 is not None:
        ax.annotate("자기 대전 시작", (stage2, 100), xytext=(4, -2), textcoords="offset points",
                    va="top", color=INK2, fontsize=9)
    last = pts[-1]
    ax.annotate(f"{last['rate']:.0%}", (steps[-1], rate[-1]), xytext=(6, 0), textcoords="offset points",
                va="center", color=INK, fontsize=10, fontweight="bold")
    ax.set_ylim(0, 100)
    ax.set_ylabel(f"{label} (%)")
    if hi.max() < 10:      # 비율이 바닥에 깔려 안 보이면 확대 그림을 따로 넣는다 (본 축 0~100%는 그대로)
        top = max(0.5, math.ceil(hi.max() * 2) / 2)
        ins = ax.inset_axes([0.45, 0.1, 0.53, 0.3])   # 기준선(위)과 본 선(바닥) 사이
        ins.fill_between(steps, lo, hi, color=color, alpha=0.15, linewidth=0)
        ins.plot(steps, rate, color=color, linewidth=1.8)
        ins.plot(steps, rate, "o", color=color, markersize=3)
        ins.set_ylim(0, top)
        ins.set_facecolor(SURFACE)
        ins.grid(axis="y", color=GRID, linewidth=0.6)
        ins.tick_params(labelsize=7)
        ins.xaxis.set_major_formatter(plt.FuncFormatter(lambda v, _: fmt_step(int(v))))
        ins.yaxis.set_major_formatter(plt.FuncFormatter(lambda v, _: f"{v:g}%"))
        ins.set_title(f"확대: 0~{top:g}% 구간", fontsize=8, color=INK2, loc="left")
        for k in range(len(steps)):
            if steps[k] in video and (k == 0 or k == len(steps) - 1):
                ins.annotate(f"{rate[k]:.1f}%", (steps[k], rate[k]), xytext=(0, 5), textcoords="offset points",
                             ha="center", fontsize=7, color=INK)
    title = f"{'슈터' if role == 'Shooter' else '키퍼'} 성장 곡선 · 상대 {opp} · 체크포인트당 {pts[0]['episodes']:,}판"
    ax.set_title(("[DEMO 데이터] " if demo else "") + title, loc="left", fontsize=12, color=INK)
    ax.legend(loc="upper left", frameon=False, fontsize=9)

    choice_label = "찬 판 비율" if role == "Shooter" else "다이브한 판 비율"
    ax2.plot(steps, chose, color=color, linewidth=2, linestyle=(0, (5, 2)), label=choice_label)
    ax2.plot(steps, ent, color=INK2, linewidth=2, label=f"정규화 엔트로피 H/log 9 (골대 안 선택 {MIN_ENTROPY_N}회 이상만)")
    ax2.plot(steps, ent, "o", color=INK2, markersize=3)
    ax2.set_ylim(0, 1.05)
    ax2.set_ylabel("비율 · 엔트로피\n(0~1)", fontsize=9)
    ax2.legend(loc="upper right", frameon=False, fontsize=8)
    ax2.set_xlabel("학습 스텝")
    ax2.xaxis.set_major_formatter(plt.FuncFormatter(lambda v, _: fmt_step(int(v))))
    fig.savefig(path, dpi=160, bbox_inches="tight")
    plt.close(fig)


def plot_heatmaps(plt, role, pts, show_steps, demo, path):
    from matplotlib.colors import LinearSegmentedColormap
    cmap = LinearSegmentedColormap.from_list("seqblue", SEQ_BLUE)
    sel = [p for p in pts if p["step"] in show_steps] or pts[-6:]
    shares = [p["grid"] / p["grid"].sum() for p in sel if p["grid"].sum() >= MIN_ENTROPY_N] or [p["grid"] / p["grid"].sum() for p in sel if p["grid"].sum()]
    vmax = max(0.2, math.ceil(max(float(x.max()) for x in shares) * 10) / 10) if shares else 1.0   # 모든 칸 같은 색 척도
    cols = min(4, len(sel))
    rows_ = math.ceil(len(sel) / cols)
    fig, axes = plt.subplots(rows_, cols, figsize=(2.6 * cols, 2.5 * rows_ + 0.6), squeeze=False)
    what = "슛 목표" if role == "Shooter" else "다이브 목표"
    for ax in axes.ravel():
        ax.axis("off")
    for ax, p in zip(axes.ravel(), sel):
        g = p["grid"]
        tot = g.sum()
        share = g / tot if tot else g.astype(float)
        ax.axis("on")
        ax.imshow(share, cmap=cmap, vmin=0, vmax=vmax)
        for i in range(3):
            for j in range(3):
                v = share[i, j]
                ax.text(j, i, f"{v:.0%}", ha="center", va="center", fontsize=9,
                        color=SURFACE if v > 0.55 * vmax else INK)
        ax.set_xticks([0, 1, 2], ["−Z", "가운데", "+Z"], fontsize=8)
        ax.set_yticks([0, 1, 2], ["위", "중간", "아래"], fontsize=8)
        ax.tick_params(which="both", length=0)
        for s in ax.spines.values():
            s.set_visible(False)
        ax.set_xticks(np.arange(-.5, 3), minor=True)
        ax.set_yticks(np.arange(-.5, 3), minor=True)
        ax.grid(which="minor", color=SURFACE, linewidth=2)
        extra = []
        if p["outside"]:
            extra.append(f"밖 {p['outside'] / p['episodes']:.0%}")
        if p["no_choice"]:
            extra.append(("못 참 " if role == "Shooter" else "안 뜀 ") + f"{p['no_choice'] / p['episodes']:.0%}")
        few = tot < MIN_ENTROPY_N
        head = f"{fmt_step(p['step'])} · " + (f"n={tot} 참고용" if few else f"H={p['entropy']:.2f}")
        if few:
            ax.imshow(np.ones((3, 3)), cmap="Greys", vmin=0, vmax=8, alpha=0.35)   # 표본이 작으면 흐리게
        ax.set_title(head + ("\n" + " · ".join(extra) if extra else ""),
                     fontsize=9, color=INK)
    fig.suptitle(("[DEMO 데이터] " if demo else "") + f"{'슈터' if role == 'Shooter' else '키퍼'} {what} 분포 "
                 f"(골대 안 3×3, 칸 숫자 = 골대 안 선택 중 비율, 색 척도 0~{vmax:.0%} 공통, n<{MIN_ENTROPY_N}은 흐리게)", x=0.01, ha="left", fontsize=11, color=INK)
    fig.tight_layout()
    fig.savefig(path, dpi=160, bbox_inches="tight")
    plt.close(fig)


# ---------------------------------------------------------------- 메인
def main(argv=None):
    try:
        sys.stdout.reconfigure(errors="replace")   # Windows 콘솔(cp949)에서 특수문자로 멈추지 않게
    except AttributeError:
        pass
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("paths", nargs="*", default=["LocalVerification/Evaluation"], help="A6 실행 폴더들 또는 그 상위 폴더 (기본: LocalVerification/Evaluation)")
    ap.add_argument("--out", default="LocalVerification/Analysis", help="결과 폴더 (기본: LocalVerification/Analysis, git 무시 폴더)")
    ap.add_argument("--offset", action="append", default=[], metavar="접두어=스텝",
                    help="이 접두어로 시작하는 체크포인트 이름에 스텝을 더함 (예: selfplay/=3000000). 2단계 경계로도 씀")
    ap.add_argument("--name-step", action="append", default=[], metavar="이름=스텝",
                    help="숫자가 없는 이름의 스텝 지정 (예: trial02/Shooter=3000000)")
    ap.add_argument("--stage2-step", type=int, help="자기 대전 시작 스텝 (없으면 --offset의 가장 작은 값)")
    ap.add_argument("--video-steps", help="영상용 목표 스텝 목록 (쉼표). 기본: 0,5만,10만,15만,20만,30만,50만,80만,120만,200만,300만")
    ap.add_argument("--baseline", type=float, help="규칙 봇끼리 기준선 (예: 0.511). 없으면 BOTS 실행에서 자동")
    args = ap.parse_args(argv)

    offsets = sorted(((a.split("=")[0], int(a.split("=")[1])) for a in args.offset), key=lambda t: -len(t[0]))
    name_steps = {a.rsplit("=", 1)[0]: int(a.rsplit("=", 1)[1]) for a in args.name_step}
    stage2 = args.stage2_step if args.stage2_step is not None else (min(o for _, o in offsets) if offsets else None)
    targets = [int(float(x)) for x in args.video_steps.split(",")] if args.video_steps else DEFAULT_VIDEO_STEPS

    runs = find_runs(args.paths)
    if not runs:
        sys.exit("A6 실행 폴더(episodes.csv)를 찾지 못했어요.")
    by_key = defaultdict(list)          # (역할, 체크포인트) → 판들
    meta = {}
    baselines = defaultdict(list)
    for folder in runs:
        rows, err = read_run(folder)
        if err:
            print(f"건너뜀 {folder.name}: {err}")
            continue
        role, ck, opp = rows[0]["role"], rows[0]["checkpoint"], rows[0]["opponent"]
        if ck.startswith("BOTS"):
            baselines[role].append(summarize(rows, role)["rate"])
            continue
        key = (role, ck)
        if key in by_key:
            print(f"주의: 같은 체크포인트 {ck}({role}) 실행이 여러 개 → 판을 합쳐서 계산")
        by_key[key] += rows
        meta[key] = opp

    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    plt = setup_fonts()
    roles = sorted({r for r, _ in by_key})
    if not roles:
        print("모델 체크포인트 평가가 없어요(BOTS 기준선만 있음).")
        for role, v in baselines.items():
            print(f"  기준선 {role}: {np.mean(v):.1%} ({len(v)}회)")
        return
    for role in roles:
        pts = []
        for (r, ck), rows in by_key.items():
            if r != role:
                continue
            step = parse_step(ck, offsets, name_steps)
            if step is None:
                print(f"건너뜀 {ck}: 이름에서 스텝을 못 읽음 → --name-step \"{ck}=스텝\"으로 지정")
                continue
            s = summarize(rows, role)
            s.update(checkpoint=ck, step=step, opponent=meta[(r, ck)])
            pts.append(s)
        if not pts:
            continue
        pts.sort(key=lambda p: p["step"])
        if len(set(p["opponent"] for p in pts)) > 1:
            print(f"주의({role}): 체크포인트마다 상대가 달라요 {sorted(set(p['opponent'] for p in pts))} → 성장 곡선은 같은 상대여야 해요")
        if len(set(p["episodes"] for p in pts)) > 1:
            print(f"주의({role}): 체크포인트마다 판 수가 달라요 → 신뢰구간 폭이 다름")
        steps = [p["step"] for p in pts]
        if len(set(steps)) != len(steps):
            print(f"주의({role}): 같은 스텝이 두 번 나와요 → 2단계 체크포인트면 --offset을 주세요")
        video = pick_video(steps, targets)
        baseline = args.baseline if args.baseline is not None else (float(np.mean(baselines[role])) if baselines[role] else None)
        demo = any(p["checkpoint"].upper().startswith("DEMO") for p in pts)

        with (out / f"growth_{role}.csv").open("w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f)
            w.writerow(["step", "checkpoint", "opponent", "episodes", "goals", "saves", "misses", "rate",
                        "ci_low", "ci_high", "entropy_norm", "in_goal_choices", "outside", "no_choice", "in_video",
                        *[f"cell_{a}{b}" for a in ("top", "mid", "low") for b in ("negZ", "center", "posZ")]])
            for p in pts:
                w.writerow([p["step"], p["checkpoint"], p["opponent"], p["episodes"], p["goals"], p["saves"],
                            p["misses"], f"{p['rate']:.4f}", f"{p['ci_low']:.4f}", f"{p['ci_high']:.4f}",
                            "" if math.isnan(p["entropy"]) else f"{p['entropy']:.4f}", int(p["grid"].sum()), p["outside"], p["no_choice"],
                            int(p["step"] in video), *p["grid"].ravel().tolist()])
        with (out / f"subtitles_{role}.csv").open("w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f)
            w.writerow(["order", "step", "checkpoint", "rate", "episodes", "subtitle"])
            word = "득점률" if role == "Shooter" else "선방률"
            for i, p in enumerate(q for q in pts if q["step"] in video):
                head = "학습 전" if p["step"] == 0 else f"학습 {p['step']:,} 스텝"
                stage = " · 자기 대전" if stage2 is not None and p["step"] >= stage2 else ""
                w.writerow([i + 1, p["step"], p["checkpoint"], f"{p['rate']:.4f}", p["episodes"],
                            f"{head}{stage} · 평가 {word} {p['rate']:.0%} ({p['episodes']:,}판)"])
        plot_growth(plt, role, pts, video, stage2, baseline, demo, out / f"growth_{role}.png")
        plot_heatmaps(plt, role, pts, video, demo, out / f"heatmaps_{role}.png")

        print(f"[{role}] 체크포인트 {len(pts)}개 · 상대 {pts[0]['opponent']} · 영상용 {len(video)}개")
        for p in pts:
            mark = "★" if p["step"] in video else " "
            print(f" {mark} {p['step']:>9,}  {p['rate']:6.1%}  [{p['ci_low']:.1%}–{p['ci_high']:.1%}]  "
                  f"H={p['entropy']:.2f}  밖 {p['outside']}  {'못 참' if role == 'Shooter' else '안 뜀'} {p['no_choice']}")
        if baseline is not None:
            print(f"   기준선(규칙 봇끼리) {baseline:.1%}")
    print(f"결과: {out.resolve()}")


if __name__ == "__main__":
    main()
