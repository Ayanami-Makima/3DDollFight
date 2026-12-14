"""Bake the selection actors from the project's CMU takes. Run with the project venv."""

import json
import sys
import uuid
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src"))


OUT = ROOT / "unity/Assets/StreamingAssets/DollFight/Interface"
# Character id, optical session, in / out at 30 Hz. Keep complete anticipation and recovery.
TAKES = {
    "tripo-b9e9ce29": ("boxing", 124, 251),
    "team": ("front_kick", 56, 184),
    "nozomi": ("lunge_punch", 91, 216),
    "mizore": ("knife_guard", 72, 184),
}


def bake(actor, name, start, end):
    from dollfight.animation_export import export_animation
    from dollfight.kinematics import quaternion, swing_rotation
    from dollfight.pipeline import make_run

    run = make_run(dict(source="cmu_" + name, noise_mm=0, cutoff=4.2))
    for frame in run["frames"]:
        frame["action_timing"] = frame.get("action_timing") or {}
    clip = export_animation(run)
    frames = clip["frames"][start:end]
    assert len(frames) == end - start and clip["fps"] == 30
    # Different takes begin at different points on the studio floor. Normalize
    # only horizontal origin. The source vertical motion and timing are kept.
    # The showroom camera follows the pelvis horizontally. Remove accumulated
    # floor travel before blending two successive planted stances. Never blend
    # the end of a two-metre advance back to the origin in half a second.
    points = np.asarray(
        json.loads((ROOT / f"data/samples/cmu_{name}.json").read_text(encoding="utf-8"))["points"]
    )[start:end]
    rest = np.asarray([list(r.values()) for r in clip["rest"]])
    if name == "front_kick":
        # A straightening leg has no stable bend-plane normal. Transfer the
        # measured segment direction without adding twist from a vanishing pole.
        # Inherit roll down the leg instead of using world-up for a vertical toe.
        for f, p in zip(frames, points, strict=True):
            for thigh in (11, 15):
                basis = np.eye(3)
                for bone in range(thigh, thigh + 3):
                    src = basis @ (rest[bone + 1] - rest[bone])
                    basis = swing_rotation(src, p[bone + 1] - p[bone]) @ basis
                    f["rotations"][bone] = dict(
                        zip("xyzw", map(float, quaternion(basis)), strict=True)
                    )
                f["rotations"][thigh + 3] = f["rotations"][thigh + 2].copy()
    origin = frames[0]["root"].copy()
    overlap = 19
    drift = {axis: frames[-overlap]["root"][axis] - origin[axis] for axis in ("x", "z")}
    for index, frame in enumerate(frames):
        frame["time"] = index / 30
        for axis in ("x", "z"):
            frame["root"][axis] -= origin[axis] + drift[axis] * index / (len(frames) - overlap)
        frame["handClose"] = 0.12 if name == "knife_guard" else 0.84
    # Close the loop in a planted guard. Normalized shortest-arc quaternion
    # interpolation avoids the 360-degree discontinuity at a sign change.
    for i in range(overlap):
        a, b = frames[-overlap + i], frames[i]
        t = i / (overlap - 1)
        k = t * t * (3 - 2 * t)
        for axis in "xyz":
            b["root"][axis] = (1 - k) * a["root"][axis] + k * b["root"][axis]
        for j, (one, two) in enumerate(zip(a["rotations"], b["rotations"], strict=True)):
            v, w = np.array(list(one.values())), np.array(list(two.values()))
            q = v * (1 - k) + (w if v @ w > 0 else -w) * k
            b["rotations"][j] = dict(zip("xyzw", q / np.linalg.norm(q), strict=True))
    clip["frames"] = frames[:-overlap]
    # Symmetric three-sample filter wraps across the seam. It has no time lag.
    q = np.array([[list(r.values()) for r in f["rotations"]] for f in clip["frames"]])
    smoothed = 2 * q
    for side in (-1, 1):
        adj = np.roll(q, side, axis=0)
        smoothed += adj * np.where((adj * q).sum(2, keepdims=True) < 0, -1, 1)
    q = smoothed / np.linalg.norm(smoothed, axis=2, keepdims=True)
    angles = 2 * np.degrees(np.arccos(np.abs((np.roll(q, 1, 0) * q).sum(2)).clip(0, 1)))
    print("Max step / seam (degrees)", round(angles.max(), 2), round(angles[0].max(), 2))
    if not np.isfinite(angles).all() or angles.max() > 55 or angles[0].max() > 12:
        raise ValueError("Review the motion continuity for " + actor)
    for f, pose in zip(clip["frames"], q, strict=True):
        f["rotations"] = [dict(zip("xyzw", map(float, r), strict=True)) for r in pose]
    output = OUT / (actor + ".json")
    output.write_text(json.dumps(clip, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    meta = output.with_suffix(".json.meta")
    if not meta.exists():
        meta.write_text(f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n", encoding="utf-8")
    print(actor, name, len(clip["frames"]))


if __name__ == "__main__":
    for key, take in TAKES.items():
        bake(key, *take)
