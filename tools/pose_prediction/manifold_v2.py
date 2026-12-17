"""NumPy inference for the four-horizon model. Coordinates are pelvis-relative metres."""

from pathlib import Path

import numpy as np

if __package__:
    from . import evaluate as v1
else:
    import evaluate as v1

LONG = 16
STEPS = (0, 1, 2, 3)
MOTION, CONTEXT, HIDDEN = 22, 24, 64
SHAPES = ((MOTION, HIDDEN), (CONTEXT, HIDDEN), (HIDDEN,), (HIDDEN, 4), (CONTEXT, 4))
V1_SHAPES = ((14, 32), (16, 32), (32,), (32, 2))
ROOT = v1.ROOT_JOINT
MODELS = v1.ROOT / "data/models"
OUTPUT = v1.ROOT / "outputs/pose-prediction"


def load_weights(path):
    data = np.frombuffer(Path(path).read_bytes(), dtype="<f4")
    for shapes in (SHAPES, V1_SHAPES):
        sizes = [np.prod(shape) for shape in shapes]
        if data.size == sum(sizes) and np.isfinite(data).all():
            return tuple(
                w.reshape(shape)
                for w, shape in zip(np.split(data, np.cumsum(sizes[:-1])), shapes, strict=True)
            )
    raise ValueError("Expected finite V1 or V2 weights")


def _velocity(body, visible, stamps):
    t = np.arange(v1.FRAMES)[:, None]
    a, b, c = np.sort(np.where(visible, t, -1), axis=0)[-3:]
    j = np.arange(v1.JOINTS)
    dt = np.maximum(stamps[c] - stamps[b], 0.01).astype("f")
    prev_dt = np.maximum(stamps[b] - stamps[a], 0.01).astype("f")
    v = np.where((b >= 0)[:, None], (body[c, j] - body[b, j]) / dt[:, None], 0)
    prev = np.where((a >= 0)[:, None], (body[b, j] - body[a, j]) / prev_dt[:, None], 0)
    dv = np.where((a >= 0)[:, None], v - prev, 0)
    local = body - body[:, v1.PARENT_SAFE]
    vl = np.where((b >= 0)[:, None], (local[c, j] - local[b, j]) / dt[:, None], 0)
    speed = v1._norm3(v)
    dot = (v.astype("d") * prev).sum(-1).astype("f")
    reversal = np.maximum(0, -dot / np.maximum(0.01, speed * v1._norm3(prev)))
    movement = np.stack([v, dv, vl, v[v1.PARENT_SAFE]], axis=-1).clip(-5, 5)
    context = np.stack(
        [
            speed.clip(max=5),
            v1._norm3(dv).clip(max=5),
            reversal,
            visible.mean(0),
            np.where(b >= 0, np.minimum(dt * 10, 2), 0),
            b >= 0,
        ],
        axis=-1,
    )
    # As in the P0 ablation, insufficient observations leave the age gate unchanged.
    gate = np.where(b >= 0, np.clip(speed - np.float32(0.35), 0, 1), 1)
    return movement, context, gate


def features(history, stamps):
    """Build primary eight-frame and optional sixteen-frame features from past samples."""
    t = np.asarray(stamps, dtype=np.float64)
    if len(history) not in (8, LONG) or t.shape != (len(history),):
        raise ValueError("Expected 8 or 16 aligned frames")
    if not np.isfinite(t).all() or np.any(np.diff(t) <= 0):
        raise ValueError("Expected finite, strictly increasing observation times")
    t = t - t[-1]
    short_m, short_c, meta = v1.manifold_features(history[-8:], t[-8:], trajectories=True)
    body, vis = meta.pop("body"), meta.pop("visible")
    movement, context, gate = _velocity(body, vis, t[-8:])
    motion = np.zeros((v1.JOINTS, 3, MOTION), dtype="f")
    ctx = np.zeros((v1.JOINTS, 3, CONTEXT), dtype="f")
    motion[..., :14], motion[..., 14:18] = short_m, movement
    ctx[..., :16], ctx[..., 16:22] = short_c, context[:, None, :]
    if len(history) == LONG:
        # Use the short window heading for both scales. A missing observation contributes
        # no displacement to the long transform, not a zero camera position.
        mm = (np.asarray(history, dtype="d") * 1000).astype("f")
        relative = (mm - mm[:, ROOT : ROOT + 1]) * np.float32(0.001)
        valid = np.isfinite(relative).all(-1)
        rel = v1._to_body(np.where(valid[..., None], relative, 0), meta["ux"], meta["uz"])
        displacement = np.where(valid[..., None], rel - meta["anchor"], 0)
        dct = np.einsum("kt,tjc->jck", LONG_BASIS, displacement.astype("d"))
        motion[..., 18:] = dct.astype("f") * 5
        ctx[..., 22] = 1
        ctx[..., 23] = valid[:8].mean(0)[:, None]
    meta["obs_gate"] *= gate
    return motion, ctx, meta


