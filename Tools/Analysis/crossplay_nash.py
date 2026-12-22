"""
교차 대결표 → 체크포인트 묶음의 내시 균형 + 표 밖 시점(홀드아웃) 판정.

1) 핵심 표(--core 시점끼리 n×n)에서 슈터·키퍼가 각 체크포인트를 고를 확률(내시 균형)과 그때의 골률 v를 구한다.
   슈터는 골률을 최대로, 키퍼는 최소로 (2인 제로섬, 선형계획법).
2) 표에 핵심 시점이 아닌 행·열이 있으면 홀드아웃으로 보고, 묶음을 상대로 판정한다 (Docs/NashHoldout.md 사전 기준).
   · 새 슈터 s:  Σ_j 키퍼비율_j × 골률(s, j)  ≤ v + margin  이어야 함 (묶음 키퍼가 새 슈터에게 안 뚫림)
   · 새 키퍼 g:  Σ_i 슈터비율_i × 골률(i, g)  ≥ v − margin  이어야 함 (새 키퍼가 묶음 슈터를 못 막음)
   비율 > 0인 상대(지지 집합)와의 칸이 모두 있어야 계산한다. 비율은 핵심 표에서만 구하고 다시 맞추지 않는다.

입력 CSV 열: shooter, goalie, episodes, goals, saves (선택: positive_direction_rate, same_side_target_rate)
  → 석용 run_s2c_crossplay.py / finalize_s2c_results.py의 02_crossplay-table.csv 형식. 여러 파일을 주면 합친다.
"""
import argparse
import csv
import math
import re
import sys
from pathlib import Path

import numpy as np
from scipy.optimize import linprog


def stage_value(label):
    """'1.9M' → 1.9e6, 'Shooter-399990' / '399990' → 399990, '0.4M' → 4e5."""
    m = re.search(r"([\d.]+)\s*M$", label)
    if m:
        return float(m.group(1)) * 1e6
    nums = re.findall(r"\d+", label)
    return float(nums[-1]) if nums else float("inf")


def solve_nash(A):
    """A[i, j] = 슈터 i vs 키퍼 j 골률. (슈터 비율 x, 키퍼 비율 y, 값 v)."""
    m, n = A.shape
    r = linprog(np.r_[np.zeros(m), -1], A_ub=np.c_[-A.T, np.ones(n)], b_ub=np.zeros(n),
                A_eq=[np.r_[np.ones(m), 0]], b_eq=[1], bounds=[(0, 1)] * m + [(None, None)], method="highs")
    r2 = linprog(np.r_[np.zeros(n), 1], A_ub=np.c_[A, -np.ones(m)], b_ub=np.zeros(m),
                 A_eq=[np.r_[np.ones(n), 0]], b_eq=[1], bounds=[(0, 1)] * n + [(None, None)], method="highs")
    if not (r.success and r2.success):
        sys.exit("선형계획법이 풀리지 않았어요.")
    x, y = np.clip(r.x[:m], 0, 1), np.clip(r2.x[:n], 0, 1)
    return x / x.sum(), y / y.sum(), float(r.x[-1])


def wilson(k, n, z=1.96):
    if n == 0:
        return float("nan"), float("nan")
    p = k / n
    d = 1 + z * z / n
    c = (p + z * z / (2 * n)) / d
    h = z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return c - h, c + h


