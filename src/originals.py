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
ROWS = {}                                       # the outline of each row of dunes, to stand things on


def ground_y(seed, x):
    """Height of a row of dunes at x (follows the same soft curve that was drawn)."""
    pts = ROWS[seed]
    for i in range(len(pts) - 1):
        (x1, y1), (x2, y2) = pts[i], pts[i + 1]
        if x1 <= x <= x2:
            p0, p3 = pts[max(i - 1, 0)], pts[min(i + 2, len(pts) - 1)]
            c1 = (x1 + (x2 - p0[0]) / 6, y1 + (y2 - p0[1]) / 6)
            c2 = (x2 - (p3[0] - x1) / 6, y2 - (p3[1] - y1) / 6)
            lo, hi = 0.0, 1.0                     # find t where the curve's x matches
            for _ in range(30):
                t = (lo + hi) / 2
                bx = (1 - t) ** 3 * x1 + 3 * (1 - t) ** 2 * t * c1[0] + 3 * (1 - t) * t * t * c2[0] + t ** 3 * x2
                lo, hi = (t, hi) if bx < x else (lo, t)
            return (1 - t) ** 3 * y1 + 3 * (1 - t) ** 2 * t * c1[1] + 3 * (1 - t) * t * t * c2[1] + t ** 3 * y2
    return pts[-1][1]


def clouds(L, alt, az):
    """Long, thin bands of cloud (soft-edged): lit from below by a low sun, silver by the moon, white at noon."""
    from_left = az < 180
    if alt > 25:
        top, under, op = (255, 255, 255), mix(L["mid"], (255, 255, 255), 0.5), 0.75
    elif alt > 3:
        top, under, op = mix((255, 255, 255), L["sun"], 0.4), mix(L["sun"], L["mid"], 0.3), 0.8
    elif alt > -9:
        top, under, op = mix(L["mid"], L["top"], 0.4), mix(L["sun"], L["hor"], 0.15), 0.8
    else:
        top, under, op = mix(L["top"], (110, 125, 180), 0.3), mix(L["top"], (150, 160, 210), 0.15), 0.55
    out = ['<filter id="soft" x="-20%" y="-200%" width="140%" height="500%"><feGaussianBlur stdDeviation="2.2"/></filter>',
           f'<linearGradient id="clg" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{hexc(top)}"/>'
           f'<stop offset="1" stop-color="{hexc(under)}"/></linearGradient>']
    r = random.Random(9)
    for cx, cy, w in ((300, 170, 520), (520, 205, 300), (1150, 120, 640), (1340, 160, 380), (880, 270, 260), (160, 300, 220)):
        g = [f'<g opacity="{op}" fill="url(#clg)" filter="url(#soft)">']
        for k in range(5):                       # a few overlapping streaks make one band
            ww = w * r.uniform(0.35, 0.7)
            x = cx + r.uniform(-0.35, 0.35) * w
            y = cy + r.uniform(-8, 8)
            g.append(f'<ellipse cx="{x:.0f}" cy="{y:.0f}" rx="{ww / 2:.0f}" ry="{r.uniform(5, 11):.1f}"/>')
        g.append("</g>")
        out += g
        if -6 < alt < 20:                        # a bright lower edge facing the low sun
            out.append(f'<ellipse cx="{cx + (-w * 0.12 if from_left else w * 0.12):.0f}" cy="{cy + 6:.0f}" rx="{w * 0.3:.0f}" ry="2.2" '
                       f'fill="{hexc(mix(L["sun"], (255, 255, 255), 0.5))}" opacity="0.5" filter="url(#soft)"/>')
    return out


def rays(L, alt, az):
    """Soft beams from a low sun."""
    if not (-2 < alt < 14):
        return []
    x, y = sun_xy(alt, az)
    out = [f'<radialGradient id="rayg" cx="{x:.0f}" cy="{y:.0f}" r="900" gradientUnits="userSpaceOnUse">'
           f'<stop offset="0" stop-color="{hexc(L["sun"])}" stop-opacity="0.13"/><stop offset="1" stop-color="{hexc(L["sun"])}" stop-opacity="0"/></radialGradient>'
           '<filter id="rayblur" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="14"/></filter><g filter="url(#rayblur)">']
    for k, a in enumerate((-160, -140, -118, -100, -78, -58, -35, -20)):
        w = 3 + (k % 3) * 2
        a1, a2 = math.radians(a - w / 2), math.radians(a + w / 2)
        out.append(f'<path d="M{x:.0f},{y:.0f} L{x + 1400 * math.cos(a1):.0f},{y + 1400 * math.sin(a1):.0f} '
                   f'L{x + 1400 * math.cos(a2):.0f},{y + 1400 * math.sin(a2):.0f} Z" fill="url(#rayg)"/>')
    return out + ["</g>"]


