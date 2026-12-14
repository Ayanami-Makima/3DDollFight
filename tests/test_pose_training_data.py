"""Regression tests for the CMU camera simulation and forecasting labels."""

from pathlib import Path

import numpy as np
import pytest


@pytest.fixture
def training(monkeypatch):
    monkeypatch.syspath_prepend(str(Path(__file__).resolve().parents[1]))
    from tools.pose_prediction import training_data

    return training_data


def test_camera_placement_preserves_translation_within_window(training):
    history = np.random.default_rng(8).normal(0, 0.2, size=(2, 16, 19, 3))
    depth = np.array([1.85, 3.8])
    camera = training._camera_history(history, depth)
    shifted = training._camera_history(history + [12, -3, -98], depth)
    np.testing.assert_allclose(camera, shifted, atol=1e-12)
    np.testing.assert_allclose(camera[:, -1, 9, 2], depth)
    np.testing.assert_allclose(np.diff(camera, axis=1), np.diff(history, axis=1), atol=1e-12)


def test_noise_scales_with_actual_depth_at_each_joint_and_time(training):
    camera = np.full((2, 16, 19, 3), 2.2)
    sigma = np.array([0.004, 0.008])
    base = training._sensor_noise(camera, sigma, np.random.default_rng(30))
    ratio = np.linspace(0.6, 1.6, camera[..., 2].size).reshape(camera.shape[:-1])
    camera[..., 2] *= ratio
    changed = training._sensor_noise(camera, sigma, np.random.default_rng(30))
    np.testing.assert_allclose(changed[..., :2], base[..., :2] * ratio[..., None])
    np.testing.assert_allclose(changed[..., 2], base[..., 2] * ratio**2)


def test_future_frames_do_not_affect_camera_inputs_or_motion_labels(training):
    # A single moving anchor at frame 31 plus the 3 future frames.
    points = np.zeros((35, 19, 3))
    points[:, 4, 0] = np.arange(35) / 100
    first = training._sample_clip(points, 30, 8, 1, np.random.default_rng(9))
    points[32:, 4, 2] -= 10
    second = training._sample_clip(points, 30, 8, 1, np.random.default_rng(9))
    for key in ("history", "stamps", "mask", "speed", "reversal"):
        np.testing.assert_array_equal(first[key], second[key])
    np.testing.assert_array_equal(first["target"][:, 0], second["target"][:, 0])
    assert not np.array_equal(first["target"][:, 1:], second["target"][:, 1:])
    distance = np.linalg.norm(first["target"][0, :, 4], axis=-1)
    np.testing.assert_allclose(distance, [0.31, 0.32, 0.33, 0.34])
    np.testing.assert_allclose(first["speed"][0, 4], 0.3)


def test_cmu_splits_geometry_and_timing(training):
    splits, clips = training.cmu_samples()
    assert set(splits["validation"]["subject"]) == {76, 88}
    assert set(splits["train"]["subject"]).isdisjoint({76, 88})
    assert set(clips["train"]).isdisjoint(clips["validation"])
    for data in splits.values():
        n = len(data["mask"])
        history, target = data["history"], data["target"]
        assert history.shape == (n, 16, 19, 3)
        assert target.shape == (n, 4, 19, 3)
        assert np.isfinite(target).all()
        assert (target[:, :, 9] == 0).all()
        assert np.isfinite(history[:, :, 9]).all()
        assert np.nanmin(history[..., 2]) > 0.2
        np.testing.assert_array_equal(data["mask"], np.isnan(history[:, -1]).all(-1))
        assert np.all(np.diff(data["stamps"], axis=1) > 0)
        assert (data["stamps"][:, -1] == 0).all()
        assert (np.diff(target[data["static"]], axis=1) == 0).all()
        assert (data["speed"][data["static"]] == 0).all()
        assert data["reversal"].any()