def read_tables(paths):
    cells = {}
    for p in paths:
        with Path(p).open(encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                key = (r["shooter"].strip(), r["goalie"].strip())
                c = cells.setdefault(key, dict(n=0, goals=0, saves=0, pos=[], same=[]))
                n = int(r["episodes"])
                c["n"] += n
                c["goals"] += int(r["goals"])
                c["saves"] += int(r["saves"])
                for col, dst in (("positive_direction_rate", "pos"), ("same_side_target_rate", "same")):
                    if r.get(col, "").strip():
                        c[dst].append((float(r[col]), n))
    return cells


def avg(pairs):
    return sum(v * n for v, n in pairs) / sum(n for _, n in pairs) if pairs else float("nan")


def main(argv=None):
    try:
        sys.stdout.reconfigure(errors="replace")
    except AttributeError:
        pass
    ap = argparse.ArgumentParser(description="교차 대결 내시 균형 + 홀드아웃 판정")
    ap.add_argument("tables", nargs="+", help="교차 대결 CSV (핵심 표 + 홀드아웃 결과, 여러 개 가능)")
    ap.add_argument("--core", default="1.2M,1.9M,2.4M,3M", help="핵심 표 시점 (슈터·키퍼 공통, 쉼표)")
    ap.add_argument("--margin", type=float, default=0.05, help="홀드아웃 허용 폭 (사전 기준 5%%p)")
    ap.add_argument("--out", default="LocalVerification/Analysis/nash")
    args = ap.parse_args(argv)

    cells = read_tables(args.tables)
    core = [c.strip() for c in args.core.split(",")]
    missing = [(s, g) for s in core for g in core if (s, g) not in cells]
    if missing:
        sys.exit(f"핵심 표에 빠진 칸: {missing}")

    rate = lambda s, g: cells[(s, g)]["goals"] / cells[(s, g)]["n"]
    A = np.array([[rate(s, g) for g in core] for s in core])
    S = np.array([[cells[(s, g)]["saves"] / cells[(s, g)]["n"] for g in core] for s in core])
    x, y, v = solve_nash(A)
    pos = np.array([[avg(cells[(s, g)]["pos"]) for g in core] for s in core])
    same = np.array([[avg(cells[(s, g)]["same"]) for g in core] for s in core])

    # 표본 오차만 반영한 부트스트랩 (체크포인트 선택의 낙관은 반영 안 됨 → 홀드아웃으로 확인)
    rng = np.random.default_rng(20261203)
    N = np.array([[cells[(s, g)]["n"] for g in core] for s in core])
    boots = [solve_nash(rng.binomial(N, A) / N)[2] for _ in range(1000)]
    lo, hi = np.percentile(boots, [2.5, 97.5])

    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    lines = [f"핵심 표 {len(core)}×{len(core)} 내시 균형 (체크포인트 묶음)"]
    lines.append("  슈터 비율: " + ", ".join(f"{s} {p:.0%}" for s, p in zip(core, x) if p > 1e-6))
    lines.append("  키퍼 비율: " + ", ".join(f"{g} {p:.0%}" for g, p in zip(core, y) if p > 1e-6))
    lines.append(f"  골률 v = {v:.1%} (부트스트랩 95% {lo:.1%}~{hi:.1%}) · 선방 {x @ S @ y:.1%}")
    if not np.isnan(pos).any():
        lines.append(f"  키퍼 +Z 비율 {x @ pos @ y:.1%}")
    if not np.isnan(same).any():
        lines.append(f"  키퍼와 같은 쪽 슛 {x @ same @ y:.1%}")
    lines.append(f"  비교: 마지막 짝 {core[-1]}/{core[-1]} 골률 {A[-1, -1]:.1%}")

    sup_g = [g for g, p in zip(core, y) if p > 1e-6]
    sup_s = [s for s, p in zip(core, x) if p > 1e-6]
    yw = {g: p for g, p in zip(core, y) if p > 1e-6}
    xw = {s: p for s, p in zip(core, x) if p > 1e-6}
    new_s = sorted({s for s, _ in cells if s not in core}, key=stage_value)
    new_g = sorted({g for _, g in cells if g not in core}, key=stage_value)

    rows = []
    for s in new_s:
        if all((s, g) in cells for g in sup_g):
            val = sum(yw[g] * rate(s, g) for g in sup_g)
            n = sum(cells[(s, g)]["n"] for g in sup_g)
            k = sum(yw[g] * cells[(s, g)]["goals"] / cells[(s, g)]["n"] for g in sup_g) * n
            rows.append(dict(role="새 슈터", ckpt=s, value=val, n=n, k=k, ok=val <= v + args.margin,
                             detail=" · ".join(f"vs 키퍼 {g} {rate(s, g):.1%}" for g in sup_g)))
    for g in new_g:
        if all((s, g) in cells for s in sup_s):
            val = sum(xw[s] * rate(s, g) for s in sup_s)
            n = sum(cells[(s, g)]["n"] for s in sup_s)
            k = val * n
            rows.append(dict(role="새 키퍼", ckpt=g, value=val, n=n, k=k, ok=val >= v - args.margin,
                             detail=" · ".join(f"vs 슈터 {s} {rate(s, g):.1%}" for s in sup_s)))

    if rows:
        lines.append("")
        lines.append(f"홀드아웃 판정 (사전 기준: 새 슈터 묶음 상대 골률 ≤ {v + args.margin:.1%}, "
                     f"새 키퍼 묶음 상대 허용 골률 ≥ {v - args.margin:.1%})")
        for r in rows:
            lo_, hi_ = wilson(r["k"], r["n"])
            lines.append(f"  {'PASS' if r['ok'] else 'FAIL'}  {r['role']} {r['ckpt']}: 묶음 상대 {r['value']:.1%} "
                         f"(95% {lo_:.1%}~{hi_:.1%}) ← {r['detail']}")
        shooters = [r for r in rows if r["role"] == "새 슈터"]
        keepers = [r for r in rows if r["role"] == "새 키퍼"]
        if shooters:
            worst = max(shooters, key=lambda r: r["value"])
            lines.append(f"  새 슈터 최고 {worst['value']:.1%} ({worst['ckpt']}) → {'PASS' if worst['ok'] else 'FAIL'}")
        if keepers:
            worst = min(keepers, key=lambda r: r["value"])
            lines.append(f"  새 키퍼 최저 {worst['value']:.1%} ({worst['ckpt']}) → {'PASS' if worst['ok'] else 'FAIL'}")
        verdict = all(r["ok"] for r in rows)
        lines.append(f"  종합: {'PASS' if verdict else 'FAIL'} ({sum(r['ok'] for r in rows)}/{len(rows)}칸 통과)")
        skipped = [s for s in new_s if not all((s, g) in cells for g in sup_g)] + \
                  [g for g in new_g if not all((s, g) in cells for s in sup_s)]
        if skipped:
            lines.append(f"  (지지 집합 칸이 없어 판정 못 함: {skipped})")
        with (out / "holdout.csv").open("w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f)
            w.writerow(["role", "checkpoint", "vs_bundle_goal_rate", "pass", "detail"])
            for r in rows:
                w.writerow([r["role"], r["ckpt"], f"{r['value']:.4f}", r["ok"], r["detail"]])

    with (out / "nash.csv").open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["role", "checkpoint", "probability"])
        w.writerows([["shooter", s, f"{p:.4f}"] for s, p in zip(core, x)] + [["goalie", g, f"{p:.4f}"] for g, p in zip(core, y)])
    text = "\n".join(lines)
    (out / "summary.txt").write_text(text + "\n", encoding="utf-8")
    print(text)


if __name__ == "__main__":
    main()
