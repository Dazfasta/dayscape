"""Little sketches of our own, shown for Apple's landscapes until they're downloaded (Apple has no small previews).
Left half: day, right half: night."""
W, H = 640, 360
DAY = dict(sky=("#4fb3d9", "#d8efe6"), sea=("#1f8f9c", "#0e5f7d"), sand="#f2cf8f", rock=("#d9a273", "#8d5a4e"), far="#9db6c4", leaf="#2f5d4a", sun="#fff6da")
NIGHT = dict(sky=("#141a4a", "#3b3f8f"), sea=("#23276b", "#12143f"), sand="#4a4a86", rock=("#3c3a78", "#1d1c48"), far="#34387c", leaf="#15163c", sun="#e6e9ff")


def _scene(name, c):
    k = "d" if c is DAY else "n"
    o = [f'<linearGradient id="s{k}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{c["sky"][0]}"/><stop offset="1" stop-color="{c["sky"][1]}"/></linearGradient>',
         f'<linearGradient id="w{k}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{c["sea"][0]}"/><stop offset="1" stop-color="{c["sea"][1]}"/></linearGradient>',
         f'<rect width="{W}" height="200" fill="url(#s{k})"/>', f'<circle cx="{150 if c is DAY else 500}" cy="62" r="17" fill="{c["sun"]}"/>']
    a, b = c["rock"]
    if name != "Desert":
        o.append(f'<rect y="{170 if name != "Lake" else 205}" width="{W}" height="200" fill="url(#w{k})"/>')
    if name == "Beach":
        o += [f'<path d="M640,60 L560,96 L520,130 L470,150 L452,172 L640,176 Z" fill="{a}"/><path d="M640,92 L585,118 L560,172 L640,176 Z" fill="{b}"/>',
              f'<path d="M640,172 L470,174 Q330,196 400,232 Q470,262 300,300 Q180,326 130,360 L640,360 Z" fill="{c["sand"]}"/>',
              f'<path d="M470,174 Q330,196 400,232 Q470,262 300,300 Q180,326 130,360" fill="none" stroke="#fff" stroke-opacity=".55" stroke-width="5"/>',
              f'<path d="M0,360 L0,286 L52,262 L96,290 L150,360 Z" fill="{a}"/><path d="M52,262 L96,290 L150,360 L70,360 Z" fill="{b}"/>']
    elif name == "Cliffs":
        for x, t, col in ((330, 130, c["far"]), (200, 96, a), (40, 40, a)):
            o.append(f'<path d="M0,{t} L{x * .5:.0f},{t - 14} L{x},{t + 18} L{x + 60},{t + 70} L{x + 96},{t + 150} L{x + 130},360 L0,360 Z" fill="{col}"/>')
            if col != c["far"]:
                for d in (0, 60, 120, 180):
                    o.append(f'<path d="M{x - d},{t + 14} L{x - d + 34},{t + 90} L{x - d + 50},360 L{x - d + 8},360 L{x - d + 10},{t + 100} Z" fill="{b}" opacity=".8"/>')
        o.append(f'<path d="M640,150 L560,158 L520,172 L640,174 Z" fill="{c["far"]}"/>')
    elif name == "Lake":
        o += [f'<path d="M0,205 L90,70 L150,120 L215,40 L300,150 L360,110 L440,205 Z" fill="{a}"/><path d="M90,70 L150,120 L130,205 L80,205 Z M215,40 L300,150 L320,205 L210,205 Z" fill="{b}"/>',
              f'<path d="M360,205 L470,96 L540,140 L600,80 L640,110 L640,205 Z" fill="{c["far"]}"/>']
        for x in range(0, 640, 26):
            h = 34 + (x * 7) % 26
            o.append(f'<path d="M{x - 15},212 L{x},{212 - h} L{x + 15},212 Z" fill="{c["leaf"]}"/>')
        o += [f'<path d="M210,212 L215,300 L300,212 Z M90,212 L92,270 L150,212 Z" fill="{b}" opacity=".35"/>',
              f'<path d="M640,360 L640,300 L560,282 L500,312 L430,360 Z" fill="{a}"/><path d="M560,282 L500,312 L430,360 L540,360 Z" fill="{b}"/>']
    else:
        o += [f'<rect y="195" width="{W}" height="170" fill="{c["sand"]}"/><path d="M0,200 L70,120 L130,150 L200,92 L290,170 L360,200 Z" fill="{a}"/><path d="M200,92 L290,170 L360,200 L210,200 Z M70,120 L130,150 L120,200 L80,200 Z" fill="{b}"/>',
              f'<path d="M420,200 L520,140 L640,186 L640,200 Z" fill="{c["far"]}"/>',
              f'<path d="M0,290 Q170,200 330,262 Q480,320 640,236 L640,360 L0,360 Z" fill="{a}" opacity=".75"/><path d="M330,262 Q300,300 360,360 L640,360 L640,236 Q480,320 330,262 Z" fill="{b}" opacity=".6"/>']
    return "".join(o)


def svg(name):
    cut = f"M{W * .58},0 L{W},0 L{W},{H} L{W * .42},{H} Z"
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}"><clipPath id="c"><path d="{cut}"/></clipPath>'
            f'{_scene(name, DAY)}<g clip-path="url(#c)">{_scene(name, NIGHT)}</g></svg>')


def save(name, out):
    import cairo, gi
    gi.require_version("Rsvg", "2.0")
    from gi.repository import Rsvg
    from PIL import Image
    surf = cairo.ImageSurface(cairo.FORMAT_RGB24, W, H)
    vp = Rsvg.Rectangle()
    vp.x, vp.y, vp.width, vp.height = 0, 0, W, H
    Rsvg.Handle.new_from_data(svg(name).encode()).render_document(cairo.Context(surf), vp)
    surf.flush()
    Image.frombuffer("RGBA", (W, H), bytes(surf.get_data()), "raw", "BGRA", 0, 1).convert("RGB").save(out, quality=90)
