"""KDE Plasma: the same days as on GNOME, shown by Dayscape's little helper.

Plasma has no time-based wallpaper file like GNOME, so the helper (tray.py) sets each picture itself at the
right moment – and during the slow fades it steps through in-between pictures. It sleeps until the next
change, so it costs nothing in between. The lock screen gets the same picture."""
import glob, hashlib, json, math, os, shutil, subprocess

import core

PLAN = os.path.join(core.DATA_DIR, "kde-plan.json")
STEPS = 12                     # in-between pictures per fade (an hour's fade: a new one every 5 minutes)


def is_kde():
    return "KDE" in (os.environ.get("XDG_CURRENT_DESKTOP") or "").upper()


def evaluate(script):
    """Run a Plasma desktop script; returns what it print()s."""
    from gi.repository import Gio, GLib
    bus = Gio.bus_get_sync(Gio.BusType.SESSION)
    r = bus.call_sync("org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell", "evaluateScript",
                      GLib.Variant("(s)", (script,)), GLib.VariantType("(s)"), 0, 5000, None)
    return r.unpack()[0]


def _desktops():
    """Plasma's desktops: [{screen, x, y, w, h}] in its own (logical) units."""
    out = evaluate("var r=[];var ds=desktops();for(var i=0;i<ds.length;i++){var d=ds[i];if(d.screen<0)continue;"
                   "var g=screenGeometry(d.screen);r.push({screen:d.screen,x:g.x,y:g.y,w:g.width,h:g.height});}"
                   "print(JSON.stringify(r));")
    return json.loads(out.strip() or "[]")


def screens():
    """Your monitors on Plasma, in real pixels: [{name, x, y, w, h, model, plasma}]."""
    out = []
    try:
        if shutil.which("kscreen-doctor"):
            j = json.loads(subprocess.run(["kscreen-doctor", "-j"], capture_output=True, text=True, timeout=5).stdout)
            for o in j.get("outputs", []):
                if not o.get("enabled") or not o.get("connected", True):
                    continue
                mode = next((m for m in o.get("modes", []) if m.get("id") == o.get("currentModeId")), None)
                size = (mode or {}).get("size") or o.get("size") or {}
                w, h = size.get("width", 1920), size.get("height", 1080)
                if o.get("rotation") in (2, 8):                       # turned on its side
                    w, h = h, w
                sc = o.get("scale") or 1
                pos = o.get("pos") or {}
                out.append({"name": o.get("name") or str(o.get("id")), "lx": pos.get("x", 0), "ly": pos.get("y", 0),
                            "x": round(pos.get("x", 0) * sc), "y": round(pos.get("y", 0) * sc), "w": w, "h": h,
                            "model": o.get("model") or o.get("name") or "Screen"})
    except Exception:
        out = []
    try:
        ds = _desktops()
    except Exception:
        ds = []
    if not out:                                   # no kscreen-doctor: Plasma's own (logical) sizes
        out = [{"name": f"screen{d['screen']}", "lx": d["x"], "ly": d["y"], "x": d["x"], "y": d["y"],
                "w": d["w"], "h": d["h"], "model": f"Screen {d['screen'] + 1}"} for d in ds]
    for s in out:                                 # which Plasma desktop sits on this screen
        near = min(ds, key=lambda d: abs(d["x"] - s["lx"]) + abs(d["y"] - s["ly"]), default=None)
        s["plasma"] = near["screen"] if near else 0
    out.sort(key=lambda s: (s["x"], s["y"]))
    return out


def set_images(by_screen):
    """{plasma screen index: picture path} – one script call for all of them."""
    if not by_screen:
        return
    js = json.dumps({str(k): "file://" + v for k, v in by_screen.items()})
    evaluate("var m=" + js + ";var ds=desktops();for(var i=0;i<ds.length;i++){var d=ds[i];var p=m[String(d.screen)];"
             "if(!p)continue;d.wallpaperPlugin='org.kde.image';"
             "d.currentConfigGroup=['Wallpaper','org.kde.image','General'];"
             "d.writeConfig('Image',p);d.writeConfig('FillMode',2);}")   # 2 = fill the screen, cropped


