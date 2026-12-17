"""Pose features, V1 reference inference, and recorded and synthetic evaluation windows."""

import gzip
import json
import os
import zipfile
from pathlib import Path

os.environ.setdefault("OPENBLAS_NUM_THREADS", "1")
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
ROOT_JOINT = 9
FRAMES = 8
JOINTS = 19
DCT_MODES = 4
MOT_DIM = 14
CTX_DIM = 16
HIDDEN = 32
OUT_HORIZONS = 2
HORIZONS = np.array([2, 3])
LIMBS = ((16, 4), (17, 7), (11, 12), (14, 15))
FULL_ARMS = ((3, 16, 4), (6, 17, 7))
CMU_INDEX = (4, 2, 5, 6, 7, 8, 9, 10, 1, 0, 11, 12, 13, 15, 16, 17, 7, 10, 3)

PARENT = (18, 8, 1, 2, 16, 1, 5, 17, 9, -1, 9, 10, 11, 9, 13, 14, 3, 6, 1)
PARENT_SAFE = np.array([p if p >= 0 else ROOT_JOINT for p in PARENT], dtype=np.int32)
ROOT_FIRST = (9, 8, 1, 18, 0, 2, 3, 16, 4, 5, 6, 17, 7, 10, 11, 12, 13, 14, 15)
MIRROR_ARR = np.array(
    (0, 1, 5, 6, 7, 2, 3, 4, 8, 9, 13, 14, 15, 10, 11, 12, 17, 16, 18), dtype=np.int32
)
LIMB_ROOT = (-1, -1, -1, 2, 2, -1, 5, 5, -1, -1, -1, 10, 10, -1, 13, 13, 2, 5, -1)
REST_Y = np.array(
    (1, 1, 0, -1, -1, 0, -1, -1, 1, 0, 0, -1, -1, 0, -1, -1, -1, -1, 1), dtype=np.float32
)
DEFAULT_LEN = np.array(
    (
        0.10,
        0.22,
        0.19,
        0.28,
        0.07,
        0.19,
        0.28,
        0.07,
        0.16,
        0.00,
        0.14,
        0.41,
        0.40,
        0.14,
        0.41,
        0.40,
        0.25,
        0.25,
        0.11,
    ),
    dtype=np.float32,
)
GROUP_TRUNK = np.array(
    [1.0 if j in (0, 1, 8, 9, 18) else 0.0 for j in range(JOINTS)], dtype=np.float32
)
GROUP_PROX = np.array(
    [1.0 if j in (2, 5, 10, 13) else 0.0 for j in range(JOINTS)], dtype=np.float32
)
GROUP_MID = np.array([1.0 if j in (3, 6, 11, 14) else 0.0 for j in range(JOINTS)], dtype=np.float32)
GROUP_DIST = np.array(
    [1.0 if j in (4, 7, 12, 15, 16, 17) else 0.0 for j in range(JOINTS)], dtype=np.float32
)

RESIDUAL_CAP = np.float32(0.30)


def _build_dct_basis(frames=FRAMES):
    basis = np.zeros((DCT_MODES, frames), dtype=np.float32)
    for k in range(DCT_MODES):
        weight = np.sqrt(1.0 / frames) if k == 0 else np.sqrt(2.0 / frames)
        for t in range(frames):
            basis[k, t] = np.float32(weight * np.cos(np.pi * (2 * t + 1) * k / (2.0 * frames)))
    return basis


def _build_ancestor_matrix():
    mat = np.zeros((JOINTS, JOINTS), dtype=np.float32)
    for j in range(JOINTS):
        cur = j
        while cur != ROOT_JOINT and cur >= 0:
            mat[j, cur] = 1.0
            cur = PARENT[cur]
    return mat


DCT_BASIS = _build_dct_basis()
ANCESTOR_MAT = _build_ancestor_matrix()


def _norm3(vec):
    v = np.asarray(vec, dtype=np.float64)
    return np.sqrt(np.sum(v * v, axis=-1)).astype(np.float32)


def _to_body(vec, ux, uz):
    v = np.asarray(vec, dtype=np.float32)
    vx = v[..., 0].astype(np.float64)
    vz = v[..., 2].astype(np.float64)
    ux64, uz64 = np.asarray(ux, dtype=np.float64), np.asarray(uz, dtype=np.float64)
    out = np.empty_like(v, dtype=np.float32)
    out[..., 0] = (vx * ux64 + vz * uz64).astype(np.float32)
    out[..., 1] = v[..., 1]
    out[..., 2] = (-vx * uz64 + vz * ux64).astype(np.float32)
    return out


