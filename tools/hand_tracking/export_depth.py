"""Export a self-contained F2 take. Only reads saved measurements, never opens a sensor."""

import csv
import json
import struct
import subprocess
import sys
import traceback
import wave
import zlib
from collections import deque
from pathlib import Path

import cv2
import numpy as np


def read_depth(stream, offset):
    """One independent raw DEFLATE stream per 640 x 480 uint16 frame."""
    stream.seek(offset)
    decoder = zlib.decompressobj(-15)
    data = bytearray()
    while not decoder.eof:
        part = stream.read(65536)
        if not part:
            raise ValueError(f"Incomplete depth record at {offset}")
        data.extend(decoder.decompress(part))
        if len(data) > 640 * 480 * 2:
            raise ValueError("Invalid depth frame size")
    return np.frombuffer(data, "<u2").reshape(480, 640)


def audio(folder, meta, log):
    rate = meta["audioRate"]
    if not (folder / "mix.bin").stat().st_size or rate < 1:
        return []
    path = folder / "audio.wav"
    # Align the first block to the capture clock, then follow the audio sample
    # clock. Only re-anchor on discontinuities such as a scene reload.
    cursor = 0
    with (folder / "mix.bin").open("rb") as source, wave.open(str(path), "wb") as dest:
        dest.setparams((2, 2, rate, 0, "NONE", "PCM"))
        while head := source.read(16):
            at, channels, size = struct.unpack("<qii", head)
            data = np.frombuffer(source.read(size), "<f4").reshape(-1, channels)
            if channels == 1:
                data = np.repeat(data, 2, axis=1)
            pos = round((at - meta["start"]) * rate / meta["hz"])
            if pos - cursor > rate * 0.08 or (not cursor and pos > 0):
                dest.writeframesraw(bytes((pos - cursor) * 4))
                cursor = pos
            if cursor - pos > rate * 0.08:
                data = data[cursor - pos :]
            dest.writeframesraw((np.clip(data[:, :2], -1, 1) * 32767).astype("<i2").tobytes())
            cursor += len(data)
    print("Game mix samples", cursor, file=log, flush=True)
    return ["-i", str(path), "-map", "0:v", "-map", "1:a", "-c:a", "aac", "-b:a", "192k"]