def milky_way(L):
    if L["stars"] < 0.9:
        return []
    r = random.Random(5)
    out = ['<radialGradient id="mw"><stop offset="0" stop-color="#b8c4ff" stop-opacity="0.13"/>'
           '<stop offset="1" stop-color="#b8c4ff" stop-opacity="0"/></radialGradient>']
    for k in range(18):                          # a soft band across the sky
        t = k / 17
        x, y = 80 + t * 1400, 420 - t * 380 + r.uniform(-20, 20)
        out.append(f'<ellipse cx="{x:.0f}" cy="{y:.0f}" rx="{r.uniform(110, 170):.0f}" ry="{r.uniform(40, 70):.0f}" '
                   f'transform="rotate(-15 {x:.0f} {y:.0f})" fill="url(#mw)"/>')
    for _ in range(420):                         # dense small stars in it
        t = r.random()
        x, y = 80 + t * 1400 + r.gauss(0, 50), 420 - t * 380 + r.gauss(0, 30)
        out.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r.choice([0.4, 0.5, 0.6, 0.8])}" fill="#fff" opacity="{r.uniform(0.3, 0.8):.2f}"/>')
    return out


def tree(L, alt, az, x, y, s, base, depth):
    """An umbrella acacia: trunk, flat crown, and a shadow on the sand away from the sun."""
    lit, shade = layer(L, base, depth)
    dark = mix(shade, (20, 16, 24), 0.45)
    crown = mix(mul((96, 112, 60), L["lit"]), L["hor"], 0.25 * (1 - depth))
    crown_sh = mix(crown, dark, 0.45)
    out = []
    if alt > 0:                                  # the shadow: long when the sun is low
        ln = min(9, 1 / math.tan(math.radians(max(alt, 6)))) * s * 22
        dx = ln if az < 180 else -ln
        out.append(f'<ellipse cx="{x + dx / 2:.0f}" cy="{y + 3:.0f}" rx="{abs(dx) / 2 + s * 30:.0f}" ry="{s * 6:.0f}" '
                   f'fill="{hexc(dark)}" opacity="0.35"/>')
    out.append(f'<path d="M{x - s * 3:.0f},{y} C{x - s * 2:.0f},{y - s * 40:.0f} {x - s * 14:.0f},{y - s * 60:.0f} {x - s * 30:.0f},{y - s * 78:.0f} '
               f'L{x - s * 26:.0f},{y - s * 80:.0f} C{x - s * 8:.0f},{y - s * 64:.0f} {x + s * 2:.0f},{y - s * 52:.0f} {x + s * 4:.0f},{y - s * 70:.0f} '
               f'C{x + s * 10:.0f},{y - s * 76:.0f} {x + s * 26:.0f},{y - s * 80:.0f} {x + s * 34:.0f},{y - s * 82:.0f} '
               f'L{x + s * 30:.0f},{y - s * 78:.0f} C{x + s * 12:.0f},{y - s * 72:.0f} {x + s * 6:.0f},{y - s * 40:.0f} {x + s * 4:.0f},{y} Z" fill="{hexc(dark)}"/>')
    r = random.Random(3)
    for k in range(9):                           # a flat, wide crown of puffs
        cx = x + (k - 4) * s * 13 + r.uniform(-4, 4) * s
        cy = y - s * 86 + r.uniform(-5, 4) * s + abs(k - 4) * s * 1.6
        out.append(f'<ellipse cx="{cx:.0f}" cy="{cy:.0f}" rx="{s * r.uniform(16, 22):.0f}" ry="{s * r.uniform(8, 11):.0f}" fill="{hexc(crown_sh)}"/>')
    lx = -1 if az < 180 else 1                   # light on the sun side of the crown
    for k in range(6):
        cx = x + (k - 2.5) * s * 13 + lx * -s * 6
        cy = y - s * 90 + abs(k - 2.5) * s * 1.6
        out.append(f'<ellipse cx="{cx:.0f}" cy="{cy:.0f}" rx="{s * 14:.0f}" ry="{s * 6:.0f}" fill="{hexc(crown)}" opacity="{0.9 if alt > 0 else 0.5}"/>')
    return out


