"""The desktop follows the slider. GNOME needs over a second to change its wallpaper, so while you drag, a picture of our own lies
between the wallpaper and your windows – one per screen, drawn by the graphics card. When you let go the real wallpaper takes over.

A small program of its own, started when the pointer reaches the slider and gone half a minute after. One JSON line in for every
picture: {"a": key, "b": key or null, "f": how much of b}, {"day": [keys]} for what may come, {"leave": ms} when the wallpaper is set.
Where there is no X server to ask, or no GNOME, nothing is shown and everything else works as before."""
import ctypes as C
import ctypes.util
import json
import os
import select
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import core

WIDE, HOLD = 1280, 26                        # how wide a picture is while it moves, and how many are kept ready
P, U, I, L = C.c_void_p, C.c_ulong, C.c_int, C.c_long


class SizeHints(C.Structure):
    _fields_ = [("flags", L)] + [(n, I) for n in ("x", "y", "w", "h", "r1", "r2", "r3", "r4", "r5", "r6", "r7", "r8", "r9", "r10", "r11", "r12", "g")]


class WMHints(C.Structure):
    _fields_ = [("flags", L), ("input", I), ("state", I), ("pixmap", U), ("window", U), ("x", I), ("y", I), ("mask", U), ("group", U)]


class Monitor(C.Structure):
    _fields_ = [("name", U), ("primary", I), ("automatic", I), ("noutput", I), ("x", I), ("y", I), ("w", I), ("h", I), ("mw", I), ("mh", I), ("outputs", P)]


def lib(name, funcs):
    so = C.CDLL(ctypes.util.find_library(name) or f"lib{name}.so")
    for f, (res, args) in funcs.items():
        g = getattr(so, f)
        g.restype, g.argtypes = res, args
    return so


class Screen:
    """One of your screens, covered by a window that is a desktop: under everything, without focus, and clicks go through it."""
    def __init__(self, x, s, at):
        self.x, self.s = x, s
        self.w, self.h = at[2], at[3]
        X, d = x.X, x.d
        self.win = X.XCreateSimpleWindow(d, x.root, *at, 0, 0, 0)
        X.XSetWindowBackgroundPixmap(d, self.win, 0)
        for prop, kind, vals in (("_NET_WM_WINDOW_TYPE", 4, ["_NET_WM_WINDOW_TYPE_DESKTOP"]),
                                 ("_NET_WM_STATE", 4, ["_NET_WM_STATE_BELOW", "_NET_WM_STATE_STICKY", "_NET_WM_STATE_SKIP_TASKBAR", "_NET_WM_STATE_SKIP_PAGER"]),
                                 ("_MOTIF_WM_HINTS", 0, [2, 0, 0, 0, 0]), ("_NET_WM_USER_TIME", 6, [0]), ("_NET_WM_WINDOW_OPACITY", 6, [0])):
            v = (U * len(vals))(*[x.atom(q) if isinstance(q, str) else q for q in vals])
            X.XChangeProperty(d, self.win, x.atom(prop), kind or x.atom(prop), 32, 0, C.cast(v, P), len(vals))
        X.XStoreName(d, self.win, b"Dayscape")
        X.XSetWMNormalHints(d, self.win, C.byref(SizeHints(flags=1 | 2 | 4 | 8, x=at[0], y=at[1], w=at[2], h=at[3])))
        X.XSetWMHints(d, self.win, C.byref(WMHints(flags=1, input=0)))
        x.E.XShapeCombineRectangles(d, self.win, 2, 0, 0, None, 0, 0, 0)
        self.back = X.XCreatePixmap(d, self.win, self.w, self.h, x.depth)
        self.pic = x.R.XRenderCreatePicture(d, self.back, x.fmt, 0, None)
        self.up = False

    def draw(self, a, b, f):
        x = self.x
        x.put(a, self)
        if b and f > 0.01:
            x.put(b, self, f)
        x.X.XCopyArea(x.d, self.back, self.win, x.gc, 0, 0, self.w, self.h, 0, 0)

    def see(self, much):
        v = (U * 1)(int(0xffffffff * much))
        self.x.X.XChangeProperty(self.x.d, self.win, self.x.atom("_NET_WM_WINDOW_OPACITY"), 6, 32, 0, C.cast(v, P), 1)


