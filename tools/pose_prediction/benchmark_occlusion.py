"""Check occlusion forecasts under repeated noise draws and on CMU validation clips."""

import argparse
import csv
import json
import tempfile
from pathlib import Path

import numpy as np

if __package__:
    from . import evaluate as v1
    from . import manifold_v2 as v2
    from . import replay_stream
    from .benchmark_v2 import _hash
    from .training_data import cmu_samples
else:
    import evaluate as v1
    import manifold_v2 as v2
    import replay_stream
    from benchmark_v2 import _hash
    from training_data import cmu_samples


def compare(seeds, noise_mm, baseline, weights):
    windows = []
    parts = []
    for seed in seeds:
        rows, masks, _ = v1.named_occlusion(seed=seed, noise_mm=noise_mm, fast=True)
        windows.extend(rows)
        parts.append(masks)
    masks = {k: np.concatenate([p[k] for p in parts]) for k in parts[0]}
    history = np.stack([w[1] for w in windows])
    times = np.stack([w[2] for w in windows])
    target = np.stack([w[3] for w in windows])

    old = (v1.manifold_features(h, t) for h, t in zip(history, times, strict=True))
    mot, ctx, meta = zip(*old, strict=True)
    features = v2.batch_features(history, times)
    estimates = {
        "v1": v1.manifold_predict_batch(
            np.stack(mot), np.stack(ctx), v1._stack_metas(meta), baseline
        ),
        "v2": v2.predict(*features, weights)[:, -2:],
        "stabilized": v2.predict(*features, weights, history=history, stamps=times)[:, -2:],
    }
    # Fail on any missing predictions, so abstention can never improve the mean.
    if any(not np.isfinite(p).all() for p in estimates.values()):
        raise ValueError("Expected full joint coverage from all three predictors")
    prior = np.isfinite(history).all(-1).any(1)[:, None]
    body = masks["body_during_occlusion"]
    hidden = masks["masked_at_anchor_and_target"]
    long = masks["masked_beyond_180ms"]
    groups = {
        "body_prior": body & prior,
        "body_all": body,
        "masked_prior": hidden & prior,
        "long_prior": long & prior,
        "long_blind": long & ~prior,
        "long_all": long,
    }
    counts = {k: mask.sum(0).sum(1).tolist() for k, mask in groups.items()}
    result = {}
    for method, pred in estimates.items():
        errors = np.linalg.norm(pred - target, axis=-1)
        result[method] = {
            key: [v1.mpjpe(errors[:, h], mask[:, h]) for h in range(2)]
            for key, mask in groups.items()
        }
    return counts, result


def compare_cmu(seed, weights):
    """Compare the runtime correction to the unchanged four-head training graph."""
    splits, _ = cmu_samples(seed)
    val = splits["validation"]
    history, times = val["history"], val["stamps"]
    features = v2.batch_features(history, times)
    masked = val["mask"]
    fast = masked & (val["speed"] >= 1.35)
    weight = 1.0 + masked
    weight[:, v2.ROOT] = 0
    report = {
        "windows": len(history),
        "masked_joints": int(masked.sum()),
        "fast_masked_joints": int(fast.sum()),
    }
    for name, opts in (("v2", {}), ("stabilized", {"history": history, "stamps": times})):
        pred = v2.predict(*features, weights, **opts)
        error = np.linalg.norm(pred - val["target"], axis=-1) * 1000
        if not np.isfinite(error).all():
            raise ValueError("Expected full coverage on CMU validation")
        per_step = (error * weight[:, None]).sum((0, 2)) / weight.sum()
        by_joint = error.transpose(0, 2, 1)
        report[name] = {
            "weighted_mean_mm": round(float(per_step.mean()), 4),
            "weighted_per_step_mm": per_step.round(4).tolist(),
            "masked_mean_mm": round(float(by_joint[masked].mean()), 3) if masked.any() else None,
            "fast_masked_mean_mm": round(float(by_joint[fast].mean()), 3) if fast.any() else None,
        }
    return report


