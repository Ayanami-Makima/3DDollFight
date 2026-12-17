"""Paired short/long-history ablation on the same dual-camera occlusions.

Reuses the original eight-frame masks, labels and speed groups. Only the input
history changes between the two V2 runs. No predictor sees unmasked targets.
"""

import argparse
import json
from collections import Counter
from pathlib import Path

import numpy as np

if __package__:
    from . import benchmark_v2 as bench
    from . import evaluate as e
    from . import manifold_v2 as v2
else:
    import benchmark_v2 as bench
    import evaluate as e
    import manifold_v2 as v2


def long_windows(capture):
    """Prepend eight real frames without changing anchor parity or the artificial mask."""
    for cam, series in e.dual_capture_series(capture):
        ts = np.array(sorted(series))
        p = np.array([series[t] for t in ts])
        for _, history, stamps, tail, limb in e._windows_from_series(cam, series):
            split = np.searchsorted(ts, stamps[0])
            start = split - (v2.LONG - e.FRAMES)
            if start < 0 or np.diff(ts[start : split + 1]).max() > 0.105:
                continue
            # Read the unmasked packet only for scoring, never for feature construction.
            anchor = split + e.FRAMES - 1
            time = stamps[-1] + 1 / 30
            hi = np.searchsorted(ts, time)
            mix = (time - ts[hi - 1]) / (ts[hi] - ts[hi - 1])
            early = np.stack([p[anchor], (1 - mix) * p[hi - 1] + mix * p[hi]])
            early -= early[:, v2.ROOT : v2.ROOT + 1].copy()
            yield (
                cam,
                np.concatenate([p[start:split], history]),
                ts[start : anchor + 1],
                np.concatenate([early, tail]),
                limb,
            )


def v1_predictions(motion, context, meta, history, stamps, weights):
    """Restore V1's absolute float32 age feature and gate on the shared short features."""
    visible = np.isfinite(history).all(-1)
    last = e.FRAMES - 1 - np.argmax(visible[:, ::-1], axis=1)
    seen_at = np.take_along_axis(stamps, last, axis=1)
    miss = stamps[:, -1:] - seen_at
    age = stamps[:, -1:].astype("f") - seen_at.astype("f")
    age = np.where(meta["ever_seen"], age.clip(0, 0.5), np.float32(0.5))
    ctx = context[..., : e.CTX_DIM].copy()
    ctx[..., 3] = age[:, :, None] * 4
    gate = np.clip(1 - (age - np.float32(0.10)) / np.float32(0.22), 0, 1)
    gate[:, v2.ROOT] = 0
    tail = e.manifold_predict_batch(
        motion[..., : e.MOT_DIM], ctx, {**meta, "obs_gate": gate}, weights
    )
    # The V1 estimator interpolates from the carried pose and compensates for
    # missing time. This emulates its relative forecast, not the full SDK filter.
    anchor = meta["tree_anchor_cam"][:, None]
    fraction = (miss[:, None] + np.arange(2)[None, :, None] / 30) / (miss[:, None] + 2 / 30)
    early = anchor + fraction[..., None].astype("f") * (tail[:, :1] - anchor)
    return np.concatenate([early, tail], axis=1)


def predict_batch(history, stamps, weights):
    motion, context, meta = v2.batch_features(history, stamps)
    long = v2.predict(motion, context, meta, weights["v2"])
    stable_long = v2.predict(motion, context, meta, weights["v2"], history=history, stamps=stamps)
    # Match eight-sample startup exactly, including the long-window availability flag.
    motion[..., 18:] = 0
    context[..., 22:] = 0
    return {
        "v1": v1_predictions(motion, context, meta, history[:, -8:], stamps[:, -8:], weights["v1"]),
        "p1": v2.predict(motion, context, meta, weights["p1"]),
        "v2_8": v2.predict(motion, context, meta, weights["v2"]),
        "v2_16": long,
        "stable_8": v2.predict(
            motion, context, meta, weights["v2"], history=history[:, -8:], stamps=stamps[:, -8:]
        ),
        "stable_16": stable_long,
    }


