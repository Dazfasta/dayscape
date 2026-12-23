"""Where the sun is – NOAA's formulas, good to about a minute. No internet, no libraries."""
import math
from datetime import datetime, timezone


def position(t, lat, lon):
    """-> (altitude, azimuth) in degrees for the aware datetime t. Azimuth: 0 north, 90 east, 180 south."""
    u = t.astimezone(timezone.utc)
    day = u.timetuple().tm_yday
    hour = u.hour + u.minute / 60 + u.second / 3600
    g = 2 * math.pi / 365 * (day - 1 + (hour - 12) / 24)
    eqtime = 229.18 * (0.000075 + 0.001868 * math.cos(g) - 0.032077 * math.sin(g)
                       - 0.014615 * math.cos(2 * g) - 0.040849 * math.sin(2 * g))
    decl = (0.006918 - 0.399912 * math.cos(g) + 0.070257 * math.sin(g)
            - 0.006758 * math.cos(2 * g) + 0.000907 * math.sin(2 * g)
            - 0.002697 * math.cos(3 * g) + 0.00148 * math.sin(3 * g))
    tst = hour * 60 + eqtime + 4 * lon
    ha = math.radians(tst / 4 - 180)
    la = math.radians(lat)
    cz = max(-1.0, min(1.0, math.sin(la) * math.sin(decl) + math.cos(la) * math.cos(decl) * math.cos(ha)))
    zen = math.acos(cz)
    alt = 90 - math.degrees(zen)
    den = math.cos(la) * math.sin(zen)
    if abs(den) < 1e-9:
        az = 180.0
    else:
        a = math.degrees(math.acos(max(-1.0, min(1.0, (math.sin(la) * cz - math.sin(decl)) / den))))
        az = (a + 180) % 360 if ha > 0 else (540 - a) % 360
    return alt, az


def now():
    return datetime.now().astimezone()


def moon_far(t):
    """How far away the moon is, in km: 357 000 – 407 000 from the middle of the Earth."""
    d = (t.astimezone(timezone.utc) - datetime(2000, 1, 1, 12, tzinfo=timezone.utc)).total_seconds() / 86400
    m, e = math.radians((134.963 + 13.064993 * d) % 360), math.radians((297.850 + 12.190749 * d) % 360)
    return 385001 - 20905 * math.cos(m) - 3699 * math.cos(2 * e - m) - 2956 * math.cos(2 * e)


def moon(t, lat, lon):
    """-> (altitude, how much of it is lit 0–1, which way the lit side points: degrees from straight up, to the left).
    Good to about half a degree – plenty for a wallpaper."""
    d = (t.astimezone(timezone.utc) - datetime(2000, 1, 1, 12, tzinfo=timezone.utc)).total_seconds() / 86400
    r = math.radians
    m, f, e, s = (r((a + b * d) % 360) for a, b in ((134.963, 13.064993), (93.272, 13.229350), (297.850, 12.190749),
                                                     (357.529, 0.98560028)))
    lo = r((218.316 + 13.176396 * d) % 360 + 6.289 * math.sin(m) + 1.274 * math.sin(2 * e - m) + 0.658 * math.sin(2 * e)
           + 0.214 * math.sin(2 * m) - 0.186 * math.sin(s) - 0.114 * math.sin(2 * f))
    la = r(5.128 * math.sin(f) + 0.281 * math.sin(m + f) + 0.278 * math.sin(m - f) + 0.173 * math.sin(2 * e - f))
    so = r((280.460 + 0.9856474 * d) % 360 + 1.915 * math.sin(s) + 0.020 * math.sin(2 * s))

    def equator(lo, la):
        o = r(23.439)
        return (math.atan2(math.sin(lo) * math.cos(o) - math.tan(la) * math.sin(o), math.cos(lo)),
                math.asin(math.sin(la) * math.cos(o) + math.cos(la) * math.sin(o) * math.sin(lo)))
    (ra, de), (ra0, de0) = equator(lo, la), equator(so, 0)
    h = r((280.46062 + 360.98564737 * d + lon) % 360) - ra
    p = r(lat)
    alt = math.asin(math.sin(p) * math.sin(de) + math.cos(p) * math.cos(de) * math.cos(h))
    lit = (1 - math.cos(la) * math.cos(lo - so)) / 2
    bright = math.atan2(math.cos(de0) * math.sin(ra0 - ra),
                        math.sin(de0) * math.cos(de) - math.cos(de0) * math.sin(de) * math.cos(ra0 - ra))
    tilt = math.atan2(math.sin(h), math.tan(p) * math.cos(de) - math.sin(de) * math.cos(h)) if abs(lat) < 89.9 else 0
    return math.degrees(alt) - 0.95 * math.cos(alt), lit, math.degrees(bright - tilt) % 360