def compare_stream(seeds, noise_mm, baseline, model):
    """Score actual packet-time output, including filter timeouts after long losses."""
    targets, hidden, ages = [], [], []
    with tempfile.TemporaryDirectory() as tmp:
        source = Path(tmp) / "packets.csv"
        with source.open("w", newline="") as stream:
            writer = csv.writer(stream)
            for person, seed in enumerate(seeds):
                history, truth, t, info = v1.occlusion_frames(seed, noise_mm, fast=True)
                replay_stream.write_packets(writer, person, t, history)
                mask, last, _ = v1.occlusion_masks(history)
                targets.append(truth - truth[:, v2.ROOT : v2.ROOT + 1])
                hidden.append(mask)
                ages.append(np.arange(len(t))[:, None] - last)
        target = np.concatenate(targets)
        predictions = {
            name: replay_stream.score_stream(
                source, Path(tmp) / f"{name}.csv", path, len(target), raw_v2=name == "v2"
            )[:, 0]
            for name, path in (("v1", baseline), ("v2", model), ("stabilized", model))
        }
    age = np.concatenate(ages)
    masked = np.concatenate(hidden)
    long = masked & (age / info["fps"] > 0.18)
    prior = age < v1.FRAMES
    masks = {
        "masked": masked,
        "long": long,
        "long_prior": long & prior,
        "long_blind": long & ~prior,
    }
    return {
        "protocol": "Continuous C# estimator at packet time, full synthetic sequence per seed. "
        "Report coverage before scoring the common subset. Long means already missing >180 ms.",
        "seeds": seeds,
        "noise_mm": noise_mm,
        "packets": len(target),
        "results": {
            key: replay_stream.metrics(target, predictions, mask) for key, mask in masks.items()
        },
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model", type=Path, default=v2.OUTPUT / "pose-mlp.bin")
    parser.add_argument("--baseline", type=Path, default=v2.OUTPUT / "pose-mlp-v1.bin")
    parser.add_argument("--output", type=Path, default=v2.OUTPUT / "occlusion-sweep.json")
    parser.add_argument("--include-runtime", action="store_true", help="Also replay in .NET 8.")
    args = parser.parse_args()
    seeds = [103, 211, 307, 401]
    baseline, weights = v2.load_weights(args.baseline), v2.load_weights(args.model)
    if len(baseline) != 4 or len(weights) != 5:
        parser.error("Expected V1 baseline and V2 checkpoint")
    report = {
        "protocol": "Same synthetic occlusion clip, independent Gaussian noise draws. "
        "Pairs are MPJPE (mm) at 2/30 and 3/30 s. Prior means at least one observation "
        "in the previous 8 frames. Long means time since last observation > 180 ms at target.",
        "seeds": seeds,
        "weights_sha256": {"v1": _hash(args.baseline), "v2": _hash(args.model)},
    }
    levels = {}
    for sigma in [1, 5, 10, 18]:
        counts, result = compare(seeds, sigma, baseline, weights)
        if report.setdefault("targets_per_noise_level", counts) != counts:
            raise ValueError("Noise changed target coverage")
        levels[sigma] = result
        print(f"{sigma} mm", result["stabilized"]["long_all"], flush=True)
    report["by_noise_mm"] = levels
    report["cmu_validation"] = {
        "protocol": "Same validation subjects, repeated augmentation seeds. Four horizons "
        "from 0 to 100 ms. Weighted mean excludes pelvis and counts hidden joints twice. "
        "Masked subsets are unweighted, with fast defined by clean speed >= 1.35 m/s.",
        "by_seed": {seed: compare_cmu(seed, weights) for seed in (313, 731, 997)},
    }
    if args.include_runtime:
        report["runtime"] = compare_stream([42, *seeds], 5, args.baseline, args.model)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
