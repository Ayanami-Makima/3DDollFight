"""Checks for causal windows, timestamp invariance, gating and the production checkpoint."""

from pathlib import Path

import numpy as np
import pytest


@pytest.fixture
def v2(monkeypatch):
    monkeypatch.syspath_prepend(str(Path(__file__).resolve().parents[1]))
    from tools.pose_prediction import manifold_v2

    return manifold_v2


def moving_history():
    # Every joint is visible. Move the wrist at 0.85 m/s then reverse at the final sample.
    t = np.arange(16, dtype="d") / 30
    pose = np.random.default_rng(17).uniform(-0.18, 0.18, (19, 3))
    pose[:, 2] += 2.2
    history = np.tile(pose, (16, 1, 1))
    history[:, 16, 0] += (t - t[-1]) * 0.85
    history[-1, 16, 0] = history[-3, 16, 0]
    return history, t


def test_validation_counts_each_horizon_once(v2):
    err = np.array([[[10, 20, 999], [40, 50, 999]]], dtype=float)
    weights = np.array([[[1, 2, 0]]])
    assert v2.v1.validation_mpjpe(err, weights) == pytest.approx(190 / 6)
    repeated = np.repeat(err, 2, axis=1)
    assert v2.v1.validation_mpjpe(repeated, weights) == pytest.approx(190 / 6)


def test_speed_and_reversal_use_observed_time(v2):
    h, t = moving_history()
    _, c, meta = v2.features(h, t)
    np.testing.assert_allclose(c[16, 0, [16, 17, 18]], [0.85, 1.70, 1.0], atol=2e-5)
    assert meta["obs_gate"][16] == pytest.approx(0.5, abs=2e-5)
    assert meta["obs_gate"][5] == 0
    _, c2, m2 = v2.features(h, t * 2)
    assert c2[16, 0, 16] == pytest.approx(0.425, abs=2e-5)
    assert m2["obs_gate"][16] == pytest.approx(0.075, abs=2e-5)
    h[-2:, 16] = np.nan
    mot, ctx, meta = v2.features(h, t + 1e8)
    assert ctx[16, 0, 18] == 0
    assert ctx[16, 0, 16] == pytest.approx(0.85, abs=2e-5)
    np.testing.assert_allclose(meta["obs_gate"][16], 0.5, atol=2e-5)
    np.testing.assert_allclose(mot, v2.features(h, t)[0], atol=2e-5)


def test_scales_and_four_outputs(v2):
    h, t = moving_history()
    short_m, short_c, _ = v2.features(h[-8:], t[-8:])
    long_m, long_c, _ = v2.features(h, t)
    np.testing.assert_array_equal(short_m[..., :18], long_m[..., :18])
    np.testing.assert_array_equal(short_c[..., :22], long_c[..., :22])
    assert not short_m[..., 18:].any() and not short_c[..., 22:].any()
    assert long_m[..., 18:].any() and np.all(long_c[..., 22:] == 1)
    for name in ("pose-mlp-p1.bin", "pose-mlp.bin"):
        weights = v2.load_weights(v2.MODELS / name)
        pred = v2.predict_single(h, t, weights)
        assert pred.shape == (4, 19, 3)
        assert np.isfinite(pred).all()
        assert not pred[:, v2.ROOT].any()
        assert np.linalg.norm(np.diff(pred[:, 16], axis=0), axis=1).min() > 1e-6
        short_pred = v2.predict_single(h[-8:], t[-8:], weights)
        if "p1" in name:
            np.testing.assert_array_equal(pred, short_pred)
        else:
            assert np.max(np.abs(pred - short_pred)) > 1e-6


def test_no_static_drift_and_finite_empty_windows(v2):
    h, t = moving_history()
    weights = v2.load_weights(v2.MODELS / "pose-mlp.bin")
    h[:] = h[0]
    expected = h[0] - h[0, v2.ROOT]
    pred = v2.predict_single(h, t, weights)
    np.testing.assert_allclose(pred, np.broadcast_to(expected, pred.shape), atol=1e-6)
    h[:] = np.nan
    assert not v2.predict_single(h, t, weights).any()
    with pytest.raises(ValueError):
        v2.features(h, t[::-1])