class Desk:
    def __init__(self, scr):
        X = self.X = lib("X11", {
            "XOpenDisplay": (P, [C.c_char_p]), "XDefaultRootWindow": (U, [P]), "XDefaultScreen": (I, [P]), "XDefaultVisual": (P, [P, I]), "XDefaultDepth": (I, [P, I]),
            "XInternAtom": (U, [P, C.c_char_p, I]), "XCreateSimpleWindow": (U, [P, U, I, I, C.c_uint, C.c_uint, C.c_uint, U, U]), "XSetWindowBackgroundPixmap": (I, [P, U, U]),
            "XChangeProperty": (I, [P, U, U, U, I, I, P, I]), "XStoreName": (I, [P, U, C.c_char_p]), "XSetWMNormalHints": (None, [P, U, P]), "XSetWMHints": (I, [P, U, P]),
            "XCreatePixmap": (U, [P, U, C.c_uint, C.c_uint, C.c_uint]), "XFreePixmap": (I, [P, U]), "XMapWindow": (I, [P, U]), "XDestroyWindow": (I, [P, U]), "XSync": (I, [P, I]),
            "XCreateGC": (P, [P, U, U, P]), "XCopyArea": (I, [P, U, U, P, I, I, C.c_uint, C.c_uint, I, I]), "XFree": (I, [P]), "XGetAtomName": (C.c_char_p, [P, U]),
            "XCreateImage": (P, [P, P, C.c_uint, I, I, P, C.c_uint, C.c_uint, I, I]), "XPutImage": (I, [P, U, P, P, I, I, I, I, C.c_uint, C.c_uint]), "XSetErrorHandler": (P, [P])})
        R = self.R = lib("Xrender", {"XRenderFindVisualFormat": (P, [P, P]), "XRenderCreatePicture": (U, [P, U, P, U, P]), "XRenderFreePicture": (None, [P, U]), "XRenderCreateSolidFill": (U, [P, P]),
            "XRenderSetPictureTransform": (None, [P, U, P]), "XRenderSetPictureFilter": (None, [P, U, C.c_char_p, P, I]), "XRenderComposite": (None, [P, I, U, U, U, I, I, I, I, I, I, C.c_uint, C.c_uint])})
        self.E = lib("Xext", {"XShapeCombineRectangles": (None, [P, U, I, I, I, P, I, I, I])})
        rr = lib("Xrandr", {"XRRGetMonitors": (C.POINTER(Monitor), [P, U, I, P])})
        self.d = d = X.XOpenDisplay(None)
        if not d:
            raise OSError("no X server")
        self.calm = C.CFUNCTYPE(I, P, P)(lambda *_a: 0)      # a window that is already gone is no reason to stop
        X.XSetErrorHandler(C.cast(self.calm, P))
        n = X.XDefaultScreen(d)
        self.root, self.vis, self.depth = X.XDefaultRootWindow(d), X.XDefaultVisual(d, n), X.XDefaultDepth(d, n)
        if self.depth not in (24, 32):
            raise OSError("unusual colours")
        self.fmt, self.gc, self.atoms = R.XRenderFindVisualFormat(d, self.vis), X.XCreateGC(d, self.root, 0, None), {}
        k = I()
        ms = rr.XRRGetMonitors(d, self.root, 1, C.byref(k))
        at = sorted([(ms[i].x, ms[i].y, ms[i].w, ms[i].h, X.XGetAtomName(d, ms[i].name).decode()) for i in range(k.value)])
        if len(at) != len(scr):
            raise OSError("other screens than expected")
        name = {m[4]: m[:4] for m in at}
        self.at = [name.get(s["name"], at[i][:4]) for i, s in enumerate(scr)]
        self.scr, self.screens, self.pics, self.sharp = scr, [], {}, []

    def atom(self, s):
        if s not in self.atoms:
            self.atoms[s] = self.X.XInternAtom(self.d, s.encode(), 0)
        return self.atoms[s]

    def load(self, im):
        """A picture for the graphics card: (what to draw with, its memory, width, height)."""
        w, h = im.size
        data = im.tobytes("raw", "BGRX" if sys.byteorder == "little" else "XRGB")
        px = self.X.XCreatePixmap(self.d, self.root, w, h, self.depth)
        img = self.X.XCreateImage(self.d, self.vis, self.depth, 2, 0, C.cast(C.c_char_p(data), P), w, h, 32, 0)
        self.X.XPutImage(self.d, px, self.gc, img, 0, 0, 0, 0, w, h)
        self.X.XFree(img)
        pic = self.R.XRenderCreatePicture(self.d, px, self.fmt, 0, None)
        self.R.XRenderSetPictureFilter(self.d, pic, b"bilinear", None, 0)
        return pic, px, w, h

    def free(self, p):
        self.R.XRenderFreePicture(self.d, p[0])
        self.X.XFreePixmap(self.d, p[1])

    def small(self, n, one):
        """Screen number n with the picture `one`, small enough to be ready at once."""
        k = (n, one)
        p = self.pics.pop(k, None)
        if p is None:
            s = self.scr[n]
            f = min(1, WIDE / s["w"])
            p = self.load(core.render((one,), [s], small=True, size=(round(s["w"] * f), round(s["h"] * f))))
        self.pics[k] = p                                     # newest last
        while len(self.pics) > HOLD:
            self.free(self.pics.pop(next(iter(self.pics))))
        return p

    def put(self, p, on, much=1.0):
        """Draws p over the whole screen; much < 1 lets what is there shine through."""
        fx = lambda v: int(v * 65536)
        self.R.XRenderSetPictureTransform(self.d, p[0], C.byref((I * 9)(fx((p[2] - 1) / max(1, on.w - 1)), 0, 0, 0, fx((p[3] - 1) / max(1, on.h - 1)), 0, 0, 0, 65536)))
        mask = 0
        if much < 1:
            mask = self.R.XRenderCreateSolidFill(self.d, C.byref((C.c_ushort * 4)(0, 0, 0, int(65535 * much))))
        self.R.XRenderComposite(self.d, 3 if mask else 1, p[0], mask, on.pic, 0, 0, 0, 0, 0, 0, on.w, on.h)
        if mask:
            self.R.XRenderFreePicture(self.d, mask)

    def show(self, a, b, f, full=False):
        """full: from the finished wallpapers, if they are made – for when your hand rests."""
        if not self.screens:
            self.screens = [Screen(self, s, at) for s, at in zip(self.scr, self.at)]
        if full:
            from PIL import Image
            c, whole = core.load(), []
            for key in (a, b if f > 0.01 else None):
                if key:
                    file = core.frame_path(key, self.scr, core.scale_for(c, self.scr, key))
                    if not os.path.exists(file):
                        return
                    with Image.open(file) as im:
                        whole.append(im.convert("RGB"))
        x0, y0 = min(s["x"] for s in self.scr), min(s["y"] for s in self.scr)
        W = max(s["x"] + s["w"] for s in self.scr) - x0
        for n, sc in enumerate(self.screens):
            if full:
                q, k = self.scr[n], whole[0].width / W
                box = tuple(round(v * k) for v in (q["x"] - x0, q["y"] - y0, q["x"] - x0 + q["w"], q["y"] - y0 + q["h"]))
                two = [self.load(im.crop(box)) for im in whole]
                sc.draw(two[0], two[1] if len(two) > 1 else None, f)
                for p in two:
                    self.free(p)
            else:
                pa = self.small(n, a[n])
                sc.draw(pa, self.small(n, b[n]) if b and f > 0.01 else None, f)
        if not self.screens[0].up:                           # the first one comes softly
            for sc in self.screens:
                self.X.XMapWindow(self.d, sc.win)
                sc.up = True
            self.X.XSync(self.d, 0)
            time.sleep(0.03)
            for sc in self.screens:                          # what was drawn before it was on screen is not kept
                self.X.XCopyArea(self.d, sc.back, sc.win, self.gc, 0, 0, sc.w, sc.h, 0, 0)
            self.fade(0, 1, 0.08)
        self.X.XSync(self.d, 0)                              # never ahead of the screen

    def fade(self, a, b, t):
        t0 = time.monotonic()
        while True:
            q = min(1, (time.monotonic() - t0) / t)
            for sc in self.screens:
                sc.see(a + (b - a) * q)
            self.X.XSync(self.d, 0)
            if q >= 1:
                return
            time.sleep(0.008)

    def leave(self):
        if self.screens:
            self.fade(1, 0, 0.3)
        for sc in self.screens:
            self.R.XRenderFreePicture(self.d, sc.pic)
            self.X.XFreePixmap(self.d, sc.back)
            self.X.XDestroyWindow(self.d, sc.win)
        self.screens = []
        self.X.XSync(self.d, 0)


