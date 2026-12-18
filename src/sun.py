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
