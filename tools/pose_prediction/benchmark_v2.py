"""Compare fixed eight-frame inference on paired recordings and synthetic occlusion.

Run with --cache-dir .scratch/manifold-v2 to reuse feature tensors when testing
new weights. The cache is keyed by the feature code, observation arrays and times.
"""

import argparse
import ast
import hashlib
import inspect
import json
from collections import Counter
from pathlib import Path

import numpy as np

if __package__:
    from . import evaluate as e
    from .manifold_v2 import OUTPUT, batch_features, load_weights, predict
else:
    import evaluate as e
    from manifold_v2 import OUTPUT, batch_features, load_weights, predict


DEFAULT_CAPTURE = e.ROOT / "20261210-162426-双摄骨骼.zip"
SLOW = 0.35
FAST = 1.35


def _cache_key(history, stamps):
    digest = hashlib.sha256(np.__version__.encode())
    digest.update(ast.dump(ast.parse(inspect.getsource(_features))).encode())
    for name in ("evaluate.py", "manifold_v2.py"):
        source = Path(__file__).with_name(name).read_text(encoding="utf-8-sig")
        digest.update(ast.dump(ast.parse(source)).encode())
    for array in (history, stamps):
        digest.update(str((array.shape, array.dtype)).encode())
        digest.update(np.ascontiguousarray(array))
    return digest.hexdigest()


def _features(history, stamps, cache_dir):
    cache = None
    if cache_dir is not None:
        cache_dir.mkdir(parents=True, exist_ok=True)
        cache = cache_dir / f"benchmark-{_cache_key(history, stamps)}.npz"
    if cache is not None and cache.is_file():
        with np.load(cache, allow_pickle=False) as data:
            return dict(data)

    print(f"Building V1 and V2 features for {len(history)} windows", flush=True)
    # Use original timestamps for the historical baseline. V2 works in time
    # relative to the last packet, avoiding cancellation in float32.
    pairs = (e.manifold_features(p, t) for p, t in zip(history, stamps, strict=True))
    old_m, old_c, old_meta = zip(*pairs, strict=True)
    new_m, new_c, new_meta = batch_features(history, stamps - stamps[:, -1:])
    data = {
        "old_m": np.stack(old_m),
        "old_c": np.stack(old_c),
        "new_m": new_m,
        "new_c": new_c,
        **{"old_" + k: v for k, v in e._stack_metas(old_meta).items()},
        **{"new_" + k: v for k, v in new_meta.items()},
    }
    if cache is not None:
        np.savez(cache, **data)
    return data


def _windows(path):
    recorded = list(e.astra_windows())
    if not recorded:
        raise ValueError("No paired Astra CSV windows found")
    synthetic, masks, config = e.named_occlusion()
    dual = []
    if path is not None:
        dual = list(e.dual_capture_windows(path))
        if not dual:
            raise ValueError(f"No dual-camera windows found in {path}")
    return recorded, synthetic, masks, config, dual


def _speed(history, stamps):
    """Match the V1 benchmark's last two valid pelvis-relative observations."""
    relative = history - history[:, :, e.ROOT_JOINT : e.ROOT_JOINT + 1]
    rows = np.arange(len(history))[:, None]
    joints = np.arange(e.JOINTS)
    times = np.arange(e.FRAMES)[None, :, None]
    valid = np.isfinite(relative).all(-1)
    recent = np.sort(np.where(valid, times, -1), axis=1)
    a, b = recent[:, -2], recent[:, -1]
    delta = relative[rows, b, joints] - relative[rows, a, joints]
    dt = stamps[rows, b] - stamps[rows, a]
    return np.linalg.norm(delta, axis=-1) / np.where(a >= 0, dt, np.nan)