def main():
    desk = Desk(json.loads(sys.argv[1]))
    key = lambda k: k and tuple((t, i) for t, i in k)
    buf, now, day, sharp, ready = b"", None, [], None, []
    gone, end = None, time.monotonic() + 30                  # when to take the picture away, and when to stop
    print("ready", flush=True)
    while True:
        t = time.monotonic()
        waits = [end - t] + [x - t for x in (gone, sharp) if x]
        if select.select([0], [], [], 0 if ready else max(0, min(waits)))[0]:
            got = os.read(0, 1 << 20)
            if not got:
                break
            *lines, buf = (buf + got).split(b"\n")
            new = None
            for q in map(json.loads, lines):
                if "day" in q:
                    day = [key(k) for k in q["day"]]
                elif "leave" in q:
                    gone, new = time.monotonic() + q["leave"] / 1000, None
                else:
                    new = q                                  # only the newest is worth drawing
            end = time.monotonic() + 30
            if new:
                now = key(new["a"]), key(new["b"]), new["f"]
                desk.show(*now)
                sharp, gone = time.monotonic() + 0.15, time.monotonic() + 20       # never forgotten there
            if (new or day) and now is None and day:
                now = day[0], None, 0
            if day and now and now[0] in day:                # the neighbours, nearest first: your hand goes there next
                n = day.index(now[0])
                ready = [(s, day[(n + k) % len(day)][s]) for k in (1, -1, 2, -2, 3, -3, 4, -4) for s in range(len(desk.scr))]
            continue
        t = time.monotonic()
        if ready:
            k = ready.pop(0)
            if k not in desk.pics:
                desk.small(*k)
        elif gone and t >= gone:
            desk.leave()
            gone = sharp = None
        elif sharp and t >= sharp:
            sharp = None
            desk.show(*now, full=True)
        elif t >= end:
            break
    if desk.screens:
        desk.leave()


if __name__ == "__main__":
    try:
        main()
    except (OSError, AttributeError) as e:                   # no X, or a library that is missing: the slider works without it
        print("dayscape: the desktop can't follow the slider here:", e, file=sys.stderr)
