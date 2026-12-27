#!/usr/bin/env python3
"""Dayscape – wallpapers that follow the sun. One window: a big preview you can scrub through the day,
your themes underneath, and a few switches. Everything else happens by itself."""
import json, os, subprocess, sys, threading, time
from datetime import timedelta

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import core
import sun
import updater
from i18n import _

# Draw with the CPU (cairo): just as smooth for a small, mostly still window, and ~250 MB less memory.
os.environ.setdefault("GSK_RENDERER", "cairo")
core.thrifty()
import gi
gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
from gi.repository import Adw, Gdk, Gio, GLib, GObject, Graphene, Gsk, Gtk
try:
    gi.require_foreign("cairo")
    import cairo
except ImportError:                                          # a package of its own on some systems; works without it too
    cairo = None

CSS = b"""
.ds-clock { font-size: 21px; font-weight: 800; font-feature-settings: "tnum"; }
.ds-pill { padding: 4px 16px; border-radius: 14px; }
.ds-donate { font-weight: 700; padding: 0 14px; min-height: 34px; }
.ds-donate image { color: #e8467c; }
.ds-play { min-width: 44px; min-height: 44px; padding: 0; }
.ds-thumb { border-radius: 12px; }
flowboxchild.ds-card { padding: 6px; border-radius: 16px; background: none; }
flowboxchild.ds-card:hover .ds-thumb { box-shadow: 0 0 0 2px alpha(@accent_color, 0.4); }
flowboxchild.ds-card:selected .ds-thumb { box-shadow: 0 0 0 3px @accent_color; }
.ds-screen { background: none; border-radius: 10px; border: 3px solid transparent; padding: 0; min-height: 0; }
.ds-screen:hover { background: alpha(white, 0.06); }
.ds-screen.ds-on { border-color: @accent_bg_color; }
.ds-tag { padding: 4px 10px; border-radius: 99px; font-weight: 700; }
.ds-on .ds-tag { background: @accent_bg_color; color: @accent_fg_color; }
.ds-frame { padding: 3px; border-radius: 10px; background: none; }
.ds-frame picture { border-radius: 8px; }
.ds-frame.ds-on { box-shadow: 0 0 0 3px @accent_color; }
.ds-dim { opacity: 0.45; filter: saturate(0.6); }
.ds-get { border-radius: 99px; padding: 10px; }
.ds-new { padding: 4px 12px; font-size: 13px; }
.ds-what { font-size: 0.85em; font-weight: 600; color: white; text-shadow: 0 1px 4px rgba(0,0,0,0.9); }
.ds-pct { font-size: 1.5em; font-weight: 800; color: white; text-shadow: 0 1px 5px rgba(0,0,0,0.8); }
.ds-add { border: 2px dashed alpha(currentColor, 0.25); border-radius: 12px; }
.ds-scale trough { min-height: 8px; border-radius: 4px;
  background-image: linear-gradient(to right, #0d1b3d, #23305e 22%, #e98a5a 34%, #8cc4f0 45%, #8cc4f0 55%,
                    #ef8a4c 66%, #2b2d63 78%, #0d1b3d); }
.ds-scale highlight { background: none; }
"""
KEEP = 14                      # preview pictures kept ready
CARD_W, CARD_H = 200, 138


def pixels():
    """How many real pixels a point has, on the sharpest screen."""
    return max([m.get_scale_factor() for m in Gdk.Display.get_default().get_monitors()] or [1])


def texture(im):
    return Gdk.MemoryTexture.new(im.width, im.height, Gdk.MemoryFormat.R8G8B8, GLib.Bytes.new(im.tobytes()), im.width * 3)


class Small(GObject.Object, Gdk.Paintable):
    """A small picture drawn straight from memory. GTK copies every texture in the window each time anything in it
    moves, also the ones that stand still, and that made playing the day cost more than the day itself."""
    def __init__(self, im):
        super().__init__()
        self.w, self.h = im.size
        self.data = bytearray(im.tobytes("raw", "BGRX" if sys.byteorder == "little" else "XRGB"))
        self.pic = cairo.ImageSurface.create_for_data(self.data, cairo.FORMAT_RGB24, self.w, self.h, self.w * 4)

    def do_snapshot(self, s, w, h):
        cr = s.append_cairo(rect(0, 0, w, h))
        cr.scale(w / self.w, h / self.h)
        cr.set_source_surface(self.pic, 0, 0)
        cr.get_source().set_extend(cairo.EXTEND_PAD)          # no soft edge around it
        cr.rectangle(0, 0, self.w, self.h)
        cr.fill()

    def do_get_flags(self):
        return Gdk.PaintableFlags.SIZE | Gdk.PaintableFlags.CONTENTS

    def do_get_intrinsic_width(self):
        return self.w

    def do_get_intrinsic_height(self):
        return self.h

    def do_get_intrinsic_aspect_ratio(self):
        return self.w / self.h


def picture(path, w, h):
    """A picture file, only as big as the place it fills: a whole one is 3.5 MB of memory for a stamp."""
    from PIL import Image
    with Image.open(path) as im:
        k = min(1, max(w / im.width, h / im.height) * pixels())
        size = (max(1, round(im.width * k)), max(1, round(im.height * k)))
        im.draft("RGB", size)
        im = im.convert("RGB").resize(size, Image.LANCZOS, reducing_gap=2)
        return Small(im) if cairo else texture(im)


class Glide:
    """Counts softly from 0 to 1 in 0.4 s and redraws its widget on the way."""
    def __init__(self, widget, end):
        self.w, self.end, self.f, self.on, self.t0 = widget, end, 1.0, False, None

    def start(self):
        self.f, self.t0 = 0.0, None
        if not self.on:
            self.on = True
            self.w.add_tick_callback(self.step)

    def step(self, _w, clock):
        now = clock.get_frame_time() / 1e6
        self.t0 = self.t0 or now
        x = min(1.0, (now - self.t0) / 0.4)
        self.f = x * x * (3 - 2 * x)
        if x >= 1:
            self.on = False
            self.end()
        self.w.queue_draw()
        return x < 1


class Preview(Gtk.Picture):
    """A picture that is always exactly as tall as the desktop's shape needs for its width."""
    def __init__(self, ratio, **kw):
        super().__init__(**kw)
        self.ratio = ratio
        self.was, self.glide = None, None

    def follow(self, old):
        """Fade in over the picture that stood in this place."""
        self.was, self.glide = old, Glide(self, lambda: setattr(self, "was", None))
        self.glide.start()

    def do_snapshot(self, s):
        if self.was is None or not self.glide.on:
            return Gtk.Picture.do_snapshot(self, s)
        self.was.snapshot(s, self.get_width(), self.get_height())
        s.push_opacity(self.glide.f)
        Gtk.Picture.do_snapshot(self, s)
        s.pop()

    def do_get_request_mode(self):
        return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

    def do_measure(self, orientation, for_size):
        cap = getattr(self, "max_h", 420)
        if orientation == Gtk.Orientation.HORIZONTAL:     # never taller than the cap: tall setups get narrower
            return (16 if cap < 100 else 160), round(cap * self.ratio), -1, -1
        w = for_size if for_size > 0 else round(cap * self.ratio)
        h = min(round(w / self.ratio), cap + 20 if cap > 100 else cap)
        return (h if for_size > 0 else min(h, round(16 / self.ratio))), h, -1, -1


def rect(x, y, w, h):
    return Graphene.Rect().init(x, y, w, h)


def rounded(r, radius):
    q = Gsk.RoundedRect()
    q.init_from_rect(r, radius)
    return q


def rgba(text):
    c = Gdk.RGBA()
    c.parse(text)
    return c


class Stage(Gtk.Widget):
    """Your screens on their stands, in front of the same light, softly blurred. The graphics card does the fading."""
    GAP, EDGE, TOP, BOTTOM = 26, 5, 24, 62               # between screens, the frame, room above and below

    def __init__(self, scr, **kw):
        super().__init__(overflow=Gtk.Overflow.HIDDEN, **kw)
        self.scr, self.a, self.b, self.f = scr, None, None, 0
        self.size, self.stills = None, {}
        self.below, self.glide, self.jumped = [], Glide(self, lambda: self.below.clear()), 0      # what is being faded away from
        self.x0, self.y0 = min(s["x"] for s in scr), min(s["y"] for s in scr)
        self.W, self.H = max(s["x"] + s["w"] for s in scr) - self.x0, max(s["y"] + s["h"] for s in scr) - self.y0
        by_x = sorted(scr, key=lambda s: s["x"])
        self.row = all(p["x"] + p["w"] <= n["x"] + 8 for p, n in zip(by_x, by_x[1:]))     # side by side: on stands
        self.order = [scr.index(s) for s in by_x]

    def do_get_request_mode(self):
        return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

    def do_measure(self, orientation, for_size):
        if orientation == Gtk.Orientation.HORIZONTAL:
            return 300, 950, -1, -1
        h = max(230, min(370, round((for_size if for_size > 0 else 950) * 0.37)))
        return h, h, -1, -1

    def places(self):
        """Where each screen is drawn: [(x, y, w, h)] in the order of self.scr."""
        w, h = self.get_width() - 48, self.get_height() - self.TOP - self.BOTTOM
        out = [None] * len(self.scr)
        if self.row:
            gaps = self.GAP * (len(self.scr) - 1)
            f = min((w - gaps) / sum(s["w"] for s in self.scr), h / max(s["h"] for s in self.scr))
            x = (self.get_width() - gaps - f * sum(s["w"] for s in self.scr)) / 2
            for i in self.order:
                s = self.scr[i]
                out[i] = (x, self.TOP + h - s["h"] * f, s["w"] * f, s["h"] * f)
                x += s["w"] * f + self.GAP
        else:                                            # above each other or mixed: just as they stand on your desk
            f = min(w / self.W, h / self.H)
            ox, oy = (self.get_width() - self.W * f) / 2, self.TOP + (h - self.H * f) / 2
            for i, s in enumerate(self.scr):
                out[i] = (ox + (s["x"] - self.x0) * f + 3, oy + (s["y"] - self.y0) * f + 3, s["w"] * f - 6, s["h"] * f - 6)
        return out

    def put(self, a, b=None, f=0, now=False):
        """Going on to the next picture is seamless; another landscape or time of day fades in over the one before."""
        if now:                                               # under your finger: exactly where the slider is, at once
            self.below.clear()
        elif self.a is not None and not any(n is not None and (n is self.a or n is self.b) for n in (a, b)):
            now = time.monotonic()
            quick, self.jumped = now - self.jumped < 0.12, now       # dragging: straight to the picture
            if not quick and self.get_mapped() and self.get_settings().get_property("gtk-enable-animations"):
                self.below.append((self.a, self.b, self.f, self.glide.f if self.below else 1.0))
                self.glide.start()
        self.a, self.b, self.f = a, b, f
        self.queue_draw()

    def _still(self, s, t):
        """The whole thing with one picture in it."""
        def tex(k, r):
            if hasattr(s, "append_scaled_texture"):
                s.append_scaled_texture(t[k], Gsk.ScalingFilter.TRILINEAR, r)
            else:
                s.append_texture(t[k], r)
        w, h = self.get_width(), self.get_height()
        s.push_rounded_clip(rounded(rect(0, 0, w, h), 18))
        s.append_color(rgba("#16171b"), rect(0, 0, w, h))
        if t:
            tex(1, rect(-w * .06, -h * .06, w * 1.12, h * 1.12))
            s.append_color(rgba("rgba(0,0,0,0.38)"), rect(0, 0, w, h))
        E = self.EDGE
        for sc, (x, y, sw, sh) in zip(self.scr, self.places()):
            if self.row:
                s.append_color(rgba("#26282e"), rect(x + sw / 2 - 13, y + sh, 26, 13))
                s.push_rounded_clip(rounded(rect(x + sw / 2 - 40, y + sh + 12, 80, 5), 2.5))
                s.append_color(rgba("#34373e"), rect(x + sw / 2 - 40, y + sh + 12, 80, 5))
                s.pop()
            box = rounded(rect(x, y, sw, sh), 10)
            s.append_outset_shadow(box, rgba("rgba(0,0,0,0.5)"), 0, 8, 0, 22)
            s.push_rounded_clip(box)
            s.append_color(rgba("#17181c"), rect(x, y, sw, sh))
            s.pop()
            x, y, sw, sh = x + E, y + E, sw - 2 * E, sh - 2 * E
            s.push_rounded_clip(rounded(rect(x, y, sw, sh), 5))
            if t:                                        # this screen's part of the whole desktop
                fx, fy = sw / sc["w"], sh / sc["h"]
                tex(0, rect(x - (sc["x"] - self.x0) * fx, y - (sc["y"] - self.y0) * fy, self.W * fx, self.H * fy))
            s.pop()
        s.pop()

    def do_snapshot(self, s):
        """Each picture is drawn once, with its shadows and blur, and kept while it is on screen. Fading then only
        mixes two finished pictures, which any computer can do many times a second."""
        w, h, px = self.get_width(), self.get_height(), self.get_scale_factor()
        if w < 1 or h < 1:
            return
        if self.size != (w, h, px):
            self.size, self.stills = (w, h, px), {}
        layers = self.below + [(self.a, self.b, self.f, self.glide.f if self.below else 1.0)]
        self.stills = {k: v for k, v in self.stills.items() if any(v[0] is p for q in layers for p in q[:2])}
        paint = []                                           # (picture, how much of it), one on top of the other
        for a, b, f, see in layers:
            f = f if b is not None else 0
            if see * f < 1:
                paint.append((a, see * (1 - f) / (1 - see * f)))
            if f > 0:
                paint.append((b, see * f))
        cr = None
        for t, much in paint:
            if much < 0.002:
                continue
            if id(t) not in self.stills:
                self.stills[id(t)] = (t, self._finish(t, w, h, px))
            pic = self.stills[id(t)][1]
            if cairo:                                        # drawn straight from memory, without a copy for every frame
                if cr is None:
                    cr = s.append_cairo(rect(0, 0, w, h))
                    cr.scale(1 / px, 1 / px)
                cr.set_source_surface(pic, 0, 0)
                cr.paint_with_alpha(much)
            else:
                s.push_opacity(much)
                s.append_texture(pic, rect(0, 0, w, h))
                s.pop()

    def _finish(self, t, w, h, px):
        q = Gtk.Snapshot()
        q.scale(px, px)
        self._still(q, t)
        if cairo:
            pic = cairo.ImageSurface(cairo.FORMAT_ARGB32, w * px, h * px)
            q.to_node().draw(cairo.Context(pic))
            return pic
        return self.get_native().get_renderer().render_texture(q.to_node(), rect(0, 0, w * px, h * px))


