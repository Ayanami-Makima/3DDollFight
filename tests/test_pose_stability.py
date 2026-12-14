"""Boundary tests for post-network, pre-projection local corrections."""

from pathlib import Path

import numpy as np
import pytest


@pytest.fixture
def case(monkeypatch):
    monkeypatch.syspath_prepend(str(Path(__file__).resolve().parents[1]))
    from tools.pose_prediction.pose_stability import stabilize_bones

    shape = (1, 19, 3)
    meta = {
        "anchor": np.zeros(shape, "f"),
        "qv": np.zeros(1, "f"),
        "ever_seen": np.ones(shape[:2], bool),
        "bone_len": np.full(shape[:2], 0.25, "f"),
    }
    return stabilize_bones, [
        np.zeros((1, 4, 19, 3), "f"),
        np.zeros((*shape, 22), "f"),
        meta,
        np.zeros((1, 8, 19, 3), "f"),
        np.ones((1, 8, 19), bool),
        np.arange(-7, 1, dtype=float)[None] / 30,
    ]


def test_mean_requires_jitter_and_quiet_fully_observed_bone(case):
    adjust, args = case
    bones, motion, meta, _, visible, _ = args
    bones[0, :, 16] = [0.02, 0, 0]
    motion[0, 16, 0, 4] = 0.01 * 10 * np.sqrt(8)
    before = bones.copy()
    np.testing.assert_array_equal(adjust(*args), before)
    meta["qv"][:] = 0.85
    for mode in (1, 5):
        motion[0, 16, 0, mode] = 1
        np.testing.assert_array_equal(adjust(*args), before)
        motion[0, 16, 0, mode] = 0
    visible[0, 1, 3] = False
    np.testing.assert_array_equal(adjust(*args), before)
    visible[0, 1, 3] = True
    np.testing.assert_allclose(adjust(*args)[0, :, 16, 0], 0.01, atol=1e-7)


@pytest.mark.parametrize(
    "gap,speed,expected", [(2, 0.5, 0), (3, 0.5, 0.05), (3, 1, 0), (6, 0.5, 0)]
)
def test_only_sustained_missing_with_three_reliable_pairs_gets_a_bounded_trend(
    case, gap, speed, expected
):
    adjust, args = case
    _, _, _, body, visible, t = args
    visible[0, -gap:, 16] = False
    # Parent translation cancels, and missing samples cannot supply velocity.
    body[0, :, 3, 0] = t[0]
    body[0, :, 16, 0] = (1 + speed) * t[0]
    body[0, -gap:, 16, 0] = 100
    np.testing.assert_allclose(adjust(*args)[0, :, 16, 0], expected, atol=1e-6)


def test_non_monotone_or_missing_parent_disables_linear_continuation(case):
    adjust, args = case
    bones, _, _, body, visible, t = args
    visible[0, -3:, 16] = False
    body[0, :5, 16, 0] = [0, 0.2, -0.2, 0.2, 0]
    np.testing.assert_array_equal(adjust(*args), np.zeros_like(bones))
    body[0, :, 16, 0] = 0.5 * t[0]
    visible[0, :3, 3] = False
    np.testing.assert_array_equal(adjust(*args), np.zeros_like(bones))


def test_blind_reflection_needs_both_mirror_endpoints_and_preserves_length(case):
    adjust, args = case
    bones, _, meta, _, visible, _ = args
    visible[0, :, 16] = False
    meta["ever_seen"][0, [16, 6]] = False
    meta["anchor"][0, 6] = [0.1, 0.1, 0.1]
    meta["anchor"][0, 17] = [0.4, 0.5, 0.1]
    bones[0, :, 16] = [0, -0.25, 0]
    before = bones.copy()
    np.testing.assert_array_equal(adjust(*args), before)
    meta["ever_seen"][0, 6] = True
    expected = np.tile([-0.15, 0.2, 0], (4, 1))
    np.testing.assert_allclose(adjust(*args)[0, :, 16], expected, atol=1e-7)