LONG_BASIS = v1._build_dct_basis(LONG).astype("d")


def batch_features(histories, stamps):
    pairs = (features(h, t) for h, t in zip(histories, stamps, strict=True))
    mot, ctx, meta = zip(*pairs, strict=True)
    return np.stack(mot), np.stack(ctx), v1._stack_metas(meta)


def _stabilizer(motion, meta, history, stamps):
    if __package__:
        from .pose_stability import stabilize_bones
    else:
        from pose_stability import stabilize_bones

    # Recreate exactly the visible SDK samples in body space. Tree-carried or
    # mirrored locations must never count as evidence of velocity or reversal.
    times = np.asarray(stamps, dtype="d")[:, -8:]
    times = times - times[:, -1:]
    mm = (np.asarray(history, dtype="d")[:, -8:] * 1000).astype("f")
    relative = (mm - mm[:, :, ROOT : ROOT + 1]) * np.float32(0.001)
    visible = np.isfinite(relative).all(-1)
    body = v1._to_body(
        np.where(visible[..., None], relative, 0),
        meta["ux"][:, None, None],
        meta["uz"][:, None, None],
    )
    t = np.where(visible, np.arange(8)[None, :, None], -1).max(1)
    hold = body[np.arange(len(body))[:, None], t, np.arange(v1.JOINTS)]
    dt = np.maximum(0.01, np.diff(times, axis=1))
    pairs = visible[:, :-1] & visible[:, 1:]
    delta = np.diff(body, axis=1)
    velocity = delta / dt[..., None, None].astype("f")
    use = pairs[:, :-1] & pairs[:, 1:]
    speed = v1._norm3(velocity)
    acceleration = v1._norm3(np.diff(velocity, axis=1))
    change = np.sum(acceleration * use, axis=(1, 2), dtype="d")
    travel = np.sum((speed[:, 1:] + speed[:, :-1]) * use, axis=(1, 2), dtype="d")
    instability = (change / np.maximum(travel, 0.001)).astype("f")
    # Rapid coordinated movement can have the same variation as a reversal.
    # Use the two speeds per observed triple for the mean, and accumulate
    # displacement only over valid intervals so gaps cannot create motion.
    mean_speed = (travel / np.maximum(1, 2 * use.sum((1, 2)))).astype("f")
    displacement = np.sum(delta * pairs[..., None], axis=1)
    elapsed = np.sum(dt[..., None] * pairs, axis=(1, 2))
    net_speed = (v1._norm3(displacement).sum(1, dtype="d") / np.maximum(elapsed, 0.001)).astype("f")
    variation = instability / np.maximum(1.0, mean_speed)
    weight = np.float32(0.65) * np.clip((variation - 0.40) / 0.10, 0, 1)
    weight *= np.clip((0.75 - net_speed) / 0.25, 0, 1)
    # At the noise floor, prefer a stable multi-frame estimate over the very
    # measurement that made the velocity inconsistent.
    noise = np.clip((instability - 0.70) / 0.10, 0, 1)
    strength = (weight * (1 - noise))[:, None] * (t >= 0)

    def adjust(bones):
        corrected = stabilize_bones(
            bones, motion, {**meta, "qv": instability}, body, visible, times
        )
        return corrected, hold, strength

    return adjust


def predict(motion, ctx, meta, weights, *, history=None, stamps=None):
    """Run stabilized inference with history and stamps, or the raw network for training."""
    if len(weights) != 5:
        raise ValueError("V2 inference requires a four-horizon checkpoint")
    if (history is None) != (stamps is None):
        raise ValueError("Stabilization requires both history and stamps")
    adjust = None if history is None else _stabilizer(motion, meta, history, stamps)
    raw = v1.equivariant_raw_forward(motion, ctx, weights[:4])
    logit = (ctx.astype("d") @ weights[4].astype("d")).astype("f")
    confidence = (1 / (1 + np.exp(-logit.astype("d")))).astype("f")
    return v1.reconstruct(raw, meta, confidence.transpose(0, 3, 1, 2), adjust)


def predict_single(history, stamps, weights, *, stabilize=True):
    options = dict(history=[history], stamps=[stamps]) if stabilize else {}
    return predict(*batch_features([history], [stamps]), weights, **options)[0]