def shrubs(L, alt, az, row, xs, base, depth, s):
    lit, shade = layer(L, base, depth)
    dark = mix(shade, (30, 26, 30), 0.35)
    leaf = mix(mul((120, 120, 70), L["lit"]), dark, 0.35)
    out = []
    for n, x in enumerate(xs):
        y = ground_y(row, x)
        r = random.Random(20 + n)
        if alt > 0:
            ln = min(8, 1 / math.tan(math.radians(max(alt, 6)))) * s * 9
            dx = ln if az < 180 else -ln
            out.append(f'<ellipse cx="{x + dx / 2:.0f}" cy="{y + 1:.0f}" rx="{abs(dx) / 2 + s * 10:.0f}" ry="{s * 2.5:.0f}" fill="{hexc(dark)}" opacity="0.3"/>')
        for k in range(6):
            out.append(f'<ellipse cx="{x + r.uniform(-9, 9) * s:.0f}" cy="{y - r.uniform(2, 9) * s:.0f}" rx="{r.uniform(4, 8) * s:.0f}" '
                       f'ry="{r.uniform(3, 6) * s:.0f}" fill="{hexc(leaf if k > 2 else dark)}"/>')
    return out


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
            pts.append(((px + nx) / 2 + span * 0.12, y0 + amp * r.uniform(0.12, 0.28)))   # fixed by the wind
    pts.append((VW + 240, y0 + amp * 0.15))
    ROWS[seed] = pts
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
    parts += milky_way(L)
    parts += clouds(L, alt, az)
    parts += rays(L, alt, az)
    parts += mesas(L, rng)
    parts += dunes(L, alt, az, rng, HORIZON + 34, 34, 6, (222, 168, 124), 0.2, 1)
    parts += dunes(L, alt, az, rng, HORIZON + 120, 72, 4, (230, 176, 128), 0.5, 2)
    tx = 1130
    parts += tree(L, alt, az, tx, ground_y(2, tx) + 4, 1.0, (230, 176, 128), 0.5)
    parts += shrubs(L, alt, az, 2, (300, 820, 1420), (230, 176, 128), 0.5, 0.8)
    parts += dunes(L, alt, az, rng, HORIZON + 300, 170, 2, sand, 0.9, 3)
    parts += ripples(L, alt, rng, HORIZON + 330, VH, sand)
    parts += shrubs(L, alt, az, 3, (150, 1250), sand, 0.9, 1.6)
    # a soft haze over the far land and a gentle darkening at the bottom edge
    parts.append(f'<linearGradient id="haze" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{hexc(L["hor"])}" stop-opacity="0"/>'
                 f'<stop offset="0.5" stop-color="{hexc(L["hor"])}" stop-opacity="0.18"/><stop offset="1" stop-color="{hexc(L["hor"])}" stop-opacity="0"/></linearGradient>'
                 f'<rect y="{HORIZON - 80}" width="{VW}" height="200" fill="url(#haze)"/>'
                 f'<linearGradient id="vig" x1="0" y1="0" x2="0" y2="1"><stop offset="0.7" stop-color="#000" stop-opacity="0"/>'
                 f'<stop offset="1" stop-color="#000" stop-opacity="0.18"/></linearGradient><rect width="{VW}" height="{VH}" fill="url(#vig)"/>')
    return parts


SCENES = {}                                     # nothing offered right now (the old Dunes was retired)


def svg(scene, phase):
    _clip_n[0] = 0
    body = "".join(SCENES[scene](phase))
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {VW} {VH}" width="{VW}" height="{VH}" '
            f'preserveAspectRatio="xMidYMid slice">{body}</svg>')


def grain(im, amount=2.5):
    """A very fine grain – like a print – which also hides colour banding in the smooth skies."""
    from PIL import Image, ImageChops
    n = Image.effect_noise(im.size, 64)
    n = n.point(lambda v: 128 + (v - 128) * amount / 64)
    return ImageChops.add(im, Image.merge("RGB", (n, n, n)), 1, -128)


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
    im = grain(im)
    im.save(out, quality=95, subsampling=0)


def build(scene, W=6016, H=3384):
    """Make the whole theme (every time of day) and add it to your themes."""
    from concurrent.futures import ThreadPoolExecutor
    dest = os.path.join(core.THEMES, core._slug("dayscape-" + scene))
    os.makedirs(core.THEMES, exist_ok=True)       # a new user has no themes folder yet
    tmp = tempfile.mkdtemp(prefix=".drawing-", dir=core.THEMES)   # same disk, so the move at the end is instant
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