def _from_body(vec, ux, uz):
    v = np.asarray(vec, dtype=np.float32)
    vx = v[..., 0].astype(np.float64)
    vz = v[..., 2].astype(np.float64)
    ux64, uz64 = np.asarray(ux, dtype=np.float64), np.asarray(uz, dtype=np.float64)
    out = np.empty_like(v, dtype=np.float32)
    out[..., 0] = (vx * ux64 - vz * uz64).astype(np.float32)
    out[..., 1] = v[..., 1]
    out[..., 2] = (vx * uz64 + vz * ux64).astype(np.float32)
    return out


def manifold_features(points, stamps, *, trajectories=False):
    """Extract equivariant motion & context tensors matching PoseResidualMlp.cs in float32."""
    pts = np.asarray(points, dtype=np.float64)
    finite_joint = np.isfinite(pts).all(axis=2)
    root_ok = finite_joint[:, ROOT_JOINT]
    vis = root_ok[:, None] & finite_joint

    pts_mm = np.where(np.isfinite(pts), pts * 1000.0, 0.0).astype(np.float32)
    root_mm = np.where(root_ok[:, None], pts_mm[:, ROOT_JOINT], np.float32(0.0))
    rel = np.where(
        vis[:, :, None], (pts_mm - root_mm[:, None, :]) * np.float32(0.001), np.float32(0.0)
    ).astype(np.float32)

    if root_ok.any():
        z_vals = (pts_mm[root_ok, ROOT_JOINT, 2] * np.float32(0.001)).astype(np.float64)
        z_root = float(np.clip(np.mean(z_vals), 1.2, 4.5))
    else:
        z_root = 2.2
    depth_factor = np.float32(np.clip((z_root / 2.2) ** 2 - 1.0, -0.6, 2.5))

    seen_any = vis.any(axis=0)
    first_seen = np.where(seen_any, np.argmax(vis, axis=0), -1).astype(np.int32)
    last_seen = np.where(seen_any, (FRAMES - 1) - np.argmax(vis[::-1], axis=0), -1).astype(np.int32)

    raw_bone_len = np.zeros(JOINTS, dtype=np.float32)
    for j in range(JOINTS):
        if j == ROOT_JOINT:
            continue
        p = PARENT[j]
        both = vis[:, j] & vis[:, p]
        if not both.any():
            continue
        d = _norm3(rel[both, j] - rel[both, p])
        good = (d > np.float32(0.015)) & (d < np.float32(0.95))
        if good.any():
            raw_bone_len[j] = np.float32(np.sum(d[good].astype(np.float64)) / int(good.sum()))
    bone_len = np.where(
        raw_bone_len > np.float32(0.0), raw_bone_len, raw_bone_len[MIRROR_ARR]
    ).astype(np.float32)

    carried = np.zeros((FRAMES, JOINTS, 3), dtype=np.float32)
    any_root = bool(first_seen[ROOT_JOINT] >= 0)
    for j in ROOT_FIRST:
        if j == ROOT_JOINT or first_seen[j] < 0:
            continue
        p = PARENT[j]
        parent_seen = bool(first_seen[p] >= 0)
        length = bone_len[j]
        t_first = int(first_seen[j])
        carried[t_first, j] = rel[t_first, j]
        for t in range(t_first + 1, FRAMES):
            if vis[t, j]:
                carried[t, j] = rel[t, j]
                continue
            cur = (
                carried[t - 1, j] + (carried[t, p] - carried[t - 1, p])
                if parent_seen
                else carried[t - 1, j].copy()
            )
            if parent_seen and length > np.float32(0.015):
                bone = cur - carried[t, p]
                norm = _norm3(bone)
                if norm > np.float32(1e-6):
                    cur = carried[t, p] + bone * np.float32(length / norm)
            carried[t, j] = cur
        for t in range(t_first - 1, -1, -1):
            cur = (
                carried[t + 1, j] + (carried[t, p] - carried[t + 1, p])
                if parent_seen
                else carried[t + 1, j].copy()
            )
            if parent_seen and length > np.float32(0.015):
                bone = cur - carried[t, p]
                norm = _norm3(bone)
                if norm > np.float32(1e-6):
                    cur = carried[t, p] + bone * np.float32(length / norm)
            carried[t, j] = cur

    lat_x, lat_z = 0.0, 0.0
    if first_seen[2] >= 0 and first_seen[5] >= 0:
        lat_x += float(
            np.sum(carried[:, 2, 0].astype(np.float64) - carried[:, 5, 0].astype(np.float64))
        )
        lat_z += float(
            np.sum(carried[:, 2, 2].astype(np.float64) - carried[:, 5, 2].astype(np.float64))
        )
    if first_seen[10] >= 0 and first_seen[13] >= 0:
        lat_x += float(
            np.sum(carried[:, 10, 0].astype(np.float64) - carried[:, 13, 0].astype(np.float64))
        )
        lat_z += float(
            np.sum(carried[:, 10, 2].astype(np.float64) - carried[:, 13, 2].astype(np.float64))
        )
    lat_norm = float(np.sqrt(lat_x * lat_x + lat_z * lat_z))
    ux = np.float32(lat_x / lat_norm) if lat_norm > 1e-4 else np.float32(1.0)
    uz = np.float32(lat_z / lat_norm) if lat_norm > 1e-4 else np.float32(0.0)

    body_carried = np.zeros_like(carried)
    seen_mask = first_seen >= 0
    if seen_mask.any():
        body_carried[:, seen_mask] = _to_body(carried[:, seen_mask], ux, uz)

    for j in ROOT_FIRST[1:]:
        if first_seen[j] >= 0 or not any_root:
            continue
        p = PARENT[j]
        m = int(MIRROR_ARR[j])
        mp = PARENT[m]
        length = bone_len[j] if bone_len[j] > np.float32(0.015) else DEFAULT_LEN[j]
        grav = np.array([0.0, np.float32(REST_Y[j] * length), 0.0], dtype=np.float32)
        can_mirror = m != j and first_seen[m] >= 0 and mp >= 0 and first_seen[mp] >= 0
        for t in range(FRAMES):
            if can_mirror:
                bm = body_carried[t, m] - body_carried[t, mp]
                refl = np.array([-bm[0], bm[1], bm[2]], dtype=np.float32)
                blend = (
                    np.float32(0.65) * refl + np.float32(0.35) * grav
                    if REST_Y[j] != np.float32(0.0)
                    else refl
                )
                n = _norm3(blend)
                offset = blend * np.float32(length / n) if n > np.float32(1e-6) else grav
                body_carried[t, j] = body_carried[t, p] + offset
            else:
                body_carried[t, j] = body_carried[t, p] + grav

    anchor = body_carried[-1].copy()
    tree_anchor_cam = _from_body(anchor, ux, uz)

    local_bone = np.zeros_like(body_carried)
    non_root = np.arange(JOINTS) != ROOT_JOINT
    local_bone[:, non_root] = body_carried[:, non_root] - body_carried[:, PARENT_SAFE[non_root]]

    dp = (body_carried - anchor[None, :, :]).astype(np.float64)
    dl = (local_bone - local_bone[-1:, :, :]).astype(np.float64)
    dct_pelvis = np.einsum("kt,tjc->kjc", DCT_BASIS.astype(np.float64), dp).astype(np.float32)
    dct_local = np.einsum("kt,tjc->kjc", DCT_BASIS.astype(np.float64), dl).astype(np.float32)

    mot = np.zeros((JOINTS, 3, MOT_DIM), dtype=np.float32)
    for j in range(JOINTS):
        ps = PARENT_SAFE[j]
        mot[j, :, 0:4] = dct_pelvis[:, j, :].T * np.float32(10.0)
        mot[j, :, 4:8] = dct_local[:, j, :].T * np.float32(10.0)
        mot[j, :, 8:12] = dct_pelvis[:, ps, :].T * np.float32(10.0)
        mot[j, :, 12] = (body_carried[6, j, :] - anchor[j, :]) * np.float32(15.0)
        mot[j, :, 13] = (body_carried[5, j, :] - anchor[j, :]) * np.float32(10.0)

    stamps64 = np.asarray(stamps, dtype=np.float64)
    t_end = np.float32(stamps64[-1])
    cadence = np.float32(
        np.clip(((float(stamps64[-1]) - float(stamps64[0])) / (7.0 / 30.0)) - 1.0, -0.5, 1.5)
    )
    cam_axis = np.array([abs(float(uz)), 0.0, abs(float(ux))], dtype=np.float32)

    ctx = np.zeros((JOINTS, 3, CTX_DIM), dtype=np.float32)
    obs_gate = np.zeros(JOINTS, dtype=np.float32)
    for j in range(JOINTS):
        p = PARENT[j]
        cf = np.float32(0.0)
        if j != ROOT_JOINT and p != ROOT_JOINT:
            b1, b0 = local_bone[-1, j], local_bone[-1, p]
            n1, n0 = _norm3(b1), _norm3(b0)
            if n1 > np.float32(1e-4) and n0 > np.float32(1e-4):
                dot = (
                    float(b1[0]) * float(b0[0])
                    + float(b1[1]) * float(b0[1])
                    + float(b1[2]) * float(b0[2])
                )
                cf = np.clip(
                    np.float32(dot / (float(n1) * float(n0))),
                    np.float32(-1.0),
                    np.float32(1.0),
                )

        lr = LIMB_ROOT[j]
        ext_ratio = np.float32(0.0)
        rad_out = np.float32(0.0)
        if lr >= 0:
            if lr == 2:
                clen = (
                    float(bone_len[3])
                    + float(bone_len[16])
                    + (float(bone_len[4]) if j == 4 else 0.0)
                )
            elif lr == 5:
                clen = (
                    float(bone_len[6])
                    + float(bone_len[17])
                    + (float(bone_len[7]) if j == 7 else 0.0)
                )
            elif lr == 10:
                clen = float(bone_len[11]) + float(bone_len[12])
            else:
                clen = float(bone_len[14]) + float(bone_len[15])
            span = anchor[j] - anchor[lr]
            dist = float(_norm3(span))
            if clen > 0.10 and dist > 1e-4:
                ext_ratio = np.float32(np.clip(dist / clen, 0.0, 1.2))
                v_tr = -dct_pelvis[1, j]
                rad_dot = (
                    float(v_tr[0]) * float(span[0])
                    + float(v_tr[1]) * float(span[1])
                    + float(v_tr[2]) * float(span[2])
                ) / dist
                rad_out = np.float32(np.clip(rad_dot * 12.0, -2.0, 2.0))

        if last_seen[j] >= 0:
            miss = np.clip(
                np.float32(t_end - np.float32(stamps64[last_seen[j]])),
                np.float32(0.0),
                np.float32(0.5),
            )
            if j != ROOT_JOINT:
                obs_gate[j] = np.clip(
                    np.float32(np.float32(1.0) - (miss - np.float32(0.10)) / np.float32(0.22)),
                    np.float32(0.0),
                    np.float32(1.0),
                )
        else:
            miss = np.float32(0.5)

        lf = np.float32(np.clip(float(_norm3(dct_pelvis[1, j])) * 12.0, 0.0, 3.0))
        accel = body_carried[7, j] - np.float32(2.0) * body_carried[6, j] + body_carried[5, j]
        hf = np.float32(np.clip(float(_norm3(accel)) * 15.0, 0.0, 3.0))

        for c in range(3):
            ctx[j, c] = np.array(
                [
                    np.float32(1.0),
                    np.float32(1.0 if vis[7, j] else 0.0),
                    np.float32(1.0 if vis[6, j] else 0.0),
                    miss * np.float32(4.0),
                    cf,
                    ext_ratio,
                    rad_out,
                    lf,
                    hf,
                    depth_factor,
                    cam_axis[c],
                    cadence,
                    GROUP_TRUNK[j],
                    GROUP_PROX[j],
                    GROUP_MID[j],
                    GROUP_DIST[j],
                ],
                dtype=np.float32,
            )

    meta = {
        "anchor": anchor,
        "tree_anchor_cam": tree_anchor_cam,
        "bone_len": bone_len,
        "ever_seen": first_seen >= 0,
        "vis_last": vis[-1].copy(),
        "obs_gate": obs_gate,
        "ux": ux,
        "uz": uz,
    }
    if trajectories:
        meta.update(body=body_carried, visible=vis)
    return mot, ctx, meta


