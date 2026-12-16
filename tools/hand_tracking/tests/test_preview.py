"""Tests for the preview window that runs on its own thread."""

from __future__ import annotations

import sys
import threading
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from preview import GamePreview, PreviewWindow  # noqa: E402


class FakeCv2:
    """Stands in for OpenCV: records calls and can block like a dragged window."""

    def __init__(self):
        self.shown = []
        self.keys = []
        self.destroyed = []
        self.draws = []
        self.first_shown = threading.Event()
        self.release = threading.Event()
        self.release.set()
        self.show_count = 0

    def imshow(self, name, frame):
        self.shown.append(frame)
        self.show_count += 1
        if self.show_count == 1:
            self.first_shown.set()
            self.release.wait(2)

    def waitKey(self, delay):
        return self.keys.pop(0) if self.keys else -1

    def destroyWindow(self, name):
        self.destroyed.append(name)

    def circle(self, frame, centre, radius, colour, thickness):
        self.draws.append(("circle", centre))


class PreviewWindowTests(unittest.TestCase):
    def make(self, **kwargs):
        cv2 = FakeCv2()
        window = PreviewWindow(cv2, idle=0.001, **kwargs)
        self.addCleanup(window.close)
        return cv2, window

    def test_shows_the_frame_it_is_given(self):
        cv2, window = self.make()
        window.show("frame")
        self.assertTrue(cv2.first_shown.wait(1.0))
        self.assertEqual(cv2.shown[0], "frame")

    def test_a_blocked_window_only_loses_frames_it_could_never_show(self):
        # The window is stuck in imshow, exactly like a window being dragged.
        cv2, window = self.make()
        cv2.release.clear()
        window.show("first")
        self.assertTrue(cv2.first_shown.wait(1.0))

        # The tracker keeps producing while the drag lasts. These must not
        # queue: the newest one replaces whatever waited before it.
        window.show("second")
        window.show("third")
        cv2.release.set()

        deadline = threading.Event()
        for _ in range(200):
            if len(cv2.shown) >= 2:
                break
            deadline.wait(0.01)
        self.assertEqual(cv2.shown[1], "third", "the frame in the middle was skipped")
        self.assertEqual(len(cv2.shown), 2)

    def test_escape_closes_the_window(self):
        cv2, window = self.make()
        cv2.keys.append(27)
        window.show("frame")
        for _ in range(200):
            if window.closed:
                break
            threading.Event().wait(0.01)
        self.assertTrue(window.closed)
        self.assertIn("DollFight camera + body skeleton", cv2.destroyed)

    def test_drawing_calls_go_straight_to_cv2(self):
        cv2, window = self.make()
        window.circle("frame", (1, 2), 3, (0, 255, 0), -1)
        self.assertEqual(cv2.draws, [("circle", (1, 2))])

    def test_close_stops_the_thread(self):
        _cv2, window = self.make()
        window.close()
        self.assertTrue(window.closed)
        self.assertFalse(window._thread.is_alive())


@unittest.skipUnless(sys.platform == "win32", "uses Win32 named shared memory")
class GamePreviewTests(unittest.TestCase):
    def test_two_slots_request_independent_latest_frames(self):
        import mmap
        import struct
        import uuid

        try:
            import cv2
            import numpy as np
        except ImportError:
            self.skipTest("requires the hand tracker environment")
        import overlay

        channels = []
        for slot in (1, 2):
            name = rf"Local\DollFightTest_{uuid.uuid4().hex}_P{slot}"
            producer = GamePreview(cv2, name)
            self.addCleanup(producer.close)
            view = mmap.mmap(-1, 16 + 640 * 480 * 3, tagname=name)
            self.addCleanup(view.close)
            channels.append((producer, view))
        (first, a), (second, b) = channels
        self.assertFalse(first.requested())
        a[4] = 1
        self.assertTrue(first.requested())
        self.assertFalse(first.requested())
        self.assertFalse(second.requested())
        image = np.zeros((480, 640, 3), dtype=np.uint8)
        image[-1, 0] = (20, 40, 70)
        overlay.draw(first, image, {0: (200, 50), 1: (200, 100)})
        first.show(image, True)
        self.assertEqual(a[16:19], bytes([70, 40, 20]))
        self.assertEqual(a[8], 1)
        self.assertEqual(struct.unpack_from("<I", a)[0], 2)
        self.assertEqual(b[:16], bytes(16))
        self.assertTrue(any(a[16 + 380 * 640 * 3 :]))
        second.show(np.full((240, 320, 3), 91, np.uint8), False)
        self.assertEqual(b[16:19], bytes([91] * 3))
        self.assertEqual(b[8], 0)
        first.show(image, False)
        self.assertEqual(struct.unpack_from("<I", a)[0], 4)
        self.assertEqual(a[8], 0)


if __name__ == "__main__":
    unittest.main()
