"""Dayscape Originals: illustrated wallpapers drawn by the app itself.

Each scene is drawn from shapes for every time of day – the sun really moves, shadows swap sides between
morning and evening, stars come out – so no picture is just another one tinted. Nothing is downloaded:
the pictures are made on your computer, at full 6K."""
import math, os, random, shutil, tempfile

import core

VW, VH = 1600, 900                 # drawing units; rendered at any size
HORIZON = 560

# time of day: (name, sun altitude, sun azimuth) – like Apple's solar wallpapers
PHASES = [("night", -25, 0), ("blue hour", -7, 95), ("sunrise", 1, 110), ("morning", 18, 130), ("noon", 45, 180),
          ("afternoon", 18, 230), ("golden hour", 6, 245), ("sunset", 0.5, 255), ("dusk", -6, 265)]

# light for each phase: sky top / middle / horizon, sun colour, light on lit faces, light in the shade, stars
LIGHT = {
    "night":       dict(top=(6, 10, 28), mid=(14, 22, 54), hor=(36, 46, 92), sun=(235, 240, 255), lit=(78, 92, 150), amb=(34, 44, 86), stars=1.0),
    "blue hour":   dict(top=(18, 28, 72), mid=(62, 72, 136), hor=(178, 136, 168), sun=(255, 210, 190), lit=(128, 124, 178), amb=(70, 74, 128), stars=0.35),
    "sunrise":     dict(top=(52, 86, 160), mid=(226, 150, 146), hor=(255, 196, 128), sun=(255, 214, 150), lit=(255, 186, 140), amb=(118, 98, 142), stars=0.0),
    "morning":     dict(top=(52, 126, 208), mid=(128, 184, 232), hor=(226, 226, 214), sun=(255, 250, 230), lit=(255, 240, 216), amb=(160, 162, 188), stars=0.0),
    "noon":        dict(top=(34, 112, 210), mid=(104, 170, 234), hor=(206, 226, 242), sun=(255, 255, 245), lit=(255, 250, 242), amb=(198, 198, 212), stars=0.0),
    "afternoon":   dict(top=(46, 118, 204), mid=(124, 178, 228), hor=(236, 222, 196), sun=(255, 245, 220), lit=(255, 232, 200), amb=(166, 160, 180), stars=0.0),
    "golden hour": dict(top=(64, 112, 186), mid=(222, 172, 140), hor=(255, 202, 128), sun=(255, 214, 140), lit=(255, 196, 128), amb=(146, 112, 130), stars=0.0),
    "sunset":      dict(top=(54, 56, 128), mid=(228, 110, 104), hor=(255, 152, 84), sun=(255, 176, 96), lit=(250, 146, 104), amb=(108, 78, 120), stars=0.0),
    "dusk":        dict(top=(22, 28, 72), mid=(106, 70, 132), hor=(220, 122, 112), sun=(255, 150, 120), lit=(132, 102, 152), amb=(68, 60, 112), stars=0.3),
}