def equivariant_raw_forward(mot, ctx, weights):
    """Bit-exact float64-accumulated, float32-rounded forward pass matching PoseResidualMlp.cs."""
    w_mot, w_ctx, b_ctx, v_out = weights
    sum_m = (mot.astype(np.float64) @ w_mot.astype(np.float64)).astype(np.float32)
    hm = np.tanh(sum_m.astype(np.float64)).astype(np.float32)

    sum_c = (ctx.astype(np.float64) @ w_ctx.astype(np.float64) + b_ctx.astype(np.float64)).astype(
        np.float32
    )
    pre_c = np.float32(0.5) * sum_c
    gc = np.float32(1.0) + np.tanh(pre_c.astype(np.float64)).astype(np.float32)
    z = (hm * gc).astype(np.float32)

    raw_last = (z.astype(np.float64) @ v_out.astype(np.float64)).astype(np.float32)
    if mot.ndim == 3:
        return np.transpose(raw_last, (2, 0, 1))
    return np.transpose(raw_last, (0, 3, 1, 2))


def manifold_predict_single(points, stamps, weights):
    """Single-window prediction in camera pelvis-relative metres matching PoseResidualMlp.cs."""
    mot, ctx, meta = manifold_features(points, stamps)
    raw = equivariant_raw_forward(mot, ctx, weights)
    anchor = meta["anchor"]
    bone_len = meta["bone_len"]
    ever_seen = meta["ever_seen"]
    vis_last = meta["vis_last"]
    obs_gate = meta["obs_gate"]
    ux, uz = meta["ux"], meta["uz"]

    pred_cam = np.zeros((OUT_HORIZONS, JOINTS, 3), dtype=np.float32)
    for hz in range(OUT_HORIZONS):
        pred_body = np.zeros((JOINTS, 3), dtype=np.float32)
        for j in ROOT_FIRST[1:]:
            p = PARENT[j]
            b_anc = anchor[j] - anchor[p]
            g = obs_gate[j]
            if g > np.float32(0.0):
                u = np.tanh((raw[hz, j] / RESIDUAL_CAP).astype(np.float64)).astype(np.float32)
                res = RESIDUAL_CAP * u * g
            else:
                res = np.zeros(3, dtype=np.float32)
            b_new = b_anc + res
            length = bone_len[j]
            if length > np.float32(0.015) and ever_seen[j] and ever_seen[p]:
                norm = _norm3(b_new)
                if norm > np.float32(1e-6):
                    target_len = (
                        length
                        if not vis_last[j]
                        else np.clip(norm, np.float32(0.95) * length, np.float32(1.05) * length)
                    )
                    b_new = b_new * np.float32(target_len / norm)
            pred_body[j] = pred_body[p] + b_new
        pred_cam[hz] = _from_body(pred_body, ux, uz)
    return pred_cam


