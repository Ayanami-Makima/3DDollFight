"""A preview window that cannot stall the tracker.

Dragging an OpenCV window on Windows runs a modal resize loop inside
``waitKey``. When that window lives on the tracking thread -- which is where
``imshow`` is normally called -- the whole pipeline stops for as long as the
drag lasts: hands freeze, nothing is sent to Unity, and every frame the camera
produced meanwhile piles up on the socket, so the picture is late afterwards
too.

Here the tracker only drops the newest frame into a slot. A slow or blocked
window costs dropped preview frames and nothing else: the slot is overwritten,
never queued.
"""

from __future__ import annotations

import threading
import time

WINDOW_NAME = "DollFight camera + body skeleton"
ESC = 27


class PreviewWindow:
    """Shows the newest frame on a thread of its own."""

    def __init__(self, cv2, name: str = WINDOW_NAME, idle: float = 0.005):
        self.cv2 = cv2
        self.name = name
        self.idle = idle
        self._lock = threading.Lock()
        self._frame = None
        self._closed = threading.Event()
        # Set when the window itself fails, so the caller can tell "the user
        # pressed Esc" apart from "there is no display".
        self.error = None
        self._thread = threading.Thread(target=self._run, name="preview", daemon=True)
        self._thread.start()

    def __getattr__(self, item):
        # Drawing helpers -- circle, putText, line -- only touch the array they
        # are handed, so they stay on the caller's thread and are proxied to cv2.
        # Every window call is defined here instead, so they never reach this.
        return getattr(self.cv2, item)

    @property
    def closed(self) -> bool:
        return self._closed.is_set()

    def show(self, frame) -> None:
        """Hand over one frame; the newest one wins if the window is behind."""
        with self._lock:
            self._frame = frame

    def close(self) -> None:
        self._closed.set()
        self._thread.join(timeout=1.0)

    def _run(self) -> None:
        try:
            while not self._closed.is_set():
                with self._lock:
                    frame, self._frame = self._frame, None
                if frame is None:
                    time.sleep(self.idle)
                    continue
                try:
                    self.cv2.imshow(self.name, frame)
                    pressed = self.cv2.waitKey(1) & 0xFF
                except Exception as error:
                    self.error = error
                    break
                if pressed == ESC:
                    break
        finally:
            self._closed.set()
            try:
                self.cv2.destroyWindow(self.name)
            except Exception:
                pass


class GamePreview:
    """One latest RGB frame per camera. Only draw when the in-game F1 view asks."""

    closed = False

    def __init__(self, cv2, name):
        import mmap

        self.cv2 = cv2
        self.buffer = mmap.mmap(-1, 16 + 640 * 480 * 3, tagname=name)
        self.sequence = 0

    def __getattr__(self, name):
        return getattr(self.cv2, name)

    def requested(self):
        if not self.buffer[4]:
            return False
        self.buffer[4] = 0
        return True

    def show(self, frame, tracked):
        import struct

        if frame.shape[:2] != (480, 640):
            frame = self.cv2.resize(frame, (640, 480))
        # Texture2D starts at bottom left. Convert OpenCV BGR in the same pass.
        pixels = self.cv2.cvtColor(self.cv2.flip(frame, 0), self.cv2.COLOR_BGR2RGB)
        # Odd means writing. A changed sequence makes Unity drop a torn read.
        struct.pack_into("<I", self.buffer, 0, self.sequence + 1)
        self.buffer[8] = int(tracked)
        self.buffer[16:] = memoryview(pixels).cast("B")
        self.sequence = (self.sequence + 2) & 0xFFFFFFFF
        struct.pack_into("<I", self.buffer, 0, self.sequence)

    def close(self):
        self.buffer.close()