def _predictions(data, speed, weights, history, stamps):
    def unpack(prefix):
        tensors = {k.removeprefix(prefix): v for k, v in data.items() if k.startswith(prefix)}
        return tensors.pop("m"), tensors.pop("c"), tensors

    old_m, old_c, old = unpack("old_")
    new_m, new_c, new = unpack("new_")
    # P0 is isolated from changes in timestamps, input features and retraining.
    gain = np.clip(np.nan_to_num(speed, nan=1.35) - 0.35, 0, 1)
    p0 = {**old, "obs_gate": (old["obs_gate"] * gain).astype("f")}

    def forward(fn, m, c, meta, model, *, stabilize=False):
        # Bound temporary float64 activations on machines without a GPU.
        batches = []
        for start in range(0, len(m), 384):
            ix = slice(start, start + 384)
            inputs = {"history": history[ix], "stamps": stamps[ix]} if stabilize else {}
            out = fn(m[ix], c[ix], {k: v[ix] for k, v in meta.items()}, weights[model], **inputs)
            batches.append(out[:, -2:])
        return np.concatenate(batches)

    return {
        "tree_hold": np.repeat(old["tree_anchor_cam"][:, None], 2, axis=1),
        "v1": forward(e.manifold_predict_batch, old_m, old_c, old, "v1"),
        "p0": forward(e.manifold_predict_batch, old_m, old_c, p0, "v1"),
        "p1": forward(predict, new_m, new_c, new, "p1"),
        "v2": forward(predict, new_m, new_c, new, "v2"),
        "stabilized": forward(predict, new_m, new_c, new, "v2", stabilize=True),
    }


def _recorded_masks(windows, speed):
    hidden = np.zeros((len(windows), e.JOINTS), dtype=bool)
    for i, window in enumerate(windows):
        hidden[i, list(window[4])] = True
    visible = np.isfinite(np.stack([w[1][-1] for w in windows])).all(-1)
    return {
        "body": np.ones_like(hidden)[:, None],
        "masked_limb": hidden[:, None],
        "fast_masked_joint": (hidden & (speed >= FAST))[:, None],
        "visible": visible[:, None],
        "slow_visible": (visible & (speed < SLOW))[:, None],
    }


def _p95(values):
    return round(float(np.percentile(values, 95)) * 1000, 2) if values.size else None


def _score(windows, estimates, masks, synthetic=False):
    target = np.stack([w[3] for w in windows])
    valid = np.isfinite(target).all(-1)
    valid[:, :, e.ROOT_JOINT] = False
    prior = np.stack([np.isfinite(w[1]).all(-1).any(0) for w in windows])[:, None]
    if not synthetic:
        valid &= prior
    available = {k: np.isfinite(v).all(-1) for k, v in estimates.items()}
    # Report tree_hold only when it has a measurement. On the synthetic set
    # also report each predictor on its full coverage, including blind joints.
    available["tree_hold"] &= prior
    common = np.logical_and.reduce(list(available.values()))
    errors = {k: np.linalg.norm(v - target, axis=-1) for k, v in estimates.items()}
    results = {}
    for label, mask in masks.items():
        results[label] = {}
        for i, horizon in enumerate(e.HORIZONS):
            eligible = (valid & mask)[:, i]
            use = eligible & common[:, i]
            row = {
                "scored": int(use.sum()),
                "eligible": int(eligible.sum()),
                "mpjpe_mm": {k: e.mpjpe(v[:, i], use) for k, v in errors.items()},
                "p95_mm": {k: _p95(v[:, i][use]) for k, v in errors.items()},
            }
            if synthetic:
                row["per_method"] = {}
                for k, v in errors.items():
                    own = eligible & available[k][:, i]
                    row["per_method"][k] = {
                        "predicted": int(own.sum()),
                        "abstained": int(eligible.sum() - own.sum()),
                        "available_mpjpe_mm": e.mpjpe(v[:, i], own),
                        "available_p95_mm": _p95(v[:, i][own]),
                    }
            results[label][int(horizon)] = row
    return results