def manifold_predict_batch(mot_batch, ctx_batch, metas, weights):
    """Vectorized batch inference matching manifold_predict_single across N windows."""
    raw = equivariant_raw_forward(mot_batch, ctx_batch, weights)
    return reconstruct(raw, metas)


def reconstruct(raw, metas, confidence=None, bone_filter=None):
    """Project local residuals and compose camera-space poses for any horizon count."""
    n, horizons = raw.shape[:2]
    anchor = metas["anchor"]
    bone_len = metas["bone_len"]
    ever_seen = metas["ever_seen"]
    vis_last = metas["vis_last"]
    obs_gate = metas["obs_gate"]
    ux, uz = metas["ux"], metas["uz"]

    b_anc = anchor - anchor[:, PARENT_SAFE]
    b_anc[:, ROOT_JOINT] = np.float32(0.0)

    g = obs_gate[:, None, :, None]
    u = np.tanh((raw / RESIDUAL_CAP).astype(np.float64)).astype(np.float32)
    res = np.where(g > np.float32(0.0), RESIDUAL_CAP * u * g, np.float32(0.0)).astype(np.float32)
    if confidence is not None:
        res *= confidence
    res[:, :, ROOT_JOINT] = np.float32(0.0)

    b_new = (b_anc[:, None] + res).astype(np.float32)
    proj_mask = (bone_len > np.float32(0.015)) & ever_seen & ever_seen[:, PARENT_SAFE]
    proj_mask[:, ROOT_JOINT] = False

    if bone_filter is not None:
        b_new, hold, strength = bone_filter(b_new)
    pred_body = np.zeros((n, horizons, JOINTS, 3), dtype=np.float32)
    for j in ROOT_FIRST[1:]:
        p = PARENT[j]
        parent = pred_body[:, :, p]
        bone = b_new[:, :, j]
        if bone_filter is not None:
            # Retreat towards the last observation in pelvis space. Project AFTER
            # subtracting the predicted parent so that the constraint still holds.
            bone = bone + (hold[:, None, j] - parent - bone) * strength[:, None, j, None]
        norm = _norm3(bone)
        length = bone_len[:, None, j]
        target = np.where(vis_last[:, None, j], np.clip(norm, 0.95 * length, 1.05 * length), length)
        scale = np.where(proj_mask[:, None, j] & (norm > 1e-6), target / np.maximum(norm, 1e-6), 1)
        pred_body[:, :, j] = parent + bone * scale[..., None]

    vx = pred_body[..., 0].astype(np.float64)
    vz = pred_body[..., 2].astype(np.float64)
    ux64 = ux[:, None, None].astype(np.float64)
    uz64 = uz[:, None, None].astype(np.float64)
    pred_cam = np.empty_like(pred_body)
    pred_cam[..., 0] = (vx * ux64 - vz * uz64).astype(np.float32)
    pred_cam[..., 1] = pred_body[..., 1]
    pred_cam[..., 2] = (vx * uz64 + vz * ux64).astype(np.float32)
    return pred_cam