def hm(sec):
    sec = int(sec) % 86400
    return f"{sec // 3600:02d}:{sec % 3600 // 60:02d}"


class Live:
    """The desktop itself follows the slider: live.py draws it, in a program of its own that is only there meanwhile."""
    def __init__(self, win):
        self.win, self.p, self.day, self.on = win, None, None, False

    def start(self):
        w = self.win
        if "GNOME" not in (os.environ.get("XDG_CURRENT_DESKTOP") or "").upper() or core.desktop() != "gnome" or not os.environ.get("DISPLAY") or not w.c.get("active") or not w.segs:
            return
        if self.p is None or self.p.poll() is not None:
            self.p = subprocess.Popen([sys.executable, "-I", os.path.join(os.path.dirname(os.path.abspath(__file__)), "live.py"), json.dumps(w.scr)],
                                      stdin=subprocess.PIPE, stdout=subprocess.DEVNULL)
            self.day = None
        if self.day != w.segs:
            self.day = list(w.segs)
            n, sec = 0, w.scale.get_value()
            for i, (s, _k) in enumerate(self.day):
                n = i if s <= sec else n
            keys = [k for _s, k in self.day]
            self.say({"day": keys[n:] + keys[:n]})

    def say(self, what):
        try:
            os.write(self.p.stdin.fileno(), (json.dumps(what) + "\n").encode())
        except (OSError, AttributeError):
            self.p = None

    def show(self, a, b, f):
        if a is None or any(t[0] == "=" for t, _i in a):      # a screen that keeps your own wallpaper is not covered
            return
        self.start()
        if self.p:
            self.on = True
            self.say({"a": a, "b": b, "f": f})

    def leave(self, ms):
        if self.on:
            self.on = False
            self.say({"leave": ms})


class Shade(Gtk.Widget):
    """The part of a picture that hasn't come in yet, darkened."""
    f = 0.0

    def do_snapshot(self, s):
        w, h = self.get_width(), self.get_height()
        x = w * self.f
        dark, line = Gdk.RGBA(), Gdk.RGBA()
        dark.parse("rgba(0,0,0,0.66)")
        line.parse("rgba(255,255,255,0.9)")
        s.append_color(dark, Graphene.Rect().init(x, 0, w - x, h))
        s.append_color(line, Graphene.Rect().init(max(0, x - 1), 0, 2, h))


class Filling(Gtk.Overlay):
    """A download shown in the picture itself: it lights up from left to right until it is all there."""
    def __init__(self):
        self.shade = Shade()
        super().__init__(child=self.shade, visible=False, can_target=False, overflow=Gtk.Overflow.HIDDEN, css_classes=["ds-thumb"])
        self.pct = Gtk.Label(label="0 %", css_classes=["ds-pct", "numeric"])
        self.what = Gtk.Label(css_classes=["ds-what", "numeric"], ellipsize=3)
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, halign=Gtk.Align.CENTER, valign=Gtk.Align.CENTER)
        box.append(self.pct)
        box.append(self.what)
        self.add_overlay(box)

    def quiet(self):
        """The landscape is in use already and the rest is on its way: only a line at the bottom."""
        self.shade.set_visible(False)
        self.pct.set_visible(False)
        self.what.get_parent().set_valign(Gtk.Align.END)
        self.what.set_margin_bottom(6)

    def show(self, f, what):
        self.shade.f = min(1.0, max(0.0, f))
        self.shade.queue_draw()
        self.pct.set_label(f"{self.shade.f * 100:.0f} %")
        self.what.set_label(what)


def coming(got, size, what):
    """What a download is doing right now, in words."""
    if what == "retry":
        return _("No connection, trying again…")
    if what == "wait":
        return _("Waiting for the one you picked…")
    if what == "unpack":
        return _("Unpacking…")
    if not size:
        return _("Connecting…")
    return _("{} of {} MB").format(round(got / 1e6), round(size / 1e6))


