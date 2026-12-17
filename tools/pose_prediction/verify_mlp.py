"""Compare the exported C# DCT-Manifold-siMLPe predictor with NumPy on recorded Astra windows."""

import argparse
import csv
import subprocess
import tempfile
from itertools import groupby
from pathlib import Path

import numpy as np

if __package__:
    from . import evaluate as v1
    from . import manifold_v2 as v2
else:
    import evaluate as v1
    import manifold_v2 as v2


def long_windows(recordings):
    """Stitch consecutive real windows, taking only the most recent limb mask."""
    prior_cam = prior_times = prior_history = None
    # Each timestamp is repeated for up to four test masks. Windows advance by four
    # samples. Keeping the first half discards the previous window's artificial mask.
    for _, group in groupby(recordings, key=lambda w: (w[0], w[2][-1])):
        cam, history, times, _, _ = next(group)
        if cam == prior_cam and np.array_equal(prior_times[-4:], times[:4]):
            history = np.concatenate((prior_history[:-4], history))[-v2.LONG :]
            times = np.concatenate((prior_times[:-4], times))[-v2.LONG :]
        if len(times) == v2.LONG:
            yield history, times
        prior_cam, prior_times, prior_history = cam, times, history


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model", type=Path, default=v2.MODELS / "pose-mlp.bin")
    parser.add_argument("--no-benchmark", action="store_true", help="Skip the warm timing loop.")
    parser.add_argument("--raw-v2", action="store_true", help="Check unmodified V2 inference.")
    parser.add_argument(
        "--dual-capture", type=Path, default=v1.ROOT / "data/local/body-frames.jsonl.gz"
    )
    args = parser.parse_args()
    if not args.dual_capture.is_file():
        parser.error("Supply --dual-capture with a body-frames.jsonl.gz file or its ZIP archive.")
    weights = v2.load_weights(args.model)
    is_v2 = len(weights) == len(v2.SHAPES)
    horizons = v2.STEPS if is_v2 else v1.HORIZONS
    recordings = list(v1.dual_capture_windows(args.dual_capture))
    short = [(history, ts) for _, history, ts, _, _ in recordings]
    long = list(long_windows(recordings))
    if not short or not long:
        raise ValueError("Expected Astra recordings with both 8- and 16-frame windows")
    # Include carry-forward through an absent pelvis and joints never seen in history.
    masked = short[0][0].copy()
    masked[:, 16] = np.nan
    masked[[1, 7], v1.ROOT_JOINT] = np.nan
    short.extend([(masked, short[0][1]), (np.full_like(masked, np.nan), short[0][1])])
    if is_v2:
        # Includes entire blind windows, coherent trends and noise-dominated tracks.
        synthetic, _, _ = v1.named_occlusion(fast=True)
        short.extend((history, ts) for _, history, ts, _, _ in synthetic)
    # Exercise a missing prefix and large absolute times, then switch window sizes
    # in one process to catch accidental reuse of scratch buffers.
    missing_prefix = long[0][0].copy()
    missing_prefix[:8] = np.nan
    long.append((missing_prefix, long[0][1] + 1_000_000.0))
    windows = long + short if is_v2 else short + long

    expected = []
    with tempfile.TemporaryDirectory() as tmp:
        source, result = Path(tmp) / "input.csv", Path(tmp) / "csharp.csv"
        with source.open("w", newline="") as stream:
            writer = csv.writer(stream)
            for window, (history, times) in enumerate(windows):
                for t, joints in zip(times, history, strict=True):
                    row = [window, t]
                    for xyz in joints:
                        row.extend((2 if np.isfinite(xyz).all() else 0, *(xyz * 1000)))
                    writer.writerow(row)
                if is_v2:
                    pred_m = v2.predict_single(history, times, weights, stabilize=not args.raw_v2)
                else:
                    pred_m = v1.manifold_predict_single(history[-8:], times[-8:], weights)
                expected.append((pred_m * np.float32(1000.0)).astype(np.float32))
        subprocess.run(
            [
                "powershell",
                "-NoProfile",
                "-ExecutionPolicy",
                "Bypass",
                "-File",
                str(Path(__file__).with_name("ScoreKalman.ps1")),
                "-InputCsv",
                str(source),
                "-OutputCsv",
                str(result),
                "-Model",
                str(args.model.resolve()),
                *(["-AllHorizons"] if is_v2 else []),
                *(["-RawV2"] if args.raw_v2 else []),
                *([] if args.no_benchmark else ["-Benchmark"]),
            ],
            check=True,
        )
        output = np.loadtxt(result, delimiter=",").reshape(len(windows), len(horizons), 59)
    np.testing.assert_array_equal(
        output[:, :, 0], np.broadcast_to(np.arange(len(windows))[:, None], output.shape[:2])
    )
    np.testing.assert_array_equal(output[:, :, 1], np.broadcast_to(horizons, output.shape[:2]))
    actual = output[:, :, 2:].reshape(-1, len(horizons), v1.JOINTS, 3)
    expected_arr = np.asarray(expected, dtype=np.float64)
    np.testing.assert_allclose(actual, expected_arr, rtol=0, atol=0.002, equal_nan=False)
    error_mm = np.abs(actual - expected_arr).max()
    print(
        f"{len(short)} short + {len(long)} long windows, {len(horizons)} horizons. "
        f"Maximum C#/NumPy coordinate difference: {error_mm:.6f} mm"
    )


if __name__ == "__main__":
    main()
