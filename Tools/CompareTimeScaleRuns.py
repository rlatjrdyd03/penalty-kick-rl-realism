"""A6 평가 실행 두 개(예: time_scale 1과 20)를 판 단위로 비교한다. Python 표준 라이브러리만 사용.

같은 시드·같은 시작 위치·같은 고정 물리 스텝(0.02초)이면 배속과 상관없이 판마다 결과가 같아야 한다.
사용: python Tools/CompareTimeScaleRuns.py <실행 폴더 A> <실행 폴더 B>
"""
import argparse
import csv
import json
import math
from pathlib import Path

NUM = ("shot_y", "shot_z", "dive_y", "dive_z", "dive_start_time")


def load(folder):
    with (folder / "episodes.csv").open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    settings_path = folder / "settings.json"
    settings = json.loads(settings_path.read_text(encoding="utf-8-sig")) if settings_path.exists() else {}
    status_path = folder / "status.txt"
    status = status_path.read_text(encoding="utf-8").splitlines()[0] if status_path.exists() else "?"
    return rows, settings, status


def rate(rows, role):
    good = {"Goal"} if role == "Shooter" else {"Save", "Miss"}
    return sum(r["result"] in good for r in rows) / len(rows)


def close(a, b, tol):
    if not a and not b:
        return True
    if not a or not b:
        return False
    return math.isclose(float(a), float(b), abs_tol=tol)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("a", type=Path)
    p.add_argument("b", type=Path)
    p.add_argument("--tol", type=float, default=1e-3, help="좌표·시간 허용 오차 (m, s)")
    args = p.parse_args()

    ra, sa, sta = load(args.a)
    rb, sb, stb = load(args.b)
    for name, st in ((args.a, sta), (args.b, stb)):
        if not st.startswith("COMPLETE"):
            print(f"주의: {name} 상태가 {st}")
    n = min(len(ra), len(rb))
    if len(ra) != len(rb):
        print(f"주의: 판 수가 다름 ({len(ra)} vs {len(rb)}), 앞 {n}판만 비교")
    for key in ("seed", "mode", "role", "checkpoint"):
        if key in sa and key in sb and sa[key] != sb[key]:
            print(f"주의: settings의 {key}가 다름 ({sa[key]} vs {sb[key]})")

    same_result = same_all = 0
    first_diff = []
    for x, y in zip(ra[:n], rb[:n]):
        r_ok = x["result"] == y["result"]
        all_ok = r_ok and all(close(x[k], y[k], args.tol) for k in NUM)
        same_result += r_ok
        same_all += all_ok
        if not all_ok and len(first_diff) < 5:
            first_diff.append((x["episode"], x["result"], y["result"],
                               {k: (x[k], y[k]) for k in NUM if not close(x[k], y[k], args.tol)}))

    role = ra[0]["role"] if ra else "Shooter"
    pa, pb = rate(ra[:n], role), rate(rb[:n], role)
    se = math.sqrt(max(pa * (1 - pa) / n + pb * (1 - pb) / n, 1e-12))
    label = "득점률" if role == "Shooter" else "선방률(밖 포함)"
    print(f"비교 {n}판 · 역할 {role}")
    print(f"A: {args.a.name}  time_scale={sa.get('timeScale', '?')}  {label} {pa:.1%}")
    print(f"B: {args.b.name}  time_scale={sb.get('timeScale', '?')}  {label} {pb:.1%}")
    print(f"판 결과 일치 {same_result}/{n} ({same_result / n:.1%}) · 좌표·시간까지 일치 {same_all}/{n}")
    print(f"{label} 차이 {abs(pa - pb):.1%}p (두 비율 차이의 표준오차 {se:.1%}p)")
    for ep, a_res, b_res, diffs in first_diff:
        print(f"  다른 판 #{ep}: {a_res} vs {b_res} {diffs}")

    if same_all == n:
        print("PASS: 판마다 완전히 같음 → 배속이 결과에 영향 없음")
    elif abs(pa - pb) <= 2 * se:
        print("PASS(통계): 판 단위로는 다르지만 비율 차이가 표준오차 2배 안. 판 단위 차이의 원인(난수·프레임 의존 코드)은 확인 권장")
    else:
        print("FAIL: 비율 차이가 표준오차 2배를 넘음 → 배속에 따라 결과가 달라짐. 프레임(Update) 의존 코드나 Time.maximumDeltaTime 확인")


if __name__ == "__main__":
    main()