class Window(Adw.ApplicationWindow):
    def __init__(self, app):
        c = core.load()
        w, h = c.get("window", [1000, 860])
        super().__init__(application=app, title="Dayscape", default_width=w, default_height=h)
        if c.get("maximized"):
            self.maximize()
        self.c = c
        self.connect("close-request", self.remember_size)
        self.scr = core.screens()
        self.frames = {}                 # preview pictures by key
        self._showing = threading.Lock()
        self.getting = {}                # downloads under way: name -> how far
        self.wanted = None               # the one to put up when it's here
        self.cards_of = {}
        self.segs = []
        self.playing = None              # the day being played: {start, from, segs}
        self.keep, self._warming = KEEP, None
        self.follow = True               # the slider follows the clock until you drag it
        self.target = 0                  # which screen the theme cards choose for (when screens differ)

        css = Gtk.CssProvider()
        css.load_from_data(CSS)
        Gtk.StyleContext.add_provider_for_display(Gdk.Display.get_default(), css, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)

        self.toast = Adw.ToastOverlay()
        tv = Adw.ToolbarView()
        self.toast.set_child(tv)
        self.set_content(self.toast)

        hb = Adw.HeaderBar()
        self.wtitle = Adw.WindowTitle(title="Dayscape")
        hb.set_title_widget(self.wtitle)
        d = None
        if updater.DONATE_URL:
            heart = Gtk.Box(spacing=6)
            heart.append(Gtk.Image(icon_name="emote-love-symbolic"))
            heart.append(Gtk.Label(label=_("Donate")))
            d = Gtk.Button(child=heart, css_classes=["flat", "ds-donate"], valign=Gtk.Align.CENTER, action_name="win.donate",
                           tooltip_text=_("Dayscape is free – a small gift keeps it going"))
        add = Gtk.MenuButton(icon_name="list-add-symbolic", tooltip_text=_("Add a wallpaper file or your own photos"))
        m = Gio.Menu()
        m.append(_("Wallpaper file (.heic, .ddw)…"), "win.add-file")
        m.append(_("Your own photos…"), "win.add-photos")
        m.append(_("One photo, made dynamic…"), "win.add-one")
        add.set_menu_model(m)
        self.back = Gtk.Button(icon_name="go-previous-symbolic", tooltip_text=_("Wallpapers"), visible=False)
        self.back.connect("clicked", lambda *_a: self.gear.set_active(False))
        hb.pack_start(self.back)
        hb.pack_start(add)
        if d:
            hb.pack_start(d)
        menu = Gio.Menu()
        menu.append(_("Feedback"), "win.report")
        menu.append(_("About Dayscape"), "win.about")
        hb.pack_end(Gtk.MenuButton(icon_name="open-menu-symbolic", menu_model=menu, tooltip_text=_("Tell us what you think, or read about Dayscape")))
        self.gear = Gtk.ToggleButton(icon_name="emblem-system-symbolic", tooltip_text=_("Settings") + "\n" + _("Your city, the moon, transitions, lock screen, language and more"))
        self.gear.connect("toggled", self.on_gear)
        hb.pack_end(self.gear)
        self.use = Gtk.Button(label=_("Use as wallpaper"), css_classes=["suggested-action"],
                              tooltip_text=_("Make this your wallpaper. It keeps following the sun, even after a restart."))
        self.use.connect("clicked", lambda *_a: self.activate_dayscape())
        hb.pack_end(self.use)
        tv.add_top_bar(hb)
        self.banner = Adw.Banner(button_label=_("Add"))
        self.banner.set_tooltip_text(_("Adds the dynamic wallpapers already on this computer"))
        self.banner.connect("button-clicked", lambda b: (b.set_revealed(False), self.import_paths(self._new)))
        tv.add_top_bar(self.banner)
        self.upd_banner = Adw.Banner(button_label=_("Update"))
        self.upd_banner.set_tooltip_text(_("Downloads and installs the new version. Your themes and settings are kept."))
        self.upd_banner.connect("button-clicked", lambda *_a: self.start_update())
        tv.add_top_bar(self.upd_banner)
        threading.Thread(target=lambda: GLib.idle_add(self.show_update, updater.newer_version(core.VERSION)),
                         daemon=True).start()
        self._new = []
        drop = Gtk.DropTarget.new(Gdk.FileList, Gdk.DragAction.COPY)
        drop.connect("drop", self.on_drop)
        self.add_controller(drop)
        self.connect("notify::is-active", lambda w, _p: w.is_active() and self.look_for_new())

        for name, fn in (("add-file", self.on_add_file), ("add-photos", self.on_add_photos), ("add-one", self.on_add_one),
                         ("off", self.on_off), ("about", self.on_about), ("report", self.on_feedback), ("donate", self.on_donate)):
            a = Gio.SimpleAction.new(name, None)
            a.connect("activate", lambda *_a, f=fn: f())
            self.add_action(a)

        self.stack = Gtk.Stack(transition_type=Gtk.StackTransitionType.CROSSFADE)
        tv.set_content(self.stack)
        self.stack.add_named(self.build_main(), "main")
        self.stack.add_named(self.build_empty(), "empty")

        self.refresh_all()
        GLib.timeout_add_seconds(30, self.tick)
        self._renewed = set()                                    # asked for once per run
        GLib.timeout_add_seconds(3, self.renew_next)
        Gdk.Display.get_default().get_monitors().connect(
            "items-changed", lambda *_a: GLib.timeout_add(1500, self.on_monitors))   # let GNOME settle first

    # ---------- layout ----------
    def build_main(self):
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=18, margin_top=12, margin_bottom=28,
                      margin_start=24, margin_end=24)
        self.picture = Stage(self.scr, hexpand=True, tooltip_text=_("Your desktop at the time below – every screen, as it will look"))
        ov = Gtk.Overlay(child=self.picture)
        pill = Gtk.Box(spacing=10, css_classes=["osd", "ds-pill"],
                       tooltip_text=_("The time you're looking at, and what the sky is doing then"),
                       halign=Gtk.Align.CENTER, valign=Gtk.Align.END, margin_bottom=9)
        self.clock = Gtk.Label(css_classes=["ds-clock"], xalign=0)
        self.when = Gtk.Label(xalign=0, css_classes=["caption"])
        pill.append(self.clock)
        pill.append(self.when)
        # one clickable area per screen, laid over the preview – click a screen to choose its theme
        self.screen_btns = []
        # one clickable frame per screen, placed exactly where that screen is in the preview
        self.screen_btns = []
        if len(self.scr) > 1:
            for i, sc in enumerate(self.scr):
                b = Gtk.Button(css_classes=["ds-screen"],
                               tooltip_text=self.screen_info(i) + "\n" + _("Click to choose a landscape just for this screen · Right-click for more"))
                b.idx = i
                tag = Gtk.Label(label=self.screen_name(i), css_classes=["osd", "ds-tag"],
                                halign=Gtk.Align.END, valign=Gtk.Align.START, margin_top=10, margin_end=10, ellipsize=3)
                b.set_child(tag)
                b.tag = tag
                more = Gtk.GestureClick(button=3)
                more.connect("pressed", lambda _g, _n, x, y, b=b: self.screen_menu(b, x, y))
                b.add_controller(more)
                b.connect("clicked", lambda _b, i=i: self.choose_target(i))
                ov.add_overlay(b)
                self.screen_btns.append(b)
            ov.connect("get-child-position", self.place_screen)
        else:                                                # one screen: a right-click for the moon
            ov.idx = 0
            self.picture.set_tooltip_text(self.picture.get_tooltip_text() + "\n" + _("Right-click to hide or show the moon"))
            more = Gtk.GestureClick(button=3)
            more.connect("pressed", lambda _g, _n, x, y: self.screen_menu(ov, x, y))
            ov.add_controller(more)
        ov.add_overlay(pill)
        box.append(ov)

        row = Gtk.Box(spacing=12)
        self.play_btn = Gtk.Button(icon_name="media-playback-start-symbolic", css_classes=["circular", "suggested-action", "ds-play"],
                                   valign=Gtk.Align.CENTER, tooltip_text=_("Play the whole day in ten seconds"))
        self.play_btn.connect("clicked", lambda *_a: self.stop_play() if self.playing else self.play())
        row.append(self.play_btn)
        self.now_btn = Gtk.Button(label=_("Automatic"), css_classes=["pill"], valign=Gtk.Align.CENTER,
                                  tooltip_text=_("Follows the time right now: the slider and the picture move with the clock. Click to come back here after looking at another time."))
        self.now_btn.connect("clicked", lambda *_a: self.on_now())
        row.append(self.now_btn)
        self.scale = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, 0, 86399, 60)
        self.scale.set_hexpand(True)
        self.scale.set_draw_value(False)
        self.scale.add_css_class("ds-scale")
        self.scale.set_tooltip_text(_("Drag to watch your day go by – let go and the wallpaper stays at that moment"))
        self.scale.connect("value-changed", self.on_scrub)
        cs = self.scale.observe_controllers()                 # the wheel scrolls the page, also when the pointer is over the slider
        for q in [cs.get_item(i) for i in range(cs.get_n_items())]:
            if isinstance(q, Gtk.EventControllerScroll):
                self.scale.remove_controller(q)
        self._held, self.live = False, Live(self)
        press = Gtk.EventControllerLegacy(propagation_phase=Gtk.PropagationPhase.CAPTURE)
        press.connect("event", self.on_press)
        self.scale.add_controller(press)
        near = Gtk.EventControllerMotion()                    # the day's pictures are made ready when your hand gets there
        near.connect("enter", lambda *_a: self.come_near(True))
        near.connect("leave", lambda *_a: self.come_near(False))
        self.scale.add_controller(near)

        row.append(self.scale)
        box.append(row)

        # every picture in the chosen theme, with the time it shows today (just to look at – the slider does the rest)
        self.strip = Gtk.Box(spacing=6, homogeneous=True)   # shrinks to fit – no scrolling
        self.strip.set_tooltip_text(_("Every picture in this theme and when it appears today. The ringed one is on screen."))
        box.append(self.strip)

        self.cats = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=8)    # one row of cards per category
        box.append(self.cats)

        clamp = Adw.Clamp(maximum_size=1100, tightening_threshold=1100, child=box)   # same width whatever the theme holds
        themes_page = Gtk.ScrolledWindow(child=clamp, hscrollbar_policy=Gtk.PolicyType.NEVER)

        # ----- Settings tab -----
        sbox = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=18, margin_top=18, margin_bottom=28,
                       margin_start=24, margin_end=24)
        self.status_row = Adw.ActionRow(title="", subtitle="",
                                        tooltip_text=_("Turns Dayscape off and brings back your old wallpaper"))
        self.status_row.add_prefix(Gtk.Image(icon_name="weather-clear-symbolic"))
        self.off_btn = Gtk.Button(label=_("Turn off Dayscape"), valign=Gtk.Align.CENTER)
        self.off_btn.connect("clicked", lambda *_a: self.on_off())
        self.status_row.add_suffix(self.off_btn)
        sg = Adw.PreferencesGroup()
        sg.add(self.status_row)
        sbox.append(sg)
        g = Adw.PreferencesGroup(title=_("Settings"))
        self.loc_row = Adw.ActionRow(title="", subtitle="")
        self.loc_row.set_tooltip_text(_("Sunrise and sunset are worked out for this place"))
        find = Gtk.Button(icon_name="find-location-symbolic", valign=Gtk.Align.CENTER, css_classes=["flat"],
                          tooltip_text=_("Finds where you are, so the sun and moon rise at the right time"))
        find.connect("clicked", lambda *_a: self.find_me())
        change = Gtk.Button(label=_("Change"), valign=Gtk.Align.CENTER, tooltip_text=_("Search for your city"))
        change.connect("clicked", lambda *_a: self.pick_city())
        self.loc_row.add_suffix(find)
        self.loc_row.add_suffix(change)
        self.loc_row.add_prefix(Gtk.Image(icon_name="mark-location-symbolic"))
        g.add(self.loc_row)

        def switch(key, title, sub, tip):
            r = Adw.SwitchRow(title=title, subtitle=sub, active=bool(self.c.get(key, key in ("same", "smooth", "tray", "lockscreen", "moon", "sun", "each"))))
            r.set_tooltip_text(tip)
            r.connect("notify::active", lambda row, _p: self.set_opt(key, row.get_active()))
            g.add(r)
            return r
        fades = [("slow", _("Slow (1 hour)")), ("medium", _("Medium (20 min)")), ("quick", _("Quick"))]
        frow = Adw.ComboRow(title=_("Transitions"), subtitle=_("How long one picture takes to fade into the next"),
                            model=Gtk.StringList.new([t for _k, t in fades]),
                            tooltip_text=_("Slow is like a real day: the light changes so gently you hardly notice"))
        cur = self.c.get("fade") or ("slow" if self.c.get("smooth", True) else "quick")
        frow.set_selected([k for k, _t in fades].index(cur) if cur in dict(fades) else 0)
        frow.connect("notify::selected", lambda r, _p: self.set_opt("fade", fades[r.get_selected()][0]))
        g.add(frow)
        self.moon_row = switch("moon", _("The real moon"), _("In your landscape when it is up where you live, with tonight's shape"),
                               _("Bigger when it is close to the Earth, and red on nights with a total eclipse you can see.") + "\n" + _("Off: the landscapes are shown without a moon. Fjord and Winter Lake have northern lights instead."))
        self.sun_row = switch("sun", _("The sun"), _("Crosses the sky with the day, where the landscape has a travelling sun"),
                              _("Off: those landscapes are shown without a sun."))
        switch("tray", _("Icon in the top bar"), _("Right-click it for Day, Night or Dynamic"),
               _("A small icon to switch the wallpaper quickly. Quit there closes Dayscape, the wallpaper stays."))
        self.daily_row = switch("shuffle", _("New theme every day"), _("Picks one of your themes each morning"),
                                _("Each day another of your themes – the same one all day"))
        self.each_row = switch("each", _("Different on each screen"), _("Off: the same one on all screens"),
                               _("Off: the same one on all screens"))
        self.sync_daily()
        if core.desktop() == "kde":
            switch("lockscreen", _("Lock screen too"), _("The lock screen shows the same picture"),
                   _("Plasma's lock screen follows the sun with your desktop"))
        else:
            lr = Adw.ActionRow(title=_("Lock screen"), subtitle=_("Follows your wallpaper automatically"),
                               tooltip_text=_("GNOME shows your wallpaper, softly blurred, behind the lock screen"))
            lr.add_prefix(Gtk.Image(icon_name="system-lock-screen-symbolic"))
            g.add(lr)
        sizes = [_("Same as my screens"), "1080p", "1440p", "4K", "5K", _("Original (up to 6016 × 6016)")]
        qrow = Adw.ComboRow(title=_("Picture size"), subtitle=_("Same as your screens is sharpest and lightest"),
                            model=Gtk.StringList.new(sizes))
        qrow.set_tooltip_text(_("How big the wallpaper pictures are made. Bigger than your screens can't look sharper, "
                                "it only uses more memory – but it's your choice."))
        q = self.c.get("quality", "screen")
        qrow.set_selected(core.QUALITY.index(q) if q in core.QUALITY else 0)
        qrow.connect("notify::selected", lambda r, _p: self.set_opt("quality", core.QUALITY[r.get_selected()]))
        g.add(qrow)
        if core.desktop() == "gnome" and "accent-color" in core._gs("list-keys", core.IFACE).split():
            switch("accent", _("Accent colour from the picture"), _("Buttons and highlights match your wallpaper"),
                   _("Picks the GNOME accent colour closest to the picture shown"))
        self.space_row = Adw.ActionRow(title=_("Space used"), subtitle="",
                                       tooltip_text=_("Your themes in full size. Right-click a theme to remove it."))
        self.space_row.add_prefix(Gtk.Image(icon_name="drive-harddisk-symbolic"))
        g.add(self.space_row)
        self.new_ver = None
        self.upd_row = Adw.ActionRow(title=f"Dayscape {core.VERSION}", subtitle="",
                                     tooltip_text=_("Downloads and installs the new version. Your themes and settings are kept."))
        self.upd_row.add_prefix(Gtk.Image(icon_name="software-update-available-symbolic"))
        self.upd_btn = Gtk.Button(label=_("Check for updates"), valign=Gtk.Align.CENTER)
        self.upd_btn.connect("clicked", lambda *_a: self.on_update())
        self.upd_row.add_suffix(self.upd_btn)
        g.add(self.upd_row)
        sbox.append(g)

        self.alone_rows = {}
        if len(self.scr) > 1:
            ag = Adw.PreferencesGroup(title=_("Leave a screen alone"),
                                      description=_("Dayscape doesn't change the wallpaper on the screens you switch on here"))
            for i, sc in enumerate(self.scr):
                r = Adw.SwitchRow(title=self.screen_name(i), subtitle=f"{sc['w']}×{sc['h']} · {sc['name']}", use_markup=False,
                                  tooltip_text=_("On: this screen keeps its own wallpaper. Off: it follows the sun."))
                r.add_prefix(Gtk.Image(icon_name="video-display-symbolic"))
                b = None
                if core.desktop() != "kde":                   # Plasma has a wallpaper per screen of its own
                    b = Gtk.Button(label=_("Choose picture…"), valign=Gtk.Align.CENTER,
                                   tooltip_text=_("Another picture for this screen, instead of the wallpaper you had"))
                    b.connect("clicked", lambda _b, n=sc["name"]: self.choose_own(n))
                    r.add_suffix(b)
                self.alone_rows[sc["name"]] = (r, b)
                r.connect("notify::active", lambda row, _p, n=sc["name"]: self.leave_alone(n, row.get_active()))
                ag.add(r)
            sbox.append(ag)

        look = Adw.PreferencesGroup(title=_("Appearance"))
        styles = [("system", _("Follow the device")), ("dark", _("On")), ("light", _("Off"))]
        st = Adw.ComboRow(title=_("Dark mode"), model=Gtk.StringList.new([t for _k, t in styles]),
                          tooltip_text=_("How this window looks. Follow the device: dark when the rest of your computer is dark"))
        st.set_selected([k for k, _t in styles].index(self.c.get("style", "system")))

        def on_style(row, _p):
            self.c["style"] = styles[row.get_selected()][0]
            core.save(self.c)
            apply_style(self.c["style"])
        st.connect("notify::selected", on_style)
        look.add(st)
        langs = [("system", _("Follow the device")), ("en", "English"), ("de", "Deutsch"), ("es", "Español"),
                 ("fr", "Français"), ("pl", "Polski"), ("pt", "Português"), ("ru", "Русский"), ("sv", "Svenska")]
        lang = Adw.ComboRow(title=_("Language"), model=Gtk.StringList.new([t for _k, t in langs]),
                            tooltip_text=_("The language of this app and its top-bar icon"))
        cur = self.c.get("language", "system")
        lang.set_selected([k for k, _t in langs].index(cur) if cur in dict(langs) else 0)

        def on_lang(row, _p):
            self.c["language"] = langs[row.get_selected()][0]
            core.save(self.c)
            t = Adw.Toast(title=_("Restart the app to change language"), button_label=_("Restart"))
            t.connect("button-clicked", lambda *_x: self.restart())
            self.toast.add_toast(t)
        lang.connect("notify::selected", on_lang)
        look.add(lang)
        sbox.append(look)
        gone = Gtk.Button(label=_("Uninstall Dayscape…"), halign=Gtk.Align.CENTER, css_classes=["flat", "destructive-action"],
                          tooltip_text=_("Removes Dayscape, its themes and settings, and gives you your old wallpaper back"))
        gone.connect("clicked", lambda *_a: self.on_uninstall())
        sbox.append(gone)
        settings_page = Gtk.ScrolledWindow(child=Adw.Clamp(maximum_size=760, child=sbox),
                                           hscrollbar_policy=Gtk.PolicyType.NEVER)

        self.view = Gtk.Stack(transition_type=Gtk.StackTransitionType.CROSSFADE)
        self.view.add_named(themes_page, "themes")
        self.view.add_named(settings_page, "settings")
        return self.view

    def on_gear(self, b):
        """The gear opens the settings, and closes them again."""
        on = b.get_active()
        self.view.set_visible_child_name("settings" if on else "themes")
        self.wtitle.set_title(_("Settings") if on else "Dayscape")
        self.back.set_visible(on)

    def on_uninstall(self):
        d = Adw.AlertDialog(heading=_("Uninstall Dayscape…").rstrip("…") + "?",
                            body=_("Dayscape goes away with all its themes and settings, and your old wallpaper comes back. Your own photos are not touched."))
        d.add_response("no", _("Cancel"))
        d.add_response("yes", _("Uninstall Dayscape…").rstrip("…"))
        d.set_response_appearance("yes", Adw.ResponseAppearance.DESTRUCTIVE)
        d.set_close_response("no")

        def done(ok):
            if ok:
                self.get_application().quit()
            else:
                self.set_sensitive(True)
                self.toast.add_toast(Adw.Toast(title=_("Couldn't remove Dayscape. Nothing was changed.")))

        def answer(_d, r):
            if r == "yes":
                self.set_sensitive(False)
                threading.Thread(target=lambda: GLib.idle_add(done, core.uninstall()), daemon=True).start()
        d.connect("response", answer)
        d.present(self)

    def build_empty(self):
        self.empty = Adw.StatusPage(icon_name="weather-few-clouds-symbolic", title=_("Add your first dynamic wallpaper"))
        b = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12, halign=Gtk.Align.CENTER)
        self.found_btn = Gtk.Button(css_classes=["pill", "suggested-action"])
        self.found_btn.connect("clicked", lambda *_a: self.import_paths(self._found))
        b.append(self.found_btn)
        for label, fn, tip in ((_("Choose a file…"), self.on_add_file, _("A .heic from a Mac or a .ddw theme")),
                               (_("Use your own photos…"), self.on_add_photos, _("Photos of one place at different times of day")),
                               (_("Make one photo dynamic…"), self.on_add_one, _("Dayscape paints dawn, sunset and night onto it"))):
            x = Gtk.Button(label=label, css_classes=["pill"], tooltip_text=tip)
            x.connect("clicked", lambda *_a, f=fn: f())
            b.append(x)
        self.empty.set_child(b)
        return self.empty

    # ---------- state ----------
    def refresh_all(self):
        ts = core.themes()
        self._found = core.find_dynamic() if not ts else []
        if not ts and self._found:                       # wallpapers already on the computer: offer them first
            self.found_btn.set_visible(bool(self._found))
            self.found_btn.set_label(_("Set Up Wallpapers"))
            self.found_btn.set_tooltip_text(_("Adds the dynamic wallpapers already on this computer"))
            self.empty.set_description(_("Dynamic wallpapers change with the sun – bright at noon, warm at sunset, "
                                         "dark at night. Bring one from a Mac, a theme file, or your own photos."))
            self.stack.set_visible_child_name("empty")
            self.gear.set_active(False)
            self.gear.set_visible(False)
            self.use.set_visible(False)
            return
        if ts and not core.theme(self.c.get("theme") or ""):
            self.c["theme"] = ts[0]["id"]
            core.save(self.c)
        self.stack.set_visible_child_name("main")
        self.gear.set_visible(True)
        self.fill_cards(ts)
        self.refresh_state()

    def look_for_new(self):
        """New dynamic wallpapers in Downloads or Pictures (e.g. just downloaded in the browser)."""
        if not core.themes():
            return
        def work():
            new = core.find_dynamic()
            GLib.idle_add(show, new)

        def show(new):
            self._new = new
            if new:
                self.banner.set_title(_("New dynamic wallpaper found: {}").format(os.path.basename(new[0])) if len(new) == 1
                                      else _("{} new dynamic wallpapers found on this computer").format(len(new)))
            self.banner.set_revealed(bool(new))
        threading.Thread(target=work, daemon=True).start()

    def refresh_state(self):
        self.stop_play()
        self._marked = None
        self.show_space()
        loc = self.c["location"]
        day0 = sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
        rise, sett = core._sun_times(day0, loc)
        self.loc_row.set_title(loc["name"])
        if rise is None or sett is None:
            alt = sun.position(sun.now(), loc["lat"], loc["lon"])[0]
            self.loc_row.set_subtitle(_("The sun stays up all day") if alt > 0 else _("The sun stays down all day"))
        else:
            self.loc_row.set_subtitle(_("Sunrise {} · Sunset {}").format(hm(rise), hm(sett)))
        self.scale.clear_marks()
        for s, label in ((rise, "☀"), (sett, "☾")):
            if s is not None:
                self.scale.add_mark(s, Gtk.PositionType.BOTTOM, f"{label} {hm(s)}")
        self.show_target()
        self.sync_daily()
        self.use.set_visible(not self.c.get("active") and bool(core.theme(self.c.get("theme") or "")))
        on = self.c.get("active")
        self.off_btn.set_visible(bool(on))
        self.status_row.set_title(_("Dayscape is on") if on else _("Dayscape is off"))
        self.status_row.set_subtitle(_("Your wallpaper follows the sun in {}").format(loc["name"]) if on
                                     else _("Pick a theme and press “Use as wallpaper”"))
        for n, (row, b) in self.alone_rows.items():
            on = n in (self.c.get("alone") or [])
            row.set_active(on)
            if b:
                b.set_visible(on)
        self.split()
        self.select_card()
        self.fill_strip()
        locked = self.c.get("mode", "dynamic") != "dynamic" or self.locked_here()
        self.now_btn.set_tooltip_text(_("Back to now – the wallpaper follows the sun again") if locked
                                      else _("Follows the time right now: the slider and the picture move with the clock. Click to come back here after looking at another time."))
        stopped = self.stopped_at()
        if stopped is not None:
            self.follow = False
        self.segs = core.timeline(self.c, self.scr, day0)
        self.frames.clear()
        threading.Thread(target=self.warm, args=(list(self.segs),), daemon=True).start()
        if getattr(self, "_stop_timer", None):               # you're dragging: never pull the slider away
            self.let_go()
            self.show_at(self.scale.get_value())
        elif self.follow:
            self.go_now()
        elif stopped is not None:
            self._setting = True
            self.scale.set_value(stopped)
            self._setting = False
            self.show_at(self.scale.get_value())
        else:
            self.show_at(self.scale.get_value())

    ORDER = ["Dayscape Originals", "macOS Big Sur", "macOS Tahoe", "macOS Sequoia", "macOS Sonoma", "macOS Ventura", "macOS Monterey",
             "macOS Catalina", "macOS Mojave", "Anime and games", "Community", "WinDynamicDesktop", "My photos"]

    def fill_strip(self):
        was = [b.pic.get_paintable() for b in getattr(self, "strip_btns", [])]
        smooth = self.get_settings().get_property("gtk-enable-animations")
        while (ch := self.strip.get_first_child()) is not None:
            self.strip.remove(ch)
        self.strip_btns = []
        t = core.theme(self.current_for_target() or "")
        if not t:
            return
        loc = self.c["location"]
        day0 = sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
        times = core._sun_times(day0, loc)
        first = {}
        light = t["kind"] == "light"
        if light:                                         # over a hundred pictures: a few of them show the day
            first = {i: sec for sec, i in core.key_pictures(t, day0, loc)}
            order = list(first)
        else:
            for m in range(0, 24 * 60, 2):
                i = core.pick(t, day0 + timedelta(minutes=m), loc, times)
                first.setdefault(i, m * 60)
            order = sorted(range(t["count"]), key=lambda i: (i not in first, first.get(i, 0)))
        top = max(sun.position(day0 + timedelta(minutes=m), loc["lat"], loc["lon"])[0] for m in range(0, 1440, 10))
        for i in order:
            pic = Preview(16 / 9, content_fit=Gtk.ContentFit.COVER, overflow=Gtk.Overflow.HIDDEN)
            pic.max_h = 63
            pic.set_paintable(picture(core.image(t, i, True), 112, 63))
            v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4)
            v.append(pic)
            shown = i in first
            summer = not shown and t["kind"] == "solar" and any(e[2] == i and e[0] > top for e in t["entries"])
            v.append(Gtk.Label(label=hm(first[i]) if shown else _("Not showing"),
                               css_classes=["caption"] + ([] if shown else ["dim-label"])))
            b = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, css_classes=["ds-frame"], margin_top=3, margin_bottom=3,
                        tooltip_text=_("The light at {} today. It moves all day, like the real sun").format(hm(first[i])) if light
                        else _("Shown from {} today").format(hm(first[i])) if shown
                        else _("Shown when the sun is high – in summer at your place") if summer
                        else _("The sun doesn't get there today at your place – it shows in other seasons"))
            b.append(v)
            b.idx, b.pic = i, pic
            n = len(self.strip_btns)
            if smooth and n < len(was) and was[n] is not None:
                pic.follow(was[n])
            dbl = Gtk.GestureClick(button=1)
            dbl.connect("pressed", lambda g, n, _x, _y, tid=t["id"], i=i: n == 2 and self.lock_picture(tid, i))
            b.add_controller(dbl)
            b.set_tooltip_text(b.get_tooltip_text() + "\n" + _("Double-click to keep this picture all day"))
            self.strip.append(b)
            self.strip_btns.append(b)
        for _i in range(9 - len(order)):                  # empty places: the pictures keep their size from theme to theme
            self.strip.append(Gtk.Box())

    def mark_strip(self, key):
        """Ring the picture that's on screen at the slider's time."""
        if not key or not getattr(self, "strip_btns", None):
            return
        tid = self.current_for_target()
        mine = key[self.target:self.target + 1] if self.each_alone() else ()      # two screens can show the same landscape at different times
        cur = next((i % core.MOON for t_, i in (*mine, *key) if t_ == tid), None)
        if cur is not None and core.is_light(tid):            # ring the nearest of the few that are shown
            loc, day0 = self.c["location"], sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
            at = {i: s for s, i in core.moments(tuple(core.theme(tid)["entries"]), day0, loc["lat"], loc["lon"])}
            gap = lambda a, b: min((a - b) % 86400, (b - a) % 86400)
            cur = min((b.idx for b in self.strip_btns), default=cur,
                      key=lambda i: gap(at.get(i, 0), at[cur]) if cur in at else i != cur)
        for b in self.strip_btns:
            (b.add_css_class if b.idx == cur else b.remove_css_class)("ds-on")

    def fill_cards(self, ts):
        while (ch := self.cats.get_first_child()) is not None:
            self.cats.remove(ch)
        self.flows = []
        now = sun.now()
        kinds = {"solar": _("follows the sun"), "light": _("follows the sun"), "time": _("follows the clock"), "phases": _("sunrise, day, sunset, night")}
        groups = {}
        for t in ts:
            groups.setdefault(t.get("category") or core.category(t["name"], t.get("source")), []).append(t)
        have = {t["name"] for t in ts if t.get("source") == "originals"}
        for name, (mb, _key) in core.ORIGINALS.items():      # not downloaded yet: shown dimmed, fetched on click
            if name not in have:
                groups.setdefault("Dayscape Originals", []).append({"gallery": name, "name": name, "mb": mb, "count": core.ORIGINAL_PICTURES})
        groups.setdefault("My photos", []).append({"add": True})      # always last: your own, and the card that adds more
        self.gallery_pics = {}
        self.cards_of = {}
        order = sorted(groups, key=lambda c: (100 if c == "My photos" else self.ORDER.index(c) if c in self.ORDER else 99, c))
        for cat in order:
            if len(groups) > 1:
                tips = {"Anime and games": _("Popular dynamic wallpapers by other people, from {}").format("GitHub"),
                        "Community": _("Dynamic wallpapers made by other people"),
                        "WinDynamicDesktop": _("Themes made for the Windows app WinDynamicDesktop"),
                        "My photos": _("Themes you made from your own photos"),
                        "Dayscape Originals": _("Made by Dayscape with AI, for every time of day")}
                self.cats.append(Gtk.Label(label=core.HEADINGS.get(cat) or (_("Add Picture") if cat == "My photos" else _(cat)), xalign=0, css_classes=["title-4"], margin_top=6,
                                           tooltip_text=tips.get(cat, _("Apple's wallpapers from {}").format(cat))))
            flow = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.SINGLE, homogeneous=True, min_children_per_line=3,
                               max_children_per_line=5, column_spacing=6, row_spacing=6, activate_on_single_click=True)
            flow.connect("child-activated", self.on_card)
            self.flows.append(flow)
            self.cats.append(flow)
            for t in groups[cat]:
                if "add" in t:
                    flow.append(self.add_card())
                    continue
                if "gallery" in t:
                    flow.append(self.gallery_card(t))
                    continue
                pic = Gtk.Picture(content_fit=Gtk.ContentFit.COVER, css_classes=["ds-thumb"], overflow=Gtk.Overflow.HIDDEN,
                                  width_request=CARD_W, height_request=CARD_H)
                try:
                    pic.set_paintable(picture(core.card(t), 320, CARD_H))     # half day, half night
                except Exception:
                    pic.set_paintable(picture(core.image(t, 0, True), 320, CARD_H))
                v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
                child = Gtk.FlowBoxChild(child=v, css_classes=["ds-card"])
                v.append(self.new_pictures(t, pic, child) if core.is_old(t) else pic)
                v.append(Gtk.Label(label=core.title(t), xalign=0, ellipsize=3, css_classes=["heading"]))
                child.tid = t["id"]
                child.set_tooltip_text(_("{} pictures · {}").format(t["count"], kinds.get(t["kind"], "")) + "\n"
                                   + _("Double-click to set as wallpaper · Right-click to remove"))
                click = Gtk.GestureClick(button=3)
                click.connect("pressed", lambda g, _n, x, y, t=t, ch=child: self.card_menu(ch, t, x, y))
                child.add_controller(click)
                dbl = Gtk.GestureClick(button=1)
                dbl.connect("pressed", lambda g, n, _x, _y: n == 2 and self.use_now())
                child.add_controller(dbl)
                flow.append(child)

        if self.gallery_pics:
            threading.Thread(target=self.load_gallery_thumbs, args=(dict(self.gallery_pics),), daemon=True).start()

    def renew_next(self):
        """Older pictures are replaced by themselves, one landscape at a time, with the bar on its card."""
        if self.getting or Gio.NetworkMonitor.get_default().get_network_metered():
            return False
        for name, what in list(getattr(self, "cards_of", {}).items()):
            t = next((t for t in core.themes() if t["name"] == name and core.is_old(t)), None)
            if t and name not in self._renewed:
                self._renewed.add(name)
                child = what[1].get_ancestor(Gtk.FlowBoxChild)
                if child:
                    self.download(child, what, False)
                    break
        return False

    def new_pictures(self, t, pic, child):
        """An own landscape from an older version: a button on its card fetches the new pictures."""
        ov = Gtk.Overlay(child=pic)
        box = Gtk.Box(spacing=6)
        box.append(Gtk.Image(icon_name="folder-download-symbolic"))
        box.append(Gtk.Label(label=_("Get the rest") if t.get("starter") else _("New pictures")))
        mb = core.ORIGINALS[t["name"]][0]
        b = Gtk.Button(child=box, css_classes=["osd", "pill", "ds-new"], halign=Gtk.Align.CENTER, valign=Gtk.Align.CENTER,
                       tooltip_text=("" if t.get("starter") else _("The light now moves in small steps, like the real sun, and the shadows glide along.") + "\n")
                       + _("{} pictures · {}").format(core.ORIGINAL_PICTURES, f"8K · {mb} MB") + "\n" + _("Click to download"))
        bar = Filling()
        if t.get("starter"):
            bar.quiet()
        ov.add_overlay(b)
        ov.add_overlay(bar)
        child.update = (t["name"], pic, b, bar)
        self.on_its_way(child, child.update)
        b.connect("clicked", lambda *_a: self.download(child, child.update))
        return ov

    def add_card(self):
        """The dashed card at the very bottom: make a landscape of your own pictures."""
        pic = Gtk.Picture(content_fit=Gtk.ContentFit.COVER, css_classes=["ds-add"], width_request=CARD_W, height_request=CARD_H,
                          paintable=Gdk.Paintable.new_empty(640, 360))      # empty, but as big as the others
        ov = Gtk.Overlay(child=pic)
        ov.add_overlay(Gtk.Image(icon_name="list-add-symbolic", pixel_size=28, css_classes=["dim-label"],
                                 halign=Gtk.Align.CENTER, valign=Gtk.Align.CENTER))
        child = Gtk.FlowBoxChild(child=ov, css_classes=["ds-card"], valign=Gtk.Align.START)
        child.tid = None
        child.set_tooltip_text(_("Make a theme of your own pictures – click, or drop them here"))
        return child

    def gallery_card(self, g):
        pic = Gtk.Picture(content_fit=Gtk.ContentFit.COVER, css_classes=["ds-thumb", "ds-dim"],
                          overflow=Gtk.Overflow.HIDDEN, width_request=CARD_W, height_request=CARD_H)
        self.gallery_pics[g["name"]] = pic
        ov = Gtk.Overlay(child=pic)
        icon = Gtk.Image(icon_name="folder-download-symbolic", pixel_size=22, css_classes=["osd", "ds-get"],
                         halign=Gtk.Align.CENTER, valign=Gtk.Align.CENTER)
        bar = Filling()
        ov.add_overlay(icon)
        ov.add_overlay(bar)
        v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        v.append(ov)
        v.append(Gtk.Label(label=g["name"], xalign=0, ellipsize=3, css_classes=["heading", "dim-label"]))
        child = Gtk.FlowBoxChild(child=v, css_classes=["ds-card"])
        child.tid = None
        child.gallery = (g["name"], pic, icon, bar)
        self.on_its_way(child, child.gallery)
        child.set_tooltip_text(_("Made by Dayscape with AI, for every time of day") + "\n"
                               + _("{} pictures · {}").format(g["count"], f"8K · {g['mb']} MB") + "\n" + _("Click to download"))
        return child

    def load_gallery_thumbs(self, pics):
        """Fetch the small previews (cached after the first time) and show each as soon as it's here."""
        def show(pic, ready):
            pic.set_paintable(ready)
            return False
        for name, pic in pics.items():
            try:
                GLib.idle_add(show, pic, picture(core.gallery_thumb(name), 320, CARD_H))
            except Exception:
                pass

    def on_its_way(self, child, what):
        """A card that is made again while its pictures are coming in carries on where it was."""
        name, pic, icon, bar = what
        self.cards_of[name] = what
        if name in self.getting:
            pic.remove_css_class("ds-dim")
            icon.set_visible(False)
            bar.show(*self.getting[name])
            bar.set_visible(True)

    def download(self, child, what=None, picked=True):
        """Fetch a theme. Several can come in at once: the one you clicked last goes up when it's here."""
        name = (what or child.gallery)[0]
        if picked:
            self.wanted = name
        if name in self.getting:
            return
        self.getting[name] = (0.0, _("Connecting…"))
        before = next((t["entries"] for t in core.themes() if t["name"] == name and t.get("starter")), [])
        self.on_its_way(child, what or child.gallery)

        def work():
            try:
                last = [None]

                def step(f, got, size, what):            # a few hundred MB: don't wake the window for every bit of it
                    now = (round(f * 200), coming(got, size, what))
                    if now != last[0]:
                        last[0] = now
                        GLib.idle_add(show, f, now[1])
                tid = core.gallery_get(name, step, picked, lambda tid: GLib.idle_add(started, tid))
                GLib.idle_add(done, tid, None)
            except Exception as e:
                net = isinstance(e, OSError) and e.errno not in (28, 122, 30, 13)      # not the disk
                GLib.idle_add(done, None, _("no answer from the internet. Click it again to carry on where it stopped") if net else str(e))

        def show(f, text):
            if name in self.getting:
                self.getting[name] = (f, text)
                self.cards_of[name][3].show(f, text)
            return False

        early = []                                       # the pictures it started with, once it is in use

        def use(tid):
            if self.wanted != name:                      # you have picked something else since
                pass
            elif core.together(self.c, self.scr):
                self.c["theme"] = tid
            else:
                self.c["screens"][self.scr[self.target]["name"]] = tid

        def started(tid):
            """The first pictures are here: up on the screen with it, the rest comes after."""
            early.append(core.theme(tid)["entries"])
            use(tid)
            core.save(self.c)
            self.refresh_all()
            if self.c.get("active"):
                self.changed()
            return False

        def done(tid, err):
            self.getting.pop(name, None)
            GLib.timeout_add_seconds(2, self.renew_next)
            if err:
                _n, pic, icon, bar = self.cards_of[name]
                bar.set_visible(False)
                icon.set_visible(True)
                if not what and not early:
                    pic.add_css_class("ds-dim")
                self.toast.add_toast(Adw.Toast(title=_("Couldn't download {}: {}").format(name, err), timeout=8))
                return
            if what or early:                            # new pictures for one you have: it stays where it is used
                core.relock(self.c, tid, early[0] if early else before, core.theme(tid)["entries"])
            else:
                use(tid)
            core.save(self.c)
            self.refresh_all()
            if self.c.get("active"):
                self.changed()
        threading.Thread(target=work, daemon=True).start()

    def sync_daily(self):
        """The two switches for a new theme every day follow what you chose elsewhere."""
        self._setting = True
        self.daily_row.set_active(bool(self.c.get("shuffle")))
        self._setting = False
        self.each_row.set_visible(len(self.scr) > 1 and bool(self.c.get("shuffle")))

    def current_for_target(self):
        same = core.together(self.c, self.scr)
        if not same and self.scr[self.target]["name"] in (self.c.get("alone") or []):
            return ""
        if self.c.get("shuffle"):
            return core.daily_themes(self.c, self.scr)[self.target if self.target < len(self.scr) else 0]
        if same:
            return self.c.get("theme")
        return core.theme_on(self.c, self.scr[self.target]["name"])

    def select_card(self):
        want = self.current_for_target()
        for flow in getattr(self, "flows", []):
            flow.unselect_all()
            ch = flow.get_first_child()
            while ch:
                if getattr(ch, "tid", None) == want:
                    flow.select_child(ch)
                ch = ch.get_next_sibling()

    # ---------- preview ----------
    def frame(self, key):
        """(the desktop, the same as soft light behind the screens), ready for the graphics card."""
        from PIL import Image, ImageFilter
        fr = self.frames.pop(key, None)
        if fr is None:
            px, st = pixels(), self.picture                # as many pixels as the preview shows, not more
            im = core.render(key, self.scr, small=True, size=(1060 * px, round((370 - st.TOP - st.BOTTOM) * px * st.H / max(s["h"] for s in self.scr)) if st.row else 370 * px))
            soft = im.resize((64, 24), Image.BOX).filter(ImageFilter.GaussianBlur(3)).resize((512, 192), Image.BICUBIC)
            fr = texture(im), texture(soft)
        self.frames[key] = fr                             # newest last
        while len(self.frames) > self.keep:               # a day can have 80 pictures: never hold them all
            self.frames.pop(next(iter(self.frames)), None)
        return fr

    def warm(self, segs):
        if len(segs) > KEEP:                              # they are drawn as you get to them instead (15 ms)
            return
        for _s, key in segs:
            try:
                self.frame(key)
            except Exception:
                pass

    # the whole day in ten seconds – only here in the window, the wallpaper stays as it is
    def play(self):
        day0 = sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
        segs = core.timeline(dict(self.c, locks={}, mode="dynamic"), self.scr, day0)
        if not segs or getattr(self, "_stop_timer", None):
            return
        self.playing = me = {"t": None, "from": self.scale.get_value(), "segs": segs}
        self.play_btn.set_icon_name("media-playback-stop-symbolic")
        n = max(0, sum(s <= me["from"] for s, _k in segs) - 1)

        def ahead():                                      # keep a few pictures ready in front of the one shown
            for k in range(len(segs)):
                while self.playing is me and k > me.get("at", 0) + 5:
                    time.sleep(0.02)
                if self.playing is not me:
                    return
                try:
                    key = segs[(n + k) % len(segs)][1]
                    if key not in self.frames:
                        self.frame(key)
                except Exception:
                    pass
        threading.Thread(target=ahead, daemon=True).start()

        def step(_w, clock):
            if self.playing is not me:
                return False
            now = clock.get_frame_time() / 1e6
            me["t"] = me["t"] or now
            f = (now - me["t"]) / 10
            if f >= 1 or not self.get_mapped():
                self.stop_play()
                return False
            sec = (me["from"] + f * 86400) % 86400
            me["at"] = (sum(s <= sec for s, _k in segs) - 1 - n) % len(segs)
            self._setting = True
            self.scale.set_value(sec)
            self._setting = False
            self.show_at(sec)
            return True
        self.add_tick_callback(step)

    def stop_play(self, back=True):
        me, self.playing = self.playing, None
        if not me:
            return
        self.play_btn.set_icon_name("media-playback-start-symbolic")
        if back and self.follow:
            self.go_now()
        elif back:
            self._setting = True
            self.scale.set_value(me["from"])
            self._setting = False
            self.show_at(me["from"])

    def blend_at(self, sec):
        """Same crossfades GNOME will do: centred on each switch, up to an hour long."""
        if self.playing:
            return core.blend(self.playing["segs"], sec, core.fade(self.c))
        segs = self.segs
        if not segs:
            return None, None, 0
        lk = core.locked_key(self.c, segs[0][1])
        if lk:
            return lk, None, 0
        a, b, f = core.blend(segs, sec, core.fade(self.c))
        if self.each_alone() and not self.follow:            # the slider is the chosen screen's: the others stay as they are now
            n = sun.now()
            a0, b0, f0 = core.blend(segs, n.hour * 3600 + n.minute * 60 + n.second, core.fade(self.c))
            rest = b0 if b0 is not None and f0 > 0.5 else a0
            a, b = (k and tuple(k[i] if i == self.target else rest[i] for i in range(len(rest))) for k in (a, b))
            if a == b:
                b, f = None, 0
        return a, b, f

    def show_at(self, sec):
        a, b, f = self.blend_at(sec)
        self.clock.set_label(hm(sec))
        loc = self.c["location"]
        t = sun.now().replace(hour=0, minute=0, second=0, microsecond=0) + timedelta(seconds=sec)
        alt = sun.position(t, loc["lat"], loc["lon"])[0]
        if alt > 6:
            mood = _("Daylight")
        elif alt > -1:
            mood = _("Golden hour")
        elif alt > -12:
            mood = _("Twilight")
        else:
            mood = _("Night")
        mode = self.c.get("mode", "dynamic")
        if getattr(self, "_stop_timer", None):
            mode = "dynamic"                                 # still dragging: say what the light is like there
        elif mode == "dynamic" and self.locked_here():
            mood = _("Locked picture") if self.stopped_at() is None else _("Stopped here")
        if mode != "dynamic":
            mood = {"day": _("Locked: day"), "night": _("Locked: night"), "at": _("Stopped here")}.get(mode, _("Locked picture"))
        if self.playing:
            mode, mood = "play", _("Playing your day")
        self.when.set_label(mood)
        if a is None:
            return
        near = b if b is not None and f > 0.5 else a
        if near != getattr(self, "_marked", None):
            self._marked = near
            self.mark_strip(near)
        try:
            self.picture.put(self.frame(a), self.frame(b) if b is not None and f > 0.01 else None, f, now=bool(getattr(self, "_stop_timer", None) or self.playing))
        except Exception as e:
            print("dayscape: preview:", e, file=sys.stderr)

    def on_scrub(self, sc):
        if not getattr(self, "_setting", False):
            self.stop_play(back=False)
            self.follow = False
            self.let_go()
            # let go, and the wallpaper stops right there; with the arrow keys, when the slider has been still for a moment
            if (getattr(self, "_stop_timer", None) or 0) > 0:
                GLib.source_remove(self._stop_timer)
            self._stop_timer = -1 if self._held else GLib.timeout_add(600, self._stop_due)
            self.show_at(sc.get_value())
            self.live.show(*self.blend_at(sc.get_value()))
        else:
            self.show_at(sc.get_value())

    def on_press(self, c, _e):
        e = c.get_current_event()                             # the one handed over is empty in some versions of PyGObject
        kind = e.get_event_type() if e else None
        if kind in (Gdk.EventType.BUTTON_PRESS, Gdk.EventType.TOUCH_BEGIN):
            self._held = True
        elif kind in (Gdk.EventType.BUTTON_RELEASE, Gdk.EventType.TOUCH_END, Gdk.EventType.TOUCH_CANCEL):
            self._held = False
            if (getattr(self, "_stop_timer", None) or 0) < 0:
                GLib.idle_add(self._stop_due)                 # after the slider itself has heard of it
        return False

    def come_near(self, here):
        if getattr(self, "_near", None):
            GLib.source_remove(self._near)
        self._near = GLib.timeout_add(120 if here else 20000, self._heat if here else self._cool)

    def _heat(self):
        """The whole day's pictures, nearest first, so that none has to be drawn while you drag."""
        self._near = None
        segs, sec = list(self.segs), self.scale.get_value()
        self.keep = max(KEEP, len(segs) + 2)
        near = sorted(segs, key=lambda q: min((q[0] - sec) % 86400, (sec - q[0]) % 86400))
        job = self._warming = object()

        def work():
            for _s, key in near:
                if self._warming is not job:
                    return
                try:
                    if key not in self.frames:
                        self.frame(key)
                except Exception:
                    pass
        threading.Thread(target=work, daemon=True).start()
        self.live.start()
        return False

    def _cool(self):
        """You are somewhere else: the memory goes back."""
        self._near = self._warming = None
        self.keep = KEEP
        while len(self.frames) > KEEP:
            self.frames.pop(next(iter(self.frames)), None)
        return False

    def _stop_due(self):
        self._stop_timer = None
        if self.stop_here() is None:                          # nothing changed: the wallpaper is already this one
            self.live.leave(200)
        self.show_at(self.scale.get_value())
        return False

    def each_alone(self):
        """Is the slider for one screen only?"""
        return not self.c.get("same", True) and len(self.scr) > 1

    def stopped_at(self):
        """The time the chosen screen (or all of them) was stopped at, None when it follows the sun."""
        if self.c.get("mode") == "at":
            return self.c.get("at", 43200)
        if not self.each_alone() or self.c.get("mode", "dynamic") != "dynamic":
            return None
        k = (self.c.get("locks") or {}).get(self.scr[self.target]["name"]) or []
        return k[2] if len(k) > 2 and k[0] == self.current_for_target() else None

    def split(self):
        """Every screen was stopped at one time, but now they are chosen one by one: each gets a stop of its own."""
        if self.c.get("mode") != "at" or not self.each_alone():
            return
        sec = self.c.get("at", 43200)
        day0 = sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
        a, b, f = core.blend(core.timeline(self.c, self.scr, day0), sec, core.fade(self.c))
        if a is None:
            return
        locks = self.c["locks"] = dict(self.c.get("locks") or {})
        for x, (tid, i) in zip(self.scr, b if b is not None and f > 0.5 else a):
            if tid[0] != "=" and (locks.get(x["name"]) or [None])[0] != tid:
                locks[x["name"]] = [tid, i, sec]
        self.c["mode"] = "dynamic"

    def join(self, name):
        """All screens the same again: they stop where this one is stopped, or follow the sun like it."""
        k = (self.c.get("locks") or {}).get(name) or []
        self.c["locks"] = {x["name"]: k for x in self.scr} if len(k) == 2 else {}
        if len(k) > 2 and self.c.get("mode", "dynamic") == "dynamic":
            self.c["mode"], self.c["at"] = "at", k[2]

    def let_go(self):
        """Dragging always moves the picture: a locked picture (or day/night) is released first. Another screen's stays."""
        locks = self.c.get("locks") or {}
        free = self.target_screens()
        held = [n for n in free if n in locks]
        if not held and self.c.get("mode", "dynamic") in ("dynamic", "at"):
            return
        for n in held:
            del locks[n]
        self.c["mode"] = "dynamic"                         # stop_here() saves where you let go
        day0 = sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
        self.segs = core.timeline(self.c, self.scr, day0)
        threading.Thread(target=self.warm, args=(list(self.segs),), daemon=True).start()

    def locked_here(self):
        locks = self.c.get("locks") or {}
        return any(n in locks for n in self.target_screens())

    def on_now(self):
        """Back to now: the chosen screen(s) follow the sun again."""
        self.stop_play()
        locks = self.c.get("locks") or {}
        if self.c.get("mode", "dynamic") != "dynamic" or self.locked_here():
            self.c["mode"] = "dynamic"
            for n in self.target_screens():
                locks.pop(n, None)
            self.changed()
        self.go_now()

    def stop_here(self):
        """You let go of the slider: the wallpaper stays at that moment until you press Automatic."""
        if self.follow or not self.c.get("active"):    # off: dragging only looks, it changes nothing
            return None
        sec = int(self.scale.get_value())
        if self.each_alone():                          # just this screen; the others go on as they are
            a, b, f = self.blend_at(sec)
            if a is None or a[self.target][0][0] == "=":
                return None
            tid, i = (b if b is not None and f > 0.5 else a)[self.target]
            self.c.setdefault("locks", {})[self.scr[self.target]["name"]] = [tid, i, sec]
            self.c["mode"] = "dynamic"
            self.changed()
            return False
        if self.c.get("mode") == "at" and abs(self.c.get("at", -1) - sec) < 60:
            return None
        self.c["mode"], self.c["at"] = "at", sec
        self.changed()
        return False

    def target_screens(self):
        """The screens the chooser points at: all of them, or the one picked."""
        if core.together(self.c, self.scr):
            return [s["name"] for s in self.scr]
        return [self.scr[self.target]["name"]]

    def lock_picture(self, tid, idx):
        """Double-click in the strip: this one picture, all day – on the chosen screen(s) only."""
        locks = self.c.setdefault("locks", {})
        for n in self.target_screens():
            locks[n] = [tid, idx]
        if self.c.get("mode", "dynamic") != "dynamic":
            self.c["mode"] = "dynamic"
        self.changed()
        if not self.c.get("active"):
            self.activate_dayscape()

    def go_now(self):
        self.follow = True
        n = sun.now()
        self._setting = True
        self.scale.set_value(n.hour * 3600 + n.minute * 60 + n.second)
        self._setting = False
        self.show_at(self.scale.get_value())

    def tick(self):
        if self.follow and self.get_mapped() and not self.playing:
            self.go_now()
        return True

    # ---------- actions ----------
    def place_screen(self, ov, w, r):
        if not hasattr(w, "idx"):
            return False
        x, y, wd, h = self.picture.places()[w.idx]
        r.x, r.y, r.width, r.height = round(x), round(y), max(1, round(wd)), max(1, round(h))
        return True

    def remember_size(self, *_a):
        """Open next time exactly as big as you left it."""
        c = core.load()
        c["maximized"] = self.is_maximized()
        if not self.is_maximized():
            c["window"] = [self.get_width(), self.get_height()]
        core.save(c)
        return False

    def layout(self):
        """'row' (side by side), 'column' (stacked) or None (anything else)."""
        if len({s["y"] for s in self.scr}) == 1:
            return "row"
        if len({s["x"] for s in self.scr}) == 1:
            return "column"
        return None

    def screen_name(self, i):
        """The screen's own model name, as GNOME reads it from the monitor."""
        m = self.scr[i].get("model") or ""
        if m.startswith("built-in"):
            return _("Built-in screen") + m[8:]
        return m or _("Screen {}").format(i + 1)

    def screen_info(self, i):
        s = self.scr[i]
        return f"{self.screen_name(i)} · {s['w']}×{s['h']} · {s['name']}"

    def on_monitors(self, *_a):
        """A screen was plugged in or out: rebuild for the new layout (and redo the wallpaper if on)."""
        new = core.screens()
        if [(s["name"], s["x"], s["y"], s["w"], s["h"]) for s in new] == [(s["name"], s["x"], s["y"], s["w"], s["h"]) for s in self.scr]:
            return False
        self.scr = new
        self.target = 0
        old = self.stack.get_child_by_name("main")
        self.stack.remove(old)
        self.stack.add_named(self.build_main(), "main")
        self.refresh_all()
        if self.c.get("active") and not core.helper_running():   # the helper redoes it otherwise
            self.run_apply(quiet=True)
        return False

    def choose_target(self, i):
        """-1 = every screen, else that screen alone."""
        same = i < 0
        if not same:
            self.target = i
        if same != self.c.get("same", True):
            self.set_opt("same", same)
        else:
            self.show_target()
            self.select_card()
            self.fill_strip()
            stopped = self.stopped_at()
            if stopped is None:
                self.go_now()
            else:                                         # the slider goes to where this screen was stopped
                self.follow = False
                self._setting = True
                self.scale.set_value(stopped)
                self._setting = False
                self.show_at(stopped)

    def show_target(self):
        same = core.together(self.c, self.scr)
        alone = self.c.get("alone") or []
        for i, b in enumerate(self.screen_btns):
            (b.add_css_class if not same and i == self.target else b.remove_css_class)("ds-on")
            b.tag.set_label(self.screen_name(i) + (" · " + _("left alone") if self.scr[i]["name"] in alone else ""))

    def screen_menu(self, b, x, y):
        """Right-click on a screen: everything about just that one."""
        name = self.scr[b.idx]["name"]
        alone = name in (self.c.get("alone") or [])
        pop = Gtk.Popover(has_arrow=False, halign=Gtk.Align.START)
        pop.add_css_class("menu")
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)

        def item(text, fn):
            i = Gtk.Button(css_classes=["flat"], child=Gtk.Label(label=text, xalign=0, css_classes=["body"]))
            i.connect("clicked", lambda *_a: (pop.popdown(), fn()))
            box.append(i)
        one = len(self.scr) < 2                               # then only the moon is left to choose here
        if not one:
            item(_("Choose a landscape for {}").format(self.screen_name(b.idx)), lambda: self.choose_target(b.idx))
        if not alone and not one:
            item(_("Same on all screens"), lambda: self.same_everywhere(name))
        if not one:
            box.append(Gtk.Separator(margin_top=4, margin_bottom=4))
        if not one or alone:
            item(_("Follow the sun again") if alone else _("Leave this screen alone"), lambda: self.leave_alone(name, not alone))
        moon = core.moon_on(self.c, name)
        if not alone:
            item(_("Hide the moon") if moon else _("Show the moon"), lambda: self.moon_here(name, not moon))
            shines = core.sun_on(self.c, name)
            item(_("Hide the sun") if shines else _("Show the sun"), lambda: self.sun_here(name, not shines))
        if alone and core.desktop() != "kde":
            item(_("Choose picture…"), lambda: self.choose_own(name))
        pop.set_child(box)
        pop.set_parent(b)
        pop.connect("closed", lambda p: GLib.idle_add(p.unparent))
        r = Gdk.Rectangle()
        r.x, r.y, r.width, r.height = int(x), int(y), 1, 1
        pop.set_pointing_to(r)
        pop.popup()

    def same_everywhere(self, name):
        """This screen's landscape on all of them."""
        shown = dict(zip([s["name"] for s in self.scr], core.daily_themes(self.c, self.scr))) if self.c.get("shuffle") else {}
        tid = shown[name] if name in shown else self.c.get("theme") if self.c.get("same", True) else core.theme_on(self.c, name)
        if not self.c.get("same", True):
            self.join(name)
        self.c["theme"], self.c["same"], self.c["shuffle"] = tid, True, False
        self.c["screens"] = {}                            # clicking on a screen later must not bring back what it had before
        self.changed()

    def moon_here(self, name, on):
        """The moon on just this screen."""
        core.set_moon(self.c, name, on, [s["name"] for s in self.scr])
        self._setting = True
        self.moon_row.set_active(self.c["moon"])
        self._setting = False
        self.changed()

    def sun_here(self, name, on):
        """The sun on just this screen."""
        core.set_sun(self.c, name, on, [s["name"] for s in self.scr])
        self._setting = True
        self.sun_row.set_active(self.c["sun"])
        self._setting = False
        self.changed()

    def leave_alone(self, name, on):
        """A screen that keeps its own wallpaper."""
        names = [n for n in self.c.get("alone") or [] if n != name] + ([name] if on else [])
        if set(names) != set(self.c.get("alone") or []):
            self.c["alone"] = names
            self.changed()

    def choose_own(self, name):
        f = Gtk.FileFilter(name=_("Photos"))
        f.add_mime_type("image/*")
        store = Gio.ListStore.new(Gtk.FileFilter)
        store.append(f)

        def got(d, res):
            try:
                p = d.open_finish(res).get_path()
            except GLib.Error:
                return
            if p:
                self.c.setdefault("own", {})[name] = p
                self.changed()
        Gtk.FileDialog(title=_("Choose picture…"), filters=store).open(self, None, got)

    def on_card(self, _fb, child):
        if getattr(child, "gallery", None):
            self.download(child)
            self.select_card()          # keep the ring on the theme you have until the new one is here
            return
        if child.tid is None:
            self.select_card()
            self.on_add_photos()
            return
        self.wanted = None                                # your choice wins over a download that finishes later
        if core.together(self.c, self.scr):
            self.c["theme"] = child.tid
            self.c["shuffle"] = False                     # choosing one yourself beats the daily pick
        else:
            name = self.scr[self.target]["name"]
            if self.c.get("shuffle"):                     # the others keep what they show today
                self.c["screens"] = dict(zip([s["name"] for s in self.scr], core.daily_themes(self.c, self.scr)))
                self.c["shuffle"] = False
            self.c["screens"][name] = child.tid
            (self.c.get("locks") or {}).pop(name, None)
            self.follow = True
            self.c["alone"] = [n for n in self.c.get("alone") or [] if n != name]     # you just chose one for it
        self.changed()

    def set_opt(self, key, val):
        if key in ("moon", "sun", "shuffle") and getattr(self, "_setting", False):       # the switch only follows what you chose elsewhere
            return
        if key in ("moon", "sun"):
            self.c[key + "less"] = []                     # the switch is for every screen
        if key == "same" and val and self.each_alone():
            self.join(self.scr[self.target]["name"])
        self.c[key] = val
        if key == "same" and not val:
            for s in self.scr:                            # start every screen from the current theme
                self.c["screens"].setdefault(s["name"], self.c.get("theme"))
        self.changed()

    def changed(self):
        self.drop_rest()                                  # before saving, so it can't write the old choice back
        core.save(self.c)
        self.refresh_state()
        if self.c.get("active"):
            if getattr(self, "_pending", None):
                GLib.source_remove(self._pending)
            self._pending = GLib.timeout_add(150, self._apply_later)

    def _apply_later(self):
        self._pending = None
        self.run_apply(quiet=True)
        return False

    def run_apply(self, quiet=False):
        """Show the picture for now at once. The rest of the day is made by a small, gentle program of its own when
        you have stopped choosing, so the window never has to wait for it."""
        self.drop_rest()
        c = json.loads(json.dumps(self.c))
        self._job = job = getattr(self, "_job", 0) + 1

        def work():
            msg = None
            try:
                with self._showing:                      # one at a time; only the latest choice is worth making
                    if job == self._job:
                        core.show_now(c)
            except Exception as e:
                msg = _("Could not set the wallpaper: {}").format(e)
            GLib.idle_add(done, msg)

        def done(msg):
            if job != self._job:                         # something newer is on its way
                return False
            if not getattr(self, "_stop_timer", None):       # GNOME fades to it for a second; then ours can go
                self.live.leave(1500 if not msg else 0)
            if msg:
                self.toast.add_toast(Adw.Toast(title=msg, timeout=4))
                return False
            was = self.c.get("active")
            for k in ("active", "previous", "previous_kde", "previous_lock"):
                if k in c:
                    self.c[k] = c[k]
            core.save(self.c)
            if not was:
                self.refresh_state()
            self._rest = GLib.timeout_add(1500, self.make_rest)
            return False
        threading.Thread(target=work, daemon=True).start()

    def make_rest(self):
        self._rest = None
        self._maker = subprocess.Popen([sys.executable, "-I", os.path.join(os.path.dirname(os.path.abspath(__file__)), "helper_do.py"), "today"])
        return False

    def drop_rest(self):
        """You chose something else: whatever was being made for the last choice isn't needed."""
        if getattr(self, "_rest", None):
            GLib.source_remove(self._rest)
            self._rest = None
        m, self._maker = getattr(self, "_maker", None), None
        if m and m.poll() is None:
            m.kill()
            m.wait()

    def restart(self):
        """New language: the icon starts over too, then this window."""
        core.restart_helper()
        os.execv(sys.executable, [sys.executable, "-I", os.path.abspath(__file__)])

    def use_now(self):
        """Double-click on a theme: it's your wallpaper right away."""
        if not self.c.get("active"):                      # else changed() already applied it
            self.activate_dayscape()

    def activate_dayscape(self):
        ext = core.other_changer()
        if not ext:
            self.run_apply()
            return
        d = Adw.AlertDialog(heading=_("Another app changes your wallpaper too"),
                            body=_("The extension “{}” would keep replacing Dayscape's wallpaper. Turn it off?").format(ext.split("@")[0]))
        d.add_response("cancel", _("Cancel"))
        d.add_response("off", _("Turn it off"))
        d.set_response_appearance("off", Adw.ResponseAppearance.SUGGESTED)

        def resp(_d, r):
            if r == "off":
                import subprocess
                subprocess.run(["gnome-extensions", "disable", ext])
                self.run_apply()
        d.connect("response", resp)
        d.present(self)

    def on_off(self):
        if not self.c.get("active"):
            self.toast.add_toast(Adw.Toast(title=_("Dayscape isn't on"), timeout=2))
            return
        self.drop_rest()
        core.turn_off(self.c)
        self.c = core.load()
        self.refresh_state()

    def show_space(self):
        """How much room the themes take (counted in the background – never slows the window)."""
        if getattr(self, "_counting", False):
            return
        self._counting = True

        def count():
            total = 0
            for base in (core.THEMES, core.RENDER):
                for dp, _d, fs in os.walk(base):
                    for f in fs:
                        try:
                            total += os.path.getsize(os.path.join(dp, f))
                        except OSError:
                            pass
            n = len(core.themes())
            GLib.idle_add(lambda: (self.space_row.set_subtitle(_("{} themes · {}").format(n, GLib.format_size(total))),
                                   setattr(self, "_counting", False), False)[-1])
        threading.Thread(target=count, daemon=True).start()

    # ---------- updates & problems ----------
    def show_update(self, ver):
        if ver:
            self.new_ver = ver
            self.upd_banner.set_title(_("Dayscape {} is available").format(ver))
            self.upd_btn.set_label(_("Update to {}").format(ver))
            self.upd_btn.add_css_class("suggested-action")
            if updater.can_update():
                self.upd_banner.set_tooltip_text(_("Downloads and installs the new version. Your themes and settings are kept."))
            else:
                self.upd_banner.set_button_label(_("Open"))
            self.upd_banner.set_revealed(True)
        return False

    def on_update(self):
        """The button in Settings: looks, and updates at once if there is something newer."""
        if self.new_ver:
            self.start_update()
            return
        self.upd_btn.set_sensitive(False)
        self.upd_row.set_subtitle(_("Looking…"))

        def found(ver, answered):
            self.upd_btn.set_sensitive(True)
            self.upd_row.set_subtitle("" if ver else _("You have the latest version") if answered else _("No answer – check your internet"))
            if ver:
                self.show_update(ver)
                self.start_update()
            return False

        def look():
            ver = updater.newer_version(core.VERSION, force=True)
            GLib.idle_add(found, ver, updater.answered)
        threading.Thread(target=look, daemon=True).start()

    def start_update(self):
        if not updater.can_update():
            Gio.AppInfo.launch_default_for_uri(f"https://github.com/{updater.REPO}/releases/latest", None)
            return
        self.upd_banner.set_revealed(False)
        d = Adw.AlertDialog(heading=_("Updating Dayscape…"))
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=10)
        lbl = Gtk.Label(label=_("Downloading…"), css_classes=["dim-label"])
        bar = Gtk.ProgressBar()
        box.append(lbl)
        box.append(bar)
        d.set_extra_child(box)
        d.set_can_close(False)
        d.present(self)

        def prog(frac, step):
            def ui():
                lbl.set_label(_("Downloading…") if step == "download" else _("Installing…"))
                bar.set_fraction(frac) if frac is not None else bar.pulse()
                return False
            GLib.idle_add(ui)

        def done(ok):
            if ok:
                core.restart_helper()             # the top-bar helper runs the new code too
                updater.restart()
                self.get_application().quit()
            else:
                d.set_heading(_("Update failed"))
                lbl.set_label(_("Nothing was changed. Try again later."))
                bar.set_visible(False)
                d.add_response("close", _("Close"))
                d.set_can_close(True)
            return False
        threading.Thread(target=lambda: GLib.idle_add(done, updater.update(self.new_ver, prog)), daemon=True).start()

    def on_donate(self):
        Gio.AppInfo.launch_default_for_uri(updater.DONATE_URL, None)

    def on_feedback(self):
        """Write and send, right here – no account needed. What is sent along is shown in the window."""
        if not updater.FEEDBACK_URL:
            return self.on_report()
        try:
            with open("/etc/os-release") as f:
                name = next(l.split("=", 1)[1].strip().strip('"') for l in f if l.startswith("PRETTY_NAME="))
        except (OSError, StopIteration):
            name = "Linux"
        info = f"Dayscape {core.VERSION} · {name} · {os.environ.get('XDG_CURRENT_DESKTOP', '?')}"
        d = Adw.Dialog(title=_("Feedback"), content_width=460)
        tv = Adw.ToolbarView()
        tv.add_top_bar(Adw.HeaderBar())
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12, margin_start=18, margin_end=18, margin_top=6, margin_bottom=18)
        box.append(Gtk.Label(label=_("What is good, what is wrong, or what do you miss?"), wrap=True, xalign=0))
        text = Gtk.TextView(wrap_mode=Gtk.WrapMode.WORD_CHAR, top_margin=10, bottom_margin=10, left_margin=10, right_margin=10, accepts_tab=False)
        box.append(Gtk.ScrolledWindow(child=text, height_request=150, css_classes=["card"], overflow=Gtk.Overflow.HIDDEN))
        contact = Gtk.Entry(placeholder_text=_("Email or Discord, if you want an answer (optional)"))
        box.append(contact)
        box.append(Gtk.Label(label=_("Also sent: {}").format(info), wrap=True, xalign=0, css_classes=["dim-label", "caption"]))
        err = Gtk.Label(wrap=True, xalign=0, css_classes=["error"], visible=False)
        box.append(err)
        send = Gtk.Button(label=_("Send"), css_classes=["suggested-action", "pill"], halign=Gtk.Align.CENTER, sensitive=False)
        box.append(send)
        tv.set_content(box)
        d.set_child(tv)
        buf = text.get_buffer()
        written = lambda: buf.get_text(buf.get_start_iter(), buf.get_end_iter(), False).strip()
        buf.connect("changed", lambda *_a: send.set_sensitive(bool(written())))

        def done(ok):
            if ok:
                d.close()
                self.toast.add_toast(Adw.Toast(title=_("Thank you! Your feedback has been sent"), timeout=4))
            else:
                err.set_label(_("Couldn't send – check your internet connection"))
                err.set_visible(True)
                send.set_sensitive(True)

        def go(_b):
            send.set_sensitive(False)
            err.set_visible(False)
            msg, who = written()[:5000], contact.get_text().strip()[:200]

            def work():
                try:
                    updater.send_feedback(msg, who, info)
                    ok = True
                except Exception:
                    ok = False
                GLib.idle_add(done, ok)
            threading.Thread(target=work, daemon=True).start()
        send.connect("clicked", go)
        d.present(self)
        text.grab_focus()

    def on_report(self):
        """A new GitHub issue with the computer's details filled in – the person sees and edits it before posting."""
        import getpass, platform, urllib.parse
        home, user = os.path.expanduser("~"), getpass.getuser()
        info = [f"- Dayscape {core.VERSION}", f"- Desktop: {os.environ.get('XDG_CURRENT_DESKTOP', '?')} "
                f"({os.environ.get('XDG_SESSION_TYPE', '?')})", f"- Kernel {platform.release()}",
                f"- Screens: " + ", ".join(f"{s['w']}×{s['h']}" for s in self.scr),
                f"- Language: {os.environ.get('LANG', '?')}"]
        try:
            with open("/etc/os-release") as f:
                info.insert(1, "- " + next(l.split("=", 1)[1].strip().strip('"') for l in f if l.startswith("PRETTY_NAME=")))
        except (OSError, StopIteration):
            pass
        body = "\n".join(["### What happened?", "<!-- Write in your own words what is wrong. Any language is fine. -->",
                          "", "", "### My computer", *info]).replace(home, "~")
        if len(user) > 2:
            body = body.replace(user, "<user>")
        url = f"https://github.com/{updater.REPO}/issues/new?" + urllib.parse.urlencode(
            {"title": "Problem: ", "body": body}, quote_via=urllib.parse.quote)
        Gio.AppInfo.launch_default_for_uri(url, None)

    def on_about(self):
        Adw.AboutDialog(application_name="Dayscape", application_icon=core.APP_ID, version=core.VERSION,
                        developer_name="Dazfasta", license_type=Gtk.License.GPL_3_0,
                        website="https://github.com/Dazfasta/dayscape",
                        comments=_("Wallpapers that follow the sun")).present(self)

    # ---------- importing ----------
    def on_add_file(self):
        f = Gtk.FileFilter(name=_("Dynamic wallpapers"))
        for p in ("*.heic", "*.HEIC", "*.ddw"):
            f.add_pattern(p)
        store = Gio.ListStore.new(Gtk.FileFilter)
        store.append(f)
        dlg = Gtk.FileDialog(title=_("Add a dynamic wallpaper"), filters=store)
        dlg.open_multiple(self, None, lambda d, r: self._picked(lambda: d.open_multiple_finish(r)))

    def on_add_photos(self, add=None):
        f = Gtk.FileFilter(name=_("Photos"))
        f.add_mime_type("image/*")
        store = Gio.ListStore.new(Gtk.FileFilter)
        store.append(f)
        dlg = Gtk.FileDialog(title=_("Your own pictures"), filters=store)

        def got(d, res):
            try:
                files = d.open_multiple_finish(res)
            except GLib.Error:
                return
            (add or self.own_pictures)([f.get_path() for f in files if f.get_path()])
        dlg.open_multiple(self, None, got)

    def own_pictures(self, paths):
        """The window where you order your pictures or give each its time."""
        import photos

        def done(name, files, times):
            busy = Adw.Toast(title=_("Adding…") + " 0 %", timeout=0)
            self.toast.add_toast(busy)

            def work():
                try:
                    tid, err = core.import_own(name, files, times, lambda f: GLib.idle_add(busy.set_title, _("Adding…") + f" {f * 100:.0f} %")), None
                except Exception as e:
                    tid, err = None, str(e)
                GLib.idle_add(end, tid, err)

            def end(tid, err):
                busy.dismiss()
                if err:
                    self.toast.add_toast(Adw.Toast(title=_("Couldn't add: {}").format(err), timeout=5))
                    return
                if core.together(self.c, self.scr):
                    self.c["theme"] = tid
                else:
                    self.c["screens"][self.scr[self.target]["name"]] = tid
                core.save(self.c)
                self.refresh_all()
                if self.c.get("active"):
                    self.changed()
            threading.Thread(target=work, daemon=True).start()
        photos.PhotoDialog(paths, done, self.on_add_photos).present(self)

    def on_drop(self, _t, files, _x, _y):
        """Dropped anywhere in the window: pictures become your own theme, theme files are added as they are."""
        import photos
        paths = []
        for f in files.get_files():
            p = f.get_path()
            if p:
                paths += [os.path.join(p, n) for n in os.listdir(p)] if os.path.isdir(p) else [p]
        themes = [p for p in paths if p.lower().endswith((".ddw", ".zip")) or (p.lower().endswith(".heic") and core.apple_meta(p))]
        pics = [p for p in paths if p not in themes and photos.is_photo(p)]
        if themes:
            self.import_paths(themes)
        elif pics:
            self.own_pictures(pics)
        return bool(themes or pics)

    def on_add_one(self):
        f = Gtk.FileFilter(name=_("Photos"))
        f.add_mime_type("image/*")
        store = Gio.ListStore.new(Gtk.FileFilter)
        store.append(f)
        dlg = Gtk.FileDialog(title=_("Pick one photo – Dayscape paints the rest of the day"), filters=store)

        def done(d, r):
            try:
                path = d.open_finish(r).get_path()
            except GLib.Error:
                return
            self.import_paths([path], one=True)
        dlg.open(self, None, done)

    def _picked(self, finish, photos=False):
        try:
            files = finish()
        except GLib.Error:
            return
        paths = [files.get_item(i).get_path() for i in range(files.get_n_items())]
        if photos:
            self.import_paths([paths], photos=True)
        else:
            self.import_paths(paths)

    def import_paths(self, paths, photos=False, one=False):
        busy = Adw.Toast(title=_("Adding…"), timeout=0)
        self.toast.add_toast(busy)

        def work():
            added, errors = [], []
            for k, p in enumerate(paths):
                if len(paths) > 1:
                    GLib.idle_add(busy.set_title, _("Adding {} of {}…").format(k + 1, len(paths)))
                try:
                    added.append(core.import_photos(p) if photos else core.import_single(p) if one else core.import_any(p))
                except Exception as e:
                    errors.append(f"{os.path.basename(p if isinstance(p, str) else p[0])}: {e}")
            GLib.idle_add(done, added, errors)

        def done(added, errors):
            busy.dismiss()
            if added:
                self.c["theme"] = added[-1]
                core.save(self.c)
            self.refresh_all()
            if added and self.c.get("active"):
                self.changed()
            if errors:
                self.toast.add_toast(Adw.Toast(title=_("Couldn't add: {}").format("; ".join(errors)), timeout=5))
        threading.Thread(target=work, daemon=True).start()

    def card_menu(self, child, t, x, y):
        pop = Gtk.Popover(has_arrow=True)
        b = Gtk.Button(label=_("Remove “{}”").format(core.title(t)), css_classes=["flat", "destructive-action"])
        pop.set_child(b)
        pop.set_parent(child)
        r = Gdk.Rectangle()
        r.x, r.y, r.width, r.height = int(x), int(y), 1, 1
        pop.set_pointing_to(r)

        def remove(*_a):
            pop.popdown()
            core.remove_theme(t["id"])
            if self.c.get("theme") == t["id"]:
                self.c["theme"] = None
            for k, v in list(self.c["screens"].items()):
                if v == t["id"]:
                    del self.c["screens"][k]
            core.save(self.c)
            self.refresh_all()
            if self.c.get("active"):
                if core.themes():
                    self.changed()
                else:
                    self.on_off()
        b.connect("clicked", remove)
        pop.popup()

    # ---------- location ----------
    def set_location(self, name, lat, lon):
        self.c["location"] = {"name": name, "lat": round(lat, 4), "lon": round(lon, 4)}
        self.changed()

    def find_me(self):
        def work():
            try:
                gi.require_version("Geoclue", "2.0")
                from gi.repository import Geoclue
                s = Geoclue.Simple.new_sync(core.APP_ID, Geoclue.AccuracyLevel.CITY, None)
                loc = s.get_location()
                lat, lon = loc.props.latitude, loc.props.longitude
                name = _nearest_city(lat, lon) or f"{lat:.2f}, {lon:.2f}"
                GLib.idle_add(self.set_location, name, lat, lon)
            except Exception:
                GLib.idle_add(lambda: self.toast.add_toast(Adw.Toast(
                    title=_("Couldn't find you – turn on Location Services in Settings → Privacy, or search for your city"),
                    timeout=6)) and False)
        threading.Thread(target=work, daemon=True).start()

    def pick_city(self):
        d = Adw.Dialog(title=_("Where are you?"), content_width=420, content_height=520)
        tv = Adw.ToolbarView()
        tv.add_top_bar(Adw.HeaderBar())
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12, margin_start=12, margin_end=12, margin_bottom=12)
        entry = Gtk.SearchEntry(placeholder_text=_("Search for a city"))
        box.append(entry)
        lb = Gtk.ListBox(css_classes=["boxed-list"], selection_mode=Gtk.SelectionMode.NONE)
        box.append(Gtk.ScrolledWindow(child=lb, vexpand=True, hscrollbar_policy=Gtk.PolicyType.NEVER))
        tv.set_content(box)
        d.set_child(tv)
        cities = _cities()

        def search(*_a):
            while (r := lb.get_first_child()) is not None:
                lb.remove(r)
            q = entry.get_text().strip().lower()
            if len(q) < 2:
                return
            hits = sorted((c for c in cities if c[0].lower().startswith(q)), key=lambda c: c[0])[:40]
            hits += [c for c in cities if q in c[0].lower() and not c[0].lower().startswith(q)][:40 - len(hits)]
            for name, country, lat, lon in hits:
                row = Adw.ActionRow(title=name, subtitle=country, activatable=True)
                row.connect("activated", lambda _r, n=name, la=lat, lo=lon: (self.set_location(n, la, lo), d.close()))
                lb.append(row)
        entry.connect("search-changed", search)
        d.present(self)
        entry.grab_focus()


