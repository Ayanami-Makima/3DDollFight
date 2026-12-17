"""Replay tracked Astra bodies through the production C# estimator without resetting per window.

The observations used for scoring are recorded SDK joints, not motion-capture truth.
Each camera/body pair is independent. The artificial drops follow a fixed schedule
regardless of visibility. The scorer sees only the masked packets, never the targets.
"""

import argparse
import csv
import hashlib
import json
import subprocess
import tempfile
from pathlib import Path

import numpy as np

if __package__:
    from .evaluate import FRAMES, JOINTS, LIMBS, ROOT, ROOT_JOINT, dual_capture_series
else:
    from evaluate import FRAMES, JOINTS, LIMBS, ROOT, ROOT_JOINT, dual_capture_series

MODELS = ROOT / "data/models"
OUTPUT = ROOT / "outputs/pose-prediction"
CAPTURE = ROOT / "data/local/body-frames.jsonl.gz"


def scheduled_masks(n, phase=0):
    """Rotate limbs every four packets, alternating one- and two-packet drops per limb."""
    mask = np.zeros((n, JOINTS), dtype=bool)
    for event, first in enumerate(range(2 * FRAMES + phase, n, 4)):
        length = 1 + (event // len(LIMBS)) % 2
        mask[first : first + length, LIMBS[event % len(LIMBS)]] = True
    return mask


def fast_mask(history, stamps):
    """Use the last two valid, unmasked pelvis-relative observations within eight packets."""
    relative = history - history[:, ROOT_JOINT, None]
    valid = np.isfinite(relative).all(-1)
    rows = np.arange(len(stamps))[:, None]
    cols = np.arange(JOINTS)
    last = np.maximum.accumulate(np.where(valid, rows, -1), axis=0)
    prior = np.vstack((np.full((1, JOINTS), -1), last[:-1]))
    # Do not let -1 sentinels index the final packet before there are two observations.
    b = last.clip(min=0)
    before = prior[b, cols]
    a = before.clip(min=0)
    dt = stamps[b] - stamps[a]
    delta = relative[b, cols] - relative[a, cols]
    usable = (before >= 0) & (rows - before < FRAMES) & (dt > 0)
    return usable & (np.linalg.norm(delta, axis=-1) >= 1.35 * dt)


def interpolate(points, stamps, age):
    """Interpolate only across short observed intervals within this recording."""
    t = stamps + age
    hi = np.searchsorted(stamps, t).clip(max=len(stamps) - 1)
    lo = np.maximum(hi - 1, 0)
    span = stamps[hi] - stamps[lo]
    alpha = ((t - stamps[lo]) / np.maximum(span, 1e-9))[:, None, None]
    out = (1 - alpha) * points[lo] + alpha * points[hi]
    exact = np.isclose(t, stamps[hi], atol=1e-8, rtol=0)
    out[exact] = points[hi[exact]]
    # t+16 ms is a display sample for this packet only if no newer one has arrived.
    out[(t > stamps[-1]) | (span > 0.105) | (np.diff(stamps, append=np.inf) < 0.016)] = np.nan
    return out


def write_packets(writer, person, stamps, history):
    """Serialize only the observations, with missing joints explicitly marked."""
    for t, frame in zip(stamps, history, strict=True):
        row = [person, t]
        for xyz in frame:
            row.extend((2, *(xyz * 1000)) if np.isfinite(xyz).all() else (0, 0, 0, 0))
        writer.writerow(row)


def sequences(capture, writer, phase=0, recordings=None):
    if recordings is None:
        recordings = list(dual_capture_series(capture))
    for person, (camera, series) in enumerate(recordings, start=phase * len(recordings)):
        if len(series) < 2 * FRAMES + 1:
            continue
        stamps = np.array(sorted(series))
        points = np.array([series[t] for t in stamps])
        hidden = scheduled_masks(len(stamps), phase)
        history = points.copy()
        history[hidden] = np.nan
        measured = np.isfinite(points).all(-1)
        masked = hidden & measured
        returned = np.zeros_like(hidden)
        returned[1:] = masked[:-1] & ~hidden[1:] & measured[1:]
        write_packets(writer, person, stamps, history)
        warm = np.arange(len(points)) >= 2 * FRAMES
        yield {
            "mask_phase": np.full(len(points), phase),
            "camera": np.full(len(points), camera),
            "packet": points,
            "display_16ms": interpolate(points, stamps, 0.016),
            "display_vs_48ms": interpolate(points, stamps, 0.048),
            "body": np.broadcast_to(warm[:, None], hidden.shape),
            "masked_limb": masked,
            "fast_masked_joint": masked & fast_mask(history, stamps),
            "reacquired": returned,
        }


def score_stream(source, dest, model, n, *, raw_v2=False):
    cmd = [
        "powershell",
        "-NoProfile",
        "-ExecutionPolicy",
        "Bypass",
        "-File",
        str(Path(__file__).with_name("ScoreKalman.ps1")),
        "-InputCsv",
        str(source),
        "-OutputCsv",
        str(dest),
        "-Stream",
    ]
    if model is not None:
        cmd.extend(["-Model", str(model.resolve())])
    if raw_v2:
        cmd.append("-RawV2")
    subprocess.run(cmd, check=True)
    raw = np.loadtxt(dest, delimiter=",").reshape(n, 2, 2 + JOINTS * 3)
    if not np.all(raw[:, :, 0] == np.arange(n)[:, None]) or not np.all(raw[:, :, 1] == [0, 16]):
        raise ValueError("Incorrect continuous replay sample order")
    poses = raw[:, :, 2:].reshape(n, 2, JOINTS, 3) / 1000
    return poses - poses[:, :, ROOT_JOINT, None]


def metrics(target, predictions, mask):
    eligible = mask & np.isfinite(target).all(-1)
    eligible[:, ROOT_JOINT] = False
    available = {name: np.isfinite(vals).all(-1) & eligible for name, vals in predictions.items()}
    common = np.logical_and.reduce(list(available.values()))
    result = {"eligible": int(eligible.sum()), "scored": int(common.sum())}
    for name, pred in predictions.items():
        errors = np.linalg.norm(pred[common] - target[common], axis=-1) * 1000
        # Keep exactly ceil(5% of n), including when quantiles are tied.
        tail_count = (errors.size + 19) // 20
        tail = np.partition(errors, -tail_count)[-tail_count:] if tail_count else errors
        result[name] = {
            "available": int(available[name].sum()),
            "mean_mm": round(float(errors.mean()), 3) if errors.size else None,
            "p95_mm": round(float(np.percentile(errors, 95)), 3) if errors.size else None,
            "p99_mm": round(float(np.percentile(errors, 99)), 3) if errors.size else None,
            "worst_5pct_mean_mm": round(float(tail.mean()), 3) if tail.size else None,
        }
    return result


def report(data, predictions, selected):
    result = {}
    for mode, i in (("packet", 0), ("display_16ms", 1), ("display_vs_48ms", 1)):
        target = data[mode] - data[mode][:, ROOT_JOINT, None]
        poses = {name: pose[:, i] for name, pose in predictions.items()}
        result[mode] = {
            scope: metrics(target, poses, data[scope] & selected[:, None])
            for scope in ("body", "masked_limb", "fast_masked_joint", "reacquired")
        }
        if mode == "packet":
            # Displacement error, not position error. Person boundaries cannot be
            # reacquisitions because each sequence starts with unmasked packets.
            result["reacquisition_delta"] = metrics(
                np.diff(target, axis=0),
                {name: np.diff(p, axis=0) for name, p in poses.items()},
                data["reacquired"][1:] & selected[1:, None],
            )
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dual-capture", type=Path, default=CAPTURE)
    parser.add_argument("--baseline", type=Path, default=MODELS / "pose-mlp-v1.bin")
    parser.add_argument("--model", type=Path, default=MODELS / "pose-mlp.bin")
    parser.add_argument("--output", type=Path)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument(
        "--phase",
        type=int,
        choices=range(4),
        default=0,
        help="Offset the first masked packet by 0 to 3 frames for a sensitivity check.",
    )
    modes.add_argument(
        "--all-phases",
        action="store_true",
        help="Repeat the same recording with all four possible mask offsets.",
    )
    args = parser.parse_args()
    if not args.dual_capture.is_file():
        parser.error("Supply --dual-capture with a body-frames.jsonl.gz file or its ZIP archive.")
    if args.output is None:
        suffix = "-phases" if args.all_phases else f"-phase-{args.phase}" if args.phase else ""
        args.output = OUTPUT / f"stream{suffix}.json"
    phases = range(4) if args.all_phases else [args.phase]
    recordings = list(dual_capture_series(args.dual_capture))
    models = {
        "biomechanics": None,
        "baseline": args.baseline,
        "raw_v2": args.model,
        "model": args.model,
    }
    with tempfile.TemporaryDirectory() as tmp:
        source = Path(tmp) / "packets.csv"
        with source.open("w", newline="") as f:
            writer = csv.writer(f)
            series = [
                s
                for phase in phases
                for s in sequences(args.dual_capture, writer, phase, recordings)
            ]
        if not series:
            raise ValueError("No sufficiently long tracked body stream")
        data = {key: np.concatenate([s[key] for s in series]) for key in series[0]}
        cameras = data["camera"]
        predictions = {
            name: score_stream(
                source, Path(tmp) / f"{name}.csv", model, len(cameras), raw_v2=name == "raw_v2"
            )
            for name, model in models.items()
        }
    result = {
        "mask_phase": "all" if args.all_phases else args.phase,
        "streams": len(series),
        "packets": len(cameras),
        "sha256": {
            key: hashlib.sha256(path.read_bytes()).hexdigest()
            for key, path in {"capture": args.dual_capture, **models}.items()
            if path is not None
        },
        "all": report(data, predictions, np.ones(len(cameras), dtype=bool)),
        "by_camera": {c: report(data, predictions, cameras == c) for c in sorted(set(cameras))},
    }
    if args.all_phases:
        result["by_phase"] = {p: report(data, predictions, data["mask_phase"] == p) for p in phases}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result["all"], indent=2))
    print(args.output)


if __name__ == "__main__":
    main()
