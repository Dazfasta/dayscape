"""Dayscape's engine – no GTK here, so the daily update runs without opening a window.

A theme is a folder with numbered pictures and a theme.json that says when each picture is shown.
Once a day we work out today's timeline from the sun, render every picture that's needed in the
exact size of your screens, and hand GNOME one small XML file. GNOME then crossfades between the
pictures on its own – nothing of ours keeps running in the background."""
import base64, bisect, functools, glob, hashlib, json, math, os, plistlib, re, shutil, subprocess, sys, tempfile, time, zipfile, zlib, threading
from datetime import datetime, timedelta, timezone

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))      # the daily update starts this file on its own
import sun
from gi.repository import Gio

APP_ID = "io.github.dazfasta.Dayscape"
VERSION = "0.1.22"
CONF_DIR = os.path.join(os.environ.get("XDG_CONFIG_HOME") or os.path.expanduser("~/.config"), "dayscape")
DATA_DIR = os.path.join(os.environ.get("XDG_DATA_HOME") or os.path.expanduser("~/.local/share"), "dayscape")
THEMES = os.path.join(DATA_DIR, "themes")
RENDER = os.path.join(DATA_DIR, "rendered")
CONF = os.path.join(CONF_DIR, "config.json")
BG = "org.gnome.desktop.background"
SMOOTH = 60 * 60          # longest crossfade, seconds (Apple-like: the light changes slowly)
QUICK = 3                 # "smooth transitions" off
FADES = {"slow": SMOOTH, "medium": 1200, "quick": QUICK}


def fade(c):
    """Longest crossfade in seconds: slow (an hour), medium (20 minutes) or quick (a moment)."""
    return FADES.get(c.get("fade") or ("slow" if c.get("smooth", True) else "quick"), SMOOTH)
PREVIEW_W = 1280          # stored small copies for the window


# ---------- settings ----------
def load():
    c = {}
    for p in (CONF, CONF + ".bak"):
        try:
            with open(p, encoding="utf-8") as f:
                c = json.load(f)
            if isinstance(c, dict):
                break
            c = {}
        except FileNotFoundError:                 # nothing chosen yet
            break
        except (OSError, ValueError):             # broken, for example by a power cut: the choices before the last one
            continue
    c.setdefault("smooth", True)
    c.setdefault("same", True)
    c.setdefault("screens", {})
    if c.get("mode") == "fixed":                 # older setting: one picture for every screen
        c["mode"] = "dynamic"
        c.pop("fixed", None)
    if "location" not in c:
        c["location"] = guess_location()
    if c.pop("dark_night", False):               # older setting: the computer turned dark at sunset. Give the light look back, once
        subprocess.run(["systemctl", "--user", "stop", "dayscape-dark.timer", "dayscape-light.timer"], capture_output=True)
        subprocess.run(["gsettings", "set", IFACE, "color-scheme", "default"], capture_output=True)
        save(c)
    return c


def save(c):
    os.makedirs(CONF_DIR, exist_ok=True)
    tmp = CONF + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(c, f, indent=1, ensure_ascii=False)
        f.flush()
        os.fsync(f.fileno())
    try:                                          # only a copy that can be read is worth keeping
        with open(CONF, encoding="utf-8") as f:
            json.load(f)
        shutil.copyfile(CONF, CONF + ".bak")
    except (OSError, ValueError):
        pass
    os.replace(tmp, CONF)


def guess_location():
    """Your time zone's city (from the system's zone list) – right to within a few minutes of sun time."""
    tz = os.environ.get("TZ", "").lstrip(":")
    try:
        tz = tz or os.readlink("/etc/localtime").split("zoneinfo/", 1)[1]   # readlink: realpath would follow
    except (OSError, IndexError):                                          # Stockholm -> Berlin
        pass
    try:
        for line in open("/usr/share/zoneinfo/zone.tab", encoding="utf-8"):
            p = line.split("\t")
            if len(p) > 2 and p[2].strip() == tz:
                m = re.match(r"([+-]\d+)([+-]\d+)", p[1])
                la, lo = m.group(1), m.group(2)
                def deg(s, n):
                    return int(s[:n + 1]) + math.copysign(int(s[n + 1:n + 3]) / 60, int(s[:n + 1] + "1"))
                return {"name": tz.split("/")[-1].replace("_", " "), "lat": round(deg(la, 2), 3), "lon": round(deg(lo, 3), 3)}
    except (OSError, AttributeError):
        pass
    return {"name": "Greenwich", "lat": 51.48, "lon": 0.0}


# ---------- themes ----------
def themes():
    out = []
    for d in sorted(glob.glob(os.path.join(THEMES, "*", "theme.json"))):
        try:
            with open(d, encoding="utf-8") as f:
                t = json.load(f)
            t["id"] = os.path.basename(os.path.dirname(d))
            t["dir"] = os.path.dirname(d)
            t.setdefault("category", category(t["name"], t.get("source")))
            out.append(t)
        except (OSError, ValueError):
            pass
    return sorted(out, key=lambda t: t["name"].lower())


def theme(tid):
    if tid and tid[0] == "=":                    # a screen left alone: its own picture, all day
        return {"id": tid, "file": tid[1:], "kind": "own", "count": 1, "entries": [], "name": ""}
    return next((t for t in themes() if t["id"] == tid), None)


# A landscape with "moon": [x, y, radius] in its theme.json gets the real moon there while it is up where you live: bright at night,
# pale in the daytime. "water": [[x, y, half width], …] are the glints it makes, and a night without a moon is a little darker.
# All that rides along in the picture's number:
# number + MOON * (strength 0–4 + 5 * (lit part 0–40, or 41 = a blood moon, + 42 * (tilt / 15° + 24 * (how much darker 0–4, or 5 = in the
#                  daytime, + 6 * (size 0–4, from how far away it is, + 5 * (how far along its way 0–13))))))
# "arc": [left, right] in theme.json says how far it may wander from its place through the night.
# Every total eclipse of the moon until 2050, in minutes since 1970 (from NASA's list): a blood moon where the moon is up then.
BLOOD = (29542294, 31031573, 31285643, 31541683, 32775314, 33028983, 33285313, 33539696, 34773013, 35028172, 35283721,
         37027426, 37281304, 38515112, 38770671, 39025178, 39281000, 40514486, 40768475, 41024573, 42258152, 42511881)
MOON = 1000
# A landscape with "sun": [x in the middle of the day, how far to each side, horizon, highest, lift at sunrise, radius] and a
# sunmask.png (white = open sky) gets its sun drawn there: up on the right, down on the left. Switched off like the moon:
NOSUN = 10 ** 12                                             # added to a picture's number when its sun is hidden
TOPS = (8, 33, 62)
SUN = [(-3.5, (255, 120, 80), (255, 100, 80), 0, 0), (-1.5, (255, 140, 90), (255, 125, 90), .45, .7), (0, (255, 206, 132), (255, 170, 104), .7, 1),
       (4, (255, 236, 180), (255, 200, 125), .7, 1), (12, (255, 248, 215), (255, 228, 165), .45, 1), (33, (255, 253, 240), (255, 244, 215), .28, 1)]


def sun_at(entry):
    """(how far through the day: -1 sunrise, 1 sunset; the sun's height) of the moment a picture shows, None at night."""
    if entry[0] == "n":
        return None
    if entry[0] in "ap":
        v = float(entry[1:])
        h, alt = (-1 + v * .012, v) if entry[0] == "a" else (1 - v * .012, v)
    else:
        top, h = entry[1:].split(":")
        h = float(h)
        alt = TOPS[int(top)] * math.cos(h * math.pi / 2)
    return (h, alt) if alt > SUN[0][0] and -1.1 < h < 1.1 else None


def sun_xy(entry, place):
    """Where the sun is at that moment, as parts of the picture's width and height; None at night."""
    at = sun_at(entry)
    if not at:
        return None
    h, alt = at
    mid, side, horizon, high, lift, _radius = place
    low = horizon - lift * min(1, max(0, -h))
    return mid - side * h, low - (low - high) * (alt / 33) ** .75 if alt > 0 else low - alt * .012


def sun_moved(a, b):
    """Is the sun somewhere else in the next picture? A slow fade would show two suns. a, b = (theme, picture number)."""
    if a[0] != b[0] or a[0].startswith("=") or a[1] >= NOSUN or b[1] >= NOSUN:
        return False
    path = os.path.join(THEMES, a[0], "theme.json")
    try:
        place, entries = _sun_of(path, os.path.getmtime(path))
        p, q = sun_xy(entries[a[1] % MOON], place), sun_xy(entries[b[1] % MOON], place)
    except (OSError, ValueError, KeyError, IndexError, TypeError):
        return False
    return bool(p and q) and math.hypot(p[0] - q[0], (p[1] - q[1]) * 9 / 16) > place[5] * .4


@functools.lru_cache(maxsize=32)
def _sun_of(path, _mtime):
    with open(path, encoding="utf-8") as f:
        j = json.load(f)
    return j["sun"], j["entries"]


@functools.lru_cache(maxsize=3)
def _sky(path, _mtime, small):
    """The mask of a landscape: white = open sky. A small one for the previews."""
    from PIL import Image
    with Image.open(path) as m:
        m = m.convert("L")
        return m.resize((1280, 720), Image.BOX) if small and m.width > 1280 else m


@functools.lru_cache(maxsize=1)
def _rays():
    """Soft uneven rays out to 9 radii, in a square 20 radii wide."""
    from PIL import Image
    n, way = 400, [0.0] * 1440
    for k in range(14):
        c, half = -math.pi + 2 * math.pi * (k + .35 * math.sin(k * 2.4)) / 14, .07 + .035 * math.sin(k * 1.7 + 1)
        for i in range(1440):
            off = abs((i * math.pi / 720 - math.pi - c + math.pi) % (2 * math.pi) - math.pi)
            if off < half:
                way[i] = max(way[i], (1 - off / half) ** .8 * (.65 + .35 * math.sin(k * 3.1)))
    out = []
    for j in range(n):
        for i in range(n):
            u, v = (i + .5) / n * 20 - 10, (j + .5) / n * 20 - 10
            d = math.hypot(u, v)
            out.append(0 if d <= 1 or d >= 9 else round(255 * way[int((math.atan2(v, u) + math.pi) * 720 / math.pi) % 1440] * min(1, (d - 1) / .8) * (1 - d / 9) ** 2.4))
    im = Image.new("L", (n, n))
    im.putdata(out)
    return im


def _hiding(sky, x, y, radius):
    """0 until about half the sun is covered, 1 when only an edge is left, 0 again when it is deep behind something."""
    from PIL import Image
    r, k = radius * sky.width, 2.5
    part = Image.new("L", (50, 50), 255)                      # above the picture it is all sky
    cut = sky.transform((50, 50), Image.EXTENT, (x * sky.width - k * r, y * sky.height - k * r, x * sky.width + k * r, y * sky.height + k * r), Image.NEAREST, fillcolor=255)
    part.paste(cut)
    v, near, wide = part.tobytes(), [], []
    for j in range(50):
        for i in range(50):
            d = math.hypot(i - 24.5, j - 24.5) / 25 * k
            if d < k:
                wide.append(v[j * 50 + i])
                if d < 1:
                    near.append(v[j * 50 + i])
    t = max(0, min(1, (1 - sum(near) / len(near) / 255 - .45) / .3))       # as in reality: from about half covered
    return t * t * (3 - 2 * t) * min(1, sum(wide) / len(wide) / 255 / .35)


def draw_sun(im, entry, place, mask, box):
    """The sun of that moment, behind everything that isn't open sky; 'box' is where the whole picture is, as for the moon."""
    from PIL import Image, ImageChops, ImageDraw
    at = sun_at(entry)
    if not at:
        return
    h, alt = at
    radius = place[5]
    x, y = sun_xy(entry, place)
    k = next((i for i in range(1, len(SUN)) if alt <= SUN[i][0]), len(SUN) - 1)
    a, b = SUN[k - 1], SUN[k]
    f = max(0, min(1, (alt - a[0]) / (b[0] - a[0])))
    mix = lambda p, q: p + (q - p) * f
    disc, glow = (tuple(round(mix(p, q)) for p, q in zip(a[n], b[n])) for n in (1, 2))
    strength, see = mix(a[3], b[3]), mix(a[4], b[4])
    r = radius * box[2]
    cx, cy = box[0] + x * box[2], box[1] + y * box[3]
    m = _sky(mask, os.path.getmtime(mask), box[2] <= 1400)
    hiding = _hiding(m, x, y, radius) * see                   # rays while it slips behind a mountain or a roof
    far = 10 if hiding > .02 else 6
    x0, y0, x1, y1 = max(0, int(cx - far * r)), max(0, int(cy - far * r)), min(im.width, int(cx + far * r) + 1), min(im.height, int(cy + far * r) + 1)
    if x1 <= x0 or y1 <= y0:
        return
    size = (x1 - x0, y1 - y0)
    k = m.width / box[2], m.height / box[3]
    sky = m.resize(size, Image.BICUBIC, box=(max(0, (x0 - box[0]) * k[0]), max(0, (y0 - box[1]) * k[1]),
                                             min(m.width, (x1 - box[0]) * k[0]), min(m.height, (y1 - box[1]) * k[1])))
    pic = im.crop((x0, y0, x1, y1))
    halo = Image.new("L", (128, 128))                         # the light around it, 6 radii out
    fade = lambda d: (lambda t: t * t * (3 - 2 * t))(max(0, min(1, (d - .6) / 5.2)))
    halo.putdata([round(255 * strength * .8 * (1 - fade(math.hypot(i - 63.5, j - 63.5) * 6 / 64)) ** 2) for j in range(128) for i in range(128)])
    halo = halo.resize((round(12 * r), round(12 * r)), Image.BILINEAR)
    spread = Image.new("L", size)
    spread.paste(halo, (round(cx - 6 * r) - x0, round(cy - 6 * r) - y0))
    spread = ImageChops.multiply(spread, sky.point([round(255 * (.22 + .78 * v / 255)) for v in range(256)]))
    pic = ImageChops.screen(pic, Image.composite(Image.new("RGB", size, glow), Image.new("RGB", size), spread))
    if far == 10:
        wide = Image.new("L", size)
        wide.paste(_rays().resize((round(20 * r), round(20 * r)), Image.BICUBIC).point([round(v * .15 * hiding) for v in range(256)]), (round(cx - 10 * r) - x0, round(cy - 10 * r) - y0))
        pic = ImageChops.screen(pic, Image.composite(Image.new("RGB", size, disc), Image.new("RGB", size), ImageChops.multiply(wide, sky)))
    s = 4
    round_ = Image.new("L", (size[0] * s, size[1] * s))
    ImageDraw.Draw(round_).ellipse(((cx - r - x0) * s, (cy - r - y0) * s, (cx + r - x0) * s, (cy + r - y0) * s), fill=round(255 * see))
    shape = ImageChops.multiply(round_.resize(size, Image.BOX), sky)
    pic.paste(ImageChops.lighter(Image.new("RGB", size, disc), pic), (0, 0), shape)
    im.paste(pic, (x0, y0))