_city_cache = []


def _cities():
    """Every city GNOME knows (≈ 4 300, all over the world): (name, country, lat, lon)."""
    if _city_cache:
        return _city_cache
    try:
        gi.require_version("GWeather", "4.0")
        from gi.repository import GWeather

        def walk(loc):
            c = loc.next_child(None)
            while c:
                if c.get_level() == GWeather.LocationLevel.CITY:
                    la, lo = c.get_coords()
                    _city_cache.append((c.get_name(), c.get_country_name() or "", la, lo))
                walk(c)
                c = loc.next_child(c)
        walk(GWeather.Location.get_world())
    except Exception:
        pass
    return _city_cache


def _nearest_city(lat, lon):
    import math
    best = min(_cities(), key=lambda c: (c[2] - lat) ** 2 + ((c[3] - lon) * math.cos(math.radians(lat))) ** 2, default=None)
    return best[0] if best else None


def apply_style(name):
    Adw.StyleManager.get_default().set_color_scheme(
        {"light": Adw.ColorScheme.FORCE_LIGHT, "dark": Adw.ColorScheme.FORCE_DARK}.get(name, Adw.ColorScheme.DEFAULT))


class App(Adw.Application):
    def __init__(self):
        super().__init__(application_id=core.APP_ID, flags=Gio.ApplicationFlags.DEFAULT_FLAGS)
        quit = Gio.SimpleAction.new("quit", None)          # Quit at the icon closes the window too
        quit.connect("activate", lambda *_: self.quit())
        self.add_action(quit)

    def do_shutdown(self):
        w = self.props.active_window or getattr(self, "win", None)
        if w and w.getting:                      # closed in the middle of a download: it carries on without the window
            subprocess.Popen([sys.executable, "-I", core.__file__, "--rest"], start_new_session=True,
                             stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        Adw.Application.do_shutdown(self)

    def do_activate(self):
        apply_style(core.load().get("style", "system"))
        w = self.win = self.props.active_window or Window(self)
        w.present()
        if core.load().get("active"):            # opened again after Quit: the icon comes back too
            core.tray(True)


if __name__ == "__main__":
    if "--update" in sys.argv:
        c = core.load()
        if c.get("active") and (c.get("theme") or c.get("shuffle")):
            core.apply(c)
        sys.exit(0)
    sys.exit(App().run([a for a in sys.argv if a != "--update"]))
