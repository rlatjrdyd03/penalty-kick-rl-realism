"""A6 multi-checkpoint batch evaluation orchestrator (Python standard library only).

Runs A6 fixed-condition evaluation sequentially over a folder of .onnx checkpoints
or a manifest CSV, validates every run with ValidateEvaluationRun.py, and aggregates
evaluation.csv, episodes.csv, and batch-manifest.csv for downstream plotting/replay.
"""
from __future__ import annotations

import argparse
import csv
import datetime as dt
import os
import re
import shutil
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

import ValidateEvaluationRun  # noqa: E402

EPISODE_HEADER = [
    "checkpoint",
    "role",
    "opponent",
    "episode",
    "shot_y",
    "shot_z",
    "dive_y",
    "dive_z",
    "dive_start_time",
    "result",
    "keeper_z_at_kick",
    "hit_y",
    "hit_z",
    "ground_touched",
    "frame_touched",
    "keeper_touched",
    "actual_shot_y",
    "actual_shot_z",
]
EVALUATION_HEADER = [
    "checkpoint",
    "role",
    "opponent",
    "episodes",
    "goals",
    "saves",
    "misses",
    "rate",
]
MANIFEST_HEADER = [
    "checkpoint",
    "stage",
    "step",
    "cumulative_steps",
    "role",
    "opponent",
    "onnx_file",
    "episodes",
    "goals",
    "saves",
    "misses",
    "rate",
    "status",
    "run_dir",
]

STEP_PATTERN = re.compile(r"[-_](\d+)\.onnx$", re.IGNORECASE)
INIT0_PATTERN = re.compile(r"(?:^|[-_])init0(?:$|[-_.]|\.onnx$)", re.IGNORECASE)


@dataclass(frozen=True)
class CheckpointSpec:
    checkpoint: str
    onnx_path: Path
    role: str  # "Shooter" or "Goalie"
    stage: str
    step: int
    cumulative_steps: int


def parse_step_from_filename(filename: str) -> int:
    """Extract numeric training step from ML-Agents ONNX filename (e.g. Shooter-199988.onnx -> 199988)."""
    if INIT0_PATTERN.search(filename):
        return 0
    match = STEP_PATTERN.search(filename)
    if match:
        return int(match.group(1))
    digits = re.findall(r"\d+", Path(filename).stem)
    if digits:
        return int(digits[-1])
    return 0


def sanitize_dir_name(label: str) -> str:
    cleaned = re.sub(r"[^A-Za-z0-9._-]+", "_", label.strip())
    return cleaned.strip("._") or "checkpoint"


def discover_onnx_dir(
    onnx_dir: Path,
    role: str,
    stage: str,
    step_offset: int = 0,
    checkpoint_prefix: str = "",
) -> list[CheckpointSpec]:
    if not onnx_dir.is_dir():
        raise FileNotFoundError(f"ONNX directory not found: {onnx_dir}")
    files = [p for p in onnx_dir.iterdir() if p.is_file() and p.suffix.lower() == ".onnx"]
    if not files:
        raise FileNotFoundError(f"No .onnx files found in: {onnx_dir}")

    specs: list[CheckpointSpec] = []
    for path in files:
        step = parse_step_from_filename(path.name)
        label = f"{checkpoint_prefix}{path.stem}"
        if label.upper().startswith("BOTS"):
            raise ValueError(f"Model checkpoint label cannot start with 'BOTS': {label}")
        specs.append(
            CheckpointSpec(
                checkpoint=label,
                onnx_path=path.resolve(),
                role=role,
                stage=stage,
                step=step,
                cumulative_steps=step_offset + step,
            )
        )
    specs.sort(key=lambda s: (s.cumulative_steps, s.step, s.checkpoint.lower()))
    return specs


