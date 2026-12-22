"""Unit tests for Tools/RunBatchEvaluation.py (Python standard library only)."""
import csv
import json
import sys
import tempfile
import unittest
from pathlib import Path

TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import RunBatchEvaluation as batch  # noqa: E402


def write_fake_completed_run(run_dir: Path, checkpoint: str, role: str, outcomes: list[str]) -> None:
    run_dir.mkdir(parents=True, exist_ok=True)
    opponent = "eval_goalie_predictive" if role == "Shooter" else "eval_shooter_gap"
    count = len(outcomes)
    goals = sum(1 for o in outcomes if o == "Goal")
    saves = sum(1 for o in outcomes if o == "Save")
    misses = sum(1 for o in outcomes if o == "Miss")
    rate = (goals / count) if role == "Shooter" else ((saves + misses) / count)

    starts = [
        {
            "episode": i + 1,
            "shooterFootPosition": {"x": -13.5, "y": 0.0, "z": 0.0},
            "shooterYawDegrees": 90.0,
            "goalieFootPosition": {"x": -0.2, "y": 0.0, "z": 0.0},
            "goalieYawDegrees": 270.0,
        }
        for i in range(count)
    ]
    (run_dir / "settings.json").write_text(
        json.dumps(
            {
                "checkpoint": checkpoint,
                "mode": "ShooterModel" if role == "Shooter" else "GoalieModel",
                "role": role,
                "episodes": count,
                "startData": json.dumps({"starts": starts}),
            }
        ),
        encoding="utf-8",
    )
    (run_dir / "status.txt").write_text(
        f"COMPLETE\n\nEpisodes={count}\nGoal={goals} Save={saves} Miss={misses}\n",
        encoding="utf-8",
    )
    with (run_dir / "evaluation.csv").open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(batch.EVALUATION_HEADER)
        w.writerow([checkpoint, role, opponent, count, goals, saves, misses, repr(rate)])

    with (run_dir / "episodes.csv").open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(batch.EPISODE_HEADER)
        for i, outcome in enumerate(outcomes, start=1):
            if outcome == "Miss" and i == count:
                # Simulate normal timeout blank launch & dive_start_time
                w.writerow([checkpoint, role, opponent, i, "", "", "", "", "", outcome, "", "", "", "", "", "", "", ""])
            else:
                w.writerow([checkpoint, role, opponent, i, "1.1", "-2.5", "1.22", "2.8", "0.04", outcome, "-0.2", "", "", "0", "0", "0", "1.1", "-2.5"])


class TestBatchEvaluation(unittest.TestCase):
    def test_step_parsing_and_numeric_ordering(self):
        with tempfile.TemporaryDirectory() as tmp:
            onnx_dir = Path(tmp)
            for name in ("Shooter-1000000.onnx", "Shooter-49988.onnx", "Shooter-init0.onnx", "Shooter-199988.onnx"):
                (onnx_dir / name).write_bytes(b"fake")
            specs = batch.discover_onnx_dir(onnx_dir, role="Shooter", stage="stage1_shooter", step_offset=50000, checkpoint_prefix="S2-")
            self.assertEqual([s.step for s in specs], [0, 49988, 199988, 1000000])
            self.assertEqual([s.cumulative_steps for s in specs], [50000, 99988, 249988, 1050000])
            self.assertEqual(specs[0].checkpoint, "S2-Shooter-init0")

    def test_manifest_loading_with_cumulative_steps(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "a.onnx").write_bytes(b"fake")
            (root / "b.onnx").write_bytes(b"fake")
            manifest = root / "list.csv"
            manifest.write_text(
                "checkpoint,onnx_path,role,stage,step,cumulative_steps\n"
                "S1-0050k,a.onnx,Shooter,stage1,50000,50000\n"
                "S2-0050k,b.onnx,Goalie,stage2_selfplay,50000,3050000\n",
                encoding="utf-8",
            )
            specs = batch.load_manifest(manifest)
            self.assertEqual(len(specs), 2)
            self.assertEqual(specs[0].role, "Shooter")
            self.assertEqual(specs[1].role, "Goalie")
            self.assertEqual(specs[1].cumulative_steps, 3050000)

    def test_aggregation_and_resume_detection(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp) / "batch"
            run1 = out / "runs" / "001_S1-50k"
            run2 = out / "runs" / "002_S1-200k"
            spec1 = batch.CheckpointSpec("S1-50k", Path("Shooter-50000.onnx"), "Shooter", "stage1", 50000, 50000)
            spec2 = batch.CheckpointSpec("S1-200k", Path("Shooter-200000.onnx"), "Shooter", "stage1", 200000, 200000)
            write_fake_completed_run(run1, "S1-50k", "Shooter", ["Goal", "Save", "Miss"])
            write_fake_completed_run(run2, "S1-200k", "Shooter", ["Goal", "Goal", "Save"])

            self.assertTrue(batch.is_valid_completed_run(run1, expected_episodes=3))
            self.assertFalse(batch.is_valid_completed_run(run1, expected_episodes=10))

            completed, failed = batch.aggregate_batch_results(
                out,
                [(spec1, run1, "COMPLETE"), (spec2, run2, "COMPLETE")],
            )
            self.assertEqual((completed, failed), (2, 0))

            with (out / "evaluation.csv").open(encoding="utf-8-sig", newline="") as f:
                eval_rows = list(csv.DictReader(f))
            self.assertEqual(len(eval_rows), 2)
            self.assertEqual([r["checkpoint"] for r in eval_rows], ["S1-50k", "S1-200k"])
            self.assertAlmostEqual(float(eval_rows[0]["rate"]), 1 / 3, places=6)
            self.assertAlmostEqual(float(eval_rows[1]["rate"]), 2 / 3, places=6)

            with (out / "episodes.csv").open(encoding="utf-8-sig", newline="") as f:
                ep_rows = list(csv.DictReader(f))
            self.assertEqual(len(ep_rows), 6)
            self.assertEqual(ep_rows[2]["shot_y"], "")
            self.assertEqual(ep_rows[2]["dive_start_time"], "")

            with (out / "batch-manifest.csv").open(encoding="utf-8-sig", newline="") as f:
                m_rows = list(csv.DictReader(f))
            self.assertEqual(len(m_rows), 2)
            self.assertEqual(m_rows[1]["cumulative_steps"], "200000")
            self.assertEqual(m_rows[1]["status"], "COMPLETE")


if __name__ == "__main__":
    unittest.main()