def read_images():
    """What each desktop shows now – to put it back when Dayscape is turned off."""
    out = evaluate("var r={};var ds=desktops();for(var i=0;i<ds.length;i++){var d=ds[i];if(d.screen<0)continue;"
                   "d.currentConfigGroup=['Wallpaper','org.kde.image','General'];"
                   "r[d.screen]={plugin:d.wallpaperPlugin,image:d.readConfig('Image')};}print(JSON.stringify(r));")
    return json.loads(out.strip() or "{}")


def restore(prev):
    if not prev:
        return
    js = json.dumps({str(k): v.get("image", "") for k, v in prev.items()})
    # an empty Image is Plasma's own default wallpaper – write it back as it was, empty included
    evaluate("var m=" + js + ";var ds=desktops();for(var i=0;i<ds.length;i++){var d=ds[i];var k=String(d.screen);"
             "if(!(k in m))continue;d.wallpaperPlugin='org.kde.image';"
             "d.currentConfigGroup=['Wallpaper','org.kde.image','General'];d.writeConfig('Image',m[k]);}")


def leave_alone(c, scr):
    """Screens Dayscape leaves alone: give back their wallpaper if ours is still there, else note the one they have now."""
    alone = [str(s["plasma"]) for s in scr if s["name"] in (c.get("alone") or [])]
    if not alone:
        return
    prev, now = c.setdefault("previous_kde", {}), read_images()
    ours = [k for k in alone if core.RENDER in (now.get(k) or {}).get("image", "")]
    restore({k: prev[k] for k in ours if k in prev})
    prev.update({k: now[k] for k in alone if k in now and k not in ours})


LOCK_KEYS = ["--file", "kscreenlockerrc", "--group", "Greeter", "--group", "Wallpaper", "--group", "org.kde.image",
             "--group", "General", "--key", "Image"]


def lock_image():
    if not shutil.which("kreadconfig6"):
        return None
    return subprocess.run(["kreadconfig6", *LOCK_KEYS], capture_output=True, text=True).stdout.strip() or None


LOCK_KIND = ["--file", "kscreenlockerrc", "--group", "Greeter", "--key", "WallpaperPlugin"]
KIND_BEFORE = os.path.join(core.DATA_DIR, "kde-lock-before")      # what the lock screen showed if it wasn't a picture


def lock_is_ours():
    return core.RENDER in (lock_image() or "")


def _lock_kind():
    r = subprocess.run(["kreadconfig6", *LOCK_KIND], capture_output=True, text=True).stdout.strip() if shutil.which("kreadconfig6") else ""
    return r or "org.kde.image"


def set_lock(path):
    """The lock screen shows the same landscape as the first screen Dayscape looks after."""
    if not path or not shutil.which("kwriteconfig6"):
        return
    kind = _lock_kind()
    if kind != "org.kde.image":                   # a plain colour, the picture of the day …: a picture would never be seen
        with open(KIND_BEFORE, "w") as f:
            f.write(kind)
        subprocess.run(["kwriteconfig6", *LOCK_KIND, "org.kde.image"], capture_output=True)
    subprocess.run(["kwriteconfig6", *LOCK_KEYS, "file://" + path], capture_output=True)


def give_back_lock(old):
    """What the lock screen showed before Dayscape."""
    if not shutil.which("kwriteconfig6"):
        return
    subprocess.run(["kwriteconfig6", *LOCK_KEYS, old or "--delete"], capture_output=True)
    try:
        with open(KIND_BEFORE) as f:
            kind = f.read().strip()
        os.remove(KIND_BEFORE)
        if kind:
            subprocess.run(["kwriteconfig6", *LOCK_KIND, kind], capture_output=True)
    except OSError:
        pass


# ---------- the day's plan, carried out by the helper ----------
def one(scr_i):
    """A screen on its own: pictures are made per screen on Plasma."""
    return [dict(scr_i, x=0, y=0)]


