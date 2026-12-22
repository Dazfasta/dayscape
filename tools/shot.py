"""Screenshots of the real window in an invisible screen: python3 tools/shot.py OUTDIR"""
import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src"))
import core
if os.environ.get("SHOT_SCREENS"):
    import json
    core.screens = lambda: json.loads(os.environ["SHOT_SCREENS"])
# screenshots must never touch the real desktop: no timers, no helper, no extras
core._timer = core.tray = lambda *a, **k: None
core._extras = lambda *a, **k: None
import app
from gi.repository import GLib, Gtk, Graphene

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
if os.environ.get("SHOT_SEQ"):        # a day in frames, for the demo GIF
    steps = [(f"seq{n:03d}", t) for n, t in enumerate(range(5 * 3600, 22 * 3600, 15 * 60))]
else:
  steps = [("main", None), ("sunset", 14 * 3600 + 40 * 60), ("night", 20 * 3600), ("dawn", 8 * 3600 + 20 * 60), ("settings", "scroll"), ("grid", "grid")]


def shot(win, name):
    W, H = win.get_width(), win.get_height()
    snap = Gtk.Snapshot()
    Gtk.WidgetPaintable(widget=win).snapshot(snap, W, H)
    tex = win.get_renderer().render_texture(snap.to_node(), Graphene.Rect().init(0, 0, W, H))
    tex.save_to_png(os.path.join(out, name + ".png"))


def run(a):
    win = a.props.active_window
    i = {"n": 0}

    def step():
        if i["n"] >= len(steps):
            a.quit()
            return False
        name, act = steps[i["n"]]
        if isinstance(act, int):
            win.follow = False
            win._setting = True              # just looking – not "stop the wallpaper here"
            win.scale.set_value(act)
            win._setting = False
            win.show_at(act)
        elif act == "gallery":
            win.view.set_visible_child_name("themes")
            win.on_gallery()
            GLib.timeout_add(3500, lambda: (shot(win, name), False)[1])
            i["n"] += 1
            return True
        elif act == "grid":
            win.view.set_visible_child_name("themes")
            win.view.get_child_by_name("themes").get_vadjustment().set_value(330)
        elif act == "scroll":
            win.view.set_visible_child_name("settings")
        GLib.timeout_add(250 if name.startswith("seq") else 700, lambda: (shot(win, name), False)[1])
        i["n"] += 1
        return True
    GLib.timeout_add(2500, lambda: (GLib.timeout_add(500 if os.environ.get("SHOT_SEQ") else 4000, step), False)[1])  # one step at a time


A = app.App()
A.set_flags(A.get_flags() | app.Gio.ApplicationFlags.NON_UNIQUE)     # never talks to a Dayscape that is already open
A.connect("activate", lambda a: GLib.idle_add(run, a))
A.run([])