def remux(folder, meta, cmd, log):
    raw = folder / "game-video.mp4"
    if not raw.exists() and (folder / "game.mp4").exists():
        return
    output = folder / "game.tmp.mp4"
    mix = audio(folder, meta, log)
    subprocess.run(
        cmd + ["-i", str(raw), *mix, "-c:v", "copy", "-movflags", "+faststart", str(output)],
        stderr=log,
        check=True,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    output.replace(folder / "game.mp4")
    if mix:
        (folder / "audio.wav").unlink()
    raw.unlink()


TEXT = (246, 241, 233)
MUTED = (184, 170, 151)
ACCENT = [(102, 169, 255), (237, 209, 79)]
BASE = (26, 19, 15)
EDGES = [
    (0, 18),
    (18, 1),
    (1, 8),
    (8, 9),
    (1, 2),
    (2, 3),
    (3, 16),
    (1, 5),
    (5, 6),
    (6, 17),
    (9, 10),
    (10, 11),
    (11, 12),
    (9, 13),
    (13, 14),
    (14, 15),
]
LUT = cv2.applyColorMap(np.arange(255, -1, -1, dtype=np.uint8), cv2.COLORMAP_TURBO)[:, 0]
DEPTH_COLORS = LUT[np.clip((np.arange(65536) - 500) * 255 // 3500, 0, 255)]
DEPTH_COLORS[0] = (10, 8, 6)
DEPTH_COLORS[32768:] = (10, 8, 6)


def label(dst, s, x, y, scale=0.65, color=TEXT, weight=1):
    cv2.putText(dst, str(s), (x, y), cv2.FONT_HERSHEY_SIMPLEX, scale, color, weight, cv2.LINE_AA)


def describe(p, meta, frame):
    body = (p.get("body") or {}) if p.get("haveBodyFrame") else {}
    person = (body.get("bodies") or [{}])[0]
    joints = {j["type"]: j for j in person.get("joints", [])}
    avatar = p.get("avatar") or []
    row = dict(
        character=p["character"],
        tracked=int(p["tracked"]),
        session=body.get("session"),
        body_id=person.get("id"),
        sequence=body.get("sequence"),
        body_frame=body.get("sourceFrame"),
        body_ms=body.get("timestampMs"),
        depth_index=p["depthIndex"],
        depth_offset=p["depthOffset"],
        depth_game_delta_ms=round((frame["qpc"] - p["depthQpc"]) * 1000 / meta["hz"], 3)
        if p["depthQpc"]
        else None,
        step_forward_m=round(p["step"]["y"], 5) if p["tracked"] else None,
        step_gain=round(p["gain"], 3),
        simulated=int(body.get("simulated", False)),
    )
    for k, name in (
        (9, "hip"),
        (12, "left_ankle"),
        (15, "right_ankle"),
        (16, "left_wrist"),
        (17, "right_wrist"),
        (2, "left_shoulder"),
        (5, "right_shoulder"),
    ):
        j = joints.get(k, {})
        row[name + "_status"] = j.get("status", 0)
        for axis in "xyz":
            row[name + "_" + axis + "_mm"] = (
                round(j["position"][axis], 2) if j.get("status") else None
            )
    for k, name in (
        (0, "hip"),
        (5, "left_shoulder"),
        (7, "left_wrist"),
        (8, "right_shoulder"),
        (10, "right_wrist"),
    ):
        for axis in "xyz":
            row["unity_" + name + "_" + axis] = (
                round(avatar[k][axis], 5) if k < len(avatar) else None
            )
    return row, joints


def depth_view(dst, index, row, joints, source, cache):
    x, y = 1460, 64 + 466 * index
    color = ACCENT[index]
    pos = row["depth_offset"]
    status = "DEPTH" if pos >= 0 else "JOINTS ONLY" if joints else "NO DATA"
    if row["simulated"]:
        status = "TEST / " + status
    label(dst, "P" + str(index + 1), x, y - 19, 0.82, color, 2)
    label(dst, status, x + 55, y - 19, 0.58)
    hip = row["hip_z_mm"]
    label(dst, "HIP Z  " + (f"{hip:.0f} mm" if hip else "--"), x + 245, y - 19, 0.62, color, 2)
    panel = dst[y : y + 330, x : x + 440]
    if pos >= 0:
        if cache[index][0] != pos:
            raw = read_depth(source, pos)
            small = cv2.resize(raw, (440, 330), interpolation=cv2.INTER_NEAREST)
            cache[index] = (pos, DEPTH_COLORS[small])
        panel[:] = cache[index][1]
    else:
        panel[:] = (17, 12, 9)
    # Project only actual depth-grid coordinates, never UVC preview pixels.
    points = {}
    for k, j in joints.items():
        if j["status"] != 2:
            continue
        d = j.get("depth") or {}
        if d.get("ok") and 0 <= d["x"] < 640 and 0 <= d["y"] < 480:
            points[k] = (round(d["x"] * 440 / 640), round(d["y"] * 330 / 480))
        elif pos < 0 and j["position"]["z"] > 0:
            # Skeleton-only fallback. This is a schematic, not a depth image.
            v = j["position"]
            points[k] = (round(220 + 390 * v["x"] / v["z"]), round(165 - 390 * v["y"] / v["z"]))
    for u, v in EDGES:
        if u in points and v in points:
            cv2.line(panel, points[u], points[v], (35, 24, 18), 3, cv2.LINE_AA)
            cv2.line(panel, points[u], points[v], TEXT, 1, cv2.LINE_AA)
    for j in (9, 16, 17):
        if j in points:
            cv2.circle(panel, points[j], 7, BASE, -1, cv2.LINE_AA)
            cv2.circle(panel, points[j], 5, color, -1, cv2.LINE_AA)

    def wrist(side):
        n = row[side + "_wrist_z_mm"]
        return f"{n:.0f}" if n and row[side + "_wrist_status"] == 2 else "--"

    label(
        dst,
        "WRIST Z   L " + wrist("left") + "    R " + wrist("right") + " mm",
        x,
        y + 364,
        0.61,
        MUTED,
    )


def graph(dst, samples, x, y, width, title, color, span):
    mid = y + 56
    cv2.line(dst, (x, mid), (x + width, mid), (74, 61, 52), 1)
    label(dst, title, x, y, 0.62, color, 2)
    last = None
    for k, v in enumerate(samples):
        if v is None:
            last = None
            continue
        pt = (
            int(x + width - (len(samples) - 1 - k) * width / (samples.maxlen - 1)),
            mid - round(np.clip(v / span, -1, 1) * 34),
        )
        if last is not None:
            cv2.line(dst, last, pt, color, 2, cv2.LINE_AA)
        last = pt
    if last:
        cv2.circle(dst, last, 4, color, -1, cv2.LINE_AA)


def render(folder, meta, cmd, log):
    fps = meta["fps"]
    game = cv2.VideoCapture(str(folder / "game.mp4"))
    if not game.isOpened():
        raise RuntimeError("Game video unavailable")
    width, height = meta["width"], meta["height"]
    scale = min(1440 / width, 810 / height)
    w, h = round(width * scale), round(height * scale)
    x, y = (1440 - w) // 2, (810 - h) // 2
    dst = np.empty((1080, 1920, 3), np.uint8)
    temp = folder / "mapping.tmp.mp4"
    encoder = subprocess.Popen(
        cmd
        + [
            "-f",
            "rawvideo",
            "-pixel_format",
            "bgr24",
            "-video_size",
            "1920x1080",
            "-framerate",
            str(fps),
            "-i",
            "pipe:0",
            "-i",
            str(folder / "game.mp4"),
            "-map",
            "0:v",
            "-map",
            "1:a?",
            "-c:a",
            "copy",
            "-c:v",
            "libx264",
            "-preset",
            "veryfast",
            "-threads",
            "4",
            "-crf",
            "17",
            "-pix_fmt",
            "yuv420p",
            "-movflags",
            "+faststart",
            str(temp),
        ],
        stdin=subprocess.PIPE,
        stderr=log,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    history = [deque(maxlen=6 * fps) for _ in range(4)]
    origin = [None, None]
    cache = [(-1, None), (-1, None)]
    i = 0
    full = [0, 0]
    try:
        with (
            (folder / "frames.jsonl").open(encoding="utf-8-sig") as doc,
            (folder / "depth.d16").open("rb") as depth,
            (folder / "sync.csv").open("w", newline="", encoding="utf-8-sig") as table,
        ):
            frames = map(json.loads, doc)
            current = next(frames)
            following = next(frames, None)
            while True:
                ok, img = game.read()
                if not ok:
                    break
                while following and following["index"] <= i:
                    current = following
                    following = next(frames, None)
                record = dict(
                    frame=i,
                    video_ms=round(i * 1000 / fps, 3),
                    source_index=current["index"],
                    unity_frame=current["unityFrame"],
                    held=int(i != current["index"]),
                    capture_ms=round((current["qpc"] - meta["start"]) * 1000 / meta["hz"], 3),
                    arena_gap=round(current["gap"], 5) if current["gap"] >= 0 else None,
                )
                dst[:] = BASE
                cv2.resize(
                    img, (w, h), dst=dst[y : y + h, x : x + w], interpolation=cv2.INTER_LINEAR
                )
                label(dst, "DOLL FIGHT   /   RGB-D", 28, 853, 0.84, TEXT, 2)
                label(dst, f"{i / fps:06.2f} s    FRAME {i:05d}", 491, 853, 0.71, MUTED)
                gap = record["arena_gap"]
                label(
                    dst,
                    "GAME GAP   " + (f"{gap:.3f}" if gap is not None else "--"),
                    1105,
                    853,
                    0.77,
                    TEXT,
                    2,
                )
                for side, p in enumerate(current["players"]):
                    row, joints = describe(p, meta, current)
                    record.update({f"p{side + 1}_{k}": v for k, v in row.items()})
                    full[side] += int(row["depth_offset"] >= 0)
                    depth_view(dst, side, row, joints, depth, cache)
                    hip, actor = row["hip_z_mm"], row["unity_hip_x"]
                    valid = row["tracked"] and row["hip_status"] == 2 and actor is not None
                    key = (row["session"], row["body_id"], row["character"])
                    if valid and (origin[side] is None or origin[side][0] != key):
                        origin[side] = (key, hip, actor)
                    travel = (hip - origin[side][1]) / 10 if valid else None
                    offset = (actor - origin[side][2]) * (1 if side == 0 else -1) if valid else None
                    for col, value in enumerate((travel, offset)):
                        hist = history[side * 2 + col]
                        hist.append(value)
                        title = "HIP Z   " if col == 0 else "AVATAR   "
                        if value is not None:
                            title += f"{value:+.1f} cm" if col == 0 else f"{value:+.3f} u"
                        else:
                            title += "--"
                        graph(
                            dst,
                            hist,
                            28 + side * 710 + col * 343,
                            939,
                            308,
                            title,
                            ACCENT[side],
                            60 if col == 0 else 0.9,
                        )
                    label(
                        dst,
                        f"P{side + 1}   {row['character'] or '--'}",
                        28 + side * 710,
                        899,
                        0.76,
                        ACCENT[side],
                        2,
                    )
                label(
                    dst,
                    "LAST 6 s   /   RELATIVE TO FIRST TRACKED POSE   /   + BACK    - FORWARD",
                    28,
                    1055,
                    0.6,
                    MUTED,
                )
                label(dst, "DEPTH   /   mm", 1460, 980, 0.61, TEXT, 2)
                dst[995:1012, 1460:1900] = LUT[np.linspace(0, 255, 440).astype(int)]
                label(dst, "500", 1460, 1045, 0.59, MUTED)
                label(dst, "2250", 1654, 1045, 0.59, MUTED)
                label(dst, "4000", 1840, 1045, 0.59, MUTED)
                if i == 0:
                    csv_out = csv.DictWriter(table, fieldnames=record.keys())
                    csv_out.writeheader()
                csv_out.writerow(record)
                encoder.stdin.write(memoryview(dst))
                i += 1
                if i % (fps * 5) == 0:
                    print("Rendered", i, "frames", file=log, flush=True)
    finally:
        game.release()
        encoder.stdin.close()
        code = encoder.wait()
    if code or not i:
        raise RuntimeError(f"Mapping encoder failed ({code}, {i} frames)")
    temp.replace(folder / "mapping.mp4")
    print(
        f"Complete. Video frames {i}. Matched depth frames P1 {full[0]}, P2 {full[1]}.",
        file=log,
        flush=True,
    )


def export_pair(folder, meta, cmd, log):
    """Give editors a clean full-resolution view with the same CFR repeats."""
    out = folder / "depth.tmp.mp4"
    with (
        (folder / "depth.d16").open("rb") as data,
        (folder / "sync.csv").open(encoding="utf-8-sig") as source,
    ):
        if not (folder / "depth.d16").stat().st_size:
            print("No raw depth. See the joint data in sync.csv.", file=log)
            return
        pair = np.zeros((480, 1280, 3), np.uint8)
        offsets = [None, None]
        args = cmd + [
            "-f",
            "rawvideo",
            "-pixel_format",
            "bgr24",
            "-video_size",
            "1280x480",
            "-framerate",
            str(meta["fps"]),
            "-i",
            "pipe:0",
            "-an",
            "-c:v",
            "libx264",
            "-threads",
            "3",
            "-crf",
            "16",
            "-preset",
            "veryfast",
            "-pix_fmt",
            "yuv420p",
            "-movflags",
            "+faststart",
            str(out),
        ]
        with subprocess.Popen(
            args,
            stdin=subprocess.PIPE,
            stderr=log,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        ) as proc:
            for record in csv.DictReader(source):
                for idx in range(2):
                    pos = int(record[f"p{idx + 1}_depth_offset"])
                    if offsets[idx] == pos:
                        continue
                    offsets[idx] = pos
                    view = pair[:, idx * 640 : (idx + 1) * 640]
                    if pos >= 0:
                        view[:] = DEPTH_COLORS[read_depth(data, pos)]
                    else:
                        view.fill(0)
                proc.stdin.write(memoryview(pair))
        if proc.returncode:
            raise RuntimeError("Depth export failed")
    out.replace(folder / "depth.mp4")
    print("Depth-only video complete.", file=log, flush=True)


def extract(folder, index):
    """Export a matched pair of untouched 16-bit PNGs for one video frame."""
    with (folder / "sync.csv").open(encoding="utf-8-sig") as table:
        row = next((r for r in csv.DictReader(table) if int(r["frame"]) == index), None)
    if row is None:
        raise ValueError("Frame outside recording")
    with (folder / "depth.d16").open("rb") as stream:
        for key in ("p1", "p2"):
            offset = int(row[key + "_depth_offset"])
            if offset >= 0:
                raw = read_depth(stream, offset)
                ok, png = cv2.imencode(".png", raw)
                if not ok:
                    raise RuntimeError("16-bit PNG encoding failed")
                (folder / f"{key}-{index:06d}-mm.png").write_bytes(png.tobytes())
            else:
                print(key, "has no depth frame for this sample")


def main(folder, ffmpeg, log):
    cv2.setNumThreads(1)
    meta = json.loads((folder / "take.json").read_text(encoding="utf-8-sig"))
    cmd = [ffmpeg, "-nostdin", "-y", "-hide_banner", "-loglevel", "error"]
    remux(folder, meta, cmd, log)
    render(folder, meta, cmd, log)
    export_pair(folder, meta, cmd, log)


if __name__ == "__main__":
    session = Path(sys.argv[1]).resolve()
    if sys.argv[2] == "--extract":
        extract(session, int(sys.argv[3]))
        sys.exit(0)
    with (session / "export.log").open("w", encoding="utf-8") as log_file:
        try:
            main(session, sys.argv[2], log_file)
        except Exception:
            traceback.print_exc(file=log_file)
            sys.exit(1)
