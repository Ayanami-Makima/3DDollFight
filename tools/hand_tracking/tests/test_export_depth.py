"""Exercise the F2 depth format without cameras, Unity or FFmpeg."""

import sys
import zlib
from io import BytesIO
from pathlib import Path

import cv2
import numpy as np
import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from export_depth import extract, read_depth  # noqa: E402


def compress(frame):
    stream = zlib.compressobj(wbits=-15)
    return stream.compress(frame.tobytes()) + stream.flush()


def test_independent_depth_frames_keep_millimetres(tmp_path):
    frames = [np.arange(640 * 480, dtype="<u2").reshape(480, 640), np.full((480, 640), 1875, "<u2")]
    first, second = map(compress, frames)
    (tmp_path / "depth.d16").write_bytes(first + second)
    (tmp_path / "sync.csv").write_text(
        f"frame,p1_depth_offset,p2_depth_offset\n7,0,{len(first)}\n", encoding="utf-8"
    )
    extract(tmp_path, 7)
    for player, frame in enumerate(frames, 1):
        raw = (tmp_path / f"p{player}-000007-mm.png").read_bytes()
        pixels = cv2.imdecode(np.frombuffer(raw, dtype=np.uint8), cv2.IMREAD_UNCHANGED)
        assert pixels.dtype == np.uint16
        np.testing.assert_array_equal(pixels, frame)


def test_truncated_depth_record_raises():
    raw = compress(np.zeros((480, 640), dtype="<u2"))
    with pytest.raises(ValueError, match="Incomplete depth record"):
        read_depth(BytesIO(raw[:-1]), 0)
