"""Causal local-bone corrections for quiet, missing and completely unseen joints.

The caller applies length projection to the result. The three corrections act on
disjoint sets of joints. They use only genuine observations in the last eight
samples, excluding kinematic carry-forward from the regression.
"""

import numpy as np

if __package__:
    from .evaluate import MIRROR_ARR, PARENT_SAFE, ROOT_JOINT, _norm3
else:
    from evaluate import MIRROR_ARR, PARENT_SAFE, ROOT_JOINT, _norm3


def _continue_bones(bones, anchor, body, visible, paired, stamps):
    """Continue a coherent local trend briefly after at least three missed samples."""
    rows, joints = np.nonzero(~visible[:, -3:].any(1) & (paired.sum(1) >= 3))
    if not len(rows):
        return

    parent = PARENT_SAFE[joints]
    valid = paired[rows, :, joints]
    local = (body[rows, :, joints] - body[rows, :, parent]).astype("d")
    t = stamps[rows]
    n = valid.sum(1, keepdims=True)
    dt = np.where(valid, t - (valid * t).sum(1, keepdims=True) / n, 0)
    center = (local * valid[..., None]).sum(1) / n
    db = np.where(valid[..., None], local - center[:, None], 0)
    sxx = (dt * dt).sum(1)
    sxy = (db * dt[..., None]).sum(1)
    syy = (db * db).sum((1, 2))
    velocity = (sxy / np.maximum(sxx[:, None], 1e-8)).astype("f")
    speed = _norm3(velocity)
    first = np.where(valid, t, np.inf).min(1)
    last = np.where(valid, t, -np.inf).max(1)

    # Only trust an approximately linear trend with sufficient displacement.
    # Fast or reversing limbs should keep the network's bounded forecast.
    quality = speed.astype("d") ** 2 * sxx / np.maximum(syy, 1e-8)
    gain = np.clip((quality - 0.5) / 0.35, 0, 1)
    gain *= np.clip((speed * (last - first) - 0.012) / 0.030, 0, 1)
    gain *= np.clip((0.90 - speed) / 0.30, 0, 1)
    gain[sxx <= 1e-8] = 0
    lead = np.minimum(0.10, np.arange(bones.shape[1])[None, :] / 30 - last[:, None])
    trend = anchor[rows, joints, None] + velocity[:, None] * lead[..., None].astype("f")
    base = bones[rows, :, joints]
    bones[rows, :, joints] = base + gain[:, None, None].astype("f") * (trend - base)


def stabilize_bones(bones, motion, meta, body, visible, stamps):
    """Adjust [batch, horizons, joints, xyz] body-frame bones in place, before projection."""
    anchor = meta["anchor"] - meta["anchor"][:, PARENT_SAFE]
    paired = visible & visible[:, :, PARENT_SAFE]
    # The first DCT mode measures net motion at both scales (pelvis and parent).
    # The DC coefficient recovers the mean displacement from the current anchor.
    # High frame-to-frame reversal alone does not certify that a joint is quiet.
    noise = np.clip((meta["qv"] - 0.70) / 0.10, 0, 1)
    low = np.maximum(_norm3(motion[..., 1]), _norm3(motion[..., 5]))
    gain = noise[:, None] * np.clip(1.5 - low / 0.50, 0, 1) * paired.all(1)
    mean = anchor + motion[..., 4] / np.float32(10 * np.sqrt(8))
    bones += gain[:, None, :, None] * (mean[:, None] - bones)
    _continue_bones(bones, anchor, body, visible, paired, stamps)

    # A raised contralateral limb carries directional information even when its
    # counterpart is fully blind. Keep the old prior if no valid reflection exists.
    mirror = MIRROR_ARR
    seen = meta["ever_seen"]
    blind = ~seen & seen[:, mirror] & seen[:, PARENT_SAFE[mirror]]
    blind[:, ROOT_JOINT] = False
    reflected = anchor[:, mirror].copy()
    reflected[..., 0] *= -1
    norm = _norm3(reflected)
    lengths = meta["bone_len"]
    rows, joints = np.nonzero(blind & (norm > 1e-6) & (lengths > 0.015))
    length_scale = lengths[rows, joints] / norm[rows, joints]
    bones[rows, :, joints] = (reflected[rows, joints] * length_scale[:, None])[:, None]
    return bones