def test_missing_limb_projection_and_corrupt_checkpoint(v2, tmp_path):
    h, t = moving_history()
    h[-2:, 16] = np.nan
    _, _, meta = v2.features(h, t)
    weights = v2.load_weights(v2.MODELS / "pose-mlp.bin")
    p = v2.predict_single(h, t, weights)
    length = np.linalg.norm(p[:, 16] - p[:, 3], axis=-1)
    np.testing.assert_allclose(length, meta["bone_len"][16], atol=1e-6)
    path = tmp_path / "bad.bin"
    path.write_bytes(b"broken")
    with pytest.raises(ValueError):
        v2.load_weights(path)
    path.write_bytes(np.full(3360, np.nan, dtype="<f4").tobytes())
    with pytest.raises(ValueError):
        v2.load_weights(path)


def test_stabilization_keeps_coherent_motion_and_bounds_reversals(v2):
    h, t = moving_history()
    h = h[-8:].copy()
    t = t[-8:]
    j = 16
    weights = v2.load_weights(v2.MODELS / "pose-mlp.bin")
    # Same speed but changing packet cadence. A constant velocity should
    # produce no retreat, even though the distance per packet varies.
    t[1::2] += 0.011
    h[:, j, 0] = 2 * (t - t[-1])
    np.testing.assert_allclose(
        v2.predict_single(h, t, weights),
        v2.predict_single(h, t, weights, stabilize=False),
        atol=1e-6,
    )
    # Three sign changes in six triples. The correction sees true samples
    # only and leaves the reference model's inputs intact.
    signs = np.array([1, 1, -1, -1, 1, 1, -1])
    h[:, j, 0] = np.r_[0, np.cumsum(signs * np.diff(t) * 2)]
    original = h.copy()
    motion, ctx, meta = v2.batch_features([h], [t])
    adjust = v2._stabilizer(motion, meta, [h], [t])
    _, hold, strength = adjust(np.zeros((1, 4, 19, 3), dtype="f"))
    assert strength[0, j] == pytest.approx(0.65, abs=2e-5)
    np.testing.assert_allclose(hold[0, j], meta["anchor"][0, j], atol=1e-6)
    stable = v2.predict_single(h, t, weights)
    raw = v2.predict(motion, ctx, meta, weights)[0]
    assert np.linalg.norm(stable[:, j] - raw[:, j]) > 1e-5
    np.testing.assert_array_equal(h, original)
    with pytest.raises(ValueError, match="both history and stamps"):
        v2.predict(motion, ctx, meta, weights, history=[h])


def test_gap_does_not_create_velocity_triples(v2):
    history, t = moving_history()
    h = history[-8:].copy()
    h[1::2] = np.nan
    motion, _, meta = v2.batch_features([h], [t[-8:]])
    adjust = v2._stabilizer(motion, meta, [h], [t[-8:]])
    bones, _, strength = adjust(np.zeros((1, 4, 19, 3), dtype="f"))
    assert not strength.any()
    assert np.isfinite(bones).all()


@pytest.mark.parametrize(
    "speeds",
    [
        [0.45, 1.35, 0.45, 1.35, 0.45, 1.35, 0.45],
        [2, 2, -2, -2, 2, 2, -2],
    ],
)
def test_coordinated_fast_movement_releases_hold(v2, speeds):
    # Both sequences have variation 0.5. The first makes steady net progress
    # and the second has high mean speed despite its reversals.
    history, t = moving_history()
    h = np.repeat(history[:1], 8, axis=0)
    h[:, np.arange(19) != v2.ROOT, 0] += np.r_[0, np.cumsum(speeds) / 30][:, None]
    weights = v2.load_weights(v2.MODELS / "pose-mlp.bin")
    np.testing.assert_allclose(
        v2.predict_single(h, t[:8], weights),
        v2.predict_single(h, t[:8], weights, stabilize=False),
        atol=1e-6,
    )