PASS = 1200                                      # seconds


@functools.lru_cache(maxsize=4000)
def _moon_up(k, lat, lon):
    return sun.moon(datetime.fromtimestamp(k * PASS, timezone.utc), lat, lon)[0]


@functools.lru_cache(maxsize=4000)
def _moon_look(k, lat, lon):
    """-> (how much of it is lit in 40ths, 41 = red, tilt in 15° steps, size) when it stands highest: the same from moonrise to moonset,
    so it never jumps. Then when it rises and sets, in seconds."""
    h = _moon_up(k, lat, lon)
    for n in (k + 1, k - 1):
        if _moon_up(n, lat, lon) > h:
            return _moon_look(n, lat, lon)
    t = datetime.fromtimestamp(k * PASS, timezone.utc)
    alt, lit, tilt = sun.moon(t, lat, lon)
    far = sun.moon_far(t) - 6371 * math.sin(math.radians(alt))          # from where you stand; the difference is drawn twice as big as it is
    size = max(0, min(4, math.floor((378000 / far - 1) * 2 / .07 + 2.5)))
    red = any(abs(k * 20 - m) < 740 and max(_moon_up((m + n) // 20, lat, lon) for n in (-20, 0, 20)) > 0 for m in BLOOD)
    up, down = k, k + 1
    while up > k - 38 and _moon_up(up - 1, lat, lon) > 0:
        up -= 1
    while down < k + 38 and _moon_up(down, lat, lon) > 0:
        down += 1
    return 41 if red else math.floor(lit * 40 + .5), math.floor(tilt / 15 + .5) % 24, size, up * PASS, down * PASS


def moon_code(when, lat, lon):
    """What the moon does to the picture just then, 0 = nothing."""
    alt = sun.moon(when, lat, lon)[0]
    high = sun.position(when, lat, lon)[0]
    n, tilt, size, up, down = _moon_look(math.floor(when.timestamp() / PASS), lat, lon)
    way = max(0, min(13, math.floor((when.timestamp() - up) / (down - up) * 14)))
    lit, extra = min(n, 40), size + 5 * (way if lat >= 0 else 13 - way)            # from left to right, the other way south of the equator
    if high > -4:                                            # pale in a light sky; a thin one can't be seen at all
        q = math.floor(4 * _ease(2, 14, alt) * _ease(.1, .5, lit / 40) + .5)
        return q + 5 * (n + 42 * (tilt + 24 * (5 + 6 * extra))) if q else 0
    night = _ease(2, 9, -high)
    q = math.floor(4 * _ease(-.5, 7, alt) * (.15 + .85 * night) + .5) if lit else 0
    dark = math.floor(4 * night * (1 - q / 4 * (lit / 40) ** .6) + .5)
    return q + 5 * ((n + 42 * (tilt + 24 * 6 * extra) if q else 0) + 42 * 24 * dark)


def _ease(a, b, x):
    x = max(0, min(1, (x - a) / (b - a)))
    return x * x * (3 - 2 * x)


def draw_moon(im, i, place, box):
    """The moon of picture number i and its light, drawn where 'place' (x, y, radius, how far left and right it
    wanders, then x, y, half width of each glint) is when
    the whole picture fills 'box' (x, y, w, h)."""
    from PIL import Image, ImageChops, ImageDraw
    n = i % NOSUN // MOON
    if not n:
        return
    n, q = divmod(n, 5)
    n, lit = divmod(n, 42)
    n, tilt = divmod(n, 24)
    extra, dark = divmod(n, 6)
    size, red, way = .8 * (.86 + .07 * (extra % 5)), lit > 40 and dark < 5, extra // 5 / 13
    dx, dy = place[3] + (place[4] - place[3]) * way, .035 * (2 * way - 1) ** 2      # a low arc: highest in the middle of the night
    lit, tilt, q, day = min(lit, 40) / 40, math.radians(tilt * 15), q / 4, dark == 5
    if dark and not day:                                     # no moonlight: darker, but not the lamps
        f = 1 - .075 * dark
        im.paste(im.point([round(v * (f + (1 - f) * (v / 255) ** 2)) for v in range(256)] * 3))
    r = place[2] * box[2] * size * (.5 if day else 1)               # in the daytime just a hint
    cx, cy = box[0] + (place[0] + dx) * box[2], box[1] + (place[1] + dy) * box[3]
    low = 1.3 * r - cy                                       # a very wide screen cuts the top away: a little lower then
    if not q or low > .045 * box[3] or not r < cx < im.width - r:
        return
    cy += max(0, low)
    k = 4                                                    # drawn four times too big, for soft edges
    if not day:
        for x, y, w in zip(place[5::3], place[6::3], place[7::3]):       # its glints on the water
            x, y, w = box[0] + (x + dx) * box[2], box[1] + y * box[3], w * box[2]
            t = max(.0008 * box[2], w * .038)
            x0, y0 = math.floor(x - w), math.floor(y - t) - 1
            m = Image.new("L", ((math.ceil(2 * w) + 2) * k, (math.ceil(2 * t) + 3) * k))
            ImageDraw.Draw(m).polygon([((x + u * w - x0) * k, (y + v * t - y0) * k) for u, v in GLINT], fill=round(255 * .6 * q * (.35 + .65 * lit)))
            im.paste((214, 120, 84) if red else (236, 238, 232), (x0, y0), m.resize((m.width // k, m.height // k), Image.BOX))
        g = round(5.8 * r)                                   # its light on the sky
        glow = Image.radial_gradient("L").point([round(255 * .31 * (.25 + .75 * lit) * q * q * (1 - _ease(.7 / 5.8, 1, v / 180)) ** 2) for v in range(256)])
        glow = glow.resize((2 * g, 2 * g), Image.BICUBIC)
        at = (round(cx) - g, round(cy) - g)
        part = im.crop((at[0], at[1], at[0] + 2 * g, at[1] + 2 * g))
        im.paste(Image.composite(ImageChops.screen(part, Image.new("RGB", part.size, (205, 88, 52) if red else (150, 178, 235))), part, glow), at)
    a = math.ceil(r) + 2                                     # the disc
    S, R, c = 2 * a * k, r * k, a * k
    ox, oy = (cx - round(cx)) * k, (cy - round(cy)) * k
    rx, ry = -math.sin(tilt), -math.cos(tilt)                # towards the lit side
    edge = []
    for d in range(-90, 91, 3):                              # along the rim, then back where day meets night on it
        edge.append((math.cos(math.radians(d)), math.sin(math.radians(d))))
    for d in range(90, -91, -3):
        edge.append(((1 - 2 * lit) * math.cos(math.radians(d)), math.sin(math.radians(d))))
    shape = Image.new("L", (S, S))
    ImageDraw.Draw(shape).polygon([(c + ox + R * (u * rx - v * ry), c + oy + R * (u * ry + v * rx)) for u, v in edge], fill=round(255 * q * (.07 if day else 1)))
    face = Image.new("L" if day else "RGB", (S, S), 255 if day else (208, 98, 60) if red else (210, 209, 198))
    fd = ImageDraw.Draw(face)
    for x, y, w in ((-.32, -.30, .27), (.18, -.52, .13), (.36, .08, .21), (-.12, .40, .17), (-.58, .22, .12), (.42, .52, .10), (.02, -.08, .09)):
        fd.ellipse((c + ox + (x - w) * R, c + oy + (y - w) * R, c + ox + (x + w) * R, c + oy + (y + w) * R), fill=215 if day else (172, 72, 46) if red else (188, 187, 179))
    small = (2 * a, 2 * a)
    at = (round(cx) - a, round(cy) - a)
    if day:                                                  # only the lit part, and the sky shines through its seas
        im.paste((250, 251, 252), (at[0], at[1], at[0] + small[0], at[1] + small[1]), ImageChops.multiply(shape, face).resize(small, Image.BOX))
        return
    dim = Image.new("L", (S, S))                             # no stars through the moon: the sky behind it without details
    ImageDraw.Draw(dim).ellipse((c + ox - R, c + oy - R, c + ox + R, c + oy + R), fill=round(255 * q))
    spot = (at[0], at[1], at[0] + small[0], at[1] + small[1])
    im.paste(im.crop(spot).resize((4, 4), Image.BOX).resize(small, Image.BICUBIC), spot, dim.resize(small, Image.BOX))
    im.paste(face.resize(small, Image.BOX), at, shape.resize(small, Image.BOX))


GLINT = ((-1, 0), (-.3, -1), (.4, -1), (1, 0), (.3, 1), (-.4, 1))


def thrifty():
    """Pictures come and go here: give their memory back at once instead of keeping it for later (glibc only)."""
    try:
        import ctypes
        libc = ctypes.CDLL(None)
        libc.mallopt(-3, 256 * 1024)              # M_MMAP_THRESHOLD: a fixed one, it otherwise grows with every picture
        libc.mallopt(-8, 2)                       # M_ARENA_MAX
    except (ImportError, OSError, AttributeError):
        pass


def image(t, i, small=False):
    if t.get("kind") == "own":
        return _small_own(t["file"]) if small else t["file"]
    return os.path.join(t["dir"], f"{'small' if small else 'img'}-{i % MOON}.jpg")


# decoding an Apple wallpaper is heavy (8 × 36 megapixels): low priority and few threads keep the PC cool
# and responsive – it's even a little faster than letting it use every core
def _heif_error(text):
    """Fedora and openSUSE leave out the HEVC decoder (patents): say what to install."""
    if "No decoding plugin" not in text:
        return text
    from i18n import _
    fedora = shutil.which("dnf")
    return _("your system can't open .heic pictures yet – install {} from {}").format(
        *(("libheif-freeworld", "RPM Fusion") if fedora else ("libheif1", "Packman") if shutil.which("zypper") else ("libde265", "libheif")))


def heif(src, out):
    """HEIC -> JPEG(s). libheif's tool is called heif-dec, on older systems (Ubuntu 24.04) heif-convert."""
    tool = shutil.which("heif-dec") or shutil.which("heif-convert")
    if not tool:                                # openSUSE has no such tool, but the same library for Python
        try:
            import pillow_heif
        except ImportError:
            raise ValueError("heif-dec is missing (package libheif-tools or libheif-examples)")
        try:
            pics = [p.to_pillow() for p in pillow_heif.open_heif(src)]
        except Exception as e:
            raise ValueError(_heif_error(str(e)))
        for i, p in enumerate(pics, 1):
            p.convert("RGB").save(out if len(pics) == 1 else out.replace(".jpg", f"-{i}.jpg"), quality=95)
        return
    threads = "--codec-threads" in subprocess.run([tool, "--help"], capture_output=True, text=True).stdout
    r = subprocess.run(["nice", "-n", "15", tool, "--quiet", *(["--codec-threads", "2"] if threads else []), "-q", "95", src, out],
                       capture_output=True, text=True)
    if r.returncode != 0:
        raise ValueError(_heif_error((r.stderr or r.stdout).strip()) or "could not read the pictures")


def _slug(name):
    s = re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-") or "theme"
    base, n = s, 2
    while os.path.exists(os.path.join(THEMES, s)):
        s, n = f"{base}-{n}", n + 1
    return s


def apple_meta(path):
    """Apple keeps the schedule as a base64 plist inside the HEIC's XMP. -> (kind, data) or None."""
    with open(path, "rb") as f:
        b = f.read()
    m = (re.search(rb'apple_desktop:(solar|h24|apr)="([^"]+)"', b)
         or re.search(rb"<apple_desktop:(solar|h24|apr)>([^<]+)<", b))
    if not m:
        return None
    return m.group(1).decode(), plistlib.loads(base64.b64decode(m.group(2)))


# Apple's wallpapers by macOS version – recognised by name, so your library sorts itself
APPLE = [("Tahoe", ["tahoe"]), ("Sequoia", ["sequoia"]), ("Sonoma", ["sonoma"]), ("Ventura", ["ventura"]), ("Monterey", ["monterey"]),
         ("Big Sur", ["big sur", "bigsur", "the beach", "the cliffs", "the lake", "the desert", "the valley", "the peak"]),
         ("Catalina", ["catalina"]), ("Mojave", ["mojave", "solar gradient"])]


HEADINGS = {"Dayscape Originals": "Dayscape Originals 2026"}     # the year they were made, only in the heading
APPLE_PLAIN = {"beach", "cliffs", "lake", "desert", "valley", "peak"}     # Big Sur's, once "The " is gone


def fingerprint(path):
    """Same file, same print – even if it's been renamed or moved."""
    with open(path, "rb") as f:
        return f"{os.path.getsize(path)}-{hashlib.sha1(f.read(1 << 20)).hexdigest()[:16]}"


def category(name, source):
    if source == "web":
        return "Anime and games"
    n = name.lower()
    if source in ("apple", "gallery") and n in APPLE_PLAIN:
        return "macOS Big Sur"
    for cat, words in APPLE:
        if any(w in n for w in words):
            return "macOS " + cat
    return {"windd": "WinDynamicDesktop", "photos": "My photos", "one-photo": "My photos",
            "originals": "Dayscape Originals"}.get(source, "Community")


def _finish(dest, name, kind, entries, count, source, file=None, more=None):
    from PIL import Image

    def small(i):
        if os.path.exists(image({"dir": dest}, i, True)):        # came along ready-made
            return
        with Image.open(image({"dir": dest}, i)) as im:
            im.draft("RGB", (PREVIEW_W, PREVIEW_W))
            im = im.convert("RGB")
            im.thumbnail((PREVIEW_W, PREVIEW_W), Image.LANCZOS)
            im.save(image({"dir": dest}, i, True), quality=88)
    make_all([lambda i=i: small(i) for i in range(count)])
    with open(os.path.join(dest, "theme.json"), "w", encoding="utf-8") as f:
        json.dump({"name": name, "kind": kind, "entries": entries, "count": count, "source": source,
                   "category": category(name if not file else os.path.basename(file), source), "file": file,
                   "fp": fingerprint(file) if file else None, **(more or {})}, f, indent=1)
    return os.path.basename(dest)


def import_heic(path, source="apple", progress=None):
    """An Apple Dynamic Desktop (.heic). Returns the new theme id; raises ValueError if it isn't one."""
    meta = apple_meta(path)
    if not meta:
        raise ValueError("not a dynamic wallpaper")
    if already(path):
        raise ValueError("already added")
    kind, p = meta
    name = os.path.splitext(os.path.basename(path))[0]
    if name.lower().startswith("the "):
        name = name[4:]
    dest = os.path.join(THEMES, _slug(name))
    tmp = tempfile.mkdtemp(prefix="dayscape-")
    want = max([e.get("i", 0) for e in p.get("si") or p.get("ti") or []] or [1]) + 1
    stop = threading.Event()

    def watch():                                 # unpacking takes a while: count the finished pictures
        while not stop.wait(0.4):
            progress(0.6 + 0.35 * min(1, len(os.listdir(tmp)) / want))
    if progress:
        threading.Thread(target=watch, daemon=True).start()
    try:
        heif(path, os.path.join(tmp, "x.jpg"))
        files = sorted(glob.glob(os.path.join(tmp, "x*.jpg")), key=lambda s: int(re.findall(r"(\d+)", s.rsplit("x", 1)[-1])[0]) if re.findall(r"\d+", s.rsplit("x", 1)[-1]) else 0)
        if not files:
            raise ValueError("could not read the pictures")
        os.makedirs(dest)
        for i, f in enumerate(files):
            shutil.move(f, image({"dir": dest}, i))
    finally:
        stop.set()
        shutil.rmtree(tmp, ignore_errors=True)
    if kind == "solar":
        entries = [[e["a"], e["z"], e["i"]] for e in p.get("si", [])]
    elif kind == "h24":
        entries = [[e["t"], e["i"]] for e in p.get("ti", [])]
    else:                                       # light / dark only
        ap = p.get("ap", p)
        kind, entries = "solar", [[6, 90, ap["l"]], [-6, 90, ap["d"]], [6, 270, ap["l"]], [-6, 270, ap["d"]]]
    return _finish(dest, name, "time" if kind == "h24" else "solar", entries, len(files), source,
                   os.path.abspath(path))


def import_ddw(path):
    """A WinDynamicDesktop theme (.ddw = zip with theme.json + pictures)."""
    if already(path):
        raise ValueError("already added")
    with zipfile.ZipFile(path) as z:
        meta_name = next(n for n in z.namelist() if n.endswith("theme.json"))
        meta = json.loads(z.read(meta_name).decode("utf-8-sig"))
        pat = re.escape(meta["imageFilename"]).replace(r"\*", r"(\d+)")
        found = {}
        for n in z.namelist():
            m = re.fullmatch(r"(?:.*/)?" + pat, n)
            if m:
                found[int(m.group(1))] = n
        lists = {k: meta.get(k + "ImageList") or [] for k in ("sunrise", "day", "sunset", "night")}
        used = sorted({i for l in lists.values() for i in l} & set(found))
        if not used:
            raise ValueError("no pictures in the theme")
        name = meta.get("displayName") or os.path.splitext(os.path.basename(path))[0]
        dest = os.path.join(THEMES, _slug(name))
        os.makedirs(dest)
        idx = {}
        for k, num in enumerate(used):
            with z.open(found[num]) as src, open(image({"dir": dest}, k), "wb") as out:
                shutil.copyfileobj(src, out)
            idx[num] = k
    entries = {k: [idx[i] for i in l if i in idx] for k, l in lists.items()}
    return _finish(dest, name, "phases", entries, len(used), "windd", os.path.abspath(path))


PHOTO_EXT = (".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".avif")


def _taken(path):
    """Seconds after midnight the photo belongs to: a time in the name (beach_16_45.jpg, 16.45.05)
    wins, then the camera's EXIF time. None if neither."""
    m = re.search(r"(?<!\d)([01]?\d|2[0-3])[_.:-]([0-5]\d)(?:[_.:-]([0-5]\d))?(?!\d)", os.path.splitext(os.path.basename(path))[0])
    if m:
        return int(m.group(1)) * 3600 + int(m.group(2)) * 60 + int(m.group(3) or 0)
    try:
        from PIL import Image
        with Image.open(path) as im:
            ex = im.getexif()
            v = ex.get_ifd(0x8769).get(0x9003) or ex.get(0x0132)        # DateTimeOriginal, DateTime
        h, m, sec = (int(x) for x in str(v).split(" ")[1].split(":"))
        return h * 3600 + m * 60 + sec
    except Exception:
        return None


PHASE_WORDS = {"sunrise": ("dawn", "sunrise", "morning"), "sunset": ("dusk", "sunset", "evening"),
               "night": ("night", "dark"), "day": ("day", "light", "noon")}


def _phase_word(path):
    n = re.sub(r"[^a-z]+", " ", os.path.splitext(os.path.basename(path))[0].lower()).split()
    for k, ws in PHASE_WORDS.items():
        if any(w in n for w in ws):
            return k
    return None


def part_of_day(i, n):
    """0 sunrise, 1 day, 2 sunset, 3 night: where picture i of n goes when they're spread over the day."""
    if n == 2:
        return (1, 3)[i]
    return next((k for k in range(4) if i < (k + 1) * n // 4), 3)


def import_own(name, paths, times=None, progress=None):
    """Your own pictures in your own order: spread from sunrise to night, or each at its time (seconds after midnight)."""
    from PIL import Image, ImageOps
    if len(paths) < 2:
        raise ValueError("pick at least two photos")
    dest = os.path.join(THEMES, _slug(name))
    os.makedirs(dest)
    try:
        for i, p in enumerate(paths):
            if p.lower().endswith((".heic", ".heif")):
                heif(p, image({"dir": dest}, i))
            else:
                with Image.open(p) as im:
                    ImageOps.exif_transpose(im).convert("RGB").save(image({"dir": dest}, i), quality=95)
            if progress:
                progress((i + 1) / len(paths))
        if times:
            return _finish(dest, name, "time", sorted([t / 86400, i] for i, t in enumerate(times)), len(paths), "photos")
        n = len(paths)
        e = {k: [i for i in range(n) if part_of_day(i, n) == j] for j, k in enumerate(("sunrise", "day", "sunset", "night"))}
        e["sunrise"] = e["sunrise"] or [n - 1, 0]
        e["sunset"] = e["sunset"] or [e["day"][-1], n - 1]
        return _finish(dest, name, "phases", e, n, "photos")
    except BaseException:
        shutil.rmtree(dest, ignore_errors=True)
        raise


def import_photos(paths, name=None, source=None):
    """Your own photos of one place at different times. With a time in the photo it's shown at that time
    of day; without, they're spread over the day in name order (first = morning)."""
    from PIL import Image
    paths = sorted(p for p in paths if p.lower().endswith(PHOTO_EXT))
    if len(paths) < 2:
        raise ValueError("pick at least two photos")
    taken = [_taken(p) for p in paths]
    name = name or os.path.basename(os.path.dirname(paths[0])) or "My photos"
    dest = os.path.join(THEMES, _slug(name))
    os.makedirs(dest)
    for i, p in enumerate(paths):
        if p.lower().endswith((".heic", ".heif")):
            heif(p, image({"dir": dest}, i))
        else:
            with Image.open(p) as im:
                from PIL import ImageOps
                ImageOps.exif_transpose(im).convert("RGB").save(image({"dir": dest}, i), quality=95)
    words = [_phase_word(p) for p in paths]
    if all(words) and "day" in [w for w in words] and "night" in words:      # Day / Night / Dawn / Dusk in the names
        entries = {k: [i for i, w in enumerate(words) if w == k] for k in ("sunrise", "day", "sunset", "night")}
        if not entries["sunrise"]:                  # switch right at sunrise: night the hour before, day the hour after
            entries["sunrise"] = [entries["night"][-1], entries["day"][0]]
        if not entries["sunset"]:
            entries["sunset"] = [entries["day"][-1], entries["night"][0]]
        return _finish(dest, name, "phases", entries, len(paths), "photos" if source is None else source)
    if all(t is not None for t in taken) and len(set(taken)) == len(taken):
        entries = sorted([t / 86400, i] for i, t in enumerate(taken))
        kind = "time"
    else:
        n = len(paths)                                       # even spread: dawn → day → dusk → night
        q = [paths[k * n // 4:(k + 1) * n // 4] for k in range(4)]
        idx, entries = 0, {}
        for key, part in zip(("sunrise", "day", "sunset", "night"), q):
            entries[key] = list(range(idx, idx + len(part)))
            idx += len(part)
        if not entries["night"]:
            entries["night"] = [n - 1]
        kind = "phases"
    return _finish(dest, name, kind, entries, len(paths), source or "photos")


# colour grades for one photo: (brightness, saturation, overlay colour, overlay strength, contrast)
GRADES = [("night", 0.85, 0.45, (55, 75, 165), 0.9, 1.08), ("dawn", 0.95, 0.9, (255, 165, 185), 0.5, 1.0),
          ("day", 1.0, 1.0, None, 0, 1.0), ("golden", 1.0, 1.15, (255, 185, 105), 0.6, 1.05),
          ("dusk", 0.85, 0.85, (165, 105, 205), 0.75, 1.04)]


def import_single(path, name=None):
    """One photo becomes a whole day: night blue, pink dawn, the photo itself, golden hour, purple dusk."""
    from PIL import Image, ImageChops, ImageEnhance, ImageOps
    if path.lower().endswith((".heic", ".heif")):
        tmp = tempfile.mktemp(suffix=".jpg")
        heif(path, tmp)
        base = Image.open(tmp).convert("RGB")
        os.remove(tmp)
    else:
        base = ImageOps.exif_transpose(Image.open(path)).convert("RGB")
    name = name or os.path.splitext(os.path.basename(path))[0]
    dest = os.path.join(THEMES, _slug(name))
    os.makedirs(dest)
    for i, (_k, bright, sat, col, amt, con) in enumerate(GRADES):
        im = ImageEnhance.Color(base).enhance(sat)
        im = ImageEnhance.Contrast(im).enhance(con)
        if col:
            tint = ImageChops.multiply(im, Image.new("RGB", im.size, col))   # coloured light, shadows stay
            im = Image.blend(im, tint, amt)
        im = ImageEnhance.Brightness(im).enhance(bright)
        im.save(image({"dir": dest}, i), quality=95)
    entries = {"night": [0], "sunrise": [1], "day": [2], "sunset": [3, 4]}
    return _finish(dest, name, "phases", entries, len(GRADES), "one-photo")


# ---------- gallery: fetched when you pick one ----------
# Dayscape's own landscapes – drawn for every time of day, 8K. The pictures are fetched when you pick one.
ORIGINALS_URL = "https://github.com/Dazfasta/dayscape/releases/download/"
ORIGINAL_PICTURES = 95
EDITIONS = {}      # new pictures since: a higher number, and the release they are in


def edition(name):
    """(number, release) of a landscape's newest pictures: those with a lower number are offered them."""
    return EDITIONS.get(name, (5, "v0.1.19"))


ORIGINALS = {   # name: (MB, key)
    "Petra": (409, "petra"),
    "Angkor Wat": (380, "angkor-wat"),
    "Maja": (448, "maja"),
    "Victoria Falls": (524, "victoria-falls"),
    "Everbay": (355, "everbay"),
    "Great Wall": (436, "great-wall"),
    "Fuji": (645, "fuji"),
    "Oasis": (558, "oasis"),
    "Fjord": (435, "fjord"),
    "Canyon": (466, "canyon"),
    "Winter Lake": (558, "winter-lake"),
    "Pyramids": (404, "pyramids"),
}
THUMBS = {n: tuple(f"https://raw.githubusercontent.com/Dazfasta/dayscape/{edition(n)[1]}/themes/{k}-{p}.jpg" for p in ("day", "night"))
          for n, (_mb, k) in ORIGINALS.items()}   # small previews, shown before anything big is downloaded
CACHE = os.path.join(os.environ.get("XDG_CACHE_HOME") or os.path.expanduser("~/.cache"), "dayscape")


def _split(day, night, W=640, H=360):
    """Day on the left, night on the right, cut diagonally."""
    from PIL import Image, ImageDraw, ImageOps
    day, night = (ImageOps.fit(im.convert("RGB"), (W, H), Image.LANCZOS) for im in (day, night))
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).polygon([(W * 0.58, 0), (W, 0), (W, H), (W * 0.42, H)], fill=255)
    day.paste(night, (0, 0), mask)
    return day


def day_night(t):
    """(brightest picture, darkest picture) of a theme."""
    e = t["entries"]
    if t["kind"] == "own":
        return 0, 0
    if t["kind"] == "light":
        return (min((i for i, p in enumerate(e) if p[:3] == "d1:" or t.get("starter") and p[0] == "d"), key=lambda i: abs(float(e[i][3:]))),
                min((i for i, p in enumerate(e) if p[0] == "n"), key=lambda i: abs(float(e[i][1:]) - .5)))
    if t["kind"] == "solar":
        return max(e, key=lambda x: x[0])[2], min(e, key=lambda x: x[0])[2]
    if t["kind"] == "time":
        return min(e, key=lambda x: abs(x[0] - 0.5))[1], min(e, key=lambda x: min(x[0], 1 - x[0]))[1]
    d = (e.get("day") or e.get("sunset") or [0])
    n = (e.get("night") or [t["count"] - 1])
    return d[len(d) // 2], n[len(n) // 2]


def card(t):
    """The theme's card picture (made once, kept in its folder)."""
    out = os.path.join(t["dir"], "card.jpg")
    if not os.path.exists(out):
        from PIL import Image
        d, n = day_night(t)
        with Image.open(image(t, d, True)) as a, Image.open(image(t, n, True)) as b:
            _split(a, b).save(out, quality=90)
    return out


def gallery_thumb(name):
    """Day on the left, night on the right – one small picture, fetched once and kept in the cache."""
    out = os.path.join(CACHE, "thumbs", re.sub(r"[^a-z0-9]+", "-", name.lower()) + f"-{edition(name)[0] + 1}.jpg")
    if os.path.exists(out):
        return out
    import io, urllib.request
    from PIL import Image, ImageDraw, ImageOps
    ims = []
    for url in THUMBS[name]:
        req = urllib.request.Request(url, headers={"User-Agent": f"Dayscape/{VERSION}"})
        with urllib.request.urlopen(req, timeout=20) as r:
            im = Image.open(io.BytesIO(r.read()))
            im.draft("RGB", (960, 540))              # big pictures: only unpack what the card needs
            im = im.convert("RGB")
            im.thumbnail((1280, 1280))
            ims.append(im)
    day = _split(*ims)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    day.save(out, quality=90)
    return out


def _part(key):
    return os.path.join(THEMES, f".part-{key}")


def _tell(progress, got, size, what):
    if progress:
        progress(0.97 * got / size if size else 0.0, got, size, what)


def _first_waits():
    """Is somebody waiting for a landscape they clicked, here or in another Dayscape? Then the ones that renew themselves pause."""
    import fcntl
    try:
        with open(os.path.join(THEMES, ".first"), "w") as f:
            fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)
        return False
    except OSError:
        return True


def _from_dayscape(name, progress, picked, ready):
    """One download of a landscape at a time: the window and the daily run never fetch the same one twice.
    Whoever comes second shows how far the first one is."""
    import fcntl
    import fetch
    os.makedirs(THEMES, exist_ok=True)
    with open(os.path.join(THEMES, f".lock-{ORIGINALS[name][1]}"), "w") as lock:
        while True:
            try:
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
                break
            except BlockingIOError:
                _tell(progress, *(fetch.so_far(_part(ORIGINALS[name][1])) or (0, 0)), "load")
                time.sleep(0.5)
        now = next((t for t in themes() if t["name"] == name and t.get("source") == "originals"), None)
        if now and not is_old(now):                          # came while we waited
            return os.path.basename(now["dir"])
        if not picked:
            return _fetch_dayscape(name, progress, _first_waits, None)
        with open(os.path.join(THEMES, ".first"), "w") as first:
            try:
                fcntl.flock(first, fcntl.LOCK_SH | fcntl.LOCK_NB)      # several can be waited for at once
            except OSError:
                pass

            def started(tid):                                       # it can be used: the rest lets others go first
                fcntl.flock(first, fcntl.LOCK_UN)
                started.done = True
                if ready:
                    ready(tid)
            started.done = False
            return _fetch_dayscape(name, progress, lambda: started.done and _first_waits(), started)


def renew_old():
    """Own landscapes with older pictures get the new ones by themselves. Returns how many did."""
    try:
        from gi.repository import Gio
        if Gio.NetworkMonitor.get_default().get_network_metered():
            return 0                                          # hundreds of MB: not on a connection you pay by the byte
    except (ImportError, ValueError):
        pass
    n = 0
    for t in [t for t in themes() if is_old(t)]:
        try:
            gallery_get(t["name"], picked=False)
            n += 1
        except Exception as e:                                # the old pictures stay, tried again next time
            print(f"Dayscape: new pictures for {t['name']} not fetched yet: {e}", file=sys.stderr)
    return n


STARTER = 6      # pictures that come first, so that a landscape can be used within seconds


def _six(entries, loc, when):
    """The pictures a landscape starts with: the one for right now, and the rest of the day around it. In order."""
    day0 = when.replace(hour=0, minute=0, second=0, microsecond=0)
    ms = [i for _t, i in moments(tuple(entries), day0, loc["lat"], loc["lon"])]

    def near(kind, x):
        return min((i for i in ms if entries[i][0] == kind), key=lambda i: abs(float(entries[i].split(":")[-1].lstrip("nap")) - x), default=None)
    out = [near("n", .5), near("a", 0), near("d", -.5), near("d", 0), near("d", .5), near("p", 0)]
    now = _pick_light({"entries": entries}, when, loc)
    if now not in out:                                           # in place of the nearest one of its kind: night stays night
        val = lambda i: float(entries[i].split(":")[-1].lstrip("nap"))
        k = min((k for k, i in enumerate(out) if i is not None and entries[i][0] == entries[now][0]), key=lambda k: abs(val(out[k]) - val(now)), default=None)
        if k is not None:
            out[k] = now
    return sorted({i for i in out if i is not None})


def _start_with(name, part, ready):
    """Makes a small theme of the first pictures while the rest of the zip is still on its way."""
    def lead(need, size):
        import zipfile
        need([(0, 1), (size - (1 << 20), size)])                 # what it is, and where everything lies in the zip
        tmp = tempfile.mkdtemp(prefix=".get-", dir=THEMES)
        try:
            with zipfile.ZipFile(part) as f:
                at = sorted([x.header_offset for x in f.infolist()] + [f.start_dir])
                meta = json.loads(f.read("theme.json"))
                if meta["kind"] != "light":
                    return
                six = _six(meta["entries"], load()["location"], sun.now())
                files = [(f"img-{i}.jpg", image({"dir": tmp}, k)) for k, i in enumerate(six)]
                files += [(f"small-{i}.jpg", image({"dir": tmp}, k, True)) for k, i in enumerate(six)]
                if "sun" in meta:
                    files.append(("sunmask.png", os.path.join(tmp, "sunmask.png")))
                spans = [f.getinfo(n).header_offset for n, _to in files]
                need([(a, at[bisect.bisect(at, a)]) for a in spans])
                for n, to in files:
                    with f.open(n) as r, open(to, "wb") as w:
                        shutil.copyfileobj(r, w, 1 << 20)
            _finish(tmp, name, meta["kind"], [meta["entries"][i] for i in six], len(six), "originals",
                    more={**{k: meta[k] for k in ("moon", "water", "arc", "sun") if k in meta}, "edition": 0, "starter": True})
            dest = os.path.join(THEMES, "dayscape-" + ORIGINALS[name][1])
            if os.path.exists(dest):
                dest = os.path.join(THEMES, _slug(os.path.basename(dest)))
            os.replace(tmp, dest)
        except (zipfile.BadZipFile, KeyError, ValueError, zlib.error):      # then all of it at once, as before
            return
        finally:
            shutil.rmtree(tmp, ignore_errors=True)
        ready(os.path.basename(dest))
    return lead


def relock(c, tid, was, now):
    """A landscape got more pictures, so they have new numbers: a screen that was stopped at one stays at the same light.
    was, now = the entries before and after. Those that are gone follow the sun again."""
    out = {}
    for k, v in (c.get("locks") or {}).items():
        if v[0] == tid:
            i = v[1] % MOON
            if i >= len(was) or was[i] not in now:
                continue
            v = [tid, v[1] - i + now.index(was[i]), *v[2:]]
        out[k] = v
    c["locks"] = out


def _fetch_dayscape(name, progress, hold, ready):
    """One of Dayscape's own landscapes: a zip with 8K pictures and the moments they belong to.
    Also how an older copy gets its new pictures: the same folder, swapped in one go."""
    import fetch, zipfile
    from i18n import _
    mb, key = ORIGINALS[name]
    os.makedirs(THEMES, exist_ok=True)
    for old in glob.glob(os.path.join(glob.escape(THEMES), ".part-*")):      # half a download nobody came back to
        try:
            if time.time() - os.path.getmtime(old) > 14 * 86400:
                os.remove(old)
        except OSError:
            pass
    z = _part(key)
    here = (fetch.so_far(z) or (0, 0))[0]
    if shutil.disk_usage(THEMES).free < (2 * mb + 100) * 1e6 - here:         # the zip and the pictures, for a moment both
        raise ValueError(_("There isn't enough space on the disk"))
    fetch.fetch(f"{ORIGINALS_URL}{edition(name)[1]}/theme-{key}.zip", z, f"Dayscape/{VERSION}", functools.partial(_tell, progress), hold,
                None if original_dir(name) or not ready else _start_with(name, z, ready))
    tmp = tempfile.mkdtemp(prefix=".get-", dir=THEMES)          # same disk, so the move at the end is instant
    try:
        pics = os.path.join(tmp, "theme")
        os.makedirs(pics)
        with zipfile.ZipFile(z) as f:
            meta = json.loads(f.read("theme.json"))
            count = int(meta["count"])
            for i in range(count):                               # only the files a theme is made of
                with f.open(f"img-{i}.jpg") as r, open(image({"dir": pics}, i), "wb") as w:
                    shutil.copyfileobj(r, w, 1 << 20)            # (the zip's own checksums are checked here)
                with f.open(f"small-{i}.jpg") as r, open(image({"dir": pics}, i, True), "wb") as w:
                    shutil.copyfileobj(r, w)
                if progress:
                    progress(0.97 + 0.03 * (i + 1) / count, 0, 0, "unpack")
        if "sun" in meta:
            with zipfile.ZipFile(z) as f, f.open("sunmask.png") as r, open(os.path.join(pics, "sunmask.png"), "wb") as w:
                shutil.copyfileobj(r, w)
        fetch.forget(z)
        _finish(pics, name, meta["kind"], meta["entries"], count, "originals",
                more={k: meta[k] for k in ("moon", "water", "arc", "sun", "edition") if k in meta})
        dest = os.path.join(THEMES, "dayscape-" + key)
        old = original_dir(name)
        if old:
            dest = old
            before = theme(os.path.basename(old))
            os.replace(old, os.path.join(tmp, "old"))
        elif os.path.exists(dest):
            dest = os.path.join(THEMES, _slug("dayscape-" + key))
        os.replace(pics, dest)
        tid = os.path.basename(dest)
        if old:                                                  # the pictures have new numbers
            c = load()
            relock(c, tid, before["entries"] if before.get("starter") else [], meta["entries"])
            save(c)
        return tid
    except (zipfile.BadZipFile, KeyError, zlib.error):           # damaged on the way: next time from the start
        fetch.forget(z)
        raise ValueError(_("The download was damaged. Try again"))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def original_dir(name):
    """The folder of one of Dayscape's own landscapes, if you have it."""
    return next((t["dir"] for t in themes() if t["name"] == name and t.get("source") == "originals"), None)


def is_old(t):
    """One of Dayscape's own landscapes with older pictures: new ones are waiting."""
    return t.get("source") == "originals" and t.get("edition", 1) < edition(t["name"])[0] and t["name"] in ORIGINALS


def title(t):
    """The name to show: a landscape that still has its older pictures says so."""
    return t["name"] + (" (old)" if is_old(t) and not t.get("starter") else "")


def gallery_get(name, progress=None, picked=True, ready=None):
    """Download one of the landscapes in the list and add it.
    progress(part of it all, bytes here, bytes in all, "connect" | "load" | "retry" | "wait" | "unpack")
    picked = somebody clicked it: goes before the ones that renew themselves.
    ready(theme id): the first few pictures are here and it can be used; the rest comes after."""
    return _from_dayscape(name, progress, picked, ready)


def import_any(path):
    if os.path.isdir(path):
        return import_photos([os.path.join(path, f) for f in os.listdir(path)], os.path.basename(path))
    return import_ddw(path) if path.lower().endswith(".ddw") else import_heic(path)


def already(path):
    """Is this file one of your themes already?"""
    try:
        fp = fingerprint(path)
    except OSError:
        return False
    base = os.path.splitext(os.path.basename(path))[0].lower()
    base = base[4:] if base.startswith("the ") else base
    return any(t.get("fp") == fp or t.get("file") == os.path.abspath(path)
               or (not t.get("fp") and t["name"].lower() == base) for t in themes())


def remove_theme(tid):
    shutil.rmtree(os.path.join(THEMES, tid), ignore_errors=True)


def find_dynamic(root=None, depth=3):
    """Apple dynamic wallpapers lying around in Pictures/Downloads that aren't imported yet."""
    ts = themes()
    have = {t.get("file") for t in ts}
    fps = {t.get("fp") for t in ts}
    names = {t["name"].lower() for t in ts}
    out = []
    for base in [root] if root else [os.path.expanduser("~/Pictures"), os.path.expanduser("~/Downloads")]:
        for dirpath, dirs, files in os.walk(base):
            if dirpath[len(base):].count(os.sep) >= depth:
                dirs[:] = []
            for f in files:
                p = os.path.join(dirpath, f)
                if p in have or not f.lower().endswith((".heic", ".ddw")):
                    continue
                base = os.path.splitext(f)[0].lower()
                if base in names or (base.startswith("the ") and base[4:] in names):
                    continue                          # added before, by name
                try:
                    if fingerprint(p) in fps:
                        continue                      # added before, moved or renamed since
                except OSError:
                    continue
                try:
                    if f.lower().endswith(".ddw") or (os.path.getsize(p) > 1_000_000 and apple_meta(p)):
                        out.append(p)
                except OSError:
                    pass
    return sorted(out)


# ---------- which picture, when ----------
def _sun_times(day0, loc):
    """-> (sunrise, sunset) in seconds after midnight, None if the sun doesn't rise/set today."""
    rise = sett = None
    prev = sun.position(day0, loc["lat"], loc["lon"])[0]
    for m in range(5, 24 * 60 + 1, 5):
        a = sun.position(day0 + timedelta(minutes=m), loc["lat"], loc["lon"])[0]
        if prev < -0.833 <= a and rise is None:
            rise = m * 60
        if prev >= -0.833 > a:
            sett = m * 60
        prev = a
    return rise, sett


@functools.lru_cache(maxsize=64)
def _sun_range(day0, lat, lon):
    """-> (highest, lowest) the sun gets this day, in degrees."""
    alts = [sun.position(day0 + timedelta(minutes=m), lat, lon)[0] for m in range(0, 24 * 60, 10)]
    return max(alts), min(alts)


# Dayscape's own landscapes ("light" themes) have over a hundred pictures where the light wanders like the real sun.
# Each picture has a place in the day: n0–n1 the night, a-14…a0 dawn by the sun's height, p0…p-14 dusk, and
# d0:-1…1 / d1:-1…1 sunrise to sunset on a low winter sun or an ordinary one.
LOW_SUN = 18              # the sun stays below this at noon: the low, golden winter day


@functools.lru_cache(maxsize=32)
def moments(specs, day0, lat, lon):
    """-> [(second of the day, picture)]: when each picture is exactly right at this place today, in order."""
    step = 4
    alt = [sun.position(day0 + timedelta(minutes=m), lat, lon)[0] for m in range(0, 1440, step)]
    n = len(alt)
    top, low = max(alt), min(alt)
    noon, mid = alt.index(top), alt.index(low)
    if top - low < 2:                            # at the poles the sun only circles: use the clock
        rise, sett, dawn = 6 * 3600.0, 18 * 3600.0, lambda h: 6 * 3600 + h * 400
        dusk = lambda h: 18 * 3600 - h * 400
    else:
        # a sun that never rises, or never sets, still gets its short day or night
        zero = top - min(1, (top - low) * .15) if top < 1 else low + min(3, (top - low) * .3) if low > -3 else -0.833
        k = min(1, (zero - low) / 17)            # bright summer nights: a shorter twilight

        def cross(h, up):
            h = zero + h * k
            a, steps = (mid, (noon - mid) % n) if up else (noon, (mid - noon) % n)
            for i in range(steps):
                y0, y1 = alt[(a + i) % n], alt[(a + i + 1) % n]
                if (y0 < h <= y1) if up else (y0 >= h > y1):
                    return ((a + i + (h - y0) / (y1 - y0)) * step * 60) % 86400
            return (noon if up else mid) * step * 60
        dawn, dusk = lambda h: cross(h, True), lambda h: cross(h, False)
        rise, sett = dawn(0), dusk(0)
    day = (sett - rise) % 86400
    evening, night = dusk(-14), (dawn(-14) - dusk(-14)) % 86400
    track = "d0" if top < LOW_SUN else "d1"
    out = []
    for i, p in enumerate(specs):
        if p[0] == "n":
            t = evening + float(p[1:]) * night
        elif p[0] == "a":
            t = dawn(float(p[1:]))
        elif p[0] == "p":
            t = dusk(float(p[1:]))
        elif p[:2] == track:
            t = rise + (float(p[3:]) + 1) / 2 * day
        else:
            continue
        out.append((t % 86400, i))
    return sorted(out)


def _pick_light(t, when, loc):
    """The picture whose moment is nearest."""
    day0 = when.replace(hour=0, minute=0, second=0, microsecond=0)
    ms = moments(tuple(t["entries"]), day0, loc["lat"], loc["lon"])
    sec = (when - day0).total_seconds()
    k = bisect.bisect(ms, (sec, 1 << 30))
    a, b = ms[k - 1], ms[k % len(ms)]
    return a[1] if (sec - a[0]) % 86400 <= (b[0] - sec) % 86400 else b[1]


def key_pictures(t, day0, loc, n=9):
    """A light theme has too many pictures to line up: these few tell the whole day. -> [(second it's on, picture)]"""
    ms = moments(tuple(t["entries"]), day0, loc["lat"], loc["lon"])
    if t.get("starter"):
        return ms
    e = t["entries"]
    want = ["n1", "a-5", "a0", -0.6, 0.0, 0.5, "p0", "p-4.5", "n0"][:n]
    out = []
    for w in want:
        if isinstance(w, str):
            hit = next((x for x in ms if e[x[1]] == w), None)
        else:
            hit = min((x for x in ms if e[x[1]][0] == "d"), key=lambda x: abs(float(e[x[1]][3:]) - w), default=None)
        if hit and hit not in out:
            out.append(hit)
    return sorted(out)


@functools.lru_cache(maxsize=64)
def _is_light(tid, _stamp):
    t = theme(tid) or {}
    return t.get("kind") == "light" and not t.get("starter")      # its few pictures are hours apart: no slow fades between them


def is_light(tid):
    try:
        return _is_light(tid, os.path.getmtime(os.path.join(THEMES, tid, "theme.json")))
    except OSError:
        return False


def _fit_day(entries, top, low):
    """Our own themes show every picture every day: a low winter sun or a bright summer night
    squeezes the steps together instead of skipping the midday or night picture."""
    up = min(1, top / 50) if top > 1 else 1
    down = min(1, -low / 25) if low < -1 else 1
    out = [[x[0] * (up if x[0] > 0 else down), x[1], x[2]] for x in entries]
    noon = max(out, key=lambda x: x[0])
    return out + [[noon[0], 360 - noon[1] if noon[1] != 180 else 179, noon[2]]]      # midday belongs to both halves


def pick(t, when, loc, times=None):
    """Picture index for theme t at the aware datetime 'when'."""
    if t["kind"] == "own":
        return 0
    if t["kind"] == "light":
        return _pick_light(t, when, loc)
    e = t["entries"]
    if t["kind"] == "solar":
        alt, az = sun.position(when, loc["lat"], loc["lon"])
        if t.get("source") == "originals":
            e = _fit_day(e, *_sun_range(when.replace(hour=0, minute=0, second=0, microsecond=0), loc["lat"], loc["lon"]))
        half = [x for x in e if (x[1] < 180) == (az < 180)] or e   # morning pictures before noon, evening after
        return min(half, key=lambda x: abs(x[0] - alt))[2]
    sec = when.hour * 3600 + when.minute * 60 + when.second
    if t["kind"] == "time":
        f = sec / 86400
        before = [x for x in e if x[0] <= f]
        return (max(before, key=lambda x: x[0]) if before else max(e, key=lambda x: x[0]))[1]
    # phases (WinDynamicDesktop): an hour either side of sunrise/sunset, day and night in between
    rise, sett = times or _sun_times(when.replace(hour=0, minute=0, second=0, microsecond=0), loc)
    if rise is None or sett is None:
        alt = sun.position(when, loc["lat"], loc["lon"])[0]
        lst = e["day"] or e["night"] if alt > 0 else e["night"] or e["day"]
        return lst[0]
    H = 3600
    spans = [("sunrise", rise - H, rise + H), ("day", rise + H, sett - H), ("sunset", sett - H, sett + H),
             ("night", sett + H, rise - H + 86400)]
    for key, a, b in spans:
        s = sec if key != "night" or sec >= a else sec + 86400
        if a <= s < b and e.get(key):
            lst = e[key]
            return lst[min(len(lst) - 1, int((s - a) / max(1, b - a) * len(lst)))]
    return (e["night"] or e["day"] or e["sunrise"])[0]


NOWHERE = "screen"                               # the name when nobody could tell which screens there are


def screens():
    """Your monitors from GNOME: [{name, x, y, w, h}] in pixels, left to right."""
    if desktop() == "kde":
        import kde
        got = kde.screens()
        if got:
            return got
    try:
        from gi.repository import Gio, GLib
        bus = Gio.bus_get_sync(Gio.BusType.SESSION)
        r = bus.call_sync("org.gnome.Mutter.DisplayConfig", "/org/gnome/Mutter/DisplayConfig",
                          "org.gnome.Mutter.DisplayConfig", "GetCurrentState", None, None, 0, 2000, None).unpack()
        _serial, monitors, logical, props = r
        sizes, models = {}, {}
        for (conn, vendor, product, _serial), modes, p in monitors:
            if p.get("is-builtin"):
                models[conn] = "built-in"
            else:                                   # the model ("XG27AQDMG") says most; else GNOME's name
                models[conn] = str(product if product and product.lower() not in ("unknown", "") else p.get("display-name") or conn)
            for m in modes:
                if m[6].get("is-current"):
                    sizes[conn] = (m[1], m[2])
        physical = props.get("layout-mode", 1) == 2
        # GNOME spans one logical desktop. Keep a uniform density across all outputs.
        density = max((item[2] for item in logical), default=1)
        out = []
        for x, y, scale, transform, _prim, mons, _p in logical:
            conn = mons[0][0]
            w, h = sizes.get(conn, (1920, 1080))
            if transform in (1, 3, 5, 7):
                w, h = h, w
            if not physical:                       # logical layout: positions are in scaled points
                # Round shared edges together so adjacent screens meet even at fractional scales.
                right, bottom = round((x + w / scale) * density), round((y + h / scale) * density)
                x, y = round(x * density), round(y * density)
                w, h = right - x, bottom - y
            out.append({"name": conn, "x": x, "y": y, "w": w, "h": h, "model": models.get(conn, conn)})
        if out:
            out.sort(key=lambda s: (s["x"], s["y"]))
            seen = {}
            for s in out:                            # two of the same model: "ROG PG278QE", "ROG PG278QE 2"
                seen[s["model"]] = seen.get(s["model"], 0) + 1
                if seen[s["model"]] > 1:
                    s["model"] += f" {seen[s['model']]}"
            return out
    except Exception:
        pass
    try:                                         # just logged in, the desktop isn't up yet: the screens from last time
        with open(os.path.join(CACHE, "screens.json")) as f:
            got = [dict(zip(("name", "x", "y", "w", "h"), s), model=s[0]) for s in json.load(f) if len(s) == 5]
        if got:
            return got
    except (OSError, ValueError, TypeError):
        pass
    return [{"name": NOWHERE, "x": 0, "y": 0, "w": 1920, "h": 1080}]


def daily_theme(c):
    """'New theme every day': the same pick all day, a different one tomorrow."""
    ts = [t["id"] for t in themes()]
    if not c.get("shuffle") or not ts:
        return c.get("theme")
    return ts[sun.now().date().toordinal() % len(ts)]


def daily_themes(c, scr):
    """The daily pick for each screen: different ones, as far apart in your list as they can be – or the same one on all."""
    ts = [t["id"] for t in themes()]
    if not ts or not c.get("each", True):
        return [daily_theme(c)] * len(scr)
    day, step = sun.now().date().toordinal(), max(1, len(ts) // max(1, len(scr)))
    return [ts[(day + i * step) % len(ts)] for i in range(len(scr))]


def together(c, scr):
    """One choice for all screens? A screen with its own keeps it also while the others are switched off."""
    return bool(c.get("same", True)) or (len(scr) < 2 and not (scr and c["screens"].get(scr[0]["name"])))


def theme_on(c, name):
    """What you chose for that screen. A screen Dayscape hasn't seen gets one you use on another, not an old choice."""
    return c["screens"].get(name) or next((t for t in c["screens"].values() if t and theme(t)), None) or c.get("theme")


def screen_themes(c, scr):
    """Theme id per screen, in screen order."""
    if c.get("shuffle"):
        ts = daily_themes(c, scr)
    elif together(c, scr):
        ts = [c.get("theme")] * len(scr)
    else:
        ts = [theme_on(c, s["name"]) for s in scr]
    alone = c.get("alone") or []
    return ["=" + own_picture(c, s, scr) if s["name"] in alone else t for s, t in zip(scr, ts)]


# ---------- screens left alone ----------
OWN = os.path.join(DATA_DIR, "own")              # their pictures, when they had to be converted or cut out


def own_picture(c, s, scr):
    """What a screen Dayscape leaves alone shows: the picture chosen for it, else the wallpaper you had.
    GNOME has one wallpaper for all screens together, so there it is drawn into Dayscape's; Plasma's stays untouched."""
    p = (c.get("own") or {}).get(s["name"])
    if p and os.path.isfile(p):
        return _readable(p)
    if desktop() == "kde":
        import kde
        try:
            now = c.get("previous_kde") or kde.read_images()
            return _readable(_plain((now.get(str(s.get("plasma"))) or {}).get("image") or ""))
        except Exception:
            return _readable("")
    old = c.get("previous") or {}
    bg = Gio.Settings.new(BG)
    get = lambda k: old[k].strip("'") if old.get(k) else bg.get_string(k)
    dark = "color-scheme" in _gs("list-keys", IFACE).split() and Gio.Settings.new(IFACE).get_string("color-scheme") == "prefer-dark"
    p = _plain((get("picture-uri-dark") if dark else "") or get("picture-uri"))
    return _readable(p, s if get("picture-options") == "spanned" else None, scr)


def _small_own(p):
    """A light copy for the preview, so the slider stays quick next to a big picture."""
    from PIL import Image
    out = os.path.join(OWN, hashlib.sha1(f"{p}{_stamp('=' + p)}".encode()).hexdigest()[:16] + "-small.jpg")
    if not os.path.exists(out):
        os.makedirs(OWN, exist_ok=True)
        with Image.open(p) as im:
            im.draft("RGB", (1280, 1280))
            im = im.convert("RGB")
            im.thumbnail((1920, 1280))
            im.save(out + ".tmp.jpg", quality=90)
        os.replace(out + ".tmp.jpg", out)
    return out


def _plain(uri):
    """A picture file from what a desktop calls its wallpaper: a file, a time-based .xml or a Plasma folder."""
    p = Gio.File.new_for_uri(uri).get_path() if uri.startswith("file:") else uri
    if not p or p.startswith(DATA_DIR + os.sep):              # one of Dayscape's own: not what you had
        return ""
    if p.endswith(".xml"):
        try:
            with open(p, encoding="utf-8") as f:
                m = re.search(r"<file>\s*(?:<size[^>]*>)?\s*([^<]+?)\s*<", f.read())
            p = m[1] if m else ""
        except (OSError, ValueError):
            p = ""
    elif os.path.isdir(p):
        p = max(glob.glob(os.path.join(p, "contents", "images", "*.*")), key=os.path.getsize, default="")
    return p


def _readable(p, cut=None, scr=()):
    """The picture as a file we can draw: converted if it's a kind Pillow can't read, cut out if it spans the screens."""
    from PIL import Image, ImageOps
    try:
        tag = [p, os.path.getmtime(p), [[x["x"], x["y"], x["w"], x["h"]] for x in [cut, *scr]] if cut else 0]
    except OSError:
        tag = ["none"]
    out = os.path.join(OWN, hashlib.sha1(json.dumps(tag).encode()).hexdigest()[:16] + ".png")
    if os.path.exists(out):
        return out
    im = None
    if tag != ["none"]:
        try:
            im = Image.open(p)
            if not cut and im.format in ("JPEG", "PNG", "WEBP") and im.getexif().get(274, 1) == 1 and im.mode in ("RGB", "L"):
                return p
            im = ImageOps.exif_transpose(im).convert("RGB")
        except Exception:
            try:
                import gi
                gi.require_version("GdkPixbuf", "2.0")
                from gi.repository import GdkPixbuf
                b = GdkPixbuf.Pixbuf.new_from_file(p)
                im = Image.frombytes("RGBA" if b.get_has_alpha() else "RGB", (b.get_width(), b.get_height()), b.get_pixels(), "raw",
                                     "RGBA" if b.get_has_alpha() else "RGB", b.get_rowstride()).convert("RGB")
            except Exception:
                im = None
    if im is None:                               # no picture at all: a plain, dark screen
        im = Image.new("RGB", (64, 36), (24, 24, 28))
    elif cut:
        x0, y0 = min(x["x"] for x in scr), min(x["y"] for x in scr)
        W, H = max(x["x"] + x["w"] for x in scr) - x0, max(x["y"] + x["h"] for x in scr) - y0
        k = max(W / im.width, H / im.height)
        ox, oy = (im.width * k - W) / 2 + cut["x"] - x0, (im.height * k - H) / 2 + cut["y"] - y0
        im = im.resize((cut["w"], cut["h"]), Image.LANCZOS, box=(ox / k, oy / k, min(im.width, (ox + cut["w"]) / k), min(im.height, (oy + cut["h"]) / k)))
    os.makedirs(OWN, exist_ok=True)
    im.save(out + ".tmp.png", compress_level=1)
    os.replace(out + ".tmp.png", out)
    return out


def moon_on(c, name):
    """Does this screen show the moon? The switch in Settings is for all of them, right-click a screen for just that one."""
    return bool(c.get("moon", True)) and name not in (c.get("moonless") or [])


def sun_on(c, name):
    """Does this screen show the sun? Chosen like the moon."""
    return bool(c.get("sun", True)) and name not in (c.get("sunless") or [])


def set_sun(c, name, on, names):
    off = {n for n in names if not sun_on(c, n)} - {name} | (set() if on else {name})
    c["sun"] = bool(set(names) - off)
    c["sunless"] = sorted(off) if c["sun"] else []


def set_moon(c, name, on, names):
    """Show or hide the moon on one of the screens 'names', the others stay as they are."""
    off = {n for n in names if not moon_on(c, n)} - {name} | (set() if on else {name})
    c["moon"] = bool(set(names) - off)                       # hidden on every screen = switched off
    c["moonless"] = sorted(off) if c["moon"] else []


def moon_share(code, k, of):
    """The same landscape on several screens: each moon keeps to its own part of the way across the sky, number k from the left,
    so it doesn't look like one picture copied."""
    if of < 2 or code % 5 == 0:
        return code
    step = 5 * 42 * 24 * 6 * 5                               # where 'how far along its way' starts in the number
    return code % step + step * (10 * k // (of - 1) + code // step * 4 // 14)


def moon_shares(c, scr, ts, held):
    """(number from the left, how many) of the screens that show the same landscape with a moon, per screen."""
    has = [t["id"] if t.get("moon") and not h and moon_on(c, s["name"]) else None for s, t, h in zip(scr, ts, held)]
    order = sorted(range(len(scr)), key=lambda i: (scr[i]["x"], scr[i]["y"]))
    return [([j for j in order if has[j] == t].index(i), has.count(t)) if t else None for i, t in enumerate(has)]


def timeline(c, scr, day0):
    """Today's pictures as [(start_second, key)], key = ((theme, index) per screen)."""
    loc = c["location"]
    ts = [theme(t) for t in screen_themes(c, scr)]
    if not all(ts):
        return []
    times = _sun_times(day0, loc)
    locks = c.get("locks") or {}                 # screen -> [theme, picture(, second it was stopped at)]: that screen keeps one picture
    held = [locks.get(s["name"]) if (locks.get(s["name"]) or [None])[0] == t["id"] else None for s, t in zip(scr, ts)]
    share = moon_shares(c, scr, ts, held)
    segs = []
    late = (sun.now() - day0).total_seconds() >= 43200
    for m in range(0, 24 * 60, 2):
        when = day0 + timedelta(minutes=m)
        # one and the same night on both sides of midnight: before noon the end is yesterday's, after noon the start is tomorrow's
        sky = when + timedelta(days=1 if late and m < 600 else -1 if not late and m >= 1320 else 0)
        extra = moon_code(sky, loc["lat"], loc["lon"]) if any(share) else 0
        key = tuple((t["id"], (h[1] % NOSUN if moon_on(c, s["name"]) else h[1] % MOON) if h else pick(t, when, loc, times) + (MOON * moon_share(extra, *m) if m else 0)
                    + (NOSUN if t.get("sun") and not sun_on(c, s["name"]) else 0))
                    for s, t, h, m in zip(scr, ts, held, share))
        if not segs or segs[-1][1] != key:
            segs.append((m * 60, key))
    # a picture shown for under 6 minutes is sampling noise around a switch – fold it into its neighbour
    segs = [s for i, s in enumerate(segs) if i == 0 or ((segs[i + 1][0] if i + 1 < len(segs) else 86400) - s[0]) >= 360]
    merged = []
    for s in segs:
        if not merged or merged[-1][1] != s[1]:
            merged.append(s)
    return merged


# ---------- which pictures may fade slowly ----------
SAME_LIGHT = 0.72         # below this the shadows have moved so much that a slow fade shows both at once


@functools.lru_cache(maxsize=256)
def _edges(path, _stamp):
    """Where a picture has edges, as 160×90 numbers with mean 0 and length 1 – colour and brightness don't matter."""
    from PIL import Image
    with Image.open(path) as im:
        im.draft("L", (320, 180))
        g = list(im.convert("L").resize((160, 90), Image.BOX).getdata())
    e = [math.hypot(g[i] - g[i - 160], g[i] - g[i - 1]) for y in range(1, 90) for i in range(y * 160 + 1, y * 160 + 160)]
    m = sum(e) / len(e)
    k = math.sqrt(sum((v - m) ** 2 for v in e)) or 1.0
    return [(v - m) / k for v in e]


@functools.lru_cache(maxsize=1024)
def _alike(pa, ta, pb, tb):
    return sum(x * y for x, y in zip(_edges(pa, ta), _edges(pb, tb))) >= SAME_LIGHT


def same_light(a, b):
    """Do two pictures, (theme, number) each, have their shadows in the same places?"""
    if a == b:
        return True
    try:
        pa, pb = (image({"dir": os.path.join(THEMES, t), "kind": ""}, i, True) for t, i in (a, b))
        return _alike(pa, os.path.getmtime(pa), pb, os.path.getmtime(pb))
    except Exception:
        return True


def moon_moved(a, b):
    """Has the moon taken a step along its way between two pictures at night? A slow fade would show two moons."""
    a, b = a // MOON, b // MOON
    way, day = (lambda c: c // 5 // 42 // 24 // 6 // 5), (lambda c: c // 5 // 42 // 24 % 6 == 5)
    return a % 5 > 0 and b % 5 > 0 and way(a) != way(b) and not day(a) and not day(b)


def fade_len(ka, kb, la, lb, smooth=True):
    """Seconds the fade between two frames takes; they are shown for la and lb seconds."""
    changed = [a[0] for a, b in zip(ka, kb) if tuple(a) != tuple(b)]
    if any(moon_moved(a[1], b[1]) or sun_moved(a, b) for a, b in zip(ka, kb)):
        return min(QUICK, la / 2, lb / 2)
    if changed and all(is_light(t) for t in changed):        # the light wanders all day: always on its way to the next
        cap = (SMOOTH if smooth else QUICK) if isinstance(smooth, bool) else smooth
        return min(la, lb) if cap >= SMOOTH else min(cap, la / 2, lb / 2)
    return min(fade_cap(ka, kb, smooth), la / 2, lb / 2)


def fade_cap(ka, kb, smooth=True):
    """Longest fade between two frames. When the light changes side it is over in a moment: otherwise you
    would see the old and the new shadows on top of each other for up to an hour."""
    cap = (SMOOTH if smooth else QUICK) if isinstance(smooth, bool) else smooth
    if cap > QUICK and not all(same_light(tuple(a), tuple(b)) for a, b in zip(ka, kb)):
        return QUICK
    return cap


def blend(segs, sec, smooth=True):
    """What GNOME shows at second 'sec': (picture key, next key or None, how far into the fade 0–1).
    Fades are centred on each switch and up to an hour long – the same maths as build_xml."""
    if not segs:
        return None, None, 0
    if len(segs) > 1 and segs[0][1] == segs[-1][1]:            # the same picture across midnight is one long one
        segs = segs[1:]
    n = len(segs)
    starts = [s for s, _k in segs]
    cur = max((i for i in range(n) if starts[i] <= sec), default=n - 1)
    def length(i):
        return (starts[i + 1] if i + 1 < n else 86400 + starts[0]) - starts[i]
    for i in range(n):
        if n < 2:
            break
        b = starts[i]
        prev = (i - 1) % n
        if segs[prev][1] == segs[i][1]:
            continue
        reach = min(length(prev), length(i))
        if not any(bb - reach / 2 <= sec < bb + reach / 2 for bb in (b, b + 86400, b - 86400)):
            continue                                          # nowhere near this switch
        T = fade_len(segs[prev][1], segs[i][1], length(prev), length(i), smooth)
        for bb in (b, b + 86400, b - 86400):
            if bb - T / 2 <= sec < bb + T / 2:
                return segs[prev][1], segs[i][1], (sec - (bb - T / 2)) / T
    return segs[cur][1], None, 0


def locked_key(c, key):
    """The still picture per screen when the wallpaper is locked, None when it follows the sun."""
    mode = c.get("mode", "dynamic")
    if mode == "day" or mode == "night":
        k = 0 if mode == "day" else 1
        return tuple((tid, day_night(theme(tid))[k]) for tid, _i in key)
    return None


# ---------- rendering ----------
QUALITY = ["screen", 1080, 1440, 2160, 2880, "max"]     # "picture size" choices


def scale_for(c, scr, key):
    """How many wallpaper pixels per screen pixel. 'screen' = exactly your screens (1.0);
    a height like 2160 = every screen drawn at least that tall; 'max' = as big as the original allows."""
    q = c.get("quality", "screen")
    if q == "screen":
        return 1.0
    if q == "max":
        from PIL import Image
        f = 99.0
        for s, (tid, i) in zip(scr, key):
            if tid[0] == "=":
                continue
            with Image.open(image(theme(tid), i)) as im:
                W, H = im.size
            # the part of the original a screen shows: full width if the screen is wider, else full height
            f = min(f, W / s["w"] if s["w"] / s["h"] > W / H else H / s["h"])
    else:
        f = q / max(s["h"] for s in scr)
    W = max(s["x"] + s["w"] for s in scr) - min(s["x"] for s in scr)
    return max(0.25, min(f, 16384 / W))          # smaller saves memory on slow PCs; never past what GPUs can load


def desktop():
    """'kde' on Plasma, else 'gnome' (GNOME and the desktops built on it)."""
    return "kde" if "KDE" in (os.environ.get("XDG_CURRENT_DESKTOP") or "").upper() else "gnome"


def blend_file(pa, pb, f):
    """An in-between picture of two frames (f = 0…1), kept next to them."""
    from PIL import Image
    q = round(f * 50)
    out = pa[:-4] + f"-{hashlib.sha1(pb.encode()).hexdigest()[:6]}-{q}.jpg"
    if not os.path.exists(out):
        with Image.open(pa) as ia, Image.open(pb) as ib:
            Image.blend(ia, ib, q / 50).save(out + ".tmp.jpg", quality=95, subsampling=0)
        os.replace(out + ".tmp.jpg", out)
    return out


def frame_path(key, scr, f=1.0):
    geo = [[s["x"], s["y"], s["w"], s["h"], round(f, 3)] for s in scr]
    made = [_stamp(tid) for tid, _i in key]              # a theme that gets new pictures gets new files here too
    h = hashlib.sha1(json.dumps([key, geo, made]).encode()).hexdigest()[:16]
    return os.path.join(RENDER, f"{h}.jpg")


def _stamp(tid):
    try:
        return int(os.path.getmtime(tid[1:] if tid[0] == "=" else os.path.join(THEMES, tid, "theme.json")))
    except OSError:
        return 0


def render(key, scr, small=False, size=None, scale=1.0):
    """One full-desktop picture: every screen gets its theme's picture cut to its exact shape."""
    from PIL import Image, ImageOps
    x0, y0 = min(s["x"] for s in scr), min(s["y"] for s in scr)
    W = max(s["x"] + s["w"] for s in scr) - x0
    H = max(s["y"] + s["h"] for s in scr) - y0
    f = scale
    if size:
        f = min(size[0] / W, size[1] / H)
    canvas = Image.new("RGB", (max(1, round(W * f)), max(1, round(H * f))))
    cache = {}
    for s, (tid, i) in zip(scr, key):
        t = theme(tid)
        w, h = max(1, round(s["w"] * f)), max(1, round(s["h"] * f))
        src = image(t, i, small)
        if (src, w, h) not in cache:
            im = Image.open(src)
            W0, H0 = im.size
            k = max(w / W0, h / H0)               # how much the picture is shrunk to cover the screen
            # JPEG can decode at 1/2, 1/4, 1/8 size straight away – ask for just enough pixels: much faster
            im.draft("RGB", (math.ceil(W0 * k), math.ceil(H0 * k)))
            cache[(src, w, h)] = im.convert("RGB")
        src = (src, w, h)
        pic = ImageOps.fit(cache[src], (w, h), Image.LANCZOS)
        if t.get("sun") and i < NOSUN:
            W0, H0 = cache[src].size
            k = max(w / W0, h / H0)
            draw_sun(pic, t["entries"][i % MOON], t["sun"], os.path.join(t["dir"], "sunmask.png"), ((w - W0 * k) / 2, (h - H0 * k) / 2, W0 * k, H0 * k))
        if i % NOSUN >= MOON and t.get("moon"):
            W0, H0 = cache[src].size
            k = max(w / W0, h / H0)
            draw_moon(pic, i, t["moon"] + (t.get("arc") or [-.075, .075]) + sum(t.get("water") or [], []), ((w - W0 * k) / 2, (h - H0 * k) / 2, W0 * k, H0 * k))
        canvas.paste(pic, (round((s["x"] - x0) * f), round((s["y"] - y0) * f)))
    return canvas


def gaming():
    """Is a game or a film filling the screen right now? Then the pictures can wait."""
    try:
        r = subprocess.run(["busctl", "--user", "--auto-start=no", "get-property", "com.feralinteractive.GameMode",
                            "/com/feralinteractive/GameMode", "com.feralinteractive.GameMode", "ClientCount"],
                           capture_output=True, text=True, timeout=5).stdout.split()
        if len(r) == 2 and int(r[1]) > 0:
            return True
    except (OSError, ValueError, subprocess.TimeoutExpired):
        pass
    if not shutil.which("xprop"):
        return False
    try:                                         # games run through X, also on Wayland: is the window in front full screen?
        w = re.search(r"0x[0-9a-f]+", subprocess.run(["xprop", "-root", "_NET_ACTIVE_WINDOW"], capture_output=True, text=True, timeout=5).stdout)
        return bool(w) and int(w[0], 16) > 0 and "_NET_WM_STATE_FULLSCREEN" in subprocess.run(
            ["xprop", "-id", w[0], "_NET_WM_STATE"], capture_output=True, text=True, timeout=5).stdout
    except (OSError, subprocess.TimeoutExpired):
        return False


def wait_for_game():
    """Sleeps until the game is over."""
    while gaming():
        time.sleep(60)


def ensure_frame(key, scr, c=None):
    f = scale_for(c or {}, scr, key)
    p = frame_path(key, scr, f)
    if not os.path.exists(p):
        os.makedirs(RENDER, exist_ok=True)
        q = 95 if all(t[0] == "=" or is_light(t) for t, _i in key) else 98                          # near-lossless, full colour detail
        render(key, scr, scale=f).save(p + ".tmp.jpg", quality=q, subsampling=0)
        os.replace(p + ".tmp.jpg", p)
    else:
        os.utime(p)                                      # used again: the last to be cleared away
    return p


def make_all(jobs, progress=None):
    """Run the jobs four at a time, results in order. progress(0–1) may raise to stop: the rest is then dropped."""
    from concurrent.futures import ThreadPoolExecutor
    out = []
    with ThreadPoolExecutor(max_workers=min(4 if os.nice(0) <= 0 else 2, max(1, len(jobs)))) as ex:     # gently in the background
        fs = [ex.submit(j) for j in jobs]
        try:
            for f in fs:
                out.append(f.result())
                if progress:
                    progress(len(out) / len(fs))
        except BaseException:
            for f in fs:
                f.cancel()
            raise
    return out


def build_xml(segs, scr, day0, smooth=True, progress=None, c=None):
    """GNOME's own time-based wallpaper: pictures held, then crossfaded, cycling every 24 h."""
    n = len(segs)
    files = make_all([lambda k=key: ensure_frame(k, scr, c) for _s, key in segs], progress)
    starts = [s for s, _k in segs]
    lens = [((starts[i + 1] if i + 1 < n else 86400) - starts[i]) for i in range(n)]
    if n > 1 and segs[-1][1] == segs[0][1]:      # same picture across midnight: one segment, begun yesterday
        lens[0] += lens.pop()
        starts[0] = starts.pop() - 86400
        files.pop()
        segs = segs[:-1]
        n -= 1
    if n == 1:
        return f'<background><static><duration>86400</duration><file>{files[0]}</file></static></background>', files
    trans = [fade_len(segs[i][1], segs[(i + 1) % n][1], lens[i], lens[(i + 1) % n], smooth)
             for i in range(n)]                                                        # fade out of segment i
    start = starts[0] + trans[-1] / 2
    begin = day0 + timedelta(seconds=start - (86400 if start > 0 else 0))          # never in the future
    x = [f"<background><starttime><year>{begin.year}</year><month>{begin.month}</month><day>{begin.day}</day>"
         f"<hour>{begin.hour}</hour><minute>{begin.minute}</minute><second>{begin.second}</second></starttime>"]
    for i in range(n):
        hold = lens[i] - trans[i - 1] / 2 - trans[i] / 2
        x.append(f"<static><duration>{hold:.1f}</duration><file>{files[i]}</file></static>")
        x.append(f'<transition type="overlay"><duration>{trans[i]:.1f}</duration>'
                 f"<from>{files[i]}</from><to>{files[(i + 1) % n]}</to></transition>")
    x.append("</background>")
    return "".join(x), files


# ---------- GNOME ----------
def _gs(*a):
    return subprocess.run(["gsettings", *a], capture_output=True, text=True).stdout.strip()


def changed_since(c):
    """The pictures took a few seconds: has something else been chosen, or Dayscape turned off, in the meantime?"""
    new = load()
    return bool(c.get("active")) and any(new.get(k) != c.get(k) for k in ("active", "theme", "screens", "same", "mode", "at", "locks", "shuffle", "each", "alone", "own", "moon", "moonless", "sun", "sunless"))


def show_now(c):
    """The picture for this moment on the desktop, at once. The rest of the day is apply()'s job, a little later."""
    scr = screens()
    now = sun.now()
    day0 = now.replace(hour=0, minute=0, second=0, microsecond=0)
    segs = timeline(c, scr, day0)
    if not segs:
        raise ValueError("choose a theme first")
    lk = locked_key(c, segs[0][1])
    if lk:
        segs = [(0, lk)]
    at = c.get("at", 43200) if c.get("mode") == "at" else None
    sec = at if at is not None else now.hour * 3600 + now.minute * 60 + now.second
    if desktop() == "kde":
        import kde
        if not c.get("active"):
            try:
                c["previous_kde"], c["previous_lock"] = kde.read_images(), kde.lock_image()
            except Exception:
                pass
        try:
            kde.leave_alone(c, scr)
        except Exception:
            pass
        plan = {"segs": segs, "scr": scr, "smooth": fade(c), "at": at}
        kde.set_images(kde.files_for(plan, kde.wanted(plan, sec), c))
    else:
        a, b, f = blend(segs, sec, fade(c))
        p = ensure_frame(a, scr, c)
        if at is not None and b is not None and 0.02 < f < 0.98:
            p = blend_file(p, ensure_frame(b, scr, c), f)
        _set_uri(_write_xml(f"<background><static><duration>86400</duration><file>{p}</file></static></background>", day0, "now"), c)
    c["active"] = True


def apply(c=None, progress=None):
    """Work out today, render what's missing, point GNOME at it. Returns the number of pictures today."""
    c = c or load()
    scr = screens()
    if c.get("active") and scr[0]["name"] == NOWHERE and not c.get("same", True) and c["screens"]:
        return 0                                 # no telling which screen is which: what you have stays until we know
    day0 = sun.now().replace(hour=0, minute=0, second=0, microsecond=0)
    segs = timeline(c, scr, day0)
    if not segs:
        raise ValueError("choose a theme first")
    lk = locked_key(c, segs[0][1])
    if lk:                                       # one picture all day: Day, Night, or one you double-clicked
        segs = [(0, lk)]
    if desktop() == "kde":
        return _apply_kde(c, segs, scr, day0, progress)
    if c.get("mode") != "at" and len(segs) > 1:
        # show the picture for right now at once; the rest of the day is made just after
        sec = sun.now().hour * 3600 + sun.now().minute * 60
        cur = blend(segs, sec, fade(c))[0]
        _set_uri(_write_xml(f"<background><static><duration>86400</duration><file>{ensure_frame(cur, scr, c)}"
                            f"</file></static></background>", day0, "now"), c)
    if c.get("mode") == "at":                    # stopped where you let go of the slider – even mid-fade
        a, b, f = blend(segs, c.get("at", 43200), fade(c))
        pa = ensure_frame(a, scr, c)
        if b is not None and 0.02 < f < 0.98:
            pa = blend_file(pa, ensure_frame(b, scr, c), f)
        xml, files = f"<background><static><duration>86400</duration><file>{pa}</file></static></background>", [pa]
    else:
        xml, files = build_xml(segs, scr, day0, fade(c), progress, c)
    if changed_since(c):
        return 0
    out = _write_xml(xml, day0, hashlib.sha1(xml.encode()).hexdigest()[:6])
    _set_uri(out, c)
    c["active"] = True
    save(c)
    _tidy(keep=set(files) | {out})
    _timer(True)
    _extras(c, day0, segs, scr, files)
    tray(True)                                   # the helper: top-bar icon (if wanted) + follows new screens
    return len(files)


def _apply_kde(c, segs, scr, day0, progress=None):
    """Plasma: make the pictures, leave the day's plan; the helper shows them at the right moments."""
    import kde
    if not c.get("active"):
        try:
            c["previous_kde"] = kde.read_images()
            c["previous_lock"] = kde.lock_image()
        except Exception:
            pass
    at = c.get("at", 43200) if c.get("mode") == "at" else None
    files = kde.write_plan(c, segs, scr, day0, at, progress)
    if changed_since(c):
        return 0
    plan = kde.load_plan()
    now = sun.now()
    want = kde.wanted(plan, now.hour * 3600 + now.minute * 60 + now.second)
    shown = kde.files_for(plan, want, c)
    lock = kde.lock_for(plan, want, c, shown) if c.get("lockscreen", True) else None
    kde.set_images(shown)                        # right away – the helper takes over from here
    if lock:
        if not kde.lock_is_ours():                # you chose another one yourself meanwhile: that is what you get back
            c["previous_lock"] = kde.lock_image()
        kde.set_lock(lock)
    elif not c.get("lockscreen", True) and kde.lock_is_ours():       # just switched off
        kde.give_back_lock(c.get("previous_lock"))
    c["active"] = True
    save(c)
    _tidy(keep=set(files) | set(shown.values()) | {lock})
    _timer(True)
    tray(True)
    return len({f for f in files})


# ---------- extras: dark style at night, accent colour from the picture ----------
ACCENTS = {"blue": (53, 132, 228), "teal": (33, 144, 164), "green": (58, 148, 74), "yellow": (200, 136, 0),
           "orange": (237, 91, 0), "red": (230, 45, 66), "pink": (213, 97, 153), "purple": (145, 65, 172),
           "slate": (111, 131, 150)}
IFACE = "org.gnome.desktop.interface"


def accent_of(path):
    """The GNOME accent colour closest to the picture's most colourful tone."""
    import colorsys
    from PIL import Image
    with Image.open(path) as im:
        im.draft("RGB", (128, 128))
        px = im.convert("RGB").resize((48, 27)).getdata()
    best, score = None, -1
    buckets = {}
    for r, g, b in px:
        h, l, sat = colorsys.rgb_to_hls(r / 255, g / 255, b / 255)
        if sat < 0.25 or not 0.15 < l < 0.85:
            continue
        k = int(h * 24)
        buckets.setdefault(k, []).append((r, g, b))
    for k, v in buckets.items():
        if len(v) * 1.0 > score:
            score, best = len(v), tuple(sum(c) / len(v) for c in zip(*v))
    if not best:
        return "slate"
    bh = colorsys.rgb_to_hls(*(c / 255 for c in best))[0]
    def dist(rgb):
        h = colorsys.rgb_to_hls(*(c / 255 for c in rgb))[0]
        d = abs(h - bh)
        return min(d, 1 - d)
    return min((k for k in ACCENTS if k != "slate"), key=lambda k: dist(ACCENTS[k]))


def _at(when, unit, cmd):
    """A one-off user timer for later today (gone after it fires, or at logout)."""
    subprocess.run(["systemctl", "--user", "stop", unit + ".timer"], capture_output=True)
    if when > sun.now():
        subprocess.run(["systemd-run", "--user", "--quiet", f"--unit={unit}", "--collect",
                        f"--on-calendar={when:%Y-%m-%d %H:%M:%S}", *cmd], capture_output=True)


def _extras(c, day0, segs, scr, files):
    have = _gs("list-keys", IFACE).split()
    now = sun.now()
    subprocess.run(["systemctl", "--user", "stop", "dayscape-accent*.timer"], capture_output=True)
    if c.get("accent") and "accent-color" in have:
        sec = now.hour * 3600 + now.minute * 60
        cur = max([i for i, (s, _k) in enumerate(segs) if s <= sec] or [0])
        files = list(files) + [files[0]] * (len(segs) - len(files))
        colour = {f: accent_of(f) for f in set(files)}
        last = colour[files[cur]]
        subprocess.run(["gsettings", "set", IFACE, "accent-color", last])
        for i, (s, _k) in enumerate(segs):
            if s > sec and colour[files[i]] != last:
                last = colour[files[i]]
                _at(day0 + timedelta(seconds=s), f"dayscape-accent{i}", ["gsettings", "set", IFACE, "accent-color", last])


def _write_xml(xml, day0, tag):
    out = os.path.join(DATA_DIR, f"today-{day0:%Y%m%d}-{tag}.xml")
    os.makedirs(DATA_DIR, exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write(xml)
    return out


def _set_uri(path, c):
    if not c.get("active") and "previous" not in c:
        c["previous"] = {k: _gs("get", BG, k) for k in ("picture-uri", "picture-uri-dark", "picture-options")}
    uri = "file://" + path
    s = Gio.Settings.new(BG)                     # in-process: no gsettings program started each time
    s.set_string("picture-options", "spanned")
    s.set_string("picture-uri", uri)
    s.set_string("picture-uri-dark", uri)
    Gio.Settings.sync()


def turn_off(c=None):
    c = c or load()
    if desktop() == "kde":
        import kde
        try:
            skip = {str(s["plasma"]) for s in screens() if s["name"] in (c.get("alone") or [])}      # may have a newer one by now
            kde.restore({k: v for k, v in (c.pop("previous_kde", None) or {}).items() if k not in skip})
            lock = c.pop("previous_lock", None)
            if c.get("lockscreen", True) and kde.lock_is_ours():
                kde.give_back_lock(lock)
            os.remove(kde.PLAN)
        except Exception:
            pass
    prev = c.get("previous") or {}
    for k in ("picture-options", "picture-uri", "picture-uri-dark") if desktop() == "gnome" else ():
        v = prev.get(k)
        subprocess.run(["gsettings", "reset", BG, k] if not v else ["gsettings", "set", BG, k, v.strip("'")])
    c["active"] = False
    c.pop("previous", None)                      # next time, remember whatever wallpaper you have then
    save(c)
    subprocess.run(["systemctl", "--user", "stop", "dayscape-accent*.timer"], capture_output=True)
    _timer(False)
    tray(False)
    _tidy(keep=set(), spare=0)
    shutil.rmtree(OWN, ignore_errors=True)


def _tidy(keep, spare=400_000_000):
    """Old days' XML goes. Pictures not in use stay as long as there is room for them, so going back to a theme is instant."""
    old = [p for p in glob.glob(os.path.join(DATA_DIR, "today-*.xml")) if p not in keep]
    pics = []
    for p in glob.glob(os.path.join(RENDER, "*.jpg")):
        try:
            if p not in keep:
                pics.append((os.path.getmtime(p), os.path.getsize(p), p))
        except OSError:
            pass
    now = time.time()
    for when, size, p in sorted(pics, reverse=True):
        spare -= size
        if spare < 0 or (p.endswith(".tmp.jpg") and now - when > 60) or now - when > 3 * 86400:
            old.append(p)
    for p in old:
        try:
            os.remove(p)
        except OSError:
            pass


UNIT = os.path.join(os.environ.get("XDG_CONFIG_HOME") or os.path.expanduser("~/.config"), "systemd", "user")


def _timer(on):
    """Once after login, just after midnight and at noon: the sun and the moon move a little every day."""
    svc, tmr = os.path.join(UNIT, "dayscape-update.service"), os.path.join(UNIT, "dayscape-update.timer")
    if not on:
        subprocess.run(["systemctl", "--user", "disable", "--now", "dayscape-update.timer"], capture_output=True)
        for p in (svc, tmr):
            try:
                os.remove(p)
            except OSError:
                pass
        subprocess.run(["systemctl", "--user", "daemon-reload"], capture_output=True)
        return
    me = os.path.abspath(__file__)
    os.makedirs(UNIT, exist_ok=True)
    s = (f"[Unit]\nDescription=Dayscape: today's wallpaper timeline\n\n[Service]\nType=oneshot\nNice=10\n"
         f"ExecStart=/usr/bin/python3 -I {me} --update\n")
    t = ("[Unit]\nDescription=Dayscape daily update\n\n[Timer]\nOnStartupSec=20\nOnCalendar=*-*-* 00:01:00\nOnCalendar=*-*-* 12:01:00\n"
         "Persistent=true\n\n[Install]\nWantedBy=timers.target\n")
    old = [open(p).read() if os.path.exists(p) else "" for p in (svc, tmr)]
    if old != [s, t]:
        with open(svc, "w") as f:
            f.write(s)
        with open(tmr, "w") as f:
            f.write(t)
        subprocess.run(["systemctl", "--user", "daemon-reload"], capture_output=True)
    subprocess.run(["systemctl", "--user", "enable", "--now", "dayscape-update.timer"], capture_output=True)


AUTOSTART = os.path.join(os.environ.get("XDG_CONFIG_HOME") or os.path.expanduser("~/.config"), "autostart",
                         APP_ID + ".Tray.desktop")


HELPER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tray.py")      # starts the C helper where it can
HELPERS = HELPER + "|" + os.path.join(os.path.dirname(HELPER), "dayscape-helper-")   # both, for pgrep/pkill


def helper_running():
    return subprocess.run(["pgrep", "-f", HELPERS], capture_output=True).returncode == 0


def restart_helper():
    if helper_running():
        subprocess.run(["pkill", "-f", HELPERS])
        subprocess.Popen(["/usr/bin/python3", "-I", HELPER], start_new_session=True,
                         stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def tray(on):
    """The top-bar icon: started now and at every login while Dayscape is on."""
    me = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tray.py")
    if not on:
        try:
            os.remove(AUTOSTART)
        except OSError:
            pass
        return                                   # a running icon sees the setting and quits by itself
    os.makedirs(os.path.dirname(AUTOSTART), exist_ok=True)
    with open(AUTOSTART, "w") as f:
        f.write(f"[Desktop Entry]\nType=Application\nName=Dayscape\nExec=/usr/bin/python3 -I {me}\n"
                f"Icon={APP_ID}\nNoDisplay=true\nX-GNOME-Autostart-enabled=true\n")
    if not helper_running():
        subprocess.Popen(["/usr/bin/python3", "-I", me], start_new_session=True,
                         stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


HOME = os.path.expanduser("~/.local/lib/dayscape")       # where install.sh puts the code


def _package():
    """The command that removes Dayscape when it came as a package, else None."""
    for ask, rm in ((["pacman", "-Qqo"], ["pacman", "-R", "--noconfirm"]), (["dpkg-query", "-S"], ["apt-get", "remove", "-y"]),
                    (["rpm", "-qf", "--qf", "%{NAME}"], ["zypper", "--non-interactive", "remove"] if shutil.which("zypper") else ["dnf", "remove", "-y"])):
        if shutil.which(ask[0]) and shutil.which(rm[0]):
            r = subprocess.run(ask + [os.path.abspath(__file__)], capture_output=True, text=True)
            if r.returncode == 0 and r.stdout.strip():
                return ["pkexec"] + rm + [r.stdout.split(":")[0].strip()]
    return None


def uninstall():
    """Everything goes: the app, its themes, pictures and settings. The old wallpaper comes back. False = it was stopped, nothing changed."""
    if desktop() == "kde":
        import kde                               # needed below, when the files are already gone  # noqa: F401
    mine = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) == HOME
    rm = None if mine else _package()
    if rm and subprocess.run(rm, capture_output=True).returncode:
        return False
    c = load()
    if c.get("active"):
        turn_off(c)
    _timer(False)
    tray(False)
    subprocess.run(["pkill", "-f", HELPERS])
    if mine:
        share = os.path.expanduser("~/.local/share")
        for p in (os.path.expanduser("~/.local/bin/dayscape"), f"{share}/applications/{APP_ID}.desktop", f"{share}/icons/hicolor/scalable/apps/{APP_ID}.svg"):
            try:
                os.remove(p)
            except OSError:
                pass
        shutil.rmtree(HOME, ignore_errors=True)
    for d in (DATA_DIR, CONF_DIR, CACHE):
        shutil.rmtree(d, ignore_errors=True)
    return True


def other_changer():
    """An extension that also changes the wallpaper and would fight us (e.g. Wallshuffle)."""
    on = _gs("get", "org.gnome.shell", "enabled-extensions")
    for ext in ("wallshuffle", "wallpaper-switcher", "randomwallpaper", "wallpaper-slideshow", "bing-wallpaper"):
        if ext in on.lower():
            m = re.search(r"'([^']*" + ext + r"[^']*)'", on, re.I)
            return m.group(1) if m else ext
    return None


if __name__ == "__main__":
    import sys
    if "--uninstall" in sys.argv:
        sys.exit(0 if uninstall() else 1)
    if "--rest" in sys.argv:                     # the window was closed while a landscape was coming in
        if renew_old():
            c = load()
            if c.get("active") and c.get("theme"):
                apply(c)
        sys.exit(0)
    if "--update" in sys.argv:
        wait_for_game()
        c = load()
        if c.get("active") and c.get("theme"):
            print(f"Dayscape: {apply(c)} pictures today")
        if renew_old():
            c = load()
            if c.get("active") and c.get("theme"):
                apply(c)
