"""Drag all eight resize handles of an isolated, foreground Windows client."""
import argparse
import ctypes
from ctypes import wintypes
import time


def verify(handle):
    user = ctypes.WinDLL("user32", use_last_error=True)
    user.SetThreadDpiAwarenessContext.argtypes = [wintypes.HANDLE]
    user.SetThreadDpiAwarenessContext.restype = wintypes.HANDLE
    if not user.SetThreadDpiAwarenessContext(-4):  # Per-monitor aware v2, for physical coordinates.
        raise ctypes.WinError(ctypes.get_last_error())
    user.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
    user.MoveWindow.argtypes = [wintypes.HWND, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, wintypes.BOOL]
    user.WindowFromPoint.argtypes = [wintypes.POINT]
    user.WindowFromPoint.restype = wintypes.HWND
    user.GetAncestor.argtypes = [wintypes.HWND, wintypes.UINT]
    user.GetAncestor.restype = wintypes.HWND

    def bounds():
        rect = wintypes.RECT()
        if not user.GetWindowRect(handle, ctypes.byref(rect)):
            raise ctypes.WinError(ctypes.get_last_error())
        return rect.left, rect.top, rect.right, rect.bottom

    left, top, right, bottom = bounds()
    axes = {"left": -1, "right": 1, "top": -1, "bottom": 1}
    edges = ("left", "right", "top", "bottom", "top-left", "top-right", "bottom-left", "bottom-right")
    for edge in edges:
        if not user.MoveWindow(handle, left, top, right - left, bottom - top, True):
            raise ctypes.WinError(ctypes.get_last_error())
        sides = edge.split("-")
        h = sum(axes[s] for s in sides if s in ("left", "right"))
        v = sum(axes[s] for s in sides if s in ("top", "bottom"))
        x = left + 2 if h < 0 else right - 3 if h > 0 else (left + right) // 2
        y = top + 2 if v < 0 else bottom - 3 if v > 0 else (top + bottom) // 2
        if user.GetAncestor(user.WindowFromPoint(wintypes.POINT(x, y)), 2) != handle:
            raise AssertionError(f"{edge}: the test window does not own ({x}, {y})")
        user.SetCursorPos(x, y)
        time.sleep(0.08)
        user.mouse_event(2, 0, 0, 0, 0)  # Left button down.
        try:
            time.sleep(0.08)
            for distance in (8, 16, 24, 32):
                user.SetCursorPos(x - h * distance, y - v * distance)
                time.sleep(0.05)
        finally:
            user.mouse_event(4, 0, 0, 0, 0)  # Left button up.
        expected = (left + 32 * (h < 0), top + 32 * (v < 0), right - 32 * (h > 0), bottom - 32 * (v > 0))
        deadline = time.monotonic() + 2
        while True:
            actual = bounds()
            if all(abs(a - b) <= 2 for a, b in zip(actual, expected)):
                break
            if time.monotonic() >= deadline:
                raise AssertionError(f"{edge}: expected {expected}, got {actual}")
            time.sleep(0.05)
        print(f"{edge}: {actual}", flush=True)
    user.MoveWindow(handle, left, top, right - left, bottom - top, True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("handle", type=int)
    verify(parser.parse_args().handle)