def mix(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def mul(c, light):
    return tuple(min(255, round(x * y / 255)) for x, y in zip(c, light))


def hexc(c):
    return "#%02x%02x%02x" % tuple(max(0, min(255, int(v))) for v in c)


def smooth(pts, closed_bottom=True):
    """A soft curve through the points (Catmull-Rom), closed down to the bottom edge."""
    d = f"M{pts[0][0]:.1f},{pts[0][1]:.1f}"
    for i in range(len(pts) - 1):
        p0, p1, p2 = pts[max(i - 1, 0)], pts[i], pts[i + 1]
        p3 = pts[min(i + 2, len(pts) - 1)]
        c1 = (p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6)
        c2 = (p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6)
        d += f" C{c1[0]:.1f},{c1[1]:.1f} {c2[0]:.1f},{c2[1]:.1f} {p2[0]:.1f},{p2[1]:.1f}"
    if closed_bottom:
        d += f" L{pts[-1][0]:.1f},{VH + 5} L{pts[0][0]:.1f},{VH + 5} Z"
    return d


def sun_xy(alt, az):
    x = 160 + (az - 90) / 180 * (VW - 320)
    y = HORIZON - math.sin(math.radians(max(alt, -10))) * 620
    return x, y


def sky(L, alt, az, rng):
    """Sky gradient, sun glow and disc (or the moon), stars."""
    out = [f'<linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">'
           f'<stop offset="0" stop-color="{hexc(L["top"])}"/><stop offset="0.45" stop-color="{hexc(L["mid"])}"/>'
           f'<stop offset="{HORIZON / VH:.3f}" stop-color="{hexc(L["hor"])}"/><stop offset="1" stop-color="{hexc(L["hor"])}"/></linearGradient>',
           f'<rect width="{VW}" height="{VH}" fill="url(#sky)"/>']
    if L["stars"]:
        for _ in range(260):
            x, y = rng.uniform(0, VW), rng.uniform(0, HORIZON * 0.85) ** 1.15 / (HORIZON * 0.85) ** 0.15
            r = rng.choice([0.6, 0.7, 0.8, 1.0, 1.3])
            o = L["stars"] * rng.uniform(0.35, 1) * (1 - y / HORIZON) ** 0.6
            out.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r}" fill="#fff" opacity="{o:.2f}"/>')
    if alt > -4:                                   # the sun
        x, y = sun_xy(alt, az)
        glow = 520 if alt < 12 else 380
        out.append(f'<radialGradient id="glow"><stop offset="0" stop-color="{hexc(L["sun"])}" stop-opacity="{0.85 if alt < 12 else 0.55}"/>'
                   f'<stop offset="0.25" stop-color="{hexc(L["sun"])}" stop-opacity="{0.35 if alt < 12 else 0.18}"/>'
                   f'<stop offset="1" stop-color="{hexc(L["sun"])}" stop-opacity="0"/></radialGradient>'
                   f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{glow}" fill="url(#glow)"/>'
                   f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{30 if alt < 12 else 24}" fill="{hexc(mix(L["sun"], (255, 255, 255), 0.6))}"/>')
    elif L["stars"] > 0.9:                         # the moon, high on the other side
        x, y = 1180, 170
        out.append(f'<radialGradient id="mglow"><stop offset="0" stop-color="#cdd6ff" stop-opacity="0.35"/>'
                   f'<stop offset="1" stop-color="#cdd6ff" stop-opacity="0"/></radialGradient>'
                   f'<circle cx="{x}" cy="{y}" r="190" fill="url(#mglow)"/>'
                   f'<circle cx="{x}" cy="{y}" r="26" fill="#eef1ff"/><circle cx="{x + 11}" cy="{y - 6}" r="23" fill="{hexc(L["top"])}" opacity="0.92"/>')
    elif alt > -9:                                 # afterglow just below the horizon
        x, _y = sun_xy(0, az)
        out.append(f'<radialGradient id="after"><stop offset="0" stop-color="{hexc(L["sun"])}" stop-opacity="0.45"/>'
                   f'<stop offset="1" stop-color="{hexc(L["sun"])}" stop-opacity="0"/></radialGradient>'
                   f'<ellipse cx="{x:.1f}" cy="{HORIZON}" rx="700" ry="260" fill="url(#after)"/>')
    return out


def layer(L, base, depth, haze=0.7):
    """Colours of one layer: lit side, shaded side – far layers fade into the horizon."""
    lit, shade = mul(base, L["lit"]), mul(base, L["amb"])
    fade = haze * (1 - depth) ** 1.4
    return mix(lit, L["hor"], fade), mix(shade, L["hor"], fade * 0.9)


_clip_n = [0]


def dunes(L, alt, az, rng, y0, amp, n, base, depth, seed):
    """A row of dunes with sharp crests: the slip face away from the sun lies in shade – crisp at the crest,
    fading out towards the valley – and it swaps sides between morning and evening."""
    r = random.Random(seed)
    lit, shade = layer(L, base, depth)
    side = 1 if az < 180 else -1                # shade lies on the side away from the sun
    span = (VW + 400) / n
    peaks = [(-200 + (i + 0.5) * span + r.uniform(-0.15, 0.15) * span, y0 - amp * r.uniform(0.55, 1.0)) for i in range(n)]
    pts = [(-240, y0 + amp * 0.15)]
    for i, (px, py) in enumerate(peaks):
        pts.append((px, py))
        if i < n - 1:                            # valleys sit closer to the steep (shaded) side
            nx = peaks[i + 1][0]
            pts.append(((px + nx) / 2 + side * span * 0.12, y0 + amp * r.uniform(0.12, 0.28)))
    pts.append((VW + 240, y0 + amp * 0.15))
    outline = smooth(pts)
    _clip_n[0] += 1
    cid = f"row{_clip_n[0]}"
    top = mix(lit, (255, 255, 255), 0.07 if alt > 0 else 0)
    out = [f'<clipPath id="{cid}"><path d="{outline}"/></clipPath>',
           f'<linearGradient id="g{cid}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{hexc(top)}"/>'
           f'<stop offset="1" stop-color="{hexc(mix(lit, shade, 0.2))}"/></linearGradient>',
           f'<path d="{outline}" fill="url(#g{cid})"/>']
    k = 0.9 if 0 < alt < 25 else 0.5 if alt >= 25 else 0.6
    sc = hexc(mix(lit, shade, k))
    g = [f'<g clip-path="url(#{cid})">']
    for i, (px, py) in enumerate(peaks):
        reach = span * 0.62                      # how far the shade reaches before it has faded out
        foot = px + side * span * 0.1
        far = px + side * reach
        gid = f"s{cid}{i}"
        x1, x2 = (px, far) if side > 0 else (px, far)
        g.append(f'<linearGradient id="{gid}" gradientUnits="userSpaceOnUse" x1="{x1:.0f}" y1="0" x2="{x2:.0f}" y2="0">'
                 f'<stop offset="0" stop-color="{sc}" stop-opacity="1"/><stop offset="0.55" stop-color="{sc}" stop-opacity="0.75"/>'
                 f'<stop offset="1" stop-color="{sc}" stop-opacity="0"/></linearGradient>')
        g.append(f'<path d="M{px:.1f},{py:.1f} C{px + side * span * 0.02:.1f},{py + (VH - py) * 0.35:.1f} '
                 f'{foot:.1f},{py + (VH - py) * 0.55:.1f} {foot + side * span * 0.05:.1f},{VH + 5} '
                 f'L{far:.1f},{VH + 5} L{far:.1f},{py - 60:.1f} L{px:.1f},{py - 60:.1f} Z" fill="url(#{gid})"/>')
    g.append("</g>")
    if 0 < alt < 25:                             # a thin bright rim on the crests when the sun is low
        g.append(f'<path d="{smooth(pts, False)}" stroke="{hexc(mix(lit, (255, 255, 255), 0.35))}" stroke-width="1.4" fill="none" opacity="0.45"/>')
    return out + g


def mesas(L, rng):
    """Buttes far away, faded into the haze: flat tops, steep cliffs, a slope of rubble at the foot."""
    base = (196, 112, 82)
    lit, shade = layer(L, base, 0.05, 0.75)
    r = random.Random(11)
    out = []
    for x, w, h in ((60, 300, 96), (470, 120, 52), (930, 380, 128), (1420, 170, 64)):
        y = HORIZON + 40                          # the foot goes down behind the first dunes: no gap
        h += 34
        cap = [(x + w * t, y - h + r.uniform(-3, 3)) for t in (0, 0.2, 0.45, 0.7, 1)]
        d = (f"M{x - w * 0.22:.0f},{y} Q{x - w * 0.05:.0f},{y - h * 0.35:.0f} {x:.0f},{y - h * 0.55:.0f} L{cap[0][0]:.0f},{cap[0][1]:.0f} "
             + " ".join(f"L{a:.0f},{b:.0f}" for a, b in cap[1:])
             + f" L{x + w:.0f},{y - h * 0.55:.0f} Q{x + w * 1.05:.0f},{y - h * 0.3:.0f} {x + w * 1.25:.0f},{y} Z")
        out.append(f'<path d="{d}" fill="{hexc(lit)}"/>')
        out.append(f'<path d="M{x + w * 0.72:.0f},{y - h:.0f} L{x + w:.0f},{y - h:.0f} L{x + w:.0f},{y - h * 0.55:.0f} '
                   f'Q{x + w * 1.05:.0f},{y - h * 0.3:.0f} {x + w * 1.25:.0f},{y} L{x + w * 0.8:.0f},{y} Z" fill="{hexc(shade)}" opacity="0.55"/>')
        for k in range(3):                       # cliff bands
            yy = y - h * (0.62 + k * 0.12)
            out.append(f'<path d="M{x + 4:.0f},{yy:.0f} L{x + w - 4:.0f},{yy + r.uniform(-2, 2):.0f}" stroke="{hexc(mix(lit, shade, 0.5))}" stroke-width="1.4" opacity="0.5"/>')
    return out


def ripples(L, alt, rng, y0, y1, base):
    """Fine wind ripples in the sand close by – they catch the light when the sun is low."""
    r = random.Random(7)
    lit, shade = layer(L, base, 1.0)
    line = mix(lit, shade, 0.55) if alt > 0 else mix(lit, shade, 0.35)
    out = []
    for k in range(26):
        y = y0 + (y1 - y0) * (k / 26) ** 1.3
        x = r.uniform(-200, VW)
        w = r.uniform(180, 520) * (0.6 + (y - y0) / (y1 - y0))
        out.append(f'<path d="M{x:.0f},{y:.0f} q{w / 2:.0f},{-6 - k * 0.3:.0f} {w:.0f},0" stroke="{hexc(line)}" '
                   f'stroke-width="{1.2 + k * 0.12:.1f}" fill="none" opacity="0.55" stroke-linecap="round"/>')
    return out


def desert(phase):
    name, alt, az = phase
    L = LIGHT[name]
    rng = random.Random(42)
    sand = (232, 186, 136)
    parts = sky(L, alt, az, rng)
    parts += mesas(L, rng)
    parts += dunes(L, alt, az, rng, HORIZON + 34, 34, 6, (222, 168, 124), 0.2, 1)
    parts += dunes(L, alt, az, rng, HORIZON + 120, 72, 4, (230, 176, 128), 0.5, 2)
    parts += dunes(L, alt, az, rng, HORIZON + 300, 170, 2, sand, 0.9, 3)
    parts += ripples(L, alt, rng, HORIZON + 330, VH, sand)
    # a soft haze over the far land and a gentle darkening at the bottom edge
    parts.append(f'<linearGradient id="haze" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{hexc(L["hor"])}" stop-opacity="0"/>'
                 f'<stop offset="0.5" stop-color="{hexc(L["hor"])}" stop-opacity="0.18"/><stop offset="1" stop-color="{hexc(L["hor"])}" stop-opacity="0"/></linearGradient>'
                 f'<rect y="{HORIZON - 80}" width="{VW}" height="200" fill="url(#haze)"/>'
                 f'<linearGradient id="vig" x1="0" y1="0" x2="0" y2="1"><stop offset="0.7" stop-color="#000" stop-opacity="0"/>'
                 f'<stop offset="1" stop-color="#000" stop-opacity="0.18"/></linearGradient><rect width="{VW}" height="{VH}" fill="url(#vig)"/>')
    return parts


SCENES = {"Dunes": desert}


def svg(scene, phase):
    _clip_n[0] = 0
    body = "".join(SCENES[scene](phase))
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {VW} {VH}" width="{VW}" height="{VH}" '
            f'preserveAspectRatio="xMidYMid slice">{body}</svg>')


def render(scene, phase, out, W=6016, H=3384):
    """Draw one picture at W × H (sharp at any size – it's drawn, not scaled)."""
    import gi
    gi.require_version("Rsvg", "2.0")
    from gi.repository import Rsvg
    import cairo
    from PIL import Image
    h = Rsvg.Handle.new_from_data(svg(scene, phase).encode())
    surf = cairo.ImageSurface(cairo.FORMAT_RGB24, W, H)
    cr = cairo.Context(surf)
    vp = Rsvg.Rectangle()
    vp.x, vp.y, vp.width, vp.height = 0, 0, W, H
    h.render_document(cr, vp)
    surf.flush()
    im = Image.frombuffer("RGBA", (W, H), bytes(surf.get_data()), "raw", "BGRA", 0, 1).convert("RGB")
    im.save(out, quality=95, subsampling=0)


def build(scene, W=6016, H=3384):
    """Make the whole theme (every time of day) and add it to your themes."""
    from concurrent.futures import ThreadPoolExecutor
    dest = os.path.join(core.THEMES, core._slug("dayscape-" + scene))
    tmp = tempfile.mkdtemp(prefix="dayscape-draw-", dir=core.THEMES if os.path.isdir(core.THEMES) else None)
    try:
        with ThreadPoolExecutor(max_workers=3) as ex:
            list(ex.map(lambda i: render(scene, PHASES[i], core.image({"dir": tmp}, i), W, H), range(len(PHASES))))
        entries = [[alt, az, i] for i, (_n, alt, az) in enumerate(PHASES)] + [[-25, 300, 0]]
        if os.path.exists(dest):
            shutil.rmtree(dest)
        os.replace(tmp, dest)
        return core._finish(dest, scene, "solar", entries, len(PHASES), "originals")
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