def score(windows, estimates, history, stamps):
    speed = bench._speed(history, stamps)
    masks = bench._recorded_masks(windows, speed)
    target = np.stack([w[3] for w in windows])
    prior = np.isfinite(history).all(-1).any(1)
    prior[:, v2.ROOT] = False
    eligible = np.isfinite(target).all(-1) & prior[:, None]
    common = np.logical_and.reduce([np.isfinite(v).all(-1) for v in estimates.values()])
    errors = {k: np.linalg.norm(v - target, axis=-1) for k, v in estimates.items()}
    results = {}
    for label in ("body", "masked_limb", "fast_masked_joint"):
        results[label] = {}
        for i in e.HORIZONS if label == "body" else v2.STEPS:
            mask = eligible[:, i] & masks[label][:, 0]
            use = mask & common[:, i]
            results[label][int(i)] = {
                "eligible": int(mask.sum()),
                "scored": int(use.sum()),
                "mpjpe_mm": {k: e.mpjpe(d[:, i], use) for k, d in errors.items()},
                "p95_mm": {k: bench._p95(d[:, i][use]) for k, d in errors.items()},
            }
    return results


def benchmark(paths, capture):
    weights = {k: v2.load_weights(path) for k, path in paths.items()}
    if len(weights["v1"]) != 4 or any(len(weights[k]) != 5 for k in ("p1", "v2")):
        raise ValueError("Expected V1, P1 and V2 checkpoints")
    windows = list(long_windows(capture))
    if not windows:
        raise ValueError("No paired 16-frame windows found")
    history = np.stack([w[1] for w in windows])
    stamps = np.stack([w[2] for w in windows])
    batches = []
    for start in range(0, len(windows), 384):
        print(f"Scoring {start + 1}..{min(start + 384, len(windows))}/{len(windows)}", flush=True)
        ix = slice(start, start + 384)
        batches.append(predict_batch(history[ix], stamps[ix], weights))
    estimates = {k: np.concatenate([b[k] for b in batches]) for k in batches[0]}
    return {
        "protocol": {
            "history_frames": {
                "v1": 8,
                "p1": 8,
                "v2_8": 8,
                "v2_16": 16,
                "stable_8": 8,
                "stable_16": 16,
            },
            "stable": "V2 weights with causal stabilization on the paired masked observations",
            "horizon_steps_30hz": list(v2.STEPS),
            "fast_mps_min": 1.35,
            "max_gap_ms": 105,
            "reference": (
                "Pelvis-relative SDK packet at 0 and interpolated SDK positions thereafter"
            ),
            "scoring": (
                "Same masks and targets, common finite predictions, prior in latest 8 frames"
            ),
            "v1_short": "Missing-time compensated interpolation from anchor to 2/30 s forecast",
        },
        "weights_sha256": {k: bench._hash(v) for k, v in paths.items()},
        "test_sha256": {capture.name: bench._hash(capture)},
        "windows": dict(Counter(w[0] for w in windows)),
        "results": score(windows, estimates, history[:, -8:], stamps[:, -8:]),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", type=Path, default=v2.MODELS / "pose-mlp-v1.bin")
    parser.add_argument("--p1", type=Path, default=v2.MODELS / "pose-mlp-p1.bin")
    parser.add_argument("--model", type=Path, default=v2.MODELS / "pose-mlp.bin")
    parser.add_argument("--dual-capture", type=Path, default=bench.DEFAULT_CAPTURE)
    parser.add_argument("--output", type=Path, default=v2.OUTPUT / "long-window.json")
    args = parser.parse_args()
    if not args.dual_capture.is_file():
        parser.error("Supply --dual-capture with a body-frames.jsonl.gz file or its ZIP archive.")
    paths = {"v1": args.baseline, "p1": args.p1, "v2": args.model}
    report = benchmark(paths, args.dual_capture)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf8")
    print(args.output)


if __name__ == "__main__":
    main()
