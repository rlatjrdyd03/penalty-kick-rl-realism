"""Independent A6 CSV/actual-reset audit check; Python standard library only."""
import argparse
import collections
import csv
import json
import math
from pathlib import Path


def validate(folder):
    def rows(name):
        with (folder / name).open(encoding="utf-8-sig", newline="") as stream:
            return list(csv.DictReader(stream))

    assert (folder / "status.txt").read_text(encoding="utf-8").startswith("COMPLETE"), "Incomplete run"
    settings = json.loads((folder / "settings.json").read_text(encoding="utf-8-sig"))
    starts = json.loads(settings["startData"])["starts"]
    episodes = rows("episodes.csv")
    summary_rows = rows("evaluation.csv")
    assert len(summary_rows) == 1, "Expected one summary"
    summary = summary_rows[0]
    count = int(summary["episodes"])
    assert len(episodes) == count == settings["episodes"]
    assert [int(row["episode"]) for row in episodes] == list(range(1, count + 1))
    optional = {"keeper_z_at_kick", "hit_y", "hit_z", "ground_touched", "frame_touched", "keeper_touched", "actual_shot_y", "actual_shot_z"}
    base = {"checkpoint", "role", "opponent", "episode", "shot_y", "shot_z", "dive_y", "dive_z", "dive_start_time", "result"}
    assert all(None not in row and base <= row.keys() and row.keys() <= base | optional for row in episodes)
    totals = collections.Counter(row["result"] for row in episodes)
    assert set(totals) <= {"Goal", "Save", "Miss"}
    for key, result in (("goals", "Goal"), ("saves", "Save"), ("misses", "Miss")):
        assert int(summary[key]) == totals[result]
    assert all(row[key] == summary[key] for row in episodes for key in ("role", "checkpoint", "opponent"))
    rate = totals["Goal"] / count if summary["role"] == "Shooter" else (totals["Save"] + totals["Miss"]) / count
    assert math.isclose(float(summary["rate"]), rate, abs_tol=1e-7)
    if (folder / "starts-audit.csv").exists():
        audit = rows("starts-audit.csv")
        assert len(audit) == 2 * count
        for role in ("Shooter", "Goalie"):
            actual = [row for row in audit if row["role"] == role]
            assert [int(row["episode"]) for row in actual] == list(range(1, count + 1))
            for row, start in zip(actual, starts):
                expected = start["shooterFootPosition" if role == "Shooter" else "goalieFootPosition"]
                for axis in ("x", "y", "z"):
                    value = expected[axis] + (1 if role == "Goalie" and axis == "y" else 0)
                    assert math.isclose(float(row[axis]), value, abs_tol=1e-4), (role, row["episode"], axis)
    for row in episodes:
        assert all(not row[key] or math.isfinite(float(row[key])) for key in ("shot_y", "shot_z", "dive_y", "dive_z", "dive_start_time"))
        if "keeper_z_at_kick" in row:
            keeper_z = row["keeper_z_at_kick"]
            assert bool(keeper_z) == bool(row["shot_y"]), "Keeper position must be recorded exactly when a launch occurs"
            assert not keeper_z or math.isfinite(float(keeper_z)), "Invalid keeper position"
        if "hit_y" in row:
            assert bool(row["hit_y"]) == bool(row["hit_z"]), "Crossing coordinates must be paired"
            assert all(not row[k] or math.isfinite(float(row[k])) for k in ("hit_y", "hit_z"))
            if row["result"] == "Save" or not row["shot_y"]:
                assert not row["hit_y"], "No crossing before a save or no launch"
        if "actual_shot_y" in row:
            assert bool(row["actual_shot_y"]) == bool(row["actual_shot_z"])
            assert all(not row[k] or math.isfinite(float(row[k])) for k in ("actual_shot_y", "actual_shot_z"))
        for key in ("ground_touched", "frame_touched", "keeper_touched"):
            if key in row:
                assert row[key] in ("", "0", "1")
        if not row["shot_y"]:
            assert not row["dive_start_time"], "No launch must have blank relative time"
    print(f"PASS: {count} episodes; {summary['role']}; {dict(totals)}; rate={rate:.3f}; fixed starts audited={len(audit) if (folder / 'starts-audit.csv').exists() else 'not present'}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("folder", type=Path)
    validate(parser.parse_args().folder)