def _hash(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        while block := stream.read(1024 * 1024):
            digest.update(block)
    return digest.hexdigest()


def _by_camera(windows, estimates, speed):
    """Stratify the short recordings by input speed, independent of each forecast."""
    cameras = np.array([w[0] for w in windows])
    hidden = _recorded_masks(windows, speed)["masked_limb"][:, 0]
    # Leave joints without two prior measurements out of all three speed bins.
    bins = {
        "slow_masked_joint": speed < SLOW,
        "medium_masked_joint": (speed >= SLOW) & (speed < FAST),
        "fast_masked_joint": speed >= FAST,
    }
    report = {}
    for camera in sorted(set(cameras)):
        keep = cameras == camera
        masks = {k: (hidden & band)[keep, None] for k, band in bins.items()}
        report[camera] = {
            "windows": int(keep.sum()),
            "results": _score(
                [windows[i] for i in np.flatnonzero(keep)],
                {k: v[keep] for k, v in estimates.items()},
                masks,
            ),
        }
    return report


def benchmark(paths, capture=None, cache_dir=None):
    weights = {k: load_weights(p) for k, p in paths.items()}
    if len(weights["v1"]) != 4 or any(len(weights[k]) != 5 for k in ("p1", "v2")):
        raise ValueError("Expected a V1 baseline and two 4-horizon P1/V2 checkpoints")
    recorded, synthetic, masks, config, dual = _windows(capture)
    combined = recorded + synthetic + dual
    history = np.stack([w[1] for w in combined])
    stamps = np.stack([w[2] for w in combined])
    speed = _speed(history, stamps)
    estimates = _predictions(_features(history, stamps, cache_dir), speed, weights, history, stamps)

    def section(start, windows):
        ix = slice(start, start + len(windows))
        return {k: v[ix] for k, v in estimates.items()}

    config["results"] = _score(synthetic, section(len(recorded), synthetic), masks, synthetic=True)
    csv_files = sorted((e.ROOT / "tools/hand_tracking").glob("P[12]-joints.csv"))
    report = {
        "model": "DCT-Manifold-siMLPe V2",
        "protocol": {
            "history_frames": e.FRAMES,
            "horizon_steps_30hz": e.HORIZONS.tolist(),
            "fast_mps_min": FAST,
            "slow_mps_exclusive_max": SLOW,
            "stabilized": "V2 weights with causal stabilization on the masked observations",
            "reference": "Pelvis-relative interpolated SDK observations or synthetic ground truth",
            "scoring": "Common finite predictions, non-root joints, recording history required",
        },
        "parameters": sum(w.size for w in weights["v2"]),
        "weights_sha256": {
            k: hashlib.sha256(b"".join(w.tobytes() for w in layers)).hexdigest()
            for k, layers in weights.items()
        },
        "test_sha256": {path.name: _hash(path) for path in csv_files},
        "test_windows": dict(Counter(w[0] for w in recorded)),
        "results": _score(
            recorded, section(0, recorded), _recorded_masks(recorded, speed[: len(recorded)])
        ),
        "by_camera": _by_camera(recorded, section(0, recorded), speed[: len(recorded)]),
        "named_occlusion": config,
    }
    if dual:
        key = "dual_capture_20261210" if capture.name.startswith("20261210") else "dual_capture"
        report["test_sha256"][capture.name] = _hash(capture)
        report[key] = {
            "windows": dict(Counter(w[0] for w in dual)),
            "results": _score(
                dual,
                section(len(recorded) + len(synthetic), dual),
                _recorded_masks(dual, speed[-len(dual) :]),
            ),
        }
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", type=Path, default=OUTPUT / "pose-mlp-v1.bin")
    parser.add_argument("--p1", type=Path, default=OUTPUT / "pose-mlp-p1.bin")
    parser.add_argument("--model", type=Path, default=OUTPUT / "pose-mlp.bin")
    parser.add_argument("--output", type=Path, default=OUTPUT / "results.json")
    parser.add_argument("--cache-dir", type=Path)
    parser.add_argument(
        "--dual-capture", type=Path, default=DEFAULT_CAPTURE if DEFAULT_CAPTURE.is_file() else None
    )
    args = parser.parse_args()
    paths = {"v1": args.baseline, "p1": args.p1, "v2": args.model}
    report = benchmark(paths, args.dual_capture, args.cache_dir)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(
        json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    print(args.output)


if __name__ == "__main__":
    main()