def load_manifest(manifest_path: Path, default_role: str = "Shooter", default_stage: str = "stage1") -> list[CheckpointSpec]:
    if not manifest_path.is_file():
        raise FileNotFoundError(f"Manifest CSV not found: {manifest_path}")
    base_dir = manifest_path.resolve().parent
    specs: list[CheckpointSpec] = []
    with manifest_path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        for row in reader:
            raw_onnx = (row.get("onnx_path") or row.get("onnx_file") or "").strip()
            if not raw_onnx:
                continue
            onnx_path = Path(raw_onnx)
            if not onnx_path.is_absolute():
                onnx_path = (base_dir / onnx_path).resolve()
            checkpoint = (row.get("checkpoint") or onnx_path.stem).strip()
            if checkpoint.upper().startswith("BOTS"):
                raise ValueError(f"Model checkpoint label cannot start with 'BOTS': {checkpoint}")
            role = (row.get("role") or default_role).strip()
            if role not in ("Shooter", "Goalie"):
                raise ValueError(f"Invalid role '{role}' for checkpoint '{checkpoint}'. Expected Shooter or Goalie.")
            stage = (row.get("stage") or default_stage).strip()
            step = int(row["step"]) if (row.get("step") or "").strip() else parse_step_from_filename(onnx_path.name)
            cum_raw = (row.get("cumulative_steps") or "").strip()
            cumulative_steps = int(cum_raw) if cum_raw else step
            specs.append(
                CheckpointSpec(
                    checkpoint=checkpoint,
                    onnx_path=onnx_path,
                    role=role,
                    stage=stage,
                    step=step,
                    cumulative_steps=cumulative_steps,
                )
            )
    if not specs:
        raise ValueError(f"Manifest CSV contains no valid checkpoint rows: {manifest_path}")
    return specs


def find_unity_executable(explicit_path: Path | None = None) -> Path:
    if explicit_path is not None:
        if not explicit_path.is_file():
            raise FileNotFoundError(f"Unity executable not found: {explicit_path}")
        return explicit_path

    candidates: list[Path] = []
    local_app = os.environ.get("LOCALAPPDATA")
    if local_app:
        candidates.extend(
            [
                Path(local_app) / "UnityEditors" / "6000.0.85f2" / "Editor" / "Unity.com",
                Path(local_app) / "UnityEditors" / "6000.0.85f2" / "Editor" / "Unity.exe",
            ]
        )
    candidates.extend(
        [
            Path(r"C:\Program Files\Unity\Hub\Editor\6000.0.85f2\Editor\Unity.com"),
            Path(r"C:\Program Files\Unity\Hub\Editor\6000.0.85f2\Editor\Unity.exe"),
        ]
    )
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    raise FileNotFoundError(
        "Could not auto-detect Unity 6000.0.85f2. Pass --unity <path-to-Unity.com-or-Unity.exe>."
    )


def get_git_revision(project_dir: Path) -> str:
    try:
        res = subprocess.run(
            ["git", "-C", str(project_dir), "rev-parse", "--short", "HEAD"],
            capture_output=True,
            text=True,
            check=False,
        )
        if res.returncode == 0 and res.stdout.strip():
            return res.stdout.strip()
    except OSError:
        pass
    return "unknown"


def is_valid_completed_run(run_dir: Path, expected_episodes: int | None = None) -> bool:
    if not (run_dir / "status.txt").is_file() or not (run_dir / "evaluation.csv").is_file():
        return False
    try:
        ValidateEvaluationRun.validate(run_dir)
        if expected_episodes is not None:
            with (run_dir / "evaluation.csv").open(encoding="utf-8-sig", newline="") as stream:
                rows = list(csv.DictReader(stream))
            if len(rows) != 1 or int(rows[0]["episodes"]) != expected_episodes:
                return False
        return True
    except Exception:
        return False


def run_single_checkpoint(
    spec: CheckpointSpec,
    unity_exe: Path,
    project_dir: Path,
    run_dir: Path,
    episodes: int,
    time_scale: float,
    source_revision: str,
) -> tuple[bool, str]:
    if not spec.onnx_path.is_file():
        return False, f"ONNX file missing: {spec.onnx_path}"

    project_assets = (project_dir / "Assets").resolve()
    staged_dir: Path | None = None
    try:
        try:
            rel_asset = spec.onnx_path.resolve().relative_to(project_assets)
            asset_path = "Assets/" + rel_asset.as_posix()
        except ValueError:
            staged_dir = project_assets / "_A6BatchStaging"
            staged_dir.mkdir(parents=True, exist_ok=True)
            staged_file = staged_dir / spec.onnx_path.name
            shutil.copy2(spec.onnx_path, staged_file)
            asset_path = f"Assets/_A6BatchStaging/{spec.onnx_path.name}"

        if run_dir.exists():
            shutil.rmtree(run_dir)
        run_dir.parent.mkdir(parents=True, exist_ok=True)
        log_file = run_dir.parent / f"{run_dir.name}.unity.log"

        eval_mode = "ShooterModel" if spec.role == "Shooter" else "GoalieModel"
        cmd = [
            str(unity_exe),
            "-batchmode",
            "-projectPath",
            str(project_dir),
            "-executeMethod",
            "PenaltyKickRL.EditorTools.EvaluationRunnerTools.RunBatch",
            "-mode",
            eval_mode,
            "-modelPath",
            asset_path,
            "-checkpoint",
            spec.checkpoint,
            "-episodes",
            str(episodes),
            "-timeScale",
            str(time_scale),
            "-outputDir",
            str(run_dir),
            "-sourceRevision",
            source_revision,
            "-logFile",
            str(log_file),
        ]
        result = subprocess.run(cmd, check=False)
        if result.returncode != 0:
            return False, f"Unity exited with code {result.returncode} (see {log_file.name})"

        ValidateEvaluationRun.validate(run_dir)
        return True, "COMPLETE"
    except Exception as exc:
        return False, str(exc)
    finally:
        if staged_dir is not None and staged_dir.exists():
            shutil.rmtree(staged_dir, ignore_errors=True)
            meta = staged_dir.with_suffix(".meta")
            if meta.exists():
                meta.unlink(missing_ok=True)


