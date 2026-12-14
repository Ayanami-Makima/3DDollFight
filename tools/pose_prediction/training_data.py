"""Deterministic CMU sequences for the multi-horizon pose predictor.

All coordinates are metres. The network sees noisy, masked camera coordinates and
relative timestamps. Clean targets and movement labels are for the loss only.
"""

import json
from pathlib import Path

import numpy as np

if __package__:
    from .evaluate import FULL_ARMS, JOINTS, LIMBS, ROOT, ROOT_JOINT, sdk_order
else:
    from evaluate import FULL_ARMS, JOINTS, LIMBS, ROOT, ROOT_JOINT, sdk_order


HISTORY = 16
STEPS = np.arange(4)
VALIDATION_SUBJECTS = {76, 88}


def _camera_history(history, depth):
    """Place the clean anchor pelvis on the optical axis, preserving translation."""
    camera = history - history[:, -1:, ROOT_JOINT : ROOT_JOINT + 1]
    # Keep even the nearest historical joint in front of the camera. Future
    # frames must not participate in the choice of camera distance.
    minimum = 0.5 - camera[..., 2].min(axis=(1, 2))
    camera[..., 2] += np.maximum(depth, minimum)[:, None, None]
    return camera


def _sensor_noise(camera, sigma, rng):
    """Use the depth of each clean joint at its observation time."""
    ratio = camera[..., 2] / 2.2
    xy = sigma[:, None, None] * ratio
    z = 2.35 * xy * ratio
    noise = rng.standard_normal(camera.shape)
    for t in range(1, camera.shape[1]):
        noise[:, t] = 0.30 * noise[:, t - 1] + np.sqrt(0.91) * noise[:, t]
    noise[..., :2] *= xy[..., None]
    noise[..., 2] *= z
    speckle = rng.random(z.shape) < 0.05
    speckle[:, :, ROOT_JOINT] = False
    noise[..., 2] += speckle * rng.standard_normal(z.shape) * (2.2 * z)
    return noise


def _occlusions(static, rng):
    """Combine random tracking loss with contiguous limb and arm outages."""
    n = len(static)
    drop = rng.random((n, HISTORY, JOINTS)) < 0.04
    drop[:, :, ROOT_JOINT] = False
    draw = rng.random(n)
    limb = rng.integers(len(LIMBS), size=n)
    arm = rng.integers(len(FULL_ARMS), size=n)
    tail = np.arange(HISTORY, 0, -1)[None, :]
    duration = rng.integers(1, 3, size=n)
    duration = np.where(draw < 0.10, rng.integers(3, 7, size=n), duration)
    duration = np.where(static, 1, duration)
    for i, joints in enumerate(LIMBS):
        selected = (limb == i) & (draw < np.where(static, 0.35, 0.70))
        drop[:, :, joints] |= (selected[:, None] & (tail <= duration[:, None]))[..., None]
    duration = rng.integers(1, 4, size=n)
    for i, joints in enumerate(FULL_ARMS):
        selected = (arm == i) & ~static & (draw >= 0.70) & (draw < 0.84)
        drop[:, :, joints] |= (selected[:, None] & (tail <= duration[:, None]))[..., None]
    return drop


def _motion_labels(clean, stamps):
    relative = clean[:, -3:] - clean[:, -3:, ROOT_JOINT : ROOT_JOINT + 1]
    dt = np.diff(stamps[:, -3:], axis=1)
    v = np.diff(relative, axis=1) / dt[..., None, None]
    speed = np.linalg.norm(v, axis=-1)
    reversal = ((v[:, 0] * v[:, 1]).sum(-1) < 0) & (speed.min(axis=1) >= 0.35)
    return speed[:, -1].astype(np.float32), reversal


def _sample_clip(points, fps, subject, copies, rng):
    # All bundled clips have been converted to 30 Hz. Keep the forecasting
    # targets fixed in wall time even if the input rate is changed.
    if fps != 30:
        raise ValueError(f"Expected CMU clips converted to 30 Hz, got {fps} Hz")
    anchors = np.repeat(np.arange(2 * (HISTORY - 1) + 1, len(points) - STEPS[-1], 2), copies)
    n = len(anchors)
    copy = np.arange(n) % copies
    static = (copy == copies - 1) & (rng.random(n) < 0.45)
    stride = np.where(rng.random(n) < 0.85, 1, 2)
    stamps = stride[:, None] * np.arange(1 - HISTORY, 1) / fps
    stamps[:, :-1] += rng.uniform(-0.003, 0.003, size=(n, HISTORY - 1))
    # Sample the trajectory at the jittered times, not merely its timestamps.
    index = anchors[:, None] + stamps * fps
    lo = np.floor(index).astype(int)
    alpha = (index - lo)[..., None, None]
    hi = np.minimum(lo + 1, anchors[:, None])
    clean = (1 - alpha) * points[lo] + alpha * points[hi]
    target = points[anchors[:, None] + STEPS]
    clean[static] = points[anchors[static], None]
    target[static] = points[anchors[static], None]
    target -= target[:, :, ROOT_JOINT : ROOT_JOINT + 1].copy()

    yaw = rng.uniform(-np.pi, np.pi, size=(n, 1, 1))
    c, s = np.cos(yaw), np.sin(yaw)
    for p in (clean, target):
        x, z = p[..., 0].copy(), p[..., 2].copy()
        p[..., 0], p[..., 2] = c * x - s * z, s * x + c * z
    speed, reversal = _motion_labels(clean, stamps)
    camera = _camera_history(clean, rng.uniform(1.85, 3.80, size=n))
    sigma = np.where(copy == 0, rng.uniform(0.0015, 0.004, n), rng.uniform(0.0035, 0.012, n))
    camera += _sensor_noise(camera, sigma, rng)
    drop = _occlusions(static, rng)
    camera[drop] = np.nan
    return {
        "history": camera.astype(np.float32),
        "stamps": stamps,
        "target": target.astype(np.float32),
        "mask": drop[:, -1].copy(),
        "static": static,
        "subject": np.full(n, subject, dtype=np.int32),
        "speed": speed,
        "reversal": reversal,
    }


def cmu_samples(seed=313):
    """Return packed arrays and clip names by subject-disjoint split."""
    parts = {"train": [], "validation": []}
    clips = {key: [] for key in parts}
    # Independent state prevents training augmentation changes from altering validation.
    generators = {key: np.random.default_rng([seed, i]) for i, key in enumerate(parts)}
    for path in sorted((ROOT / "data/samples").glob("cmu_*.json")):
        clip = json.loads(path.read_text(encoding="utf-8-sig"))
        subject = next(int(Path(k).stem) for k in clip["source_hashes"] if k.endswith(".asf"))
        split = "validation" if subject in VALIDATION_SUBJECTS else "train"
        copies = 3 if split == "train" else 2
        data = _sample_clip(
            sdk_order(clip["points"]), clip["fps"], subject, copies, generators[split]
        )
        parts[split].append(data)
        clips[split].append(path.stem)
    if not all(parts.values()):
        raise ValueError("Expected both train and validation CMU clips")
    splits = {
        split: {key: np.concatenate([d[key] for d in datasets]) for key in datasets[0]}
        for split, datasets in parts.items()
    }
    return splits, clips
