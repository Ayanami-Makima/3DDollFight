"""Ensure the same masked inputs, labels and score denominators across model variants."""

import csv
from io import StringIO
from pathlib import Path

import numpy as np
import pytest


@pytest.fixture
def bench(monkeypatch):
    monkeypatch.syspath_prepend(str(Path(__file__).resolve().parents[1]))
    from tools.pose_prediction import benchmark_long

    return benchmark_long


def test_masked_speed_uses_last_two_visible_pelvis_relative_samples(bench):
    t = np.arange(8, dtype=float)[None] / 30
    h = np.zeros((1, 8, 19, 3))
    h[0, :, :, 0] = t[0, :, None] * 4
    h[0, :, 16, 1] = t[0] * 1.5
    h[0, [4, 6, 7], 16] = np.nan
    h[0, 1:, 17] = np.nan
    speed = bench.bench._speed(h, t)
    assert speed[0, 16] == pytest.approx(1.5)
    assert speed[0, 7] == 0
    assert np.isnan(speed[0, 17])


def test_camera_bins_and_scores_share_finite_targets(bench):
    h = np.zeros((8, 19, 3))
    h[-1, [4, 16]] = np.nan
    y = np.zeros((2, 19, 3))
    windows = [(cam, h, np.arange(8) / 30, y, [4, 16]) for cam in ("P1", "P2", "P1")]
    speed = np.zeros((3, 19))
    speed[:, [4, 16]] = [[0.34, 0.35], [1.35, np.nan], [1.34, 1.35]]
    estimates = {k: np.zeros((3, 2, 19, 3)) for k in ("tree_hold", "v2", "stabilized")}
    estimates["stabilized"][0, 0, 16] = np.nan
    estimates["v2"][0, 0, 16, 0] = 1
    estimates["stabilized"][2, 0, 4, 0] = 0.012
    by_camera = bench.bench._by_camera(windows, estimates, speed)
    first, second = (by_camera[c]["results"] for c in ("P1", "P2"))
    assert first["slow_masked_joint"][2]["scored"] == 1
    assert first["fast_masked_joint"][2]["scored"] == 1
    assert second["fast_masked_joint"][2]["scored"] == 1
    assert second["medium_masked_joint"][2]["scored"] == 0
    assert second["slow_masked_joint"][2]["scored"] == 0
    middle = first["medium_masked_joint"][2]
    assert (middle["scored"], middle["eligible"]) == (1, 2)
    assert middle["mpjpe_mm"]["v2"] == 0
    assert middle["mpjpe_mm"]["stabilized"] == 12
    assert first["medium_masked_joint"][3]["scored"] == 2


def test_short_and_long_stabilized_columns_match_independent_inference(bench):
    v2 = bench.v2
    weights = {
        name: v2.load_weights(v2.MODELS / f"pose-mlp{suffix}.bin")
        for name, suffix in (("v1", "-v1"), ("p1", "-p1"), ("v2", ""))
    }
    rng = np.random.default_rng(37)
    t = np.cumsum(rng.uniform(0.028, 0.040, size=(2, 16)), axis=1)
    h = rng.normal(0, 0.015, (2, 16, 19, 3)) + rng.normal(0, 0.12, (2, 1, 19, 3))
    h[..., 2] += 2.4
    h[:, -2:, [16, 4]] = np.nan
    full = bench.predict_batch(h, t, weights)
    for n in (8, 16):
        history, stamps = h[:, -n:], t[:, -n:]
        inputs = v2.batch_features(history, stamps)
        raw = v2.predict(*inputs, weights["v2"])
        stable = v2.predict(*inputs, weights["v2"], history=history, stamps=stamps)
        np.testing.assert_array_equal(full[f"v2_{n}"], raw)
        np.testing.assert_array_equal(full[f"stable_{n}"], stable)
        assert not np.array_equal(raw, stable)
    short_h, short_t = h[:, -8:], t[:, -8:]
    features = bench.bench._features(short_h, short_t, None)
    speed = bench.bench._speed(short_h, short_t)
    short = bench.bench._predictions(features, speed, weights, short_h, short_t)
    np.testing.assert_array_equal(short["stabilized"], full["stable_8"][:, -2:])
    np.testing.assert_array_equal(short["v2"], full["v2_8"][:, -2:])


def test_sweep_uses_the_same_observations_and_targets_as_the_pipeline(bench):
    full = bench.e.named_occlusion()
    fast = bench.e.named_occlusion(fast=True)
    assert full[2] == fast[2]
    for original, quick in zip(full[0], fast[0], strict=True):
        for i in range(1, 5):
            np.testing.assert_array_equal(original[i], quick[i])
    for key in full[1]:
        np.testing.assert_array_equal(full[1][key], fast[1][key])


def test_occlusion_masks_exclude_inferred_hands_and_reset_on_return(bench):
    h = np.zeros((11, 19, 3))
    h[1:10, [4, 7, 9, 16]] = np.nan
    hidden, last, physical = bench.e.occlusion_masks(h)
    assert physical.sum() == 16
    assert hidden.sum() == 9
    assert hidden[1:10, 16].all()
    np.testing.assert_array_equal(last[:, 16], [0] * 10 + [10])


def test_stream_offsets_mask_inputs_without_leaking_the_target(bench):
    from tools.pose_prediction import replay_stream as replay

    points = np.zeros((40, 19, 3))
    points[..., 2] = 2
    points[:, 16, 0] = 2 * np.arange(40) / 30
    for phase in range(4):
        first = 16 + phase
        input_rows = []
        for x in (1, 10):
            points[first, 16, 0] = x
            recording = [("P1", {i / 30: frame for i, frame in enumerate(points)})]
            csv_file = StringIO()
            data = next(replay.sequences(None, csv.writer(csv_file), phase, recording))
            assert data["packet"][first, 16, 0] == x
            assert not data["masked_limb"][:first].any()
            assert data["fast_masked_joint"][first, 16]
            assert data["reacquired"][first + 1, 16]
            assert data["masked_limb"][first + 16 : first + 18, 16].all()
            input_rows.append(csv_file.getvalue())
        assert input_rows[0] == input_rows[1]
        points[first, 16, 0] = 2 * first / 30


def test_stream_tail_uses_common_coverage_and_handles_empty_groups(bench):
    from tools.pose_prediction import replay_stream as replay

    target = np.zeros((22, 19, 3))
    mask = np.zeros(target.shape[:2], dtype=bool)
    mask[:, 16] = True
    first = target.copy()
    first[:, 16, 0] = np.arange(22) / 1000
    second = target.copy()
    second[-1, 16] = np.nan
    scores = replay.metrics(target, {"a": first, "b": second}, mask)
    assert (scores["eligible"], scores["scored"]) == (22, 21)
    assert scores["a"]["available"] == 22
    assert scores["a"]["p95_mm"] == 19
    assert scores["a"]["p99_mm"] == 19.8
    assert scores["a"]["worst_5pct_mean_mm"] == 19.5
    empty = replay.metrics(target, {"a": first}, np.zeros_like(mask))
    assert empty["a"]["worst_5pct_mean_mm"] is None
