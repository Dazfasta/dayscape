"""Run with python3 -m unittest discover -s tests."""
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "src"))
import core


class ScreenLayout(unittest.TestCase):
    def rectangles(self, *outputs, layout=1):
        monitors, logical = [], []
        for i, (x, y, w, h, scale, transform) in enumerate(outputs):
            spec = (str(i), "", "Display", "")
            mode = ("id", w, h, 60, 1, [], {"is-current": True})
            monitors.append((spec, [mode], {}))
            logical.append((x, y, scale, transform, i == 0, [spec], {}))
        state = (1, monitors, logical, {"layout-mode": layout})
        with patch.object(core, "desktop", return_value="gnome"), patch.object(core.Gio, "bus_get_sync") as bus:
            bus.return_value.call_sync.return_value.unpack.return_value = state
            return [(s["x"], s["y"], s["w"], s["h"]) for s in core.screens()]

    def test_stacked_4k(self):
        self.assertEqual(self.rectangles((0, 0, 3840, 2160, 1.5, 0), (0, 1440, 3840, 2160, 2, 0)),
                         [(0, 0, 5120, 2880), (0, 2880, 3840, 2160)])

    def test_rotated_neighbor(self):
        self.assertEqual(self.rectangles((0, 0, 1920, 1080, 1, 0), (1920, 0, 2560, 1440, 1.25, 1)),
                         [(0, 0, 2400, 1350), (2400, 0, 1440, 2560)])

    def test_uniform_scaling(self):
        self.assertEqual(self.rectangles((0, 0, 3840, 2160, 1.5, 0), (2560, 0, 1920, 1080, 1.5, 0)),
                         [(0, 0, 3840, 2160), (3840, 0, 1920, 1080)])

    def test_physical_layout(self):
        self.assertEqual(self.rectangles((0, 0, 1920, 1080, 1, 0), (1920, 0, 3840, 2160, 2, 0), layout=2),
                         [(0, 0, 1920, 1080), (1920, 0, 3840, 2160)])

    def test_fractional_edges_meet(self):
        left, middle, right = self.rectangles((0, 0, 1366, 768, 1, 0), (1366, 0, 1366, 768, 1, 0),
                                              (2732, 0, 1920, 1080, 1.25, 0))
        self.assertEqual(left[0] + left[2], middle[0])
        self.assertEqual(middle[0] + middle[2], right[0])