def frame(pair, s, c):
    return core.ensure_frame((tuple(pair),), one(s), c)


def write_plan(c, segs, scr, day0, at=None, progress=None):
    """Make the day's pictures for every screen (in parallel), and leave the plan for the helper."""
    jobs = {(i, tuple(k[i])) for _s, k in segs for i in range(len(scr)) if k[i][0][0] != "="}
    files = set(core.make_all([lambda j=j: frame(j[1], scr[j[0]], c) for j in jobs], progress))
    plan = {"day0": day0.isoformat(), "segs": [[s, [list(p) for p in k]] for s, k in segs], "scr": scr,
            "smooth": core.fade(c), "at": at, "lock": c.get("lockscreen", True)}
    tmp = PLAN + ".tmp"
    with open(tmp, "w") as f:
        json.dump(plan, f)
    os.replace(tmp, PLAN)
    return files


def load_plan():
    try:
        with open(PLAN) as f:
            p = json.load(f)
        p["segs"] = [(s, tuple(tuple(x) for x in k)) for s, k in p["segs"]]
        return p
    except (OSError, ValueError, KeyError):
        return None


def wanted(plan, sec):
    """Per screen: (picture a, picture b or None, step) for second 'sec' of the day, fades in STEPS steps."""
    if plan.get("at") is not None:
        sec = plan["at"]
    a, b, f = core.blend(plan["segs"], sec, plan.get("smooth", True))
    q = round(f * STEPS) if b is not None else 0
    if b is not None and any(x != y and core.is_light(x[0]) for x, y in zip(a, b)):
        q = round(f * STEPS / 4) * 4              # pictures that are close already, all day long: a few steps will do
    if q in (0, STEPS):                       # the very start or end of a fade: a plain picture
        a, b, q = (b, None, 0) if q == STEPS else (a, None, 0)
    return a, b, q


def files_for(plan, want, c):
    """The actual picture files for one moment, making in-between pictures as needed."""
    a, b, q = want
    out = {}
    for i, s in enumerate(plan["scr"]):
        if a[i][0][0] == "=":                     # left alone
            continue
        pa = frame(a[i], s, c)
        if b is not None and b[i] != a[i]:
            pa = core.blend_file(pa, frame(b[i], s, c), q / STEPS)
        out[s.get("plasma", i)] = pa
    return out


def lock_for(plan, want, c, files):
    """The lock screen has one picture for all screens, and Plasma cuts it to each of them. One that is already cut to a
    wide screen would lose its top or its sides on the others: they get the whole picture then."""
    scr = plan["scr"]
    i = next((i for i, k in enumerate(want[0]) if k[0][0] != "="), None)
    if i is None or not files:
        return None
    if len({(s["w"], s["h"]) for s in scr}) < 2:
        return files[scr[i].get("plasma", i)]
    from PIL import Image
    a, b, q = want
    with Image.open(core.image(core.theme(a[i][0]), a[i][1])) as im:
        w, h = im.size
    k = max(max(s["w"] / w, s["h"] / h) for s in scr)
    whole = {"name": "lock", "x": 0, "y": 0, "w": round(w * k), "h": round(h * k)}
    pa = frame(a[i], whole, c)
    return core.blend_file(pa, frame(b[i], whole, c), q / STEPS) if b is not None and b[i] != a[i] else pa


def drop_old_steps(now):
    """In-between pictures are only needed once: keep the ones on screen and those just before (Plasma may still be fading)."""
    steps = [p for p in glob.glob(os.path.join(core.RENDER, "*-*-*.jpg")) if p not in set(now)]
    for p in sorted(steps, key=os.path.getmtime)[:-4]:
        try:
            os.remove(p)
        except OSError:
            pass


def next_change(plan, sec):
    """Seconds until the picture should change (checked every 30 s ahead, cheaply – no pictures made)."""
    if plan.get("at") is not None or len(plan["segs"]) < 2:
        return None
    now = wanted(plan, sec)
    t = sec
    while t < sec + 86400:
        t += 30
        if wanted(plan, t % 86400) != now:
            return t - sec
    return None