def sdk_order(points):
    """Map canonical19 to SDK coordinates. The two hand centres are synthetic."""
    p = np.asarray(points, dtype=np.float32)[:, CMU_INDEX] * [-1, 1, -1]
    for hand, wrist, elbow in ((4, 16, 3), (7, 17, 6)):
        arm = p[:, wrist] - p[:, elbow]
        p[:, hand] += 0.07 * arm / np.maximum(1e-6, np.linalg.norm(arm, axis=1, keepdims=True))
    return p


def _stack_metas(meta_list):
    keys = (
        "anchor",
        "tree_anchor_cam",
        "bone_len",
        "ever_seen",
        "vis_last",
        "obs_gate",
        "ux",
        "uz",
    )
    return {k: np.asarray([m[k] for m in meta_list]) for k in keys}


def _windows_from_series(label, series):
    ts = np.array(sorted(series))
    p = np.array([series[t] for t in ts])
    for anchor in range(7, len(ts), 4):
        ix = np.arange(anchor - 7, anchor + 1)
        target_time = ts[anchor] + HORIZONS / 30
        hi = np.searchsorted(ts, target_time)
        if hi[-1] >= len(ts) or np.diff(ts[ix[0] : hi[-1] + 1]).max() > 0.105:
            continue
        if not np.isfinite(p[ix, ROOT_JOINT]).all():
            continue
        mix = ((target_time - ts[hi - 1]) / (ts[hi] - ts[hi - 1]))[:, None, None]
        truth = (1 - mix) * p[hi - 1] + mix * p[hi]
        truth -= truth[:, ROOT_JOINT : ROOT_JOINT + 1].copy()
        for limb in LIMBS:
            n = 1 + ((anchor // 4) % 2)
            if not np.isfinite(p[anchor - n : anchor + 1, limb]).all():
                continue
            history = p[ix].copy()
            history[-n:, limb, :] = np.nan
            yield label, history, ts[ix], truth, limb


def dual_capture_series(capture_path):
    """Read separate camera/person time series from a body-frames.jsonl.gz or .zip."""
    people = {}

    def _consume(lines):
        for line in lines:
            if not line.strip():
                continue
            pkt = json.loads(line)
            cam = pkt.get("camera", "cam")
            frame = pkt.get("frame") or {}
            bodies = frame.get("bodies") or []
            if not bodies:
                continue
            ts_ms = frame.get("timestampMs")
            stamp = float(ts_ms) * 1e-3 if ts_ms is not None else float(pkt["host_us"]) * 1e-6
            for body in bodies:
                if body.get("status") not in (2, 3):
                    continue
                key = (cam, body.get("id"))
                series = people.setdefault(key, {})
                if stamp in series:
                    continue
                arr = np.full((19, 3), np.nan)
                for j in body.get("joints") or []:
                    jtype = int(j["type"])
                    pos = j.get("position") or {}
                    xyz = np.array([float(pos["x"]), float(pos["y"]), float(pos["z"])]) / 1000.0
                    ok = int(j.get("status", 0)) == 2 and np.isfinite(xyz).all()
                    if ok and 0.2 < xyz[2] < 8.0:
                        arr[jtype] = xyz
                series[stamp] = arr

    capture_path = Path(capture_path)
    if zipfile.is_zipfile(capture_path):
        with zipfile.ZipFile(capture_path) as zf:
            member = next(n for n in zf.namelist() if n.endswith("body-frames.jsonl.gz"))
            with gzip.open(zf.open(member), "rt", encoding="utf-8") as stream:
                _consume(stream)
    else:
        with gzip.open(capture_path, "rt", encoding="utf-8") as stream:
            _consume(stream)

    for (cam, _body_id), series in sorted(people.items()):
        yield cam, series


def dual_capture_windows(capture_path):
    for cam, series in dual_capture_series(capture_path):
        yield from _windows_from_series(cam, series)


def validation_mpjpe(err, weights):
    """Average over all scored joints and horizons, with masked joint weighting."""
    return float(np.average(err, weights=np.broadcast_to(weights, err.shape)))


def mpjpe(errors, use):
    return round(float(1000 * errors[use].mean()), 2) if use.any() else None


def occlusion_frames(seed, noise_mm, *, fast=False):
    """Return the same SDK observations and clean labels for windows and continuous replay."""
    from dollfight.pipeline import load_clip, make_run

    config = {"source": "occlusion", "seed": seed, "noise_mm": noise_mm, "dropout": 0}
    clip = load_clip("occlusion")
    truth = sdk_order(clip["points"])
    fps = clip["fps"]
    stamps = np.arange(len(truth)) / fps
    if fast:
        # Reproduce only make_run's observation stage for noise sweeps. Round
        # exactly as the raw frame serializer does, before changing joint order.
        clean = clip["points"]
        sigma = np.clip(float(noise_mm), 0, 80) / 1000
        noisy = clean + np.random.default_rng(seed).normal(0, sigma, clean.shape)
        raw = np.fromiter((round(float(x), 5) for x in noisy.flat), dtype=float).reshape(
            clean.shape
        )
        raw[(stamps > 1.5) & (stamps < 2.1), 6:8] = np.nan
        raw[(stamps > 8.8) & (stamps < 9.1), 16:18] = np.nan
    else:
        run = make_run(config)
        raw = np.array(
            [
                [xyz if xyz is not None else [np.nan] * 3 for xyz in frame["raw"]]
                for frame in run["frames"]
            ]
        )
    observed = sdk_order(raw)
    observed[:, :, 2] += 2.5  # Place the synthetic actor in SDK camera space.
    return observed, truth, stamps, {"config": config, "fps": fps}


def occlusion_masks(observed):
    """Ignore the pelvis and the two hand centres synthesized by sdk_order."""
    visible = np.isfinite(observed).all(-1)
    last_seen = np.maximum.accumulate(
        np.where(visible, np.arange(len(observed))[:, None], -1), axis=0
    )
    physical = np.ones(19, dtype=bool)
    physical[[4, 7, ROOT_JOINT]] = False
    return ~visible & physical, last_seen, physical


def named_occlusion(seed=42, noise_mm=5, *, fast=False):
    observed, truth, stamps, info = occlusion_frames(seed, noise_mm, fast=fast)
    hidden_joints, last_seen, physical = occlusion_masks(observed)
    windows, masked, expired = [], [], []
    for anchor in range(7, len(truth) - max(HORIZONS)):
        missing = hidden_joints[anchor]
        if not missing.any():
            continue
        future = anchor + HORIZONS
        target = truth[future] - truth[future, ROOT_JOINT : ROOT_JOINT + 1]
        history = slice(anchor - 7, anchor + 1)
        windows.append(
            ("occlusion", observed[history], stamps[history], target, np.where(missing)[0])
        )
        hidden = missing & hidden_joints[future]
        age = (future[:, None] - last_seen[anchor]) / info["fps"]
        masked.append(hidden)
        expired.append(hidden & (age > 0.18))
    masks = {
        "body_during_occlusion": np.broadcast_to(physical, (len(windows), 2, 19)),
        "masked_at_anchor_and_target": np.array(masked),
        "masked_beyond_180ms": np.array(expired),
    }
    return windows, masks, {**info, "windows": len(windows)}