def aggregate_batch_results(
    out_dir: Path,
    entries: Iterable[tuple[CheckpointSpec, Path, str]],
) -> tuple[int, int]:
    """Aggregate completed per-checkpoint runs into evaluation.csv, episodes.csv, and batch-manifest.csv."""
    out_dir.mkdir(parents=True, exist_ok=True)
    eval_rows: list[dict[str, str]] = []
    manifest_rows: list[dict[str, str]] = []
    completed = 0
    failed = 0

    episodes_out = out_dir / "episodes.csv"
    with episodes_out.open("w", encoding="utf-8-sig", newline="") as ep_stream:
        ep_writer = csv.DictWriter(ep_stream, fieldnames=EPISODE_HEADER)
        ep_writer.writeheader()

        for spec, run_dir, status_msg in entries:
            eval_csv = run_dir / "evaluation.csv"
            ep_csv = run_dir / "episodes.csv"
            if status_msg == "COMPLETE" and eval_csv.is_file() and ep_csv.is_file():
                with eval_csv.open(encoding="utf-8-sig", newline="") as f:
                    summary = next(csv.DictReader(f))
                eval_rows.append({k: summary[k] for k in EVALUATION_HEADER})
                with ep_csv.open(encoding="utf-8-sig", newline="") as f:
                    for row in csv.DictReader(f):
                        ep_writer.writerow({k: row.get(k, "") for k in EPISODE_HEADER})
                manifest_rows.append(
                    {
                        "checkpoint": spec.checkpoint,
                        "stage": spec.stage,
                        "step": str(spec.step),
                        "cumulative_steps": str(spec.cumulative_steps),
                        "role": summary["role"],
                        "opponent": summary["opponent"],
                        "onnx_file": spec.onnx_path.name,
                        "episodes": summary["episodes"],
                        "goals": summary["goals"],
                        "saves": summary["saves"],
                        "misses": summary["misses"],
                        "rate": summary["rate"],
                        "status": "COMPLETE",
                        "run_dir": str(run_dir.relative_to(out_dir)) if run_dir.is_relative_to(out_dir) else str(run_dir),
                    }
                )
                completed += 1
            else:
                manifest_rows.append(
                    {
                        "checkpoint": spec.checkpoint,
                        "stage": spec.stage,
                        "step": str(spec.step),
                        "cumulative_steps": str(spec.cumulative_steps),
                        "role": spec.role,
                        "opponent": "eval_goalie_predictive" if spec.role == "Shooter" else "eval_shooter_gap",
                        "onnx_file": spec.onnx_path.name,
                        "episodes": "0",
                        "goals": "0",
                        "saves": "0",
                        "misses": "0",
                        "rate": "",
                        "status": f"FAILED: {status_msg}",
                        "run_dir": str(run_dir.relative_to(out_dir)) if run_dir.is_relative_to(out_dir) else str(run_dir),
                    }
                )
                failed += 1

    with (out_dir / "evaluation.csv").open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=EVALUATION_HEADER)
        writer.writeheader()
        writer.writerows(eval_rows)

    with (out_dir / "batch-manifest.csv").open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=MANIFEST_HEADER)
        writer.writeheader()
        writer.writerows(manifest_rows)

    return completed, failed


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Run A6 fixed-condition evaluation sequentially over multiple ONNX checkpoints."
    )
    src = parser.add_mutually_exclusive_group(required=True)
    src.add_argument("--onnx-dir", type=Path, help="Folder containing .onnx checkpoint files.")
    src.add_argument("--manifest", type=Path, help="CSV manifest listing checkpoints (checkpoint,onnx_path,role,stage,cumulative_steps).")
    parser.add_argument("--role", choices=("Shooter", "Goalie"), default="Shooter", help="Evaluated model role (default: Shooter).")
    parser.add_argument("--stage", default="stage1", help="Stage label for batch-manifest.csv (e.g. stage1_shooter, stage2_selfplay).")
    parser.add_argument("--step-offset", type=int, default=0, help="Offset added to step for cumulative_steps (useful for Stage 2).")
    parser.add_argument("--checkpoint-prefix", default="", help="Optional prefix for checkpoint labels (e.g. S1- or S2-).")
    parser.add_argument("--episodes", type=int, default=1000, help="Episodes per checkpoint (default: 1000).")
    parser.add_argument("--time-scale", type=float, default=20.0, help="Unity Time.timeScale (default: 20).")
    parser.add_argument("--only-steps", default="", help="Optional comma-separated step numbers to filter (e.g. 0,50000,100000).")
    parser.add_argument("--project", type=Path, default=SCRIPT_DIR.parent, help="Unity project directory (default: repo root).")
    parser.add_argument("--unity", type=Path, default=None, help="Path to Unity.com or Unity.exe (auto-detected if omitted).")
    parser.add_argument("--out", type=Path, default=None, help="Output root directory for batch results.")
    parser.add_argument("--source-revision", default=None, help="Git revision label stored in settings.json.")
    parser.add_argument("--resume", action="store_true", help="Skip checkpoints that already have a validated COMPLETE run in --out.")
    parser.add_argument("--stop-on-error", action="store_true", help="Abort immediately if any checkpoint fails.")
    parser.add_argument("--dry-run", action="store_true", help="Print ordered checkpoint plan without invoking Unity.")
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    if args.onnx_dir is not None:
        specs = discover_onnx_dir(
            args.onnx_dir,
            role=args.role,
            stage=args.stage,
            step_offset=args.step_offset,
            checkpoint_prefix=args.checkpoint_prefix,
        )
    else:
        specs = load_manifest(args.manifest, default_role=args.role, default_stage=args.stage)

    if args.only_steps.strip():
        wanted = {int(token.strip()) for token in args.only_steps.split(",") if token.strip()}
        specs = [s for s in specs if s.step in wanted or s.cumulative_steps in wanted]
        if not specs:
            raise ValueError(f"No checkpoints matched --only-steps={args.only_steps}")

    out_dir = (
        args.out.resolve()
        if args.out is not None
        else (args.project.resolve() / "LocalVerification" / "A6Batch" / dt.datetime.now(dt.timezone.utc).strftime("%Y%m%d-%H%M%S"))
    )

    print(f"A6 Batch Plan: {len(specs)} checkpoint(s), {args.episodes} episodes each, out={out_dir}")
    for i, spec in enumerate(specs, start=1):
        print(f"  [{i:02d}/{len(specs):02d}] {spec.checkpoint} | role={spec.role} | stage={spec.stage} | step={spec.step} (cum={spec.cumulative_steps}) | {spec.onnx_path.name}")

    if args.dry_run:
        return 0

    unity_exe = find_unity_executable(args.unity)
    project_dir = args.project.resolve()
    source_rev = args.source_revision or get_git_revision(project_dir)
    runs_root = out_dir / "runs"
    runs_root.mkdir(parents=True, exist_ok=True)

    results: list[tuple[CheckpointSpec, Path, str]] = []
    for i, spec in enumerate(specs, start=1):
        run_dir = runs_root / f"{i:03d}_{sanitize_dir_name(spec.checkpoint)}"
        if args.resume and is_valid_completed_run(run_dir, expected_episodes=args.episodes):
            print(f"[{i:02d}/{len(specs):02d}] SKIP (already COMPLETE): {spec.checkpoint}")
            results.append((spec, run_dir, "COMPLETE"))
            continue

        print(f"[{i:02d}/{len(specs):02d}] RUN: {spec.checkpoint} ({args.episodes} episodes)...")
        ok, msg = run_single_checkpoint(
            spec=spec,
            unity_exe=unity_exe,
            project_dir=project_dir,
            run_dir=run_dir,
            episodes=args.episodes,
            time_scale=args.time_scale,
            source_revision=source_rev,
        )
        results.append((spec, run_dir, "COMPLETE" if ok else msg))
        print(f"[{i:02d}/{len(specs):02d}] {'PASS' if ok else 'FAIL'}: {spec.checkpoint} -> {msg}")
        if not ok and args.stop_on_error:
            break

    completed, failed = aggregate_batch_results(out_dir, results)
    print(f"BATCH SUMMARY: completed={completed}, failed={failed}, evaluation.csv={out_dir / 'evaluation.csv'}")
    return 0 if failed == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
