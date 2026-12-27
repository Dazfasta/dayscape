// Dayscape for Windows – wallpaper that follows the sun.
// One small exe: sleeps in the taskbar corner and wakes only when the picture should change.
// Build: bygg.cmd (the C# compiler that comes with Windows – nothing to install).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Dayscape")]
[assembly: AssemblyProduct("Dayscape")]
[assembly: AssemblyDescription("Wallpaper that follows the sun")]
[assembly: AssemblyVersion("0.1.22.0")]
[assembly: AssemblyFileVersion("0.1.22.0")]

namespace Dayscape
{
    // ---------------------------------------------------------------- where the sun is (NOAA, ~1 minute)
    static class Sun
    {
        public static void Position(DateTime utc, double lat, double lon, out double alt, out double az)
        {
            int day = utc.DayOfYear;
            double hour = utc.Hour + utc.Minute / 60.0 + utc.Second / 3600.0;
            double g = 2 * Math.PI / 365 * (day - 1 + (hour - 12) / 24);
            double eq = 229.18 * (0.000075 + 0.001868 * Math.Cos(g) - 0.032077 * Math.Sin(g)
                                  - 0.014615 * Math.Cos(2 * g) - 0.040849 * Math.Sin(2 * g));
            double decl = 0.006918 - 0.399912 * Math.Cos(g) + 0.070257 * Math.Sin(g) - 0.006758 * Math.Cos(2 * g)
                          + 0.000907 * Math.Sin(2 * g) - 0.002697 * Math.Cos(3 * g) + 0.00148 * Math.Sin(3 * g);
            double tst = hour * 60 + eq + 4 * lon;
            double ha = (tst / 4 - 180) * Math.PI / 180;
            double la = lat * Math.PI / 180;
            double cz = Math.Max(-1, Math.Min(1, Math.Sin(la) * Math.Sin(decl) + Math.Cos(la) * Math.Cos(decl) * Math.Cos(ha)));
            double zen = Math.Acos(cz);
            alt = 90 - zen * 180 / Math.PI;
            double den = Math.Cos(la) * Math.Sin(zen);
            if (Math.Abs(den) < 1e-9) { az = 180; return; }
            double a = Math.Acos(Math.Max(-1, Math.Min(1, (Math.Sin(la) * cz - Math.Sin(decl)) / den))) * 180 / Math.PI;
            az = ha > 0 ? (a + 180) % 360 : (540 - a) % 360;
        }

        public static double Altitude(DateTime local, double lat, double lon)
        {
            double alt, az;
            Position(local.ToUniversalTime(), lat, lon, out alt, out az);
            return alt;
        }

        /// <summary>Sunrise and sunset as seconds after midnight; -1 when the sun doesn't rise/set that day.</summary>
        public static void Times(DateTime day0, double lat, double lon, out int rise, out int set)
        {
            rise = set = -1;
            double prev = Altitude(day0, lat, lon);
            for (int m = 5; m <= 24 * 60; m += 5)
            {
                double a = Altitude(day0.AddMinutes(m), lat, lon);
                if (prev < -0.833 && a >= -0.833 && rise < 0) rise = m * 60;
                if (prev >= -0.833 && a < -0.833) set = m * 60;
                prev = a;
            }
        }
    }

    // ---------------------------------------------------------------- a theme: pictures + when to show each
    class Theme
    {
        public string Id, Dir, Name, Kind, Category, Source = "", FileName = "";
        /// <summary>The heading it is listed under, the same as in the Linux app.</summary>
        public string Group { get { return Category == "Dayscape Originals" ? Category : Gallery.Group(FileName != "" ? FileName : Name, Source); } }
        public int Count;
        public List<double[]> Solar = new List<double[]>();          // [altitude, azimuth, picture]
        public List<double[]> Timed = new List<double[]>();          // [fraction of day, picture]
        public Dictionary<string, int[]> Phases = new Dictionary<string, int[]>();
        public List<string> Light = new List<string>();              // where in the day each picture belongs, see Moments
        public bool IsLight { get { return Kind == "light"; } }
        /// <summary>One of Dayscape's own landscapes with older pictures: new ones are waiting.</summary>
        public bool IsOld { get { return Category == "Dayscape Originals" && Edition < Gallery.Edition(Name); } }
        public int Edition = 1;
        /// <summary>Only the first few pictures of a landscape: it is in use while the rest comes in.</summary>
        public bool Starter;
        /// <summary>The name to show: a landscape that still has its older pictures says so.</summary>
        public string Title { get { return IsOld && !Starter ? Name + " (old)" : Name; } }

        /// <summary>Where the moon is in a landscape of ours: x, y, radius (parts of the width, height, width). Null = none here.</summary>
        public double[] Moon;
        /// <summary>[x in the middle of the day, how far to each side, horizon, highest, lift at sunrise, radius] of a travelling sun,
        /// drawn where sunmask.png is white. Null = none here. NoSun added to a picture's number leaves it out.</summary>
        public double[] Shine;
        public const int NoSun = 500;      // in the picture's last three digits: the moon's code above them reaches the top of an int
        public int Frame(int i) { return Shine != null ? i % NoSun : i % 1000; }
        public string Mask { get { return Path.Combine(Dir, "sunmask.png"); } }
        public bool Shines(int i) { double h, alt; return Shine != null && i % 1000 < NoSun && Light != null && i % 1000 < Light.Count && SunArt.At(Light[i % 1000], out h, out alt); }
        /// <summary>Is the sun somewhere else in the next picture? A slow fade would show two suns.</summary>
        public bool SunMoved(int a, int b)
        {
            if (!Shines(a) || !Shines(b)) return false;
            double x, y, u, v;
            SunArt.Spot(Light[a % 1000], Shine, out x, out y); SunArt.Spot(Light[b % 1000], Shine, out u, out v);
            return Math.Sqrt(Math.Pow(x - u, 2) + Math.Pow((y - v) * 9 / 16, 2)) > Shine[5] * .4;
        }
        public bool Mooned(int i) { return Moon != null && i >= 1000; }
        /// <summary>The small picture; the sun and moon that belong in it are written after a * (Pics.Cover draws them).</summary>
        public string SmallAt(int i)
        {
            bool shine = Shines(i), moon = Mooned(i);
            if (!shine && !moon) return Small(i);
            Func<double[], string> csv = v => string.Join(",", v.Select(x => x.ToString(CultureInfo.InvariantCulture)));
            return Small(i) + "*" + i + "*" + (moon ? csv(Moon) : "") + "*" + (shine ? csv(Shine) : "") + "*" + (shine ? Light[i % 1000] : "");
        }
        public string Img(int i) { return Path.Combine(Dir, "img-" + Frame(i) + ".jpg"); }
        public string Small(int i)
        {
            string s = Path.Combine(Dir, "small-" + Frame(i) + ".jpg");
            return File.Exists(s) ? s : Img(i);
        }

        readonly Dictionary<int, double[]> edges = new Dictionary<int, double[]>();
        readonly Dictionary<long, bool> alike = new Dictionary<long, bool>();

        /// <summary>Do two pictures have their shadows in the same places? If not, a slow fade would show
        /// the old and the new shadows on top of each other.</summary>
        public bool SameLight(int a, int b)
        {
            if (a == b) return true;
            long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
            bool r;
            if (alike.TryGetValue(key, out r)) return r;
            try
            {
                double[] x = Edges(a), y = Edges(b);
                double dot = 0;
                for (int i = 0; i < x.Length; i++) dot += x[i] * y[i];
                r = dot >= 0.72;
            }
            catch { r = true; }
            alike[key] = r;
            return r;
        }

        /// <summary>Where a picture has edges: 160×90 numbers with mean 0 and length 1, so colour and brightness don't matter.</summary>
        double[] Edges(int n)
        {
            double[] e;
            if (edges.TryGetValue(n, out e)) return e;
            const int W = 160, H = 90;
            var g = new double[W * H];
            using (var im = Pics.Open(Small(n)))
            using (var bm = new Bitmap(im, W * 4, H * 4))
            {
                var d = bm.LockBits(new Rectangle(0, 0, W * 4, H * 4), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                var px = new byte[d.Stride * H * 4];
                System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, px.Length);
                int stride = d.Stride;
                bm.UnlockBits(d);
                for (int y = 0; y < H * 4; y++)
                    for (int x = 0; x < W * 4; x++)
                    {
                        int o = y * stride + x * 3;
                        g[y / 4 * W + x / 4] += (px[o] * 0.114 + px[o + 1] * 0.587 + px[o + 2] * 0.299) / 16;
                    }
            }
            e = new double[(W - 1) * (H - 1)];
            int k = 0; double sum = 0, sq = 0;
            for (int y = 1; y < H; y++)
                for (int x = 1; x < W; x++)
                {
                    double dx = g[y * W + x] - g[y * W + x - 1], dy = g[y * W + x] - g[(y - 1) * W + x];
                    sum += e[k++] = Math.Sqrt(dx * dx + dy * dy);
                }
            for (int i = 0; i < k; i++) { e[i] -= sum / k; sq += e[i] * e[i]; }
            sq = sq > 0 ? Math.Sqrt(sq) : 1;
            for (int i = 0; i < k; i++) e[i] /= sq;
            edges[n] = e;
            return e;
        }

        public static Theme Load(string dir)
        {
            try
            {
                var js = new JavaScriptSerializer();
                var d = (Dictionary<string, object>)js.DeserializeObject(File.ReadAllText(Path.Combine(dir, "theme.json"), Encoding.UTF8));
                var t = new Theme { Id = Path.GetFileName(dir), Dir = dir };
                t.Name = d.ContainsKey("name") ? Convert.ToString(d["name"]) : t.Id;
                t.Kind = d.ContainsKey("kind") ? Convert.ToString(d["kind"]) : "solar";
                t.Count = Convert.ToInt32(d["count"]);
                t.Category = d.ContainsKey("category") && d["category"] != null ? Convert.ToString(d["category"]) : "";
                if (d.ContainsKey("moon")) { t.Moon = ((object[])d["moon"]).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray(); if (t.Moon.Length != 3) t.Moon = null; }
                if (t.Moon != null) t.Moon = t.Moon.Concat(d.ContainsKey("arc") ? ((object[])d["arc"]).Take(2).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)) : new[] { -.075, .075 }).ToArray();     // how far left and right it wanders through the night
                if (t.Moon != null && d.ContainsKey("water")) t.Moon = t.Moon.Concat(((object[])d["water"]).SelectMany(q => ((object[])q).Take(3)).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture))).ToArray();     // … and its glints
                if (d.ContainsKey("sun") && File.Exists(t.Mask)) { t.Shine = ((object[])d["sun"]).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray(); if (t.Shine.Length != 6) t.Shine = null; }
                if (d.ContainsKey("edition")) t.Edition = Convert.ToInt32(d["edition"]);
                t.Starter = d.ContainsKey("starter") && Convert.ToBoolean(d["starter"]);
                if (d.ContainsKey("source")) t.Source = Convert.ToString(d["source"]);
                if (d.ContainsKey("file") && d["file"] != null) t.FileName = Path.GetFileName(Convert.ToString(d["file"]));
                if (t.Kind == "phases")
                {
                    foreach (var kv in (Dictionary<string, object>)d["entries"])
                        t.Phases[kv.Key] = ((object[])kv.Value).Select(x => Convert.ToInt32(x)).ToArray();
                }
                else if (t.IsLight) t.Light = ((object[])d["entries"]).Select(x => Convert.ToString(x)).ToList();
                else
                {
                    foreach (object[] e in (object[])d["entries"])
                    {
                        var row = e.Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
                        if (t.Kind == "solar") t.Solar.Add(row); else t.Timed.Add(row);
                    }
                }
                for (int i = 0; i < t.Count; i++) if (!File.Exists(t.Img(i))) return null;
                return t;
            }
            catch { return null; }
        }

        List<double[]> fit; string fitKey;
        /// <summary>Dayscape's own themes show every picture every day: a low winter sun or a bright summer night
        /// squeezes the steps together instead of skipping the midday or night picture.</summary>
        List<double[]> FitDay(DateTime day0, double lat, double lon)
        {
            string key = day0.Ticks + "|" + lat + "|" + lon;
            if (fitKey == key) return fit;
            double top = -90, low = 90;
            for (int m = 0; m < 24 * 60; m += 10) { double a = Sun.Altitude(day0.AddMinutes(m), lat, lon); top = Math.Max(top, a); low = Math.Min(low, a); }
            double up = top > 1 ? Math.Min(1, top / 50) : 1, down = low < -1 ? Math.Min(1, -low / 25) : 1;
            var list = Solar.Select(x => new[] { x[0] * (x[0] > 0 ? up : down), x[1], x[2] }).ToList();
            var noon = list.OrderBy(x => x[0]).Last();
            list.Add(new[] { noon[0], noon[1] != 180 ? 360 - noon[1] : 179, noon[2] });      // midday belongs to both halves
            fit = list; fitKey = key;
            return list;
        }

        /// <summary>The pictures a landscape starts with: the one for right now, and the rest of the day around it. In order.</summary>
        public static List<int> Six(List<string> entries, DateTime now, double lat, double lon)
        {
            var t = new Theme { Kind = "light", Light = entries };
            var ms = t.Moments(now.Date, lat, lon).Select(x => x.Value).ToList();
            Func<int, double> val = i => N(entries[i].Substring(entries[i].IndexOf(':') + 1).TrimStart('n', 'a', 'p'));
            var six = new List<int>();
            foreach (var w in new[] { "n.5", "a0", "d-.5", "d0", "d.5", "p0" })
            {
                double x = N(w.Substring(1));
                var kind = ms.Where(i => entries[i][0] == w[0]).OrderBy(i => Math.Abs(val(i) - x)).ToList();
                if (kind.Count > 0) six.Add(kind[0]);
            }
            int at = t.Pick(now, lat, lon, 0, 0);
            if (!six.Contains(at))                                   // in place of the nearest one of its kind: night stays night
            {
                var near = six.Where(i => entries[i][0] == entries[at][0]).OrderBy(i => Math.Abs(val(i) - val(at))).ToList();
                if (near.Count > 0) six[six.IndexOf(near[0])] = at;
            }
            return six.Distinct().OrderBy(x => x).ToList();
        }

        static double N(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
        static double Wrap(double x, double n) { x %= n; return x < 0 ? x + n : x; }

        List<KeyValuePair<double, int>> moments; string momentsKey;
        /// <summary>Dayscape's own landscapes have over a hundred pictures where the light wanders like the real sun.
        /// Each has a place in the day: n0–n1 the night, a-14…a0 dawn by the sun's height, p0…p-14 dusk, and d0:-1…1 /
        /// d1:-1…1 sunrise to sunset on a low winter sun or an ordinary one. This says when that is here today:
        /// (second of the day, picture), in order.</summary>
        public List<KeyValuePair<double, int>> Moments(DateTime day0, double lat, double lon)
        {
            string mk = day0.Ticks + "|" + lat + "|" + lon;
            if (momentsKey == mk) return moments;
            const int step = 4, n = 1440 / step;
            var alt = new double[n];
            for (int i = 0; i < n; i++) alt[i] = Sun.Altitude(day0.AddMinutes(i * step), lat, lon);
            double top = alt.Max(), low = alt.Min();
            int noon = Array.IndexOf(alt, top), mid = Array.IndexOf(alt, low);
            Func<double, double> dawn, dusk;
            if (top - low < 2)                                       // at the poles the sun only circles: use the clock
            {
                dawn = h => 6 * 3600 + h * 400; dusk = h => 18 * 3600 - h * 400;
            }
            else
            {
                // a sun that never rises, or never sets, still gets its short day or night
                double zero = top < 1 ? top - Math.Min(1, (top - low) * .15) : low > -3 ? low + Math.Min(3, (top - low) * .3) : -0.833;
                double k = Math.Min(1, (zero - low) / 17);           // bright summer nights: a shorter twilight
                Func<double, bool, double> cross = (h0, up) =>
                {
                    double h = zero + h0 * k;
                    int a = up ? mid : noon, b = up ? noon : mid, steps = (b - a + n) % n;
                    for (int i = 0; i < steps; i++)
                    {
                        double y0 = alt[(a + i) % n], y1 = alt[(a + i + 1) % n];
                        if (up ? y0 < h && h <= y1 : y0 >= h && h > y1) return Wrap((a + i + (h - y0) / (y1 - y0)) * step * 60, 86400);
                    }
                    return b * step * 60.0;
                };
                dawn = h => cross(h, true); dusk = h => cross(h, false);
            }
            double rise = dawn(0), day = Wrap(dusk(0) - rise, 86400), evening = dusk(-14), night = Wrap(dawn(-14) - evening, 86400);
            string track = top < 18 ? "d0" : "d1";                   // below 18° at noon: the low, golden winter day
            var list = new List<KeyValuePair<double, int>>();
            for (int i = 0; i < Light.Count; i++)
            {
                string p = Light[i];
                double t;
                if (p[0] == 'n') t = evening + N(p.Substring(1)) * night;
                else if (p[0] == 'a') t = dawn(N(p.Substring(1)));
                else if (p[0] == 'p') t = dusk(N(p.Substring(1)));
                else if (p.StartsWith(track)) t = rise + (N(p.Substring(3)) + 1) / 2 * day;
                else continue;
                list.Add(new KeyValuePair<double, int>(Wrap(t, 86400), i));
            }
            moments = list.OrderBy(x => x.Key).ThenBy(x => x.Value).ToList(); momentsKey = mk;
            return moments;
        }

        /// <summary>So many pictures are too much to line up: these few tell the whole day.</summary>
        public List<KeyValuePair<double, int>> KeyPictures(DateTime day0, double lat, double lon)
        {
            var ms = Moments(day0, lat, lon);
            if (Starter) return ms;
            var days = ms.Where(x => Light[x.Value][0] == 'd').ToList();
            var list = new List<KeyValuePair<double, int>>();
            foreach (string w in new[] { "n1", "a-5", "a0", "p0", "p-4.5", "n0" }) list.AddRange(ms.Where(x => Light[x.Value] == w));
            foreach (double u in new[] { -0.6, 0, 0.5 })
                if (days.Count > 0) list.Add(days.OrderBy(x => Math.Abs(N(Light[x.Value].Substring(3)) - u)).First());
            return list.Distinct().OrderBy(x => x.Key).ToList();
        }

        /// <summary>Which picture belongs to this moment.</summary>
        public int Pick(DateTime local, double lat, double lon, int rise, int set)
        {
            if (IsLight)                                             // the one whose moment is nearest
            {
                var ms = Moments(local.Date, lat, lon);
                double now = local.TimeOfDay.TotalSeconds;
                int k = ms.Count(x => x.Key <= now);
                var before = ms[(k - 1 + ms.Count) % ms.Count]; var after = ms[k % ms.Count];
                return Wrap(now - before.Key, 86400) <= Wrap(after.Key - now, 86400) ? before.Value : after.Value;
            }
            if (Kind == "solar")
            {
                double alt, az;
                Sun.Position(local.ToUniversalTime(), lat, lon, out alt, out az);
                var all = Category == "Dayscape Originals" ? FitDay(local.Date, lat, lon) : Solar;
                var half = all.Where(x => (x[1] < 180) == (az < 180)).ToList();   // morning pictures before noon
                if (half.Count == 0) half = all;
                return (int)half.OrderBy(x => Math.Abs(x[0] - alt)).First()[2];
            }
            int sec = (int)local.TimeOfDay.TotalSeconds;
            if (Kind == "time")
            {
                double f = sec / 86400.0;
                var before = Timed.Where(x => x[0] <= f).ToList();
                return (int)(before.Count > 0 ? before.OrderBy(x => x[0]).Last() : Timed.OrderBy(x => x[0]).Last())[1];
            }
            // phases (WinDynamicDesktop): an hour either side of sunrise/sunset, day and night in between
            Func<string, int[]> L = k => Phases.ContainsKey(k) ? Phases[k] : new int[0];
            if (rise < 0 || set < 0)
            {
                var lst = Sun.Altitude(local, lat, lon) > 0 ? (L("day").Length > 0 ? L("day") : L("night"))
                                                              : (L("night").Length > 0 ? L("night") : L("day"));
                return lst.Length > 0 ? lst[0] : 0;
            }
            const int H = 3600;
            var spans = new[] { Tuple.Create("sunrise", rise - H, rise + H), Tuple.Create("day", rise + H, set - H),
                                Tuple.Create("sunset", set - H, set + H), Tuple.Create("night", set + H, rise - H + 86400) };
            foreach (var sp in spans)
            {
                int s = sp.Item1 != "night" || sec >= sp.Item2 ? sec : sec + 86400;
                var lst = L(sp.Item1);
                if (sp.Item2 <= s && s < sp.Item3 && lst.Length > 0)
                    return lst[Math.Min(lst.Length - 1, (int)((s - sp.Item2) / (double)Math.Max(1, sp.Item3 - sp.Item2) * lst.Length))];
            }
            var any = L("night").Length > 0 ? L("night") : L("day").Length > 0 ? L("day") : L("sunrise");
            return any.Length > 0 ? any[0] : 0;
        }

        /// <summary>Brightest and darkest picture.</summary>
        public void DayNight(out int day, out int night)
        {
            if (IsLight)
            {
                var all = Enumerable.Range(0, Light.Count).ToList();
                day = all.Where(i => Light[i].StartsWith(Starter ? "d" : "d1:")).OrderBy(i => Math.Abs(N(Light[i].Substring(3)))).First();
                night = all.Where(i => Light[i][0] == 'n').OrderBy(i => Math.Abs(N(Light[i].Substring(1)) - .5)).First();
            }
            else if (Kind == "solar")
            {
                day = (int)Solar.OrderBy(x => x[0]).Last()[2];
                night = (int)Solar.OrderBy(x => x[0]).First()[2];
            }
            else if (Kind == "time")
            {
                day = (int)Timed.OrderBy(x => Math.Abs(x[0] - 0.5)).First()[1];
                night = (int)Timed.OrderBy(x => Math.Min(x[0], 1 - x[0])).First()[1];
            }
            else
            {
                int[] d = Phases.ContainsKey("day") && Phases["day"].Length > 0 ? Phases["day"] : new[] { 0 };
                int[] n = Phases.ContainsKey("night") && Phases["night"].Length > 0 ? Phases["night"] : new[] { Count - 1 };
                day = d[d.Length / 2]; night = n[n.Length / 2];
            }
        }
    }

    // ---------------------------------------------------------------- today's plan: which picture when, and the fades
    class Seg { public int Start; public int Pic; }

    class Plan
    {
        public List<Seg> Segs = new List<Seg>();
        public int Rise = -1, Set = -1;
        public DateTime Day0;
        public bool Late = DateTime.Now.Hour >= 12;      // the same night's moon on both sides of midnight: before noon the end is yesterday's, after noon the start is tomorrow's
        /// <summary>For this day, and with the right moon?</summary>
        public bool Fits(DateTime day0) { return Day0 == day0 && Late == (DateTime.Now.Hour >= 12); }
        Theme theme;

        public static Plan Make(Theme t, double lat, double lon, DateTime day0)
        {
            var p = new Plan { Day0 = day0, theme = t };
            Sun.Times(day0, lat, lon, out p.Rise, out p.Set);
            var raw = new List<Seg>();
            for (int m = 0; m < 24 * 60; m += 2)
            {
                int pic = t.Pick(day0.AddMinutes(m), lat, lon, p.Rise, p.Set);
                if (t.Moon != null && t.IsLight) pic += 1000 * Moon.Code(day0.AddMinutes(p.Late && m < 600 ? m + 1440 : !p.Late && m >= 1320 ? m - 1440 : m), lat, lon);
                if (raw.Count == 0 || raw[raw.Count - 1].Pic != pic) raw.Add(new Seg { Start = m * 60, Pic = pic });
            }
            // a picture shown for under 6 minutes is sampling noise around a switch – fold it into its neighbour
            var kept = new List<Seg>();
            for (int i = 0; i < raw.Count; i++)
            {
                int end = i + 1 < raw.Count ? raw[i + 1].Start : 86400;
                if (i == 0 || end - raw[i].Start >= 360) kept.Add(raw[i]);
            }
            foreach (var s in kept)
                if (p.Segs.Count == 0 || p.Segs[p.Segs.Count - 1].Pic != s.Pic) p.Segs.Add(s);
            return p;
        }

        /// <summary>What shows at second 'sec': picture a, fading into b (or -1) by f. Also when this fade
        /// started and how long it is (for the next step). Fades are centred on each switch.</summary>
        public void At(double sec, int cap, out int a, out int b, out double f, out double fadeStart, out double fadeLen)
        {
            a = Segs.Count > 0 ? Segs[0].Pic : 0; b = -1; f = 0; fadeStart = fadeLen = 0;
            int n = Segs.Count;
            if (n == 0) return;
            int cur = 0;
            for (int i = 0; i < n; i++) if (Segs[i].Start <= sec) cur = i;
            a = Segs[cur].Pic;
            if (n < 2) return;
            for (int i = 0; i < n; i++)
            {
                int prev = (i - 1 + n) % n;
                if (Segs[prev].Pic == Segs[i].Pic) continue;
                double T = Fade(prev, i, cap);
                foreach (double bb in new double[] { Segs[i].Start, Segs[i].Start + 86400, Segs[i].Start - 86400 })
                {
                    if (bb - T / 2 <= sec && sec < bb + T / 2)
                    {
                        a = Segs[prev].Pic; b = Segs[i].Pic;
                        f = (sec - (bb - T / 2)) / T; fadeStart = bb - T / 2; fadeLen = T;
                        return;
                    }
                }
            }
        }

        /// <summary>Seconds (after midnight) when the next fade begins after 'sec'; 86400+ = tomorrow.</summary>
        public double NextFade(double sec, int cap)
        {
            int n = Segs.Count;
            double best = 86400 + 60;
            if (n < 2) return best;
            for (int i = 0; i < n; i++)
            {
                int prev = (i - 1 + n) % n;
                if (Segs[prev].Pic == Segs[i].Pic) continue;
                double T = Fade(prev, i, cap);
                foreach (double bb in new double[] { Segs[i].Start, Segs[i].Start + 86400 })
                    if (bb - T / 2 > sec + 0.5 && bb - T / 2 < best) best = bb - T / 2;
            }
            return best;
        }

        /// <summary>How long one picture takes to fade into the next – just a moment when the light changes side.</summary>
        double Fade(int prev, int i, int cap)
        {
            if (Moon.Moved(Segs[prev].Pic / 1000, Segs[i].Pic / 1000) || theme.SunMoved(Segs[prev].Pic, Segs[i].Pic)) cap = Math.Min(cap, 3);
            bool few = theme.Starter;                                 // its pictures are hours apart: no slow fades between them
            if (theme.IsLight && !few && cap >= 3600) return Math.Min(Len(prev), Len(i));       // the light wanders all day: always on its way to the next
            if ((!theme.IsLight || few) && cap > 3 && !theme.SameLight(Segs[prev].Pic, Segs[i].Pic)) cap = 3;
            return Math.Min(cap, Math.Min(Len(prev) / 2.0, Len(i) / 2.0));
        }

        int Len(int i)
        {
            int n = Segs.Count, len = (i + 1 < n ? Segs[i + 1].Start : 86400 + Segs[0].Start) - Segs[i].Start;
            if (n > 2 && Segs[0].Pic == Segs[n - 1].Pic)                 // the same picture across midnight is one long one
            {
                if (i == 0) len += 86400 - Segs[n - 1].Start;
                if (i == n - 1) len += Segs[1].Start;
            }
            return len;
        }
    }

    // ---------------------------------------------------------------- Windows' own wallpaper switch
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
        uint GetMonitorDevicePathCount();
        RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    class DesktopWallpaperClass { }

    static class Wall
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(int action, int param, string vparam, int winIni);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(int action, int param, StringBuilder vparam, int winIni);

        static IDesktopWallpaper Com()
        {
            try { return (IDesktopWallpaper)new DesktopWallpaperClass(); } catch { return null; }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int ms, out IntPtr res);

        /// <summary>Asks the desktop to fade softly from one wallpaper to the next, as it does in Windows' own slideshow. Without it the picture just jumps.</summary>
        static void Softly()
        {
            try { IntPtr r, p = FindWindow("Progman", null); if (p != IntPtr.Zero) SendMessageTimeout(p, 0x052C, IntPtr.Zero, IntPtr.Zero, 2, 500, out r); } catch { }
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

        /// <summary>Is a game or a film filling a screen right now? Then the pictures can wait.</summary>
        public static bool FullScreen()
        {
            try
            {
                int state; if (SHQueryUserNotificationState(out state) == 0 && state == 3) return true;      // a game that owns the screen
                IntPtr h = GetForegroundWindow(); RECT r;
                if (h == IntPtr.Zero || !GetWindowRect(h, out r) || (GetWindowLong(h, -16) & 0xC00000) == 0xC00000) return false;       // with a title bar: only maximized
                var name = new StringBuilder(64); GetClassName(h, name, 64);
                if (name.ToString() == "Progman" || name.ToString() == "WorkerW") return false;               // the desktop itself
                var b = Screen.FromHandle(h).Bounds;
                return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
            }
            catch { return false; }
        }

        /// <summary>The picture on these screens (null = every one), except those left alone.</summary>
        /// <summary>False when Windows didn't take it, for example because the desktop isn't up yet.</summary>
        public static bool Set(string path, ICollection<string> alone, ICollection<string> on = null)
        {
            var w = Com();
            if (w != null)
            {
                try
                {
                    Softly();
                    if (w.GetPosition() != 4) w.SetPosition(4);          // fill: covers every screen, nothing stretched
                    if (alone.Count == 0 && on == null) w.SetWallpaper(null, path);
                    else foreach (var s in Screens()) if (!alone.Contains(s.Key) && (on == null || on.Contains(s.Key))) w.SetWallpaper(s.Key, path);
                    Marshal.ReleaseComObject(w);
                    return true;
                }
                catch { }
            }
            if (alone.Count > 0 || on != null) return false;      // the old way below can't tell screens apart
            return SystemParametersInfo(0x14, 0, path, 3);        // SPI_SETDESKWALLPAPER, save + tell everyone
        }

        /// <summary>The screens plugged in right now, from left to right: Windows' own name for each and where it is.</summary>
        public static List<KeyValuePair<string, Rectangle>> Screens()
        {
            var list = new List<KeyValuePair<string, Rectangle>>();
            var w = Com();
            if (w == null) return list;
            try
            {
                uint n = w.GetMonitorDevicePathCount();
                for (uint i = 0; i < n; i++)
                    try
                    {
                        string id = w.GetMonitorDevicePathAt(i);
                        var r = w.GetMonitorRECT(id);                     // fails for one that isn't plugged in any more
                        if (!string.IsNullOrEmpty(id) && r.Right > r.Left) list.Add(new KeyValuePair<string, Rectangle>(id, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)));
                    }
                    catch { }
            }
            catch { }
            Marshal.ReleaseComObject(w);
            return list.OrderBy(x => x.Value.X).ThenBy(x => x.Value.Y).ToList();
        }

        /// <summary>The picture on one screen now.</summary>
        public static string Shown(string id) { var x = Current().FirstOrDefault(y => y[0] == id); return x == null ? "" : x[1]; }

        public static readonly string Win0 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows\img0.jpg");

        /// <summary>Is this Windows' own copy of the wallpaper? It is overwritten as soon as another one is set.</summary>
        static bool Copy(string p) { return Path.GetFileName(p).StartsWith("Transcoded", StringComparison.OrdinalIgnoreCase); }

        /// <summary>A picture that can be given back later. Set by another program, Windows only names its own copy: then the real file,
        /// or the copy put aside. Never one of Dayscape's own (they are gone after an uninstall): Windows' own instead.</summary>
        public static string Keep(string p)
        {
            try
            {
                if (p != "" && Copy(p))
                {
                    string real = "", had = p;
                    if (Path.GetFileName(p).Equals("TranscodedWallpaper", StringComparison.OrdinalIgnoreCase))
                        using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop")) if (k != null) real = k.GetValue("WallPaper") as string ?? "";
                    if (real != "" && !Copy(real) && (File.Exists(real) || real.StartsWith(Store.Data, StringComparison.OrdinalIgnoreCase))) p = real;
                    else { p = Path.Combine(Path.GetDirectoryName(had), "Wallpaper before Dayscape" + Path.GetFileName(had).Substring(10).Replace("Wallpaper", "") + ".jpg"); File.Copy(had, p, true); }
                }
            }
            catch { }
            return p.StartsWith(Store.Data, StringComparison.OrdinalIgnoreCase) && File.Exists(Win0) ? Win0 : p;
        }

        /// <summary>The wallpaper you had, per screen, so Quit can give it back.</summary>
        public static List<string[]> Current()
        {
            var list = new List<string[]>();
            var w = Com();
            if (w != null)
            {
                try
                {
                    uint n = w.GetMonitorDevicePathCount();
                    for (uint i = 0; i < n; i++)
                    {
                        string id = w.GetMonitorDevicePathAt(i);
                        list.Add(new[] { id, w.GetWallpaper(id) ?? "" });
                    }
                    list.Add(new[] { "position", w.GetPosition().ToString() });
                    Marshal.ReleaseComObject(w);
                    return list;
                }
                catch { list.Clear(); }
            }
            var sb = new StringBuilder(520);
            SystemParametersInfo(0x73, sb.Capacity, sb, 0);          // SPI_GETDESKWALLPAPER
            list.Add(new[] { "", sb.ToString() });
            return list;
        }

        public static void Restore(List<string[]> old)
        {
            if (old == null || old.Count == 0) return;
            var w = Com();
            try
            {
                foreach (var o in old)
                {
                    if (o[0] != "position" && o[1] != "" && (Copy(o[1]) || !File.Exists(o[1])) && File.Exists(Win0)) o[1] = Win0;      // gone since then
                    if (o[0] == "position") { if (w != null) w.SetPosition(int.Parse(o[1])); continue; }
                    if (w != null && o[0] != "") w.SetWallpaper(o[0], o[1]);
                    else SystemParametersInfo(0x14, 0, o[1], 3);
                }
            }
            catch { }
            if (w != null) Marshal.ReleaseComObject(w);
        }
    }

    // ---------------------------------------------------------------- settings + files
    static class Store
    {
        public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dayscape");
        public static readonly string Themes = Path.Combine(Data, "themes");
        public static readonly string Cache = Path.Combine(Data, "cache");
        public static readonly string ConfFile = Path.Combine(Data, "config.json");
        public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Dayscape");
        public static readonly string Exe = Path.Combine(Home, "Dayscape.exe");
        public static readonly string StartMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Dayscape.lnk");
        public static readonly string Desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Dayscape.lnk");
        public const string UnKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Dayscape";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static bool fine = true;                   // can the file that is there be read? Only then is it worth keeping as the copy
        public static Dictionary<string, object> Load()
        {
            foreach (var f in new[] { ConfFile, ConfFile + ".bak" })       // broken, for example by a power cut: the choices before the last one
                try
                {
                    if (!File.Exists(ConfFile)) break;                      // nothing chosen yet
                    var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f, Encoding.UTF8));
                    if (d != null) { fine = f == ConfFile; return d; }
                }
                catch { }
            fine = false;
            return new Dictionary<string, object>();
        }

        public static void Save(Dictionary<string, object> c)
        {
            Directory.CreateDirectory(Data);
            string tmp = ConfFile + ".tmp";
            var b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(c));
            using (var o = File.Create(tmp)) { o.Write(b, 0, b.Length); o.Flush(true); }
            if (File.Exists(ConfFile)) File.Replace(tmp, ConfFile, fine ? ConfFile + ".bak" : null); else File.Move(tmp, ConfFile);
            fine = true;
        }

        public static string Str(Dictionary<string, object> c, string k, string def)
        {
            object v;
            return c.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : def;
        }

        public static double Num(Dictionary<string, object> c, string k, double def)
        {
            object v;
            return c.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : def;
        }

        public static List<Theme> AllThemes()
        {
            var list = new List<Theme>();
            if (!Directory.Exists(Themes)) return list;
            foreach (var d in Directory.GetDirectories(Themes))
            {
                if (Path.GetFileName(d).StartsWith(".")) continue;
                var t = Theme.Load(d);
                if (t != null) list.Add(t);
            }
            // Dayscape's own first, then by name
            return list.OrderBy(t => t.Category == "Dayscape Originals" ? 0 : 1).ThenBy(t => t.Name).ToList();
        }

        public static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Dayscape") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("Dayscape", "\"" + Application.ExecutablePath + "\" --tray");
                    else if (k.GetValue("Dayscape") != null) k.DeleteValue("Dayscape");
                }
            }
        }

        public static string Slug(string name)
        {
            string s = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (s == "") s = "theme";
            string d = Path.Combine(Themes, s);
            int n = 2;
            while (Directory.Exists(d)) d = Path.Combine(Themes, s + "-" + n++);
            return d;
        }
    }

    /// <summary>The lock screen's picture, through Windows' own (WinRT) call – no admin needed.</summary>
    static class LockPic
    {
        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", Rot = "RotatingLockScreenEnabled";
        /// <summary>Windows Spotlight: Microsoft's own changing pictures. Windows switches it off when a picture is set.</summary>
        public static bool Spotlight
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(Cdm)) return k != null && Convert.ToInt32(k.GetValue(Rot, 0)) == 1; } catch { return false; } }
            set { try { using (var k = Registry.CurrentUser.CreateSubKey(Cdm)) k.SetValue(Rot, value ? 1 : 0, RegistryValueKind.DWord); } catch { } }
        }
        static Type Rt(string name, string ns) { return Type.GetType(name + ", " + ns + ", ContentType=WindowsRuntime", true); }
        static object Wait(object op, Type result)
        {
            var ext = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.WindowsRuntimeSystemExtensions");
            var m = ext.GetMethods().First(x => x.Name == "AsTask" && x.GetParameters().Length == 1 && x.IsGenericMethod == (result != null)
                                               && x.GetParameters()[0].ParameterType.Name == (result != null ? "IAsyncOperation`1" : "IAsyncAction"));
            var task = (System.Threading.Tasks.Task)(result != null ? m.MakeGenericMethod(result) : m).Invoke(null, new[] { op });
            if (!task.Wait(15000)) throw new TimeoutException();
            return result != null ? task.GetType().GetProperty("Result").GetValue(task, null) : null;
        }
        public static void Set(string path)
        {
            var file = Rt("Windows.Storage.StorageFile", "Windows.Storage");
            object f = Wait(file.GetMethod("GetFileFromPathAsync").Invoke(null, new object[] { path }), file);
            Wait(Rt("Windows.System.UserProfile.LockScreen", "Windows.System.UserProfile").GetMethod("SetImageFileAsync").Invoke(null, new[] { f }), null);
        }
        /// <summary>Windows said no, twice – a workplace or a school can decide over the lock screen.</summary>
        public static bool Refused;
        public static void Try(string path)
        {
            try { Set(path); }
            catch { Thread.Sleep(1500); Set(path); }
            Refused = false;
        }
        public static string Get()
        {
            var u = Rt("Windows.System.UserProfile.LockScreen", "Windows.System.UserProfile").GetProperty("OriginalImageFile").GetValue(null, null) as Uri;
            return u != null && u.IsFile ? u.LocalPath : "";
        }
    }

    // ---------------------------------------------------------------- the sun that crosses the sky
    static class SunArt
    {
        static readonly double[] Tops = { 8, 33, 62 };
        // height, disc, glow, strength of the glow, how solid the disc is
        static readonly double[][] Table =
        {
            new[] { -3.5, 255, 120, 80, 255, 100, 80, 0, 0 }, new[] { -1.5, 255, 140, 90, 255, 125, 90, .45, .7 }, new[] { 0.0, 255, 206, 132, 255, 170, 104, .7, 1 },
            new[] { 4.0, 255, 236, 180, 255, 200, 125, .7, 1 }, new[] { 12.0, 255, 248, 215, 255, 228, 165, .45, 1 }, new[] { 33.0, 255, 253, 240, 255, 244, 215, .28, 1 }
        };

        /// <summary>How far through the day (-1 sunrise, 1 sunset) and how high the sun is when a picture is from; false at night.</summary>
        public static bool At(string entry, out double h, out double alt)
        {
            h = 0; alt = -90;
            if (entry.Length < 2 || entry[0] == 'n') return false;
            if (entry[0] == 'a' || entry[0] == 'p')
            {
                double v = double.Parse(entry.Substring(1), CultureInfo.InvariantCulture);
                h = entry[0] == 'a' ? -1 + v * .012 : 1 - v * .012; alt = v;
            }
            else
            {
                var p = entry.Substring(1).Split(':');
                h = double.Parse(p[1], CultureInfo.InvariantCulture); alt = Tops[int.Parse(p[0])] * Math.Cos(h * Math.PI / 2);
            }
            return alt > Table[0][0] && h > -1.1 && h < 1.1;
        }

        static double Smooth(double a, double b, double x) { double t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        public static void Spot(string entry, double[] place, out double x, out double y)
        {
            double h, alt; At(entry, out h, out alt);
            double low = place[2] - place[4] * Math.Min(1, Math.Max(0, -h));
            x = place[0] - place[1] * h; y = alt > 0 ? low - (low - place[3]) * Math.Pow(alt / 33, .75) : low - alt * .012;
        }

        /// <summary>How bright the soft, uneven rays are in each direction, in quarters of a degree.</summary>
        static double[] Rays()
        {
            if (rays != null) return rays;
            var way = new double[1440];
            for (int k = 0; k < 14; k++)
            {
                double c = -Math.PI + 2 * Math.PI * (k + .35 * Math.Sin(k * 2.4)) / 14, half = .07 + .035 * Math.Sin(k * 1.7 + 1);
                for (int i = 0; i < 1440; i++)
                {
                    double off = Math.Abs(((i * Math.PI / 720 - c) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI) - Math.PI);
                    if (off < half) way[i] = Math.Max(way[i], Math.Pow(1 - off / half, .8) * (.65 + .35 * Math.Sin(k * 3.1)));
                }
            }
            return rays = way;
        }
        static double[] rays;
        static readonly Dictionary<string, double> hid = new Dictionary<string, double>();

        /// <summary>0 until about half the sun is covered, 1 when only an edge is left, 0 again when it is deep behind something.</summary>
        static double Hiding(string mask, double x, double y, double radius)
        {
            string key = mask + "|" + File.GetLastWriteTimeUtc(mask).Ticks + "|" + x + "|" + y;
            lock (hid) { double known; if (hid.TryGetValue(key, out known)) return known; }
            double near = 0, wide = 0; int n = 0, w = 0;
            using (var part = new Bitmap(50, 50, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(part))
                using (var m = Image.FromFile(mask))
                {
                    g.Clear(Color.White);                       // above the picture it is all sky
                    double k = 25 / (2.5 * radius * m.Width);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(m, new RectangleF((float)(25 - x * m.Width * k), (float)(25 - y * m.Height * k), (float)(m.Width * k), (float)(m.Height * k)));
                }
                for (int j = 0; j < 50; j++) for (int i = 0; i < 50; i++)
                {
                    double d = Math.Sqrt((i - 24.5) * (i - 24.5) + (j - 24.5) * (j - 24.5)) / 10; if (d >= 2.5) continue;
                    double open = part.GetPixel(i, j).B / 255.0; wide += open; w++; if (d < 1) { near += open; n++; }
                }
            }
            double all = Smooth(.45, .75, 1 - near / n) * Math.Min(1, wide / w / .35);
            lock (hid) { if (hid.Count > 2000) hid.Clear(); hid[key] = all; }
            return all;
        }

        /// <summary>'box' is where the whole picture is, as for the moon.</summary>
        public static void Draw(Bitmap bm, string entry, double[] place, string mask, RectangleF box)
        {
            double h, alt; if (!At(entry, out h, out alt) || !File.Exists(mask)) return;
            double x, y; Spot(entry, place, out x, out y);
            int k = 1; while (k < Table.Length - 1 && alt > Table[k][0]) k++;
            double f = Math.Max(0, Math.Min(1, (alt - Table[k - 1][0]) / (Table[k][0] - Table[k - 1][0])));
            var v = Table[k - 1].Select((a, i) => a + (Table[k][i] - a) * f).ToArray();
            double r = place[5] * box.Width, cx = box.X + x * box.Width, cy = box.Y + y * box.Height;
            double hiding = Hiding(mask, x, y, place[5]) * v[8], far = hiding > .02 ? 10 : 6;     // rays while it slips behind a mountain or a roof
            var way = far == 10 ? Rays() : null;
            var area = Rectangle.Intersect(new Rectangle(0, 0, bm.Width, bm.Height), new Rectangle((int)(cx - far * r), (int)(cy - far * r), (int)(2 * far * r) + 2, (int)(2 * far * r) + 2));
            if (area.Width < 1 || area.Height < 1) return;
            using (var sky = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(sky))
                using (var m = Image.FromFile(mask))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(m, new RectangleF(box.X - area.X, box.Y - area.Y, box.Width, box.Height));
                }
                var all = new Rectangle(0, 0, area.Width, area.Height);
                var from = sky.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var to = bm.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                var s = new byte[area.Width * 4]; var p = new byte[area.Width * 4];
                for (int j = 0; j < area.Height; j++)
                {
                    Marshal.Copy(IntPtr.Add(from.Scan0, j * from.Stride), s, 0, s.Length);
                    Marshal.Copy(IntPtr.Add(to.Scan0, j * to.Stride), p, 0, p.Length);
                    for (int i = 0; i < area.Width; i++)
                    {
                        double dist = Math.Sqrt(Math.Pow(area.X + i + .5 - cx, 2) + Math.Pow(area.Y + j + .5 - cy, 2)), open = s[i * 4] / 255.0;
                        double halo = v[7] * .8 * Math.Pow(1 - Smooth(.6, 5.8, dist / r), 2) * (.22 + .78 * open);
                        double solid = (1 - Smooth(r - .9, r + .9, dist)) * v[8] * open, ray = 0, d = dist / r;
                        if (way != null && d > 1 && d < 9)
                            ray = .15 * hiding * open * way[(int)((Math.Atan2(area.Y + j + .5 - cy, area.X + i + .5 - cx) + Math.PI) * 720 / Math.PI) % 1440] * Math.Min(1, (d - 1) / .8) * Math.Pow(1 - d / 9, 2.4);
                        for (int c = 0; c < 3; c++)                          // blue first in memory
                        {
                            double pix = p[i * 4 + c]; pix = 255 - (255 - pix) * (1 - halo * v[6 - c] / 255) * (1 - ray * v[3 - c] / 255);
                            pix = pix * (1 - solid) + Math.Max(v[3 - c], pix) * solid;
                            p[i * 4 + c] = (byte)Math.Max(0, Math.Min(255, pix + .5));
                        }
                    }
                    Marshal.Copy(p, 0, IntPtr.Add(to.Scan0, j * to.Stride), p.Length);
                }
                sky.UnlockBits(from); bm.UnlockBits(to);
            }
        }
    }

    // ---------------------------------------------------------------- tonight's moon, where you live
    /// <summary>A landscape with "moon": [x, y, radius] in its theme.json gets the real moon there while it is up: bright at night,
    /// pale in the daytime. "water": [[x, y, half width], …] are the glints it makes, and a night without a moon is a little darker. In the picture's number:
    /// number + 1000 * (strength 0–4 + 5 * (lit part 0–40, or 41 = a blood moon, + 42 * (tilt / 15° + 24 * (how much darker 0–4, or 5 = in the daytime,
    /// + 6 * (size 0–4, from how far away it is, + 5 * (how far along its way 0–13)))))). Just fits in an int.</summary>
    static class Moon
    {
        /// <summary>The part of the picture at x0, y0 with only its slow changes left: the mean of 4 × 4 fields, softly joined.</summary>
        static void Calm(Bitmap bm, Bitmap to, int x0, int y0)
        {
            int s = to.Width; var m = new double[4, 4, 3];
            using (var part = new Bitmap(s, s, PixelFormat.Format24bppRgb))
            {
                using (var f = Graphics.FromImage(part)) f.DrawImage(bm, new Rectangle(0, 0, s, s), new Rectangle(x0, y0, s, s), GraphicsUnit.Pixel);
                var d = part.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                var row = new byte[d.Stride]; var n = new int[4, 4];
                for (int y = 0; y < s; y++)
                {
                    Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                    for (int x = 0; x < s; x++) { int i = x * 4 / s, j = y * 4 / s; n[i, j]++; for (int c = 0; c < 3; c++) m[i, j, c] += row[x * 3 + c]; }
                }
                part.UnlockBits(d);
                for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) for (int c = 0; c < 3; c++) m[i, j, c] /= Math.Max(1, n[i, j]);
            }
            var o = to.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var line = new byte[o.Stride];
            for (int y = 0; y < s; y++)
            {
                double v = Math.Max(0, Math.Min(3, (y + .5) * 4 / s - .5)); int j = Math.Min(2, (int)v); v -= j;
                for (int x = 0; x < s; x++)
                {
                    double u = Math.Max(0, Math.Min(3, (x + .5) * 4 / s - .5)); int i = Math.Min(2, (int)u); u -= i;
                    for (int c = 0; c < 3; c++) line[x * 4 + c] = (byte)Math.Round((m[i, j, c] * (1 - u) + m[i + 1, j, c] * u) * (1 - v) + (m[i, j + 1, c] * (1 - u) + m[i + 1, j + 1, c] * u) * v);
                    line[x * 4 + 3] = 255;
                }
                Marshal.Copy(line, 0, new IntPtr(o.Scan0.ToInt64() + (long)y * o.Stride), line.Length);
            }
            to.UnlockBits(o);
        }

        /// <summary>Has it taken a step along its way between two pictures at night? A slow fade would show two moons.</summary>
        public static bool Moved(int a, int b)
        {
            Func<int, int> way = c => c / 5 / 42 / 24 / 6 / 5; Func<int, bool> day = c => c / 5 / 42 / 24 % 6 == 5;
            return a % 5 > 0 && b % 5 > 0 && way(a) != way(b) && !day(a) && !day(b);
        }

        /// <summary>Its height, how much of it is lit (0–1) and which way the lit side points (degrees from straight up, to the left).
        /// Good to about half a degree – plenty for a wallpaper.</summary>
        public static void Position(DateTime utc, double lat, double lon, out double alt, out double lit, out double tilt)
        {
            double r = Math.PI / 180, d = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;
            double m = (134.963 + 13.064993 * d) % 360 * r, f = (93.272 + 13.229350 * d) % 360 * r, e = (297.850 + 12.190749 * d) % 360 * r, s = (357.529 + 0.98560028 * d) % 360 * r;
            double lo = ((218.316 + 13.176396 * d) % 360 + 6.289 * Math.Sin(m) + 1.274 * Math.Sin(2 * e - m) + 0.658 * Math.Sin(2 * e)
                         + 0.214 * Math.Sin(2 * m) - 0.186 * Math.Sin(s) - 0.114 * Math.Sin(2 * f)) * r;
            double la = (5.128 * Math.Sin(f) + 0.281 * Math.Sin(m + f) + 0.278 * Math.Sin(m - f) + 0.173 * Math.Sin(2 * e - f)) * r;
            double so = ((280.460 + 0.9856474 * d) % 360 + 1.915 * Math.Sin(s) + 0.020 * Math.Sin(2 * s)) * r, o = 23.439 * r;
            double ra = Math.Atan2(Math.Sin(lo) * Math.Cos(o) - Math.Tan(la) * Math.Sin(o), Math.Cos(lo)), de = Math.Asin(Math.Sin(la) * Math.Cos(o) + Math.Cos(la) * Math.Sin(o) * Math.Sin(lo));
            double ra0 = Math.Atan2(Math.Sin(so) * Math.Cos(o), Math.Cos(so)), de0 = Math.Asin(Math.Sin(o) * Math.Sin(so));
            double h = (280.46062 + 360.98564737 * d + lon) % 360 * r - ra, p = lat * r;
            double a = Math.Asin(Math.Sin(p) * Math.Sin(de) + Math.Cos(p) * Math.Cos(de) * Math.Cos(h));
            lit = (1 - Math.Cos(la) * Math.Cos(lo - so)) / 2;
            double bright = Math.Atan2(Math.Cos(de0) * Math.Sin(ra0 - ra), Math.Sin(de0) * Math.Cos(de) - Math.Cos(de0) * Math.Sin(de) * Math.Cos(ra0 - ra));
            double lean = Math.Abs(lat) < 89.9 ? Math.Atan2(Math.Sin(h), Math.Tan(p) * Math.Cos(de) - Math.Sin(de) * Math.Cos(h)) : 0;
            alt = a / r - 0.95 * Math.Cos(a);
            tilt = (((bright - lean) / r) % 360 + 360) % 360;
        }

        /// <summary>How far away it is, in km: 357 000 – 407 000 from the middle of the Earth.</summary>
        static double Far(DateTime utc)
        {
            double r = Math.PI / 180, d = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays, m = (134.963 + 13.064993 * d) % 360 * r, e = (297.850 + 12.190749 * d) % 360 * r;
            return 385001 - 20905 * Math.Cos(m) - 3699 * Math.Cos(2 * e - m) - 2956 * Math.Cos(2 * e);
        }
        /// <summary>Every total eclipse of the moon until 2050, in minutes since 1970 (from NASA's list): a blood moon where the moon is up then.</summary>
        static readonly long[] Blood = { 29542294, 31031573, 31285643, 31541683, 32775314, 33028983, 33285313, 33539696, 34773013, 35028172, 35283721,
                                         37027426, 37281304, 38515112, 38770671, 39025178, 39281000, 40514486, 40768475, 41024573, 42258152, 42511881 };

        static double Ease(double a, double b, double x) { x = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return x * x * (3 - 2 * x); }

        static readonly Dictionary<string, double> ups = new Dictionary<string, double>();
        static double Up(long k, double lat, double lon)
        {
            string key = k + "|" + lat + "|" + lon; double alt, lit, tilt;
            if (ups.TryGetValue(key, out alt)) return alt;
            if (ups.Count > 4000) ups.Clear();
            Position(Epoch.AddSeconds(k * 1200), lat, lon, out alt, out lit, out tilt);
            return ups[key] = alt;
        }
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static int Near(double x) { return (int)Math.Floor(x + .5); }

        /// <summary>What the moon does to the picture just then, 0 = nothing. Its shape is taken when it stands highest: the same from moonrise to moonset, so it never jumps.</summary>
        public static int Code(DateTime when, double lat, double lon)
        {
            double alt, lit, tilt, x; var utc = when.ToUniversalTime(); bool red;
            Position(utc, lat, lon, out alt, out lit, out tilt);
            long k = (long)Math.Floor((utc - Epoch).TotalSeconds / 1200);
            lock (ups)
                for (; ; )
                {
                    double h = Up(k, lat, lon);
                    if (Up(k + 1, lat, lon) > h) k++; else if (Up(k - 1, lat, lon) > h) k--; else break;
                }
            lock (ups) red = Blood.Any(m => Math.Abs(k * 20 - m) < 740 && (Up(m / 20, lat, lon) > 0 || Up((m - 20) / 20, lat, lon) > 0 || Up((m + 20) / 20, lat, lon) > 0));
            long up = k, down = k + 1;                                // when it rises and sets
            lock (ups) { while (up > k - 38 && Up(up - 1, lat, lon) > 0) up--; while (down < k + 38 && Up(down, lat, lon) > 0) down++; }
            int way = Math.Max(0, Math.Min(13, (int)Math.Floor(((utc - Epoch).TotalSeconds - up * 1200) / ((down - up) * 1200) * 14)));
            Position(Epoch.AddSeconds(k * 1200), lat, lon, out x, out lit, out tilt);
            double far = Far(Epoch.AddSeconds(k * 1200)) - 6371 * Math.Sin(x * Math.PI / 180);        // from where you stand; the difference is drawn twice as big as it is
            int l = Near(lit * 40), t = Near(tilt / 15) % 24, extra = Math.Max(0, Math.Min(4, (int)Math.Floor((378000 / far - 1) * 2 / .07 + 2.5))) + 5 * (lat >= 0 ? way : 13 - way), n = red ? 41 : l;       // from left to right, the other way south of the equator
            double high = Sun.Altitude(when, lat, lon);
            if (high > -4)                                            // pale in a light sky; a thin one can't be seen at all
            {
                int d = Near(4 * Ease(2, 14, alt) * Ease(.1, .5, l / 40.0));
                return d > 0 ? d + 5 * (n + 42 * (t + 24 * (5 + 6 * extra))) : 0;
            }
            double night = Ease(2, 9, -high);
            int q = l > 0 ? Near(4 * Ease(-.5, 7, alt) * (.15 + .85 * night)) : 0;
            int dark = Near(4 * night * (1 - q / 4.0 * Math.Pow(l / 40.0, .6)));
            return q + 5 * ((q > 0 ? n + 42 * (t + 24 * 6 * extra) : 0) + 42 * 24 * dark);
        }

        /// <summary>The same landscape on several screens: each moon keeps to its own part of the way across the sky, so it doesn't look like
        /// one picture copied. Takes the picture's number and { number from the left, how many }.</summary>
        public static int Share(int pic, int[] s)
        {
            const int step = 5 * 42 * 24 * 6 * 5;                     // where 'how far along its way' starts in the number
            int c = pic / 1000;
            if (pic < 1000 || s == null || s[1] < 2 || c % 5 == 0) return pic;
            return pic % 1000 + 1000 * (c % step + step * (10 * s[0] / (s[1] - 1) + c / step * 4 / 14));
        }
        /// <summary>{ number from the left, how many } of the screens that show the same landscape with a moon. 'has' = screen, where it is, landscape.</summary>
        public static Dictionary<string, int[]> Shares(IEnumerable<Tuple<string, Rectangle, string>> has)
        {
            var all = new Dictionary<string, int[]>();
            foreach (var g in has.GroupBy(x => x.Item3))
            {
                var row = g.OrderBy(x => x.Item2.X).ThenBy(x => x.Item2.Y).ToList();
                if (row.Count > 1) for (int i = 0; i < row.Count; i++) all[row[i].Item1] = new[] { i, row.Count };
            }
            return all;
        }

        /// <summary>No moonlight: darker, but not the lamps.</summary>
        static void Darken(Bitmap bm, int dark)
        {
            double f = 1 - .075 * dark; var lut = new byte[256];
            for (int v = 0; v < 256; v++) lut[v] = (byte)Math.Round(v * (f + (1 - f) * (v / 255.0) * (v / 255.0)));
            var d = bm.LockBits(new Rectangle(0, 0, bm.Width, bm.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            var row = new byte[bm.Width * 4];
            for (int y = 0; y < bm.Height; y++)
            {
                var at = new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride);
                System.Runtime.InteropServices.Marshal.Copy(at, row, 0, row.Length);
                for (int i = 0; i < row.Length; i += 4) { row[i] = lut[row[i]]; row[i + 1] = lut[row[i + 1]]; row[i + 2] = lut[row[i + 2]]; row[i + 3] = 255; }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, at, row.Length);
            }
            bm.UnlockBits(d);
        }

        static readonly double[][] Glint = { new[] { -1.0, 0 }, new[] { -.3, -1 }, new[] { .4, -1 }, new[] { 1.0, 0 }, new[] { .3, 1 }, new[] { -.4, 1 } };
        static readonly double[][] Seas = { new[] { -.32, -.30, .27 }, new[] { .18, -.52, .13 }, new[] { .36, .08, .21 }, new[] { -.12, .40, .17 }, new[] { -.58, .22, .12 }, new[] { .42, .52, .10 }, new[] { .02, -.08, .09 } };

        /// <summary>Draws it and its light where 'place' (x, y, radius, how far left and right it wanders, then x, y, half width of each glint) is when the whole picture fills 'box'; 'seen' is the part that shows.</summary>
        public static void Draw(Bitmap bm, Graphics g, int number, double[] place, RectangleF box, RectangleF seen)
        {
            int n = number / 1000;
            if (n == 0) return;
            double q = n % 5 / 4.0, lit = Math.Min(40, n / 5 % 42) / 40.0, tilt = n / 5 / 42 % 24 * 15 * Math.PI / 180;
            int dark = n / 5 / 42 / 24 % 6, extra = n / 5 / 42 / 24 / 6; bool day = dark == 5, red = n / 5 % 42 > 40 && !day;
            double way = extra / 5 / 13.0, dx = place[3] + (place[4] - place[3]) * way, dy = .035 * (2 * way - 1) * (2 * way - 1);      // a low arc: highest in the middle of the night
            if (dark > 0 && !day) { g.Flush(FlushIntention.Sync); Darken(bm, dark); }
            if (q == 0) return;
            double r = place[2] * box.Width * .8 * (.86 + .07 * (extra % 5)) * (day ? .5 : 1), cx = box.X + (place[0] + dx) * box.Width, cy = box.Y + (place[1] + dy) * box.Height;
            double low = seen.Top + 1.3 * r - cy;                     // a very wide screen cuts the top away: a little lower then
            if (low > .045 * box.Height || cx < seen.Left + r || cx > seen.Right - r) return;
            cy += Math.Max(0, low);
            var was = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (!day)
                using (var b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * .6 * q * (.35 + .65 * lit)), red ? Color.FromArgb(214, 120, 84) : Color.FromArgb(236, 238, 232))))      // its glints on the water
                    for (int i = 5; i + 2 < place.Length; i += 3)
                    {
                        double x = box.X + (place[i] + dx) * box.Width, y = box.Y + place[i + 1] * box.Height, w = place[i + 2] * box.Width, t = Math.Max(.0008 * box.Width, w * .038);
                        g.FillPolygon(b, Glint.Select(p => new PointF((float)(x + p[0] * w), (float)(y + p[1] * t))).ToArray());
                    }
            double R = 5.8 * r;                                       // its light on the sky
            if (!day) using (var path = new GraphicsPath())
            {
                path.AddEllipse((float)(cx - R), (float)(cy - R), (float)(2 * R), (float)(2 * R));
                using (var b = new PathGradientBrush(path))
                {
                    const int k = 40;
                    var mix = new ColorBlend(k + 1);
                    for (int i = 0; i <= k; i++)                      // 0 is the rim, 1 the middle
                    {
                        mix.Positions[i] = i / (float)k;
                        mix.Colors[i] = Color.FromArgb((int)Math.Round(255 * .31 * (.25 + .75 * lit) * q * q * Math.Pow(1 - Ease(.7, 5.8, (1 - i / (double)k) * 5.8), 2)), red ? Color.FromArgb(205, 88, 52) : Color.FromArgb(150, 178, 235));
                    }
                    b.InterpolationColors = mix;
                    g.FillPath(b, path);
                }
            }
            if (!day)                                                 // no stars through the moon: the sky behind it without details
            {
                int s = (int)Math.Ceiling(2 * r) + 4, x0 = (int)Math.Floor(cx - s / 2.0), y0 = (int)Math.Floor(cy - s / 2.0);
                g.Flush(FlushIntention.Sync);
                using (var sky = new Bitmap(s, s, PixelFormat.Format32bppPArgb))
                {
                    Calm(bm, sky, x0, y0);
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix33 = (float)q });
                        using (var t = new TextureBrush(sky, new Rectangle(0, 0, s, s), ia)) { t.TranslateTransform(x0, y0); g.FillEllipse(t, (float)(cx - r), (float)(cy - r), (float)(2 * r), (float)(2 * r)); }
                    }
                }
            }
            double rx = -Math.Sin(tilt), ry = -Math.Cos(tilt);        // towards the lit side
            var edge = new List<PointF>();
            Action<double, double> at = (u, v) => edge.Add(new PointF((float)(cx + r * (u * rx - v * ry)), (float)(cy + r * (u * ry + v * rx))));
            for (int d = -90; d <= 90; d += 3) at(Math.Cos(d * Math.PI / 180), Math.Sin(d * Math.PI / 180));                           // along the rim …
            for (int d = 87; d >= -87; d -= 3) at((1 - 2 * lit) * Math.Cos(d * Math.PI / 180), Math.Sin(d * Math.PI / 180));         // … and back where day meets night on it
            int S = (int)Math.Ceiling(2 * r) + 4;
            float ox = (float)Math.Floor(cx - S / 2.0), oy = (float)Math.Floor(cy - S / 2.0);
            using (var face = new Bitmap(S, S, PixelFormat.Format32bppPArgb))
            {
                using (var f = Graphics.FromImage(face))
                using (var sea = new SolidBrush(day ? Color.FromArgb(215, 250, 251, 252) : red ? Color.FromArgb(172, 72, 46) : Color.FromArgb(188, 187, 179)))
                {
                    f.SmoothingMode = SmoothingMode.AntiAlias;
                    f.Clear(day ? Color.FromArgb(250, 251, 252) : red ? Color.FromArgb(208, 98, 60) : Color.FromArgb(210, 209, 198));
                    if (day) { f.CompositingMode = CompositingMode.SourceCopy; f.SmoothingMode = SmoothingMode.None; }       // the sky shines through its seas
                    foreach (var c in Seas) f.FillEllipse(sea, (float)(cx - ox + (c[0] - c[2]) * r), (float)(cy - oy + (c[1] - c[2]) * r), (float)(2 * c[2] * r), (float)(2 * c[2] * r));
                }
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = (float)(q * (day ? .07 : 1)) });
                    using (var b = new TextureBrush(face, new Rectangle(0, 0, S, S), ia)) { b.TranslateTransform(ox, oy); g.FillPolygon(b, edge.ToArray()); }
                }
            }
            g.Restore(was);
        }
    }

    // ---------------------------------------------------------------- pictures
    static class Pics
    {
        /// <summary>Opens a picture without keeping the file locked.</summary>
        public static Bitmap Open(string path)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(path)))
            using (var im = Image.FromStream(ms))
                return new Bitmap(im);
        }

        public static Bitmap OpenSmall(string path, int maxW)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(path)))
            using (var im = Image.FromStream(ms, false, false))
            {
                double s = Math.Min(1.0, maxW / (double)im.Width);
                var bm = new Bitmap(Math.Max(1, (int)(im.Width * s)), Math.Max(1, (int)(im.Height * s)));
                using (var g = Graphics.FromImage(bm))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(im, 0, 0, bm.Width, bm.Height);
                }
                return bm;
            }
        }

        /// <summary>a, with b laid over it at strength f (0–1).</summary>
        public static Bitmap Mix(Image a, Image b, double f, int w, int h)
        {
            var bm = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bm))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(a, 0, 0, w, h);
                if (b != null && f > 0)
                {
                    var cm = new ColorMatrix { Matrix33 = (float)f };
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(cm);
                        g.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            return bm;
        }

        public static void SaveJpg(Image im, string path, long quality)
        {
            var enc = ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg");
            using (var p = new EncoderParameters(1))
            {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                im.Save(path, enc, p);
            }
        }

        /// <summary>The theme's card: day on the left, night on the right, split diagonally. Made once.</summary>
        public static string Card(Theme t)
        {
            string out_ = Path.Combine(t.Dir, "card.jpg");
            if (File.Exists(out_)) return out_;
            int d, n;
            t.DayNight(out d, out n);
            using (var a = OpenSmall(t.Small(d), 640))
            using (var b = OpenSmall(t.Small(n), 640))
            using (var bm = new Bitmap(480, 270))
            using (var g = Graphics.FromImage(bm))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawCover(g, a, new Rectangle(0, 0, 480, 270));
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(new[] { new PointF(480 * 0.58f, 0), new PointF(480, 0), new PointF(480, 270), new PointF(480 * 0.42f, 270) });
                    g.SetClip(path);
                    DrawCover(g, b, new Rectangle(0, 0, 480, 270));
                }
                SaveJpg(bm, out_, 90);
            }
            return out_;
        }

        /// <summary>A picture file cut and scaled to exactly this size, in the format the screen draws fastest.</summary>
        public static Bitmap Cover(string path, int w, int h)
        {
            var part = path.Split('*');                             // a landscape with sun or moon in it: picture*number*moon*sun*moment
            using (var ms = new MemoryStream(File.ReadAllBytes(part[0])))
            using (var im = Image.FromStream(ms, false, false))
            {
                var bm = Cover(im, w, h);
                if (part.Length >= 5)
                {
                    double k = Math.Max(bm.Width / (double)im.Width, bm.Height / (double)im.Height);
                    var box = new RectangleF((float)(bm.Width - im.Width * k) / 2, (float)(bm.Height - im.Height * k) / 2, (float)(im.Width * k), (float)(im.Height * k));
                    Func<string, double[]> nums = v => v.Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                    if (part[3] != "") SunArt.Draw(bm, part[4], nums(part[3]), Path.Combine(Path.GetDirectoryName(part[0]), "sunmask.png"), box);
                    if (part[2] != "") using (var g = Graphics.FromImage(bm)) Moon.Draw(bm, g, int.Parse(part[1]), nums(part[2]), box, new RectangleF(0, 0, bm.Width, bm.Height));
                }
                return bm;
            }
        }

        public static Bitmap Cover(Image im, int w, int h)
        {
            var bm = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bm))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);               // no pale edge
                g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                double s = Math.Max(bm.Width / (double)im.Width, bm.Height / (double)im.Height), cw = bm.Width / s, ch = bm.Height / s;
                g.DrawImage(im, new Rectangle(0, 0, bm.Width, bm.Height), (float)((im.Width - cw) / 2), (float)((im.Height - ch) / 2), (float)cw, (float)ch, GraphicsUnit.Pixel, ia);
            }
            return bm;
        }

        /// <summary>Paints a ready-made picture inside a rounded shape, with smooth corners.</summary>
        public static void Paint(Graphics g, Image im, Point at, GraphicsPath path, double alpha = 1)
        {
            using (var ia = new ImageAttributes())
            {
                if (alpha < 1) ia.SetColorMatrix(new ColorMatrix { Matrix33 = (float)alpha });
                using (var b = new TextureBrush(im, new Rectangle(0, 0, im.Width, im.Height), ia)) { b.WrapMode = WrapMode.TileFlipXY; b.TranslateTransform(at.X, at.Y); g.FillPath(b, path); }
            }
        }

        public static void DrawCover(Graphics g, Image im, Rectangle r)
        {
            double s = Math.Max(r.Width / (double)im.Width, r.Height / (double)im.Height);
            double w = r.Width / s, h = r.Height / s;
            g.DrawImage(im, r, new RectangleF((float)((im.Width - w) / 2), (float)((im.Height - h) / 2), (float)w, (float)h), GraphicsUnit.Pixel);
        }
    }

    // ---------------------------------------------------------------- gallery: Dayscape's own landscapes, fetched when picked
    static class Gallery
    {
        public class Item { public string Name; public int MB; public string Day, Night, Res, Own; public volatile At Now; }
        // Dayscape's own landscapes: 95 pictures each in 8K, in a zip that belongs to the release
        const string Rel = "https://github.com/Dazfasta/dayscape/releases/download/", Raw = "https://raw.githubusercontent.com/Dazfasta/dayscape/";
        public static int Edition(string name) { return 5; }                             // a higher number: those with older pictures are offered the new ones
        static string From(string name) { return "v0.1.19/"; }                   // the release they are in
        static Item Mine(string name, int mb, string key)
        {
            return new Item { Name = name, MB = mb, Res = "8K", Own = key, Day = Raw + From(name) + "themes/" + key + "-day.jpg", Night = Raw + From(name) + "themes/" + key + "-night.jpg" };
        }
        public static readonly Item[] All =
        {
            Mine("Petra", 409, "petra"),
            Mine("Angkor Wat", 380, "angkor-wat"),
            Mine("Maja", 448, "maja"),
            Mine("Victoria Falls", 524, "victoria-falls"),
            Mine("Everbay", 355, "everbay"),
            Mine("Great Wall", 436, "great-wall"),
            Mine("Fuji", 645, "fuji"),
            Mine("Oasis", 558, "oasis"),
            Mine("Fjord", 435, "fjord"),
            Mine("Canyon", 466, "canyon"),
            Mine("Winter Lake", 558, "winter-lake"),
            Mine("Pyramids", 404, "pyramids"),
        };

        static readonly string[] Mac = { "Tahoe", "Sequoia", "Sonoma", "Ventura", "Monterey", "Big Sur", "Catalina", "Mojave" };
        static readonly string[] BigSur = { "beach", "cliffs", "lake", "desert", "valley", "peak" };
        public static readonly string[] Order = { "Dayscape Originals", "macOS Big Sur", "macOS Tahoe", "macOS Sequoia", "macOS Sonoma", "macOS Ventura", "macOS Monterey",
                                                  "macOS Catalina", "macOS Mojave", "Anime and games", "Community", "WinDynamicDesktop", "My pictures" };
        public static string Group(string name, string source)
        {
            if (source == "originals") return "Dayscape Originals";
            if (source == "web") return "Anime and games";                // from before 0.1.8
            string n = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            if (n.StartsWith("the ")) n = n.Substring(4);
            if ((source == "apple" || source == "gallery") && BigSur.Contains(n)) return "macOS Big Sur";
            foreach (var m in Mac) if (n.Contains(m.ToLowerInvariant()) || n.Contains(m.ToLowerInvariant().Replace(" ", ""))) return "macOS " + m;
            if (n.Contains("solar gradient")) return "macOS Mojave";
            return source == "windd" ? "WinDynamicDesktop" : source == "photos" || source == "one-photo" ? "My pictures" : "Community";
        }

        public static bool Have(Item it)
        {
            return Store.AllThemes().Any(t => t.Name == it.Name);
        }

        /// <summary>Small day/night card for the gallery (two ≈50 kB pictures, fetched once and kept).</summary>
        static readonly object oneThumb = new object();
        public static string Thumb(Item it)
        {
            string dir = Path.Combine(Store.Cache, "thumbs"), out_ = Path.Combine(dir, Regex.Replace(it.Name.ToLowerInvariant(), "[^a-z0-9]+", "-") + "-" + (Edition(it.Name) + 1) + ".jpg");
            if (File.Exists(out_)) return out_;
            Directory.CreateDirectory(dir);
            lock (oneThumb)                                         // big pictures: one at a time, so it stays light
            using (var w = Engine.Web())
            using (var a = Image.FromStream(new MemoryStream(w.DownloadData(it.Day))))
            using (var b = Image.FromStream(new MemoryStream(w.DownloadData(it.Night))))
            using (var bm = new Bitmap(480, 270))
            using (var g = Graphics.FromImage(bm))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Pics.DrawCover(g, a, new Rectangle(0, 0, 480, 270));
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(new[] { new PointF(480 * 0.58f, 0), new PointF(480, 0), new PointF(480, 270), new PointF(480 * 0.42f, 270) });
                    g.SetClip(path);
                    Pics.DrawCover(g, b, new Rectangle(0, 0, 480, 270));
                }
                Pics.SaveJpg(bm, out_, 90);
            }
            return out_;
        }

        /// <summary>Downloads the pictures (tells how far it is as it goes) and makes a theme of them.</summary>
        public static Theme Get(Item it, Step progress, bool picked = true, Action<Theme> ready = null)
        {
            // the window and the background never fetch the same one twice: whoever comes second shows how far the first one is
            while (!Monitor.TryEnter(it, 400)) { var f = it.Now; if (f != null) progress(f.Part, f.Got, f.Size, f.What); }
            bool waiting = picked;
            if (picked) Interlocked.Increment(ref first);      // somebody waits for it: the ones that renew themselves pause
            try
            {
                var all = Store.AllThemes();
                var done = all.FirstOrDefault(x => x.Name == it.Name && x.Category == "Dayscape Originals" && !x.IsOld);
                return done ?? Fetch(it, (p, got, size, what) => { it.Now = new At { Part = p, Got = got, Size = size, What = what }; progress(p, got, size, what); }, () => !waiting && Volatile.Read(ref first) > 0,
                                     !picked || ready == null ? (Action<Theme>)null : t => { waiting = false; Interlocked.Decrement(ref first); ready(t); });      // it can be used: the rest lets others go first
            }
            finally { if (waiting) Interlocked.Decrement(ref first); it.Now = null; Monitor.Exit(it); }
        }
        /// <summary>part of it all, bytes here, bytes in all, what it is doing: connect, load, retry or unpack</summary>
        public delegate void Step(double part, long got, long size, string what);
        public class At { public double Part; public long Got, Size; public string What; }
        /// <summary>What a download is doing right now, in words.</summary>
        public static string Words(long got, long size, string what)
        {
            if (what == "retry") return T.R("No connection, trying again…");
            if (what == "wait") return T.R("Waiting for the one you picked…");
            if (what == "unpack") return T.R("Unpacking…");
            if (size <= 0) return T.R("Connecting…");
            return string.Format(T.R("{0} of {1} MB"), Math.Round(got / 1e6), Math.Round(size / 1e6));
        }

        static int first;
        /// <summary>A picture in it may just be open, in the window or in a virus scanner: tries for a few seconds.</summary>
        static void Move(string from, string to)
        {
            for (int n = 0; ; n++) try { Directory.Move(from, to); return; } catch (IOException) { if (n > 30) throw; Thread.Sleep(200); } catch (UnauthorizedAccessException) { if (n > 30) throw; Thread.Sleep(200); }
        }

        /// <summary>Where everything lies in a zip: name -> from, to. Only the end of the file has to be here.</summary>
        static Dictionary<string, long[]> Map(string zip)
        {
            var map = new Dictionary<string, long[]>();
            using (var f = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new BinaryReader(f))
            {
                int tail = (int)Math.Min(f.Length, 66000); f.Position = f.Length - tail; var b = r.ReadBytes(tail);
                int e = tail - 22; while (e >= 0 && BitConverter.ToUInt32(b, e) != 0x06054b50) e--;
                if (e < 0) throw new InvalidDataException();
                int count = BitConverter.ToUInt16(b, e + 10); long dir = BitConverter.ToUInt32(b, e + 16);
                f.Position = dir; var at = new List<KeyValuePair<long, string>>();
                for (int i = 0; i < count; i++)
                {
                    var h = r.ReadBytes(46); if (h.Length < 46 || BitConverter.ToUInt32(h, 0) != 0x02014b50) throw new InvalidDataException();
                    string name = Encoding.UTF8.GetString(r.ReadBytes(BitConverter.ToUInt16(h, 28)));
                    r.ReadBytes(BitConverter.ToUInt16(h, 30) + BitConverter.ToUInt16(h, 32));
                    at.Add(new KeyValuePair<long, string>(BitConverter.ToUInt32(h, 42), name));
                }
                at = at.OrderBy(x => x.Key).ToList();
                for (int i = 0; i < at.Count; i++) map[at[i].Value] = new[] { at[i].Key, i + 1 < at.Count ? at[i + 1].Key : dir };
            }
            return map;
        }

        /// <summary>Makes a small theme of the first pictures while the rest of the zip is still on its way.</summary>
        static void Start(Item it, string zip, Action<IEnumerable<long[]>> need, long size, Action<Theme> ready)
        {
            need(new[] { new[] { 0L, 1L }, new[] { size - (1 << 20), size } });      // what it is, and where everything lies in the zip
            string tmp = Path.Combine(Store.Themes, ".get-" + Guid.NewGuid().ToString("N").Substring(0, 8)), home;
            Dictionary<string, object> d; List<int> six; Dictionary<string, long[]> map;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            try
            {
                Directory.CreateDirectory(tmp);
                map = Map(zip);
                using (var f = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var z = new ZipArchive(f, ZipArchiveMode.Read))
                {
                    using (var r = new StreamReader(z.GetEntry("theme.json").Open(), Encoding.UTF8)) d = (Dictionary<string, object>)js.DeserializeObject(r.ReadToEnd());
                    if (Convert.ToString(d["kind"]) != "light") return;
                    var all = ((object[])d["entries"]).Select(x => Convert.ToString(x)).ToList();
                    var c = Store.Load(); six = Theme.Six(all, DateTime.Now, Store.Num(c, "lat", 51.5), Store.Num(c, "lon", 0));
                    var files = six.SelectMany((i, k) => new[] { new[] { "img-" + i + ".jpg", "img-" + k + ".jpg" }, new[] { "small-" + i + ".jpg", "small-" + k + ".jpg" } }).ToList();
                    if (d.ContainsKey("sun")) files.Add(new[] { "sunmask.png", "sunmask.png" });
                    need(files.Select(x => map[x[0]]).ToList());
                    foreach (var x in files) z.GetEntry(x[0]).ExtractToFile(Path.Combine(tmp, x[1]));
                    d["entries"] = six.Select(i => all[i]).ToArray(); d["count"] = six.Count; d["edition"] = 0; d["starter"] = true;
                }
                File.WriteAllText(Path.Combine(tmp, "theme.json"), js.Serialize(d), new UTF8Encoding(false));
                if (Theme.Load(tmp) == null) return;
                home = Store.Slug("dayscape-" + it.Own);
                Move(tmp, home);
            }
            catch (InvalidDataException) { return; }                 // then all of it at once, as before
            catch (KeyNotFoundException) { return; }
            finally { Import.TryDelete(tmp); }
            var mine = Theme.Load(home);
            Import.MakeSmall(mine);
            ready(mine);
        }

        static Theme Fetch(Item it, Step progress, Func<bool> hold, Action<Theme> ready)
        {
            Directory.CreateDirectory(Store.Themes);
            foreach (var old in Directory.GetFiles(Store.Themes, ".part-*"))      // half a download nobody came back to
                try { if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-14)) File.Delete(old); } catch { }
            string zip = Path.Combine(Store.Themes, ".part-" + it.Own);
            var get = new Puller(Rel + From(it.Name) + "theme-" + it.Own + ".zip", zip, (got, size, what) => progress(size > 0 ? 0.97 * got / size : 0, got, size, what)) { Hold = hold };
            if (ready != null && !Store.AllThemes().Any(x => x.Name == it.Name && x.Category == "Dayscape Originals")) get.Lead = (need, size) => Start(it, zip, need, size, ready);
            long room = -1; try { room = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Store.Themes))).AvailableFreeSpace; } catch { }
            if (room >= 0 && room + Puller.SoFar(zip) < (2L * it.MB + 100) * 1000000) throw new InvalidDataException(T.R("There isn't enough space on the disk"));     // the zip and the pictures, for a moment both
            get.Run();
            string tmp = Path.Combine(Store.Themes, ".get-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                progress(0.97, 0, 0, "unpack");
                try
                {
                    using (var z = ZipFile.OpenRead(zip))
                    {
                        int n = 0;
                        foreach (var en in z.Entries)              // only the files a theme is made of
                        {
                            if (Regex.IsMatch(en.FullName, @"^(theme\.json|sunmask\.png|(img|small)-\d+\.jpg)$")) en.ExtractToFile(Path.Combine(tmp, en.FullName));
                            progress(0.97 + 0.03 * ++n / z.Entries.Count, 0, 0, "unpack");
                        }
                    }
                }
                catch (InvalidDataException) { Puller.Forget(zip); throw new InvalidDataException(T.R("The download was damaged. Try again")); }     // next time from the start
                if (Theme.Load(tmp) == null) throw new InvalidDataException(T.R("Couldn't read the pictures"));
                // an older copy gets its new pictures in the same folder, so it stays where it is used
                var had = Store.AllThemes().FirstOrDefault(x => x.Name == it.Name && x.IsOld);
                string home = had != null ? had.Dir : Store.Slug("dayscape-" + it.Own), away = tmp + "-old";
                if (had != null) Move(home, away);
                try { Move(tmp, home); }
                catch { if (had != null) Directory.Move(away, home); throw; }
                Puller.Forget(zip);
                Import.TryDelete(away);
                var mine = Theme.Load(home);
                Import.MakeSmall(mine);
                progress(1, 0, 0, "unpack");
                return mine;
            }
            finally { Import.TryDelete(tmp); }
        }
    }

    /// <summary>Big downloads: several pieces at a time, carries on where it stopped (also after a restart), and never hangs in silence.</summary>
    class Puller
    {
        const int Piece = 1 << 20, AtOnce = 5;
        const int Quiet = 20000;                                   // ms without a single byte: that connection is dead, start a new one
        const int GiveUp = 180000;                                 // ms without anything at all: say so
        readonly string url, path; readonly Action<long, long, string> step;
        volatile string direct;                                    // where GitHub sent us: saves asking again for every piece
        long size, movedAt; string tag = ""; int[] got; bool[] taken; Exception err; volatile bool stop, trouble, held;
        /// <summary>Called first, with a way to get just these bytes [from, to] into the file, and the size of it all.</summary>
        public Action<Action<IEnumerable<long[]>>, long> Lead;
        HashSet<int> only;                                         // what is wanted before the rest
        public Func<bool> Hold = () => false;                      // somebody waits for another download: let that one go first
        readonly object gate = new object(); FileStream file;
        readonly Stopwatch clock = Stopwatch.StartNew();
        public Puller(string url, string path, Action<long, long, string> step) { this.url = url; this.path = path; this.step = step; }

        static string Note(string path) { return path + ".txt"; }
        /// <summary>The bytes already here of a download that was stopped.</summary>
        public static long SoFar(string path)
        {
            try { return File.ReadAllLines(Note(path)).Skip(3).Sum(x => long.Parse(x, CultureInfo.InvariantCulture)); } catch { return 0; }
        }
        public static void Forget(string path) { foreach (var f in new[] { path, Note(path), Note(path) + ".new" }) try { File.Delete(f); } catch { } }

        HttpWebResponse Ask(long from, long to) { HttpWebRequest q; return Ask(from, to, out q); }
        HttpWebResponse Ask(long from, long to, out HttpWebRequest q)
        {
            Engine.Net();
            q = (HttpWebRequest)WebRequest.Create(direct ?? url);
            q.UserAgent = "Dayscape/" + Engine.MyVer; q.Timeout = q.ReadWriteTimeout = Quiet;
            if (to >= 0) q.AddRange(from, to);
            try { return (HttpWebResponse)q.GetResponse(); }
            catch { direct = null; throw; }                        // that address only lives for a while
        }

        /// <summary>Something went wrong: is it worth another try? Waits a little if so.</summary>
        void Again(Exception e, int n)
        {
            var w = e as WebException; var a = w == null ? null : w.Response as HttpWebResponse;
            if (a != null)
            {
                int c = (int)a.StatusCode; a.Close();
                if (c >= 400 && c < 500 && c != 401 && c != 403 && c != 408 && c != 416 && c != 429) throw new WebException(e.Message, e);
            }
            else if (!(e is WebException) && !(e is Cut)) throw new IOException(e.Message, e);      // the disk, not the net
            trouble = true;
            if (clock.ElapsedMilliseconds - Interlocked.Read(ref movedAt) > GiveUp) throw new WebException(e.Message, e);
            for (int ms = (int)Math.Min(10000, 500 * Math.Pow(2, Math.Min(n, 5))); ms > 0 && !stop; ms -= 100) Thread.Sleep(100);
        }
        class Cut : Exception { public Cut(string m) : base(m) { } }

        public void Run()
        {
            step(0, 0, "connect");
            for (int n = 0; ; n++)                                 // how big is it, and can it be had in pieces?
                try
                {
                    using (var r = Ask(0, 0))
                    {
                        tag = r.Headers["ETag"] ?? r.Headers["Last-Modified"] ?? "";
                        if (r.StatusCode == HttpStatusCode.PartialContent) { size = long.Parse(r.Headers["Content-Range"].Split('/')[1], CultureInfo.InvariantCulture); direct = r.ResponseUri.ToString(); }
                    }
                    break;
                }
                catch (Exception e) { Again(e, n); step(0, 0, "retry"); }
            if (size == 0) { Whole(); return; }
            int count = (int)((size + Piece - 1) / Piece);
            got = new int[count];
            try
            {
                var l = File.ReadAllLines(Note(path));
                if (l.Length == count + 3 && l[0] == url && l[1] == size.ToString(CultureInfo.InvariantCulture) && l[2] == tag && new FileInfo(path).Length == size)
                    got = l.Skip(3).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            }
            catch { }
            taken = Enumerable.Range(0, count).Select(i => got[i] == Length(i)).ToArray();
            using (file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 1))
            {
                if (file.Length != size) file.SetLength(size);
                try
                {
                    if (Lead != null) Lead(spans => { only = new HashSet<int>(spans.SelectMany(x => { int a = (int)(Math.Max(0, x[0]) / Piece), b = (int)((Math.Min(x[1], size) - 1) / Piece); return Enumerable.Range(a, b - a + 1); })); Go(); }, size);
                    only = null;
                    Go();
                }
                finally { Keep(); }
            }
            step(size, size, "load");
        }

        void Go()
        {
            var mine = only != null ? only.OrderBy(x => x).ToList() : Enumerable.Range(0, got.Length).ToList();
            long all = mine.Sum(i => (long)Length(i));
            var team = Enumerable.Range(0, Math.Min(AtOnce, mine.Count(i => !taken[i]))).Select(_ => new Thread(Work) { IsBackground = true }).ToList();
            try
            {
                foreach (var t in team) t.Start();
                for (int k = 0; team.Any(t => t.IsAlive); k++)
                {
                    Thread.Sleep(200);
                    held = Hold();
                    step(mine.Sum(i => (long)got[i]), all, held ? "wait" : trouble && clock.ElapsedMilliseconds - Interlocked.Read(ref movedAt) > 3000 ? "retry" : "load");
                    if (k % 5 == 4) Keep();
                }
            }
            catch { stop = true; throw; }
            finally { foreach (var t in team) if (t.IsAlive) t.Join(Quiet + 5000); }
            if (err != null) throw err;
        }

        bool Free(int i) { return !taken[i] && (only == null || only.Contains(i)); }
        int Length(int i) { return (int)Math.Min(Piece, size - (long)i * Piece); }

        /// <summary>What is here so far: written next to the file, so a restart carries on from it.</summary>
        void Keep()
        {
            try
            {
                var now = (int[])got.Clone();
                lock (gate) file.Flush();
                File.WriteAllLines(Note(path) + ".new", new[] { url, size.ToString(CultureInfo.InvariantCulture), tag }.Concat(now.Select(x => x.ToString(CultureInfo.InvariantCulture))));
                File.Delete(Note(path)); File.Move(Note(path) + ".new", Note(path));
            }
            catch { }
        }

        /// <summary>The longest stretch nobody is fetching: from its start, or from its middle if somebody is on their way into it.</summary>
        bool Pick(out int a, out int b)
        {
            a = b = 0;
            for (int i = 0; i < taken.Length;)
            {
                if (!Free(i)) { i++; continue; }
                int j = i + 1;
                while (j < taken.Length && Free(j) && got[j] == 0) j++;
                if (j - i > b - a) { a = i; b = j; }
                i = j;
            }
            if (b == a) return false;
            if (a > 0 && taken[a - 1] && got[a - 1] < Length(a - 1)) a += (b - a) / 2;
            taken[a] = true;
            return true;
        }

        void Work()
        {
            try
            {
                while (!stop)
                {
                    int a, b;
                    lock (gate) if (!Pick(out a, out b)) return;
                    Stretch(a, b);
                }
            }
            catch (Exception e) { lock (gate) if (err == null) err = e; stop = true; }
        }

        /// <summary>Pieces i … last - 1 over one connection, until somebody else has taken the next one.</summary>
        void Stretch(int i, int last)
        {
            var buf = new byte[1 << 16];
            for (int n = 0; !stop;)
            {
                if (held) { Interlocked.Exchange(ref movedAt, clock.ElapsedMilliseconds); Thread.Sleep(300); continue; }
                long at = (long)i * Piece + got[i], end = (long)(last - 1) * Piece + Length(last - 1);
                HttpWebRequest q = null;
                try
                {
                    using (var r = Ask(at, end - 1, out q))
                    {
                        if (r.StatusCode != HttpStatusCode.PartialContent || !(r.Headers["Content-Range"] ?? "").StartsWith("bytes " + at + "-")) throw new Cut("not the piece we asked for");
                        direct = r.ResponseUri.ToString();
                        var s = r.GetResponseStream();
                        while (!stop && !held)
                        {
                            int k;
                            try { k = s.Read(buf, 0, Math.Min(buf.Length, Length(i) - got[i])); } catch (IOException e) { throw new Cut(e.Message); }
                            if (k <= 0) throw new Cut("cut off");
                            lock (gate) { file.Position = (long)i * Piece + got[i]; file.Write(buf, 0, k); got[i] += k; }
                            Interlocked.Exchange(ref movedAt, clock.ElapsedMilliseconds); trouble = false; n = 0;
                            if (got[i] < Length(i)) continue;
                            lock (gate)
                            {
                                if (i + 1 < last && !taken[i + 1]) { taken[++i] = true; continue; }
                            }
                            q.Abort();                             // or closing would first read all the rest
                            return;
                        }
                        q.Abort();                                 // stopped, or on hold: asks again from here
                    }
                }
                catch (Exception e) { if (q != null) q.Abort(); if (stop) return; Again(e, n++); }
            }
        }

        /// <summary>A server (or something in between) that only gives all of it at once.</summary>
        void Whole()
        {
            for (int n = 0; ; n++)
                try
                {
                    using (var r = Ask(0, -1))
                    using (var s = r.GetResponseStream())
                    using (var f = File.Create(path))
                    {
                        long all = r.ContentLength, here = 0; int k; var buf = new byte[1 << 16];
                        while (true)
                        {
                            try { k = s.Read(buf, 0, buf.Length); } catch (IOException e) { throw new Cut(e.Message); }
                            if (k <= 0) break;
                            f.Write(buf, 0, k); here += k; Interlocked.Exchange(ref movedAt, clock.ElapsedMilliseconds);
                            step(here, Math.Max(all, 0), "load");
                        }
                        if (here < all) throw new Cut("cut off");
                    }
                    return;
                }
                catch (Exception e) { if (n > 5) throw; Again(e, n); step(0, 0, "retry"); }
        }
    }

    // ---------------------------------------------------------------- Apple's dynamic wallpapers (.heic)
    static class Heic
    {
        /// <summary>Makes a theme of an Apple dynamic wallpaper: every picture in full size, with Apple's own sun positions.</summary>
        public static Theme Add(string path, string source, Action<double> progress)
        {
            string kind; object plan;
            if (!Schedule(path, out kind, out plan)) throw new InvalidDataException(T.R("That isn't a dynamic theme"));
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith("The ", StringComparison.OrdinalIgnoreCase)) name = name.Substring(4);
            Directory.CreateDirectory(Store.Themes);
            string tmp = Path.Combine(Store.Themes, ".heic-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                int n = Unpack(path, tmp, progress);
                var p = (Dictionary<string, object>)plan;
                var entries = new List<object>();
                if (kind == "solar")
                    foreach (Dictionary<string, object> e in (List<object>)p["si"]) entries.Add(new[] { D(e["a"]), D(e["z"]), D(e["i"]) });
                else if (kind == "h24")
                    foreach (Dictionary<string, object> e in (List<object>)p["ti"]) entries.Add(new[] { D(e["t"]), D(e["i"]) });
                else                                                // light / dark only
                {
                    var ap = p.ContainsKey("ap") ? (Dictionary<string, object>)p["ap"] : p;
                    foreach (var az in new[] { 90.0, 270.0 }) { entries.Add(new[] { 6, az, D(ap["l"]) }); entries.Add(new[] { -6, az, D(ap["d"]) }); }
                }
                if (entries.Cast<double[]>().Any(e => e[e.Length - 1] < 0 || e[e.Length - 1] >= n)) throw new InvalidDataException(T.R("That isn't a dynamic theme"));
                bool big = Regex.IsMatch(name, "^(beach|cliffs|lake|desert|valley|peak)$", RegexOptions.IgnoreCase);
                var meta = new Dictionary<string, object> { { "name", name }, { "kind", kind == "h24" ? "time" : "solar" }, { "entries", entries }, { "count", n },
                                                            { "source", source }, { "category", big ? "macOS Big Sur" : "macOS" } };
                File.WriteAllText(Path.Combine(tmp, "theme.json"), new JavaScriptSerializer().Serialize(meta), Encoding.UTF8);
                string dest = Store.Slug(name);
                Directory.Move(tmp, dest);
                var t = Theme.Load(dest);
                Import.MakeSmall(t);
                progress(1);
                return t;
            }
            finally { Import.TryDelete(tmp); }
        }

        static double D(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }

        /// <summary>Runs the small reader that comes inside Dayscape.exe; turns each picture into a jpg as soon as it's there.</summary>
        static int Unpack(string path, string dir, Action<double> progress)
        {
            string exe = Path.Combine(dir, "heif.exe");
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("heif.exe"))
            using (var f = File.Create(exe)) s.CopyTo(f);
            int done = 0; string err = "";
            var si = new ProcessStartInfo(exe, "\"" + path + "\" \"" + Path.Combine(dir, "p") + "\"")
                     { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var pr = Process.Start(si))
            {
                try { pr.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                pr.ErrorDataReceived += (o, a) => { if (a.Data != null) err = a.Data; };
                pr.BeginErrorReadLine();
                string line;
                while ((line = pr.StandardOutput.ReadLine()) != null)
                {
                    var m = Regex.Match(line, @"^(\d+)/(\d+)");
                    if (!m.Success) continue;
                    string bmp = Path.Combine(dir, "p" + done + ".bmp");
                    using (var im = Pics.Open(bmp)) Pics.SaveJpg(im, Path.Combine(dir, "img-" + done + ".jpg"), 95);
                    File.Delete(bmp);
                    GC.Collect();                                   // 6K pictures: give the memory back right away
                    done++;
                    progress(0.85 * done / double.Parse(m.Groups[2].Value));
                }
                pr.WaitForExit();
                if (pr.ExitCode != 0 || done == 0) throw new InvalidDataException(T.R("Couldn't read the pictures") + (err == "" ? "" : ": " + err));
            }
            File.Delete(exe);
            return done;
        }

        /// <summary>Apple keeps the schedule as a base64 plist inside the file.</summary>
        static bool Schedule(string path, out string kind, out object plan)
        {
            kind = null; plan = null;
            string s = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(path));
            int at = s.IndexOf("apple_desktop:", StringComparison.Ordinal);
            while (at >= 0)
            {
                var m = Regex.Match(s.Substring(at, Math.Min(200000, s.Length - at)), "^apple_desktop:(solar|h24|apr)(?:=\"([^\"]+)\"|>([^<]+)<)");
                if (m.Success)
                {
                    kind = m.Groups[1].Value;
                    plan = new Plist(Convert.FromBase64String((m.Groups[2].Success ? m.Groups[2] : m.Groups[3]).Value)).Root;
                    return plan is Dictionary<string, object>;
                }
                at = s.IndexOf("apple_desktop:", at + 10, StringComparison.Ordinal);
            }
            return false;
        }

        /// <summary>Just enough of Apple's binary plist: dictionaries, lists, numbers and short text.</summary>
        class Plist
        {
            readonly byte[] b; readonly int refs, offs; readonly long table;
            public readonly object Root;
            public Plist(byte[] data)
            {
                b = data;
                if (b.Length < 40 || Encoding.ASCII.GetString(b, 0, 6) != "bplist") throw new InvalidDataException(T.R("That isn't a dynamic theme"));
                int t = b.Length - 32;
                offs = b[t + 6]; refs = b[t + 7]; table = Int(t + 24, 8);
                Root = Read(Int(t + 16, 8), 0);
            }
            long Int(long at, int n) { long v = 0; for (int i = 0; i < n; i++) v = v << 8 | b[at + i]; return v; }
            object Read(long obj, int deep)
            {
                if (deep > 12) throw new InvalidDataException();
                long p = Int(table + obj * offs, offs);
                int type = b[p] >> 4, low = b[p] & 15; p++;
                if (type == 0) return low == 9;
                if (type == 1) return (double)Int(p, 1 << low);
                if (type == 2)
                {
                    var r = new byte[1 << low]; Array.Copy(b, p, r, 0, r.Length); Array.Reverse(r);
                    return low == 2 ? BitConverter.ToSingle(r, 0) : BitConverter.ToDouble(r, 0);
                }
                long n = low;
                if (low == 15) { int w = 1 << (b[p] & 15); n = Int(p + 1, w); p += 1 + w; }
                if (type == 5) return Encoding.ASCII.GetString(b, (int)p, (int)n);
                if (type == 10)
                {
                    var l = new List<object>();
                    for (long i = 0; i < n; i++) l.Add(Read(Int(p + i * refs, refs), deep + 1));
                    return l;
                }
                if (type == 13)
                {
                    var d = new Dictionary<string, object>();
                    for (long i = 0; i < n; i++) d[Convert.ToString(Read(Int(p + i * refs, refs), deep + 1))] = Read(Int(p + (n + i) * refs, refs), deep + 1);
                    return d;
                }
                return null;
            }
        }
    }

    // ---------------------------------------------------------------- adding themes
    static class Import
    {
        /// <summary>A WinDynamicDesktop theme (.ddw) or a Dayscape theme (.zip). Returns the new theme.</summary>
        static Action<double> report = f => { };
        static void Report(double f) { try { report(Math.Max(0, Math.Min(1, f))); } catch { } }

        public static Theme File_(string path) { return File_(path, null); }

        /// <summary>Same, telling 'progress' how far it is (0–1) – called from the worker thread.</summary>
        public static Theme File_(string path, Action<double> progress)
        {
            report = progress ?? (f => { });
            Report(0);
            if (path.EndsWith(".heic", StringComparison.OrdinalIgnoreCase)) return Heic.Add(path, "apple", f => Report(f));
            Directory.CreateDirectory(Store.Themes);
            using (var z = ZipFile.OpenRead(path))
            {
                var meta = z.Entries.FirstOrDefault(e => e.Name.Equals("theme.json", StringComparison.OrdinalIgnoreCase));
                if (meta == null) throw new InvalidDataException(T.R("That isn't a dynamic theme"));
                string json;
                using (var r = new StreamReader(meta.Open(), Encoding.UTF8)) json = r.ReadToEnd();
                var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
                if (d.ContainsKey("kind")) return Ours(z, d, Path.GetFileNameWithoutExtension(path));
                return Windd(z, d, Path.GetFileNameWithoutExtension(path));
            }
        }

        static Theme Ours(ZipArchive z, Dictionary<string, object> d, string fallback)
        {
            string name = d.ContainsKey("name") ? Convert.ToString(d["name"]) : fallback;
            string dest = Store.Slug(name);
            Directory.CreateDirectory(dest);
            var want = z.Entries.Where(e => e.Name != "" && Regex.IsMatch(e.Name, @"^(img|small)-\d+\.jpg$|^theme\.json$|^sunmask\.png$", RegexOptions.IgnoreCase)).ToList();
            for (int i = 0; i < want.Count; i++)
            {
                want[i].ExtractToFile(Path.Combine(dest, want[i].Name.ToLowerInvariant()), true);
                Report(0.7 * (i + 1) / want.Count);
            }
            var t = Theme.Load(dest);
            if (t == null) { TryDelete(dest); throw new InvalidDataException(T.R("That isn't a dynamic theme")); }
            MakeSmall(t);
            return t;
        }

        static Theme Windd(ZipArchive z, Dictionary<string, object> d, string fallback)
        {
            string pat = "^(?:.*/)?" + Regex.Escape(Convert.ToString(d["imageFilename"])).Replace(@"\*", @"(\d+)") + "$";
            var found = new Dictionary<int, ZipArchiveEntry>();
            foreach (var e in z.Entries)
            {
                var m = Regex.Match(e.FullName, pat, RegexOptions.IgnoreCase);
                if (m.Success) found[int.Parse(m.Groups[1].Value)] = e;
            }
            var lists = new Dictionary<string, int[]>();
            foreach (var k in new[] { "sunrise", "day", "sunset", "night" })
            {
                object v;
                lists[k] = d.TryGetValue(k + "ImageList", out v) && v is object[] ? ((object[])v).Select(x => Convert.ToInt32(x)).ToArray() : new int[0];
            }
            var used = lists.Values.SelectMany(x => x).Distinct().Where(found.ContainsKey).OrderBy(x => x).ToList();
            if (used.Count == 0) throw new InvalidDataException(T.R("That isn't a dynamic theme"));
            string name = d.ContainsKey("displayName") && d["displayName"] != null ? Convert.ToString(d["displayName"]) : fallback;
            string dest = Store.Slug(name);
            Directory.CreateDirectory(dest);
            var idx = new Dictionary<int, int>();
            for (int k = 0; k < used.Count; k++)
            {
                string tmp = Path.Combine(dest, "src-" + k);
                found[used[k]].ExtractToFile(tmp, true);
                using (var im = Pics.Open(tmp)) Pics.SaveJpg(im, Path.Combine(dest, "img-" + k + ".jpg"), 95);
                File.Delete(tmp);
                idx[used[k]] = k;
                Report(0.8 * (k + 1) / used.Count);
            }
            var entries = new Dictionary<string, object>();
            foreach (var kv in lists) entries[kv.Key] = kv.Value.Where(idx.ContainsKey).Select(i => idx[i]).ToArray();
            var meta = new Dictionary<string, object> { { "name", name }, { "kind", "phases" }, { "entries", entries },
                                                        { "count", used.Count }, { "source", "windd" }, { "category", "WinDynamicDesktop" } };
            File.WriteAllText(Path.Combine(dest, "theme.json"), new JavaScriptSerializer().Serialize(meta), Encoding.UTF8);
            var t = Theme.Load(dest);
            MakeSmall(t);
            return t;
        }

        public static void MakeSmall(Theme t)
        {
            double from = 0.8;
            for (int i = 0; i < t.Count; i++)
            {
                string s = Path.Combine(t.Dir, "small-" + i + ".jpg");
                if (!File.Exists(s)) using (var bm = Pics.OpenSmall(t.Img(i), 640)) Pics.SaveJpg(bm, s, 85);
                Report(from + (1 - from) * (i + 1) / t.Count);
            }
        }

        public static void TryDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    // ---------------------------------------------------------------- places
    class City
    {
        public string Name, Country;
        public double Lat, Lon;
        public override string ToString() { return Name + ", " + Country; }
    }

    static class Cities
    {
        static List<City> all;
        public static List<City> All
        {
            get
            {
                if (all != null) return all;
                all = new List<City>();
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("cities.txt"))
                using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        var p = line.Split('|');
                        if (p.Length == 4)
                            all.Add(new City { Name = p[0], Country = p[1], Lat = double.Parse(p[2], CultureInfo.InvariantCulture), Lon = double.Parse(p[3], CultureInfo.InvariantCulture) });
                    }
                }
                return all;
            }
        }

        public static City Find(string text)
        {
            text = (text ?? "").Trim();
            return All.FirstOrDefault(c => c.ToString().Equals(text, StringComparison.OrdinalIgnoreCase))
                ?? All.FirstOrDefault(c => c.Name.Equals(text.Split(',')[0].Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>A first guess from Windows' time zone and region – you can change it any time.</summary>
        public static City Guess()
        {
            try
            {
                string country = new RegionInfo(CultureInfo.CurrentCulture.Name).EnglishName;
                string tz = TimeZoneInfo.Local.DisplayName;
                int i = tz.IndexOf(')');
                var names = (i >= 0 ? tz.Substring(i + 1) : tz).Split(',').Select(x => x.Trim()).ToList();
                var inCountry = All.Where(c => c.Country == country).ToList();
                foreach (var n in names)
                {
                    var c = inCountry.FirstOrDefault(x => x.Name == n);
                    if (c != null) return c;
                }
                foreach (var n in names)
                {
                    var c = All.FirstOrDefault(x => x.Name == n);
                    if (c != null) return c;
                }
                if (inCountry.Count > 0) return inCountry[0];
            }
            catch { }
            return All.FirstOrDefault(c => c.Name == "London") ?? new City { Name = "London", Country = "United Kingdom", Lat = 51.5, Lon = -0.13 };
        }
    }

    // ---------------------------------------------------------------- the part that runs all day
    /// <summary>A picture of our own between the wallpaper and the icons, only while you drag the slider: Windows waits until you stop before it
    /// shows a new wallpaper, and then fades for a second. If the desktop is built in a way we don't know, nothing is shown and only that happens.</summary>
    static class Veil
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int ms, out IntPtr res);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
        [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Point p, int n);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int how);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int how);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int x2, int y2, int w2, int h2, int how);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        class Pane : NativeWindow
        {
            public int Wide, High; public bool Seen;
            protected override void WndProc(ref Message m) { if (m.Msg == 0x14) { m.Result = new IntPtr(1); return; } base.WndProc(ref m); }      // never wiped
        }
        static readonly object one = new object();
        static readonly Dictionary<string, Pane> panes = new Dictionary<string, Pane>();
        static SynchronizationContext own;              // the panes live on a thread that only waits for messages: the desktop must never wait for us
        static System.Threading.Timer gone;

        static void Ready()
        {
            if (own != null) return;
            using (var up = new ManualResetEvent(false))
            {
                var t = new Thread(() =>
                {
                    try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }          // real pixels on every screen
                    own = new WindowsFormsSynchronizationContext(); SynchronizationContext.SetSynchronizationContext(own);
                    up.Set(); Application.Run();
                }) { IsBackground = true };
                t.SetApartmentState(ApartmentState.STA); t.Start(); up.WaitOne();
            }
        }

        /// <summary>One pane per screen, right behind the icons.</summary>
        static void Hang(string id)
        {
            IntPtr r, home = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null), icons, top = IntPtr.Zero, parent = IntPtr.Zero;
            if (home == IntPtr.Zero) return;
            SendMessageTimeout(home, 0x052C, new IntPtr(0xD), new IntPtr(1), 2, 500, out r);
            icons = FindWindowEx(home, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (icons != IntPtr.Zero) parent = home;                                         // Windows 11 from 24H2: everything in one window
            else
                while ((top = FindWindowEx(IntPtr.Zero, top, "WorkerW", null)) != IntPtr.Zero)
                    if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { parent = FindWindowEx(IntPtr.Zero, top, "WorkerW", null); break; }
            var at = Wall.Screens().Where(x => x.Key == id).Select(x => x.Value).FirstOrDefault();
            if (parent == IntPtr.Zero || at.Width < 1) return;
            var p = at.Location; MapWindowPoints(IntPtr.Zero, parent, ref p, 1);
            var pane = new Pane { Wide = at.Width, High = at.Height };
            // a child that lets clicks through, never takes the focus, and has a picture of its own
            pane.CreateHandle(new CreateParams { Parent = parent, Style = 0x40000000, ExStyle = 0x80000 | 0x20 | 0x8000000, X = p.X, Y = p.Y, Width = at.Width, Height = at.Height });
            SetLayeredWindowAttributes(pane.Handle, 0, 0, 2);                                  // not seen until it has its first picture
            SetWindowPos(pane.Handle, icons, p.X, p.Y, at.Width, at.Height, 0x10 | 0x40);      // behind the icons (or on top of the old wallpaper's window)
            panes[id] = pane;
        }

        /// <summary>Called from a worker thread; comes back when the pictures are up.</summary>
        public static void Show(List<Engine.Frame> frames)
        {
            lock (one)
            {
                Ready();
                if (gone == null) gone = new System.Threading.Timer(_ => Drop());
                gone.Change(20000, Timeout.Infinite);                                         // never forgotten there
                foreach (var g in frames.GroupBy(x => x.A + "|" + x.B + "|" + x.F + "|" + x.Shape.ToString("0.00")))
                {
                    var x = g.First(); int w = 1280, h = Math.Max(1, (int)Math.Round(w / x.Shape));
                    using (var a = Pics.Cover(x.A, w, h))
                    using (var b = x.B == null || x.F < 0.02 ? null : Pics.Cover(x.B, w, h))
                    using (var m = b == null ? null : Pics.Mix(a, b, x.F, w, h))
                        foreach (var f in g)
                        {
                            Pane pane;
                            if (!panes.TryGetValue(f.Id, out pane)) own.Send(_ => Hang(f.Id), null);
                            if (panes.TryGetValue(f.Id, out pane)) Put(pane, m ?? a);
                        }
                }
            }
        }

        static void Put(Pane p, Bitmap im)
        {
            IntPtr bits = im.GetHbitmap(), dc = CreateCompatibleDC(IntPtr.Zero), was = SelectObject(dc, bits), to = GetDC(p.Handle);
            try
            {
                SetStretchBltMode(to, 4);                                                     // smooth
                StretchBlt(to, 0, 0, p.Wide, p.High, dc, 0, 0, im.Width, im.Height, 0x00CC0020);
            }
            finally { ReleaseDC(p.Handle, to); SelectObject(dc, was); DeleteObject(bits); DeleteDC(dc); }
            if (p.Seen) return;
            for (int k = 1; k <= 10; k++) { SetLayeredWindowAttributes(p.Handle, 0, (byte)(255 * k / 10), 2); if (k < 10) Thread.Sleep(16); }      // the first one comes softly
            p.Seen = true;
        }

        /// <summary>The real wallpaper is in place: go when Windows has finished fading to it.</summary>
        public static void Leave() { var t = gone; if (t != null) t.Change(1800, Timeout.Infinite); }
        static void Drop()
        {
            lock (one)
            {
                if (own == null || panes.Count == 0) return;
                own.Send(_ => { foreach (var p in panes.Values) p.DestroyHandle(); }, null);
                panes.Clear();
            }
        }
        public static void Close() { try { Drop(); } catch { } }
    }

    class Engine : ApplicationContext
    {
        public static Engine Me;
        public Dictionary<string, object> C;
        NotifyIcon tray;
        ToolStripMenuItem miDyn, miDay, miNight;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        System.Windows.Forms.Timer settle = new System.Windows.Forms.Timer();
        MainForm win;
        Plan plan;
        Theme theme;
        string shownKey;
        int frameFlip;
        SynchronizationContext ui;
        volatile bool busy, off;                   // off: turned off, so a picture on its way must not be shown
        readonly object gate = new object();

        public Engine(bool showWindow, bool removing = false)
        {
            Me = this;
            this.removing = removing;
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            C = Store.Load(); alone = Alone();
            if (C.ContainsKey("dark_night") || C.ContainsKey("previous_style")) { GiveBackStyle(); Store.Save(C); }      // an older setting: the look you had comes back, once
            Fluent.Style = Store.Str(C, "style", "system");
            Fluent.Load();
            ToolStripManager.Renderer = new FMenu();
            BuildTray();
            if (removing) return;
            SystemEvents.UserPreferenceChanged += (s, e) => ui.Post(_ => Restyle(), null);
            timer.Tick += (s, e) => { timer.Stop(); if (On && Wall.FullScreen()) { timer.Interval = 30000; timer.Start(); } else Tick(); };       // never in the middle of a game
            settle.Interval = 2000;
            settle.Tick += (s, e) => { settle.Stop(); if (Wall.FullScreen()) { settle.Interval = 15000; settle.Start(); return; } settle.Interval = 2000; shownKey = null; Refresh(); };
            SystemEvents.DisplaySettingsChanged += (s, e) => Later();
            SystemEvents.TimeChanged += (s, e) => Later();
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) Later(); };
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionUnlock) Later(); };
            if (On) Refresh();
            if (showWindow || !On) ShowWindow();
            try { File.Delete(Application.ExecutablePath + ".old"); } catch { }   // left from the last update
            updTimer.Interval = 90 * 1000;                     // first look a minute after start, then every 6 h (asks GitHub at most once a day)
            updTimer.Tick += (s, e) => { updTimer.Interval = 6 * 3600 * 1000; CheckUpdate(false); tried.Clear(); Renew(); };
            updTimer.Start();
        }

        // ---------- older pictures are replaced by themselves, one landscape at a time ----------
        readonly HashSet<string> tried = new HashSet<string>();
        bool renewing;
        public void Renew()
        {
            if (renewing) return;
            var old = Store.AllThemes().FirstOrDefault(t => t.IsOld && !tried.Contains(t.Name));
            var it = old == null ? null : Gallery.All.FirstOrDefault(x => x.Name == old.Name);
            if (it == null) return;
            tried.Add(old.Name);
            if (win != null && !win.IsDisposed) { win.Download(it, false); return; }      // the window shows how far it is
            renewing = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Theme t = null;
                try { t = Gallery.Get(it, (p, got, size, what) => { }, false); } catch { }      // the old pictures stay, tried again next time
                ui.Post(__ => { if (t != null && old.Starter) Renumber(t.Id, old.Light, t.Light); renewing = false; shownKey = null; if (On) Refresh(); Trim(); Renew(); }, null);
            });
        }

        // ---------- updates ----------
        public const string Repo = "Dazfasta/dayscape";
        // where the Feedback window sends its text (a form with three fields: message, contact, computer) – empty = GitHub
        public static readonly string FeedbackUrl = "https://docs.google.com/forms/d/e/1FAIpQLSe7X_HzXuIap6lzgyjodCYf02c7m1qS-5pnpk7knbPGpCjZXg/formResponse";
        public static readonly string[] FeedbackFields = { "entry.508560297", "entry.200887520", "entry.988882601" };
        public static readonly string DonateUrl = "https://ko-fi.com/dazfasta";          // the Donate link appears when this is set
        public string NewVer;
        public bool Updating;
        System.Windows.Forms.Timer updTimer = new System.Windows.Forms.Timer();
        public static string MyVer { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; } }

        static bool Newer(string a, string b)
        {
            Version x, y;
            return Version.TryParse(a, out x) && Version.TryParse(b, out y) && x > y;
        }

        public static void Net()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2 on older Windows 10
            if (ServicePointManager.DefaultConnectionLimit < 24) ServicePointManager.DefaultConnectionLimit = 24;      // Windows' own limit is two downloads at a time
        }

        public static WebClient Web()
        {
            Net();
            var w = new WebClient();
            w.Headers[HttpRequestHeader.UserAgent] = "Dayscape/" + MyVer;
            return w;
        }

        /// <summary>Asks GitHub for the latest release – in the background, at most once an hour unless 'now'.
        /// answer: did GitHub answer? (NewVer then says whether there is something newer)</summary>
        public void CheckUpdate(bool now, Action<bool> answer = null)
        {
            DateTime last;
            if (!now && DateTime.TryParse(Store.Str(C, "checked", ""), CultureInfo.InvariantCulture, DateTimeStyles.None, out last)
                && last.TimeOfDay != TimeSpan.Zero && Math.Abs((DateTime.Now - last).TotalHours) < 1)
            {
                if (NewVer == null && (NewVer = Pending()) != null && win != null) win.Sync();
                return;
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string v = null;
                try
                {
                    using (var w = Web())
                    {
                        var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(w.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest"));
                        v = ((string)js["tag_name"]).TrimStart('v');
                    }
                }
                catch                                          // offline: try again later
                {
                    if (answer != null) ui.Post(__ => answer(false), null);
                    return;
                }
                ui.Post(__ =>
                {
                    C["checked"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); C["latest"] = v; Store.Save(C);
                    if (!Newer(v, MyVer)) { if (answer != null) answer(true); return; }
                    NewVer = v;
                    if (Store.Str(C, "told-update", "") != v && answer == null)
                    {
                        C["told-update"] = v; Store.Save(C);
                        Balloon(string.Format(T.R("Dayscape {0} is ready – open Dayscape to update"), v));
                    }
                    if (win != null) win.Sync();
                    if (answer != null) answer(true);
                }, null);
            });
        }

        string Pending() { string v = Store.Str(C, "latest", ""); return Newer(v, MyVer) ? v : null; }

        /// <summary>Downloads the new exe next to this one, swaps them (a running exe may be renamed) and restarts.</summary>
        public void Update(Action<int> progress, Action<bool> done)
        {
            string v = NewVer;
            if (Updating || v == null) return;
            Updating = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = false;
                string me = Application.ExecutablePath, fresh = me + ".new";
                try
                {
                    using (var w = Web())
                    using (var src = w.OpenRead("https://github.com/" + Repo + "/releases/download/v" + v + "/Dayscape.exe"))
                    using (var dst = File.Create(fresh))
                    {
                        long total = 0; long.TryParse(w.ResponseHeaders[HttpResponseHeader.ContentLength] ?? "0", out total);
                        var buf = new byte[65536]; long got = 0; int n, last = -1;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, n); got += n;
                            int pc = total > 0 ? (int)(got * 100 / total) : 0;
                            if (pc != last) { last = pc; ui.Post(__ => progress(pc), null); }
                        }
                    }
                    var b = File.ReadAllBytes(fresh);
                    if (b.Length < 1000000 || b[0] != 'M' || b[1] != 'Z') throw new Exception("not an exe");
                    try { File.Delete(me + ".old"); } catch { }
                    File.Move(me, me + ".old");
                    File.Move(fresh, me);
                    ok = true;
                }
                catch { try { File.Delete(fresh); } catch { } }
                ui.Post(__ =>
                {
                    if (!ok) { Updating = false; done(false); return; }
                    Process.Start(me, "--wait");                // waits until this copy has let go, then opens its window
                    tray.Visible = false;
                    ExitThread();
                }, null);
            });
        }

        public bool On { get { return Store.Str(C, "active", "") == "True"; } }
        public bool IsGone;
        bool pending;

        public void Balloon(string text)
        {
            if (!tray.Visible) return;
            tray.BalloonTipTitle = "Dayscape";
            tray.BalloonTipText = text;
            tray.ShowBalloonTip(5000);
        }

        /// <summary>Windows switched light/dark or accent: reopen the window in the new look.</summary>
        void Restyle()
        {
            bool dark = Fluent.Dark;
            if (!Fluent.Load() || win == null || win.IsDisposed) return;
            if (dark == Fluent.Dark)                           // only the accent colour: paint again
            {
                foreach (Form f in Application.OpenForms) f.Invalidate(true);
                return;
            }
            if (win.Settings != null) { win.Settings.Reload(); return; }
            if (win.OwnedForms.Length == 0) Reopen(-1);
        }

        public bool Reopening;
        /// <summary>The window again, in a new look or language. scroll 0+ = with Settings open, scrolled to there.</summary>
        public void Reopen(int scroll)
        {
            if (win == null || win.IsDisposed) return;
            var b = win.Bounds; var st = win.WindowState;
            Reopening = true;
            win.Close();
            Reopening = false;
            var old = tray.ContextMenuStrip; tray.ContextMenuStrip = BuildMenu(); old.Dispose();
            ShowWindow();
            if (win == null) return;
            win.StartPosition = FormStartPosition.Manual;
            win.Bounds = b; win.WindowState = st;
            if (scroll >= 0) win.BeginInvoke((Action)(() => win.OpenSettings(scroll)));
        }

        public bool Opt(string k) { return Store.Str(C, k, k == "tray" || k == "moon" || k == "sun" || k == "each" || k == "lockscreen" ? "True" : "False") == "True"; }

        /// <summary>A setting was changed: save it and let it show at once.</summary>
        public void SetOpt(string k, object v)
        {
            C[k] = v is bool ? ((bool)v ? "True" : "False") : v;
            if (k == "tray") tray.Visible = Opt("tray");
            if (k == "moon" || k == "sun") C[k + "less"] = new object[0];          // the switch is for every screen
            if (k == "accent") Accent(On && Opt(k));
            if (k == "lockscreen" && !Opt(k)) GiveBackLock();
            if (k == "shuffle" && Opt(k) && Store.Str(C, "mode", "dynamic").StartsWith("pic:")) C["mode"] = "dynamic";
            if (k == "shuffle" && Opt(k)) C.Remove("screens");        // it picks for every screen, until you choose one yourself
            Store.Save(C);
            shownKey = null;
            Refresh();
            if (win != null) win.Sync();
        }

        // ---------- accent colour, lock screen: each gives back what you had ----------
        const string Pers = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Desk = @"Control Panel\Desktop";
        static void WriteStyle(int apps, int system)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Pers))
            {
                if (Equals(k.GetValue("AppsUseLightTheme"), apps) && Equals(k.GetValue("SystemUsesLightTheme"), system)) return;
                k.SetValue("AppsUseLightTheme", apps, RegistryValueKind.DWord); k.SetValue("SystemUsesLightTheme", system, RegistryValueKind.DWord);
            }
            Tell();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr res);
        /// <summary>Tell every program that the colours changed.</summary>
        static void Tell()
        {
            ThreadPool.QueueUserWorkItem(_ => { IntPtr x; SendMessageTimeout((IntPtr)0xffff, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 1000, out x); });
        }

        void GiveBackStyle()
        {
            string v = Store.Str(C, "previous_style", "");
            C.Remove("previous_style"); C.Remove("dark_night");
            var p = v.Split(',');
            int a, b;
            if (p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b)) WriteStyle(a, b);
        }

        static readonly string[][] AccentKeys = { new[] { @"Software\Microsoft\Windows\DWM", "AccentColor" }, new[] { @"Software\Microsoft\Windows\DWM", "ColorizationColor" },
            new[] { @"Software\Microsoft\Windows\DWM", "ColorizationAfterglow" }, new[] { @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentPalette" },
            new[] { @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentColorMenu" }, new[] { @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "StartColorMenu" },
            new[] { Desk, "AutoColorization" } };

        /// <summary>Windows itself can take its accent colour from the wallpaper: switch that on, or give back the colour you had.</summary>
        void Accent(bool on)
        {
            object prev;
            if (on)
            {
                if (!C.ContainsKey("previous_accent"))
                    C["previous_accent"] = AccentKeys.Select(a =>
                    {
                        using (var k = Registry.CurrentUser.OpenSubKey(a[0]))
                        {
                            object v = k == null ? null : k.GetValue(a[1]);
                            return (object)(v is byte[] ? "b" + Convert.ToBase64String((byte[])v) : v is int ? "d" + v : "");
                        }
                    }).ToArray();
                using (var k = Registry.CurrentUser.CreateSubKey(Desk)) k.SetValue("AutoColorization", 1, RegistryValueKind.DWord);
            }
            else
            {
                if (!C.TryGetValue("previous_accent", out prev)) return;
                C.Remove("previous_accent");
                var l = ((System.Collections.IEnumerable)prev).Cast<object>().Select(x => Convert.ToString(x)).ToArray();
                for (int i = 0; i < Math.Min(l.Length, AccentKeys.Length); i++)
                    using (var k = Registry.CurrentUser.CreateSubKey(AccentKeys[i][0]))
                    {
                        if (l[i] == "") k.DeleteValue(AccentKeys[i][1], false);
                        else if (l[i][0] == 'b') k.SetValue(AccentKeys[i][1], Convert.FromBase64String(l[i].Substring(1)), RegistryValueKind.Binary);
                        else k.SetValue(AccentKeys[i][1], int.Parse(l[i].Substring(1)), RegistryValueKind.DWord);
                    }
            }
            Tell();
        }

        bool removing;
        void GiveBackLock()
        {
            string old = Store.Str(C, "previous_lock", "");
            bool spot = Store.Str(C, "previous_spotlight", "") == "True", had = C.ContainsKey("previous_lock");
            C.Remove("previous_lock"); C.Remove("previous_spotlight");
            if (!had) return;                                  // never touched it
            if (old == "" || !File.Exists(old) || old.StartsWith(Store.Cache, StringComparison.OrdinalIgnoreCase))       // gone, or our own from last time: Windows' picture
                old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Screen\img100.jpg");
            var t = new Thread(() => { try { LockPic.Set(old); } catch { } if (spot) LockPic.Spotlight = true; });
            t.Start();
            if (removing) t.Join(8000);                        // about to close: it must be done first
        }

        /// <summary>'New theme every day': the same one all day, another tomorrow.</summary>
        string daily; DateTime dailyFor;
        string ThemeId()
        {
            string id = Store.Str(C, "theme", "");
            if (!Opt("shuffle")) return id;
            if (dailyFor == DateTime.Today && daily != null) return daily;
            var all = Store.AllThemes();
            if (all.Count == 0) return id;
            dailyFor = DateTime.Today;
            return daily = all[(int)(DateTime.Today.Ticks / TimeSpan.TicksPerDay % all.Count)].Id;
        }

        /// <summary>Does every screen get its own daily pick?</summary>
        public bool Each { get { return Opt("shuffle") && Opt("each") && Screen.AllScreens.Length > 1; } }

        /// <summary>Do the screens show different landscapes?</summary>
        public bool Differ { get { return Own().Count > 0 || Each; } }

        Dictionary<string, Theme> dailyOn; DateTime dailyOnFor;
        /// <summary>Today's pick for this screen: as far from the others in your list as it can be. The main screen has the usual one.</summary>
        Theme DailyOn(string id)
        {
            if (dailyOn == null || dailyOnFor != DateTime.Today)
            {
                var all = Store.AllThemes();
                var sc = Wall.Screens().OrderBy(x => x.Value.X == 0 && x.Value.Y == 0 ? 0 : 1).Select(x => x.Key).ToList();
                if (all.Count == 0 || sc.Count == 0) return null;
                long day = DateTime.Today.Ticks / TimeSpan.TicksPerDay; int step = Math.Max(1, all.Count / sc.Count);
                dailyOnFor = DateTime.Today;
                dailyOn = sc.Select((x, i) => new { x, i }).ToDictionary(p => p.x, p => all[(int)((day + p.i * step) % all.Count)]);
            }
            Theme t;
            return dailyOn.TryGetValue(id, out t) ? t : null;
        }

        void Later() { ui.Post(_ => { settle.Stop(); settle.Start(); }, null); }

        // ---------- tray ----------
        ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            var open = new ToolStripMenuItem(T.R("Open Dayscape"), null, (s, e) => ShowWindow());
            open.Font = new Font(open.Font, FontStyle.Bold);
            menu.Items.Add(open);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(T.R("Wallpaper")) { Enabled = false });
            miDyn = new ToolStripMenuItem(T.R("Dynamic – follows the sun"), null, (s, e) => SetMode("dynamic"));
            miDay = new ToolStripMenuItem(T.R("Day"), null, (s, e) => SetMode("day"));
            miNight = new ToolStripMenuItem(T.R("Night"), null, (s, e) => SetMode("night"));
            miDyn.ToolTipText = T.R("The picture changes with the sun where you are");
            miDay.ToolTipText = T.R("Keep the brightest picture all day");
            miNight.ToolTipText = T.R("Keep the darkest picture all day");
            menu.Items.AddRange(new ToolStripItem[] { miDyn, miDay, miNight, new ToolStripSeparator() });
            var quit = new ToolStripMenuItem(T.R("Quit"), null, (s, e) => QuitAll());
            quit.ToolTipText = T.R("Closes Dayscape. The wallpaper stays as it is now.");
            menu.Items.Add(quit);
            menu.ShowItemToolTips = true;
            FMenu.Style(menu);
            menu.Opening += (s, e) => SyncMenu();
            return menu;
        }

        void BuildTray()
        {
            tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "Dayscape", ContextMenuStrip = BuildMenu(), Visible = Opt("tray") };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
        }

        void SyncMenu()
        {
            string m = Store.Str(C, "mode", "dynamic");
            miDyn.Checked = m == "dynamic"; miDay.Checked = m == "day"; miNight.Checked = m == "night";
            foreach (var mi in new[] { miDyn, miDay, miNight }) mi.Enabled = On;
        }

        public void ShowWindow()
        {
            if (win == null || win.IsDisposed)
            {
                win = new MainForm(this);
                win.FormClosed += (s, e) => { win = null; Trim(); };
                win.Show();
            }
            if (win.WindowState == FormWindowState.Minimized) win.WindowState = FormWindowState.Normal;
            win.Activate();
        }

        /// <summary>The picture for a non-dynamic mode: "day", "night" or "pic:N" (one picture kept all day). "pic:N@M" = stopped with the slider
        /// at minute M; the number then has that night's moon in it, before it is shared between screens.</summary>
        public static int Fixed(Theme t, string mode)
        {
            int d, n; t.DayNight(out d, out n);
            if (mode.StartsWith("pic:")) { int k; if (int.TryParse(mode.Substring(4).Split('@')[0], out k) && k >= 0 && k % 1000 < t.Count) return t.Moon != null ? k : k % 1000; return d; }
            return mode == "night" ? n : d;
        }

        /// <summary>The minute the slider was stopped at, -1 when it wasn't.</summary>
        public static int StoppedAt(string mode) { int m, i = mode.IndexOf('@'); return i > 0 && mode.StartsWith("pic:") && int.TryParse(mode.Substring(i + 1), out m) ? m : -1; }

        /// <summary>Keep one picture of a theme all day (turns Dayscape on with that theme if needed).</summary>
        public void Keep(Theme t, int pic, string on = null, int minute = -1)
        {
            string how = "pic:" + pic + (minute >= 0 ? "@" + minute : "");
            if (on != null)
            {
                string m = Store.Str(C, "mode", "dynamic");
                if (m == "day" || m == "night") C["mode"] = "dynamic";
                UseOn(on, t, "|" + how); return;
            }
            if (!On || CurrentTheme() == null || CurrentTheme().Id != t.Id) Use(t);
            SetMode(how);
        }

        public void SetMode(string m)
        {
            C["mode"] = m;
            Store.Save(C);
            shownKey = null;
            Refresh();
            if (win != null) win.Sync();
        }

        // ---------- turning on and off ----------
        public void Use(Theme t)
        {
            C.Remove("screens");                                             // the same on every screen
            Activate(t);
        }

        void Activate(Theme t)
        {
            off = false;
            if (!On)
            {
                C["previous"] = Wall.Current().Select(x => (object)new[] { x[0], x[0] == "position" ? x[1] : Wall.Keep(x[1]) }).ToArray();
                Store.Autostart = true;
            }
            C["theme"] = t.Id;
            if (Opt("shuffle") && ThemeId() != t.Id) C["shuffle"] = "False";     // choosing one yourself beats the daily pick
            C["active"] = "True";
            if (Opt("accent")) Accent(true);
            C["mode"] = "dynamic";
            Store.Save(C);
            plan = null; shownKey = null;
            Refresh();
        }

        // ---------- a landscape of its own for a screen ----------
        /// <summary>Screens with their own: Windows' name for the screen -> theme, or "theme|pic:N" when one picture is kept.</summary>
        public Dictionary<string, object> Own()
        {
            object o;
            return C.TryGetValue("screens", out o) && o is Dictionary<string, object> ? (Dictionary<string, object>)o : new Dictionary<string, object>();
        }

        public void UseOn(string id, Theme t, string kept = "")
        {
            var own = new Dictionary<string, object>(Own());
            if (Alone().Contains(id)) LeaveAlone(id, false);
            if (CurrentTheme() == null || !On) { Activate(CurrentTheme() ?? t); }
            own[id] = t.Id + kept;
            C["screens"] = own;
            Store.Save(C);
            shownKey = null;
            Refresh();
        }

        /// <summary>What a screen shows: its theme and how ("dynamic", "day", "night" or "pic:N").</summary>
        public Theme ThemeOn(string id, out string mode)
        {
            mode = Store.Str(C, "mode", "dynamic");
            object v;
            if (id == null || !Own().TryGetValue(id, out v)) return (id != null && Each ? DailyOn(id) : null) ?? CurrentTheme();
            var part = Convert.ToString(v).Split('|');
            Theme t;
            if (!known.TryGetValue(part[0], out t)) known[part[0]] = t = Store.AllThemes().FirstOrDefault(x => x.Id == part[0]);
            if (t == null) return CurrentTheme();                             // removed since: the same as the others
            if (mode == "dynamic" || mode.StartsWith("pic:")) mode = part.Length > 1 ? part[1] : "dynamic";
            return t;
        }
        readonly Dictionary<string, Theme> known = new Dictionary<string, Theme>();
        readonly Dictionary<string, Plan> plans = new Dictionary<string, Plan>();

        /// <summary>A kept picture on this screen (or on all of them) is let go: it follows the sun again.</summary>
        public void Release(string id)
        {
            object v; string all = Store.Str(C, "mode", "dynamic");
            if (id == null || all == "day" || all == "night") { SetMode("dynamic"); if (id == null) return; }
            if (!Own().TryGetValue(id, out v)) { string how; if (all.StartsWith("pic:")) UseOn(id, ThemeOn(id, out how)); else { shownKey = null; Refresh(); } return; }      // the others stay stopped
            Own()[id] = Convert.ToString(v).Split('|')[0];
            Store.Save(C); shownKey = null; Refresh();
        }

        /// <summary>A landscape got more pictures, so they have new numbers: what was stopped at one stays at the same light.</summary>
        public void Renumber(string themeId, List<string> was, List<string> now)
        {
            Func<string, string> move = how =>
            {
                if (!how.StartsWith("pic:")) return how;
                var part = how.Substring(4).Split('@'); long n;
                if (!long.TryParse(part[0], out n)) return "dynamic";
                int i = (int)(n % 1000), k = i < was.Count ? now.IndexOf(was[i]) : -1;
                return k < 0 ? "dynamic" : "pic:" + (n - i + k) + (part.Length > 1 ? "@" + part[1] : "");
            };
            var cur = CurrentTheme();
            if (cur != null && cur.Id == themeId) C["mode"] = move(Store.Str(C, "mode", "dynamic"));
            var own = Own();
            foreach (var x in own.ToList())
            {
                var part = Convert.ToString(x.Value).Split('|');
                if (part[0] == themeId && part.Length > 1) { string how = move(part[1]); own[x.Key] = how == "dynamic" ? themeId : themeId + "|" + how; }
            }
            Store.Save(C); shownKey = null;
        }
        /// <summary>New pictures came in without the window: on the screen with them.</summary>
        public void Renewed() { shownKey = null; if (On) Refresh(); Trim(); Renew(); }

        /// <summary>A theme is about to be removed: no screen may keep pointing at it.</summary>
        public void Forget(string themeId)
        {
            var own = Own();
            foreach (var k in own.Where(x => Convert.ToString(x.Value).Split('|')[0] == themeId).Select(x => x.Key).ToList()) own.Remove(k);
            Store.Save(C); shownKey = null; Refresh();
        }

        // ---------- the sun, per screen: chosen like the moon ----------
        List<string> Sunless() { object o; return C.TryGetValue("sunless", out o) && o is object[] ? ((object[])o).Select(x => Convert.ToString(x)).ToList() : new List<string>(); }
        public bool SunOn(string id) { return Opt("sun") && (id == null || !Sunless().Contains(id)); }
        public void SetSun(string id, bool on)
        {
            var all = Wall.Screens().Select(x => x.Key).ToList();
            var off = all.Where(x => x == id ? !on : !SunOn(x)).ToList();
            bool any = off.Count < all.Count;
            C["sun"] = any ? "True" : "False"; C["sunless"] = any ? off.Cast<object>().ToArray() : new object[0];
            Store.Save(C);
            shownKey = null;
            Refresh();
            if (win != null) win.Sync();
        }

        // ---------- the moon, per screen ----------
        List<string> Moonless() { object o; return C.TryGetValue("moonless", out o) && o is object[] ? ((object[])o).Select(x => Convert.ToString(x)).ToList() : new List<string>(); }

        /// <summary>Does this screen show the moon? The switch in Settings is for all of them, right-click a screen for just that one.</summary>
        public bool MoonOn(string id) { return Opt("moon") && (id == null || !Moonless().Contains(id)); }

        /// <summary>Show or hide the moon on one screen, the others stay as they are.</summary>
        public void SetMoon(string id, bool on)
        {
            var all = Wall.Screens().Select(x => x.Key).ToList();
            var off = all.Where(x => x == id ? !on : !MoonOn(x)).ToList();
            bool any = off.Count < all.Count;                         // hidden on every screen = switched off
            C["moon"] = any ? "True" : "False"; C["moonless"] = any ? off.Cast<object>().ToArray() : new object[0];
            Store.Save(C);
            shownKey = null;
            Refresh();
            if (win != null) win.Sync();
        }

        // ---------- screens left alone ----------
        List<string> alone;                       // read when a picture is ready, not when it was begun: you may have chosen since
        public List<string> Alone()
        {
            object o;
            return C.TryGetValue("alone", out o) && o is object[] ? ((object[])o).Select(x => Convert.ToString(x)).ToList() : new List<string>();
        }

        /// <summary>The wallpapers from before Dayscape: { screen, picture }.</summary>
        List<string[]> Before()
        {
            object o;
            return C.TryGetValue("previous", out o) && o is object[] ? ((object[])o).Select(p => ((object[])p).Select(x => Convert.ToString(x)).ToArray()).ToList() : new List<string[]>();
        }

        /// <summary>This screen keeps its own wallpaper (and gets it back now) – or follows the sun again.</summary>
        public void LeaveAlone(string id, bool on)
        {
            var list = Alone(); list.Remove(id);
            if (on) list.Add(id);
            lock (gate)
            {
                if (On)
                {
                    var old = Before();
                    if (on)                                                 // plugged in later: the same one your other screen had
                    {
                        var had = old.FirstOrDefault(x => x[0] == id) ?? old.FirstOrDefault(x => x[0] != "position");
                        if (had != null) Wall.Restore(new List<string[]> { new[] { id, had[1] } });
                    }
                    else                                                    // what it shows now is what Quit gives back later
                    {
                        var now = Wall.Current().Where(x => x[0] == id && !x[1].StartsWith(Store.Data, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (now.Count > 0) C["previous"] = old.Where(x => x[0] != id).Concat(now.Select(x => new[] { x[0], Wall.Keep(x[1]) })).Select(x => (object)x).ToArray();
                    }
                }
                C["alone"] = list.Select(x => (object)x).ToArray();
                alone = list;
            }
            Store.Save(C);
            shownKey = null;
            Refresh();
        }

        public void TurnOff()
        {
            timer.Stop();
            lock (gate) off = true;
            object prev;
            if (C.TryGetValue("previous", out prev) && prev is object[])
                Wall.Restore(Before().Where(x => !alone.Contains(x[0])).ToList());       // those left alone have the one you want already
            else if (On)                                       // no note of what you had: never leave a picture that is about to go
                Wall.Restore(Wall.Current().Where(x => x[0] != "position" && Wall.Keep(x[1]) == Wall.Win0).Select(x => new[] { x[0], Wall.Win0 }).ToList());
            C.Remove("previous");
            GiveBackStyle(); Accent(false); GiveBackLock();
            C["active"] = "False";
            Store.Save(C);
            Store.Autostart = false;
            shownKey = null;
        }

        /// <summary>Only closes the app: the wallpaper stays. Dayscape itself is turned off in Settings.</summary>
        void QuitAll()
        {
            timer.Stop();
            tray.Visible = false;
            if (win != null) win.Close();
            ExitThread();
        }

        public void Uninstall()
        {
            removing = true;
            TurnOff();
            tray.Visible = false;
            try { File.Delete(Store.StartMenu); } catch { }
            try { File.Delete(Store.Desktop); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(Store.UnKey, false); } catch { }
            Import.TryDelete(Store.Data);
            // the exe can't delete itself while running: a tiny delayed clean-up does it
            string me = Path.GetDirectoryName(Application.ExecutablePath);
            if (me.Equals(Store.Home, StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + me + "\"")
                { CreateNoWindow = true, UseShellExecute = false });
            ExitThread();
        }

        // ---------- the clock ----------
        public Theme CurrentTheme()
        {
            string id = ThemeId();
            if (theme != null && theme.Id == id) return theme;
            DateTime at = Directory.Exists(Store.Themes) ? Directory.GetLastWriteTimeUtc(Store.Themes) : DateTime.MinValue;
            if (theme == null && missing == id && missedAt == at) return null;          // looked for it already, and no landscape has come or gone since
            theme = Store.AllThemes().FirstOrDefault(x => x.Id == id); plan = null;
            missing = theme == null ? id : null; missedAt = at;
            return theme;
        }
        string missing; DateTime missedAt;

        public City Place()
        {
            var name = Store.Str(C, "city", "");
            if (name == "")
            {
                var g = Cities.Guess();
                C["city"] = g.ToString(); C["lat"] = g.Lat; C["lon"] = g.Lon;
                try { Store.Save(C); } catch { }
                return g;
            }
            return new City { Name = name.Split(',')[0], Country = "", Lat = Store.Num(C, "lat", 51.5), Lon = Store.Num(C, "lon", 0) };
        }

        public int Cap()
        {
            switch (Store.Str(C, "fade", "slow")) { case "medium": return 1200; case "quick": return 3; default: return 3600; }
        }

        public Plan PlanFor(Theme t, DateTime day0)
        {
            var p = Place();
            return Plan.Make(t, p.Lat, p.Lon, day0);
        }

        public void Refresh()
        {
            theme = null; plan = null; daily = null; dailyOn = null;
            known.Clear(); plans.Clear();
            hurry = true;
            Tick();
        }

        /// <summary>Show the right picture now, then sleep until the next change.</summary>
        void Tick()
        {
            timer.Stop();
            if (!On) return;
            var t = CurrentTheme();
            if (t == null) return;
            var now = DateTime.Now;
            if (plan == null || !plan.Fits(now.Date)) { plan = PlanFor(t, now.Date); plans.Clear(); }
            double sec = (now - now.Date).TotalSeconds;
            var jobs = new List<Job>();
            string mode;
            var there = Wall.Screens(); var shares = new Dictionary<string, int[]>();
            if (there.Count > 1) shares = Moon.Shares(there.Where(x => !alone.Contains(x.Key) && MoonOn(x.Key)).Select(x => { string how; var th = ThemeOn(x.Key, out how); return Tuple.Create(x.Key, x.Value, th.Moon != null && th.IsLight && (how == "dynamic" || Fixed(th, how) >= 1000) ? th.Id : null); }).Where(x => x.Item3 != null));
            if (!Differ && Moonless().Count == 0 && Sunless().Count == 0 && shares.Count == 0) jobs.Add(new Job { T = ThemeOn(null, out mode), Mode = mode, Moon = MoonOn(null), Sun = SunOn(null) });
            else
                foreach (var sc in there.OrderBy(x => x.Value.X == 0 && x.Value.Y == 0 ? 0 : 1))       // the main one first: the lock screen follows it
                {
                    if (alone.Contains(sc.Key)) continue;
                    var th = ThemeOn(sc.Key, out mode);
                    int[] part; shares.TryGetValue(sc.Key, out part);
                    var same = jobs.FirstOrDefault(x => x.T.Id == th.Id && x.Mode == mode && x.Moon == MoonOn(sc.Key) && x.Sun == SunOn(sc.Key) && x.Part == null && part == null);
                    if (same == null) jobs.Add(same = new Job { T = th, Mode = mode, Moon = MoonOn(sc.Key), Sun = SunOn(sc.Key), Part = part, On = new List<string>() });
                    same.On.Add(sc.Key);
                }
            double wait = 86400 - sec + 5;                            // midnight: a new day, new times
            foreach (var x in jobs)
            {
                Plan p;
                if (x.T.Id == t.Id) p = plan;
                else if (!plans.TryGetValue(x.T.Id, out p)) plans[x.T.Id] = p = PlanFor(x.T, now.Date);
                wait = Math.Min(wait, Moment(x, p, sec));
                if (!x.Moon) { x.A %= 1000; if (x.B >= 0) x.B %= 1000; if (x.B == x.A) x.B = -1; }
                else if (x.Part != null) { x.A = Moon.Share(x.A, x.Part); if (x.B >= 0) x.B = Moon.Share(x.B, x.Part); if (x.B == x.A) x.B = -1; }
                if (x.T.Shine != null && !x.Sun) { x.A += Theme.NoSun; if (x.B >= 0) x.B += Theme.NoSun; }
            }
            hurry = false;
            if (jobs.Count > 0) Show(jobs);
            // never longer than ten minutes: many laptops don't tell that they have slept, and a timer stands still meanwhile
            timer.Interval = (int)Math.Max(1000, Math.Min(600000, wait * 1000));
            timer.Start();
        }

        int tries;
        bool hurry;                               // you just chose something: one whole picture at once, the exact mix a few seconds later

        /// <summary>One wallpaper to make, and the screens it is for (null = all).</summary>
        class Job { public Theme T; public string Mode; public bool Moon, Sun; public int[] Part; public int A, B = -1; public double F; public List<string> On; public string Path, Pa, Pb; }

        /// <summary>Works out the picture for right now. Returns the seconds until the next change.</summary>
        double Moment(Job x, Plan p, double sec)
        {
            if (x.Mode != "dynamic") { x.A = Fixed(x.T, x.Mode); return 86400; }
            double fs, fl;
            p.At(sec, Cap(), out x.A, out x.B, out x.F, out fs, out fl);
            if (hurry && x.B >= 0 && fl > 30)
            {
                if (x.F >= 0.5) x.A = x.B;
                x.B = -1;
                return 4;
            }
            if (x.B >= 0 && fl > 30)
            {
                int steps = Math.Max(2, Math.Min(24, (int)(fl / (x.T.IsLight ? 180 : 90))));
                int k = Math.Min(steps - 1, (int)(x.F * steps));
                x.F = (k + 1) / (double)(steps + 1);
                return fs + (k + 1) * fl / steps - sec;
            }
            if (x.B >= 0) { x.A = x.B; x.B = -1; }
            return p.NextFade(sec, Cap()) - sec;
        }

        void Show(List<Job> jobs)
        {
            string key = string.Join(";", jobs.Select(x => x.T.Id + ":" + x.A + ":" + x.B + ":" + x.F.ToString("0.000", CultureInfo.InvariantCulture) + ":" + (x.On == null ? "" : string.Join(",", x.On))));
            if (key == shownKey) return;
            if (busy) { pending = true; return; }
            shownKey = key;
            busy = true;
            string q = Store.Str(C, "quality", "screen");
            bool lockToo = Opt("lockscreen"), first = !C.ContainsKey("previous_lock");
            // opening big pictures takes a moment – do it quietly in the background
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string oldLock = null; bool ok = true, spot = false;
                frameFlip ^= 1;
                try
                {
                    Directory.CreateDirectory(Store.Cache);
                    for (int n = 0; n < jobs.Count; n++)
                    {
                        var x = jobs[n];
                        x.Path = x.Pa = Fit(x.T, x.A, q);
                        if (x.B >= 0)
                        {
                            x.Pb = Fit(x.T, x.B, q);
                            using (var A = Pics.Open(x.Pa))
                            using (var B = Pics.Open(x.Pb))
                            using (var m = Pics.Mix(A, B, x.F, A.Width, A.Height))
                            {
                                x.Path = Path.Combine(Store.Cache, "frame-" + frameFlip + (n == 0 ? "" : "-" + n) + ".jpg");
                                Pics.SaveJpg(m, x.Path, 92);
                            }
                        }
                        lock (gate) if (!off && !Wall.Set(x.Path, alone, x.On)) ok = false;
                    }
                    if (lockToo) try { if (first) { spot = LockPic.Spotlight; oldLock = LockPic.Get(); } LockPic.Try(jobs[0].Path); } catch { LockPic.Refused = true; }
                }
                catch { ok = false; }
                ui.Post(__ =>
                {
                    busy = false; Veil.Leave();                    // Windows shows it itself from here
                    if (!On) { pending = false; return; }          // turned off meanwhile: your old wallpaper stays
                    if (ok)
                    {
                        foreach (var old in Directory.GetFiles(Store.Cache, "fit-*.jpg")) if (!jobs.Any(x => x.Pa == old || x.Pb == old)) try { File.Delete(old); } catch { }
                        if (jobs.Count == 1) foreach (var old in Directory.GetFiles(Store.Cache, "frame-?-*.jpg")) try { File.Delete(old); } catch { }
                    }
                    else shownKey = null;
                    if (ok) tries = 0; else if (++tries <= 8) { settle.Stop(); settle.Interval = Math.Min(60000, 4000 * tries); settle.Start(); }      // the desktop wasn't ready: again soon, not at the next picture
                    if (oldLock != null) { C["previous_lock"] = oldLock; if (spot) C["previous_spotlight"] = "True"; Store.Save(C); }
                    if (win == null) Trim();                       // with the window open, speed matters more
                    if (pending) { pending = false; Tick(); }
                }, null);
            });
        }

        // ---------- the desktop follows the slider ----------
        public class Frame { public string Id, A, B; public double F, Shape; }
        List<Frame> liveNext; bool living; readonly object liveLock = new object();
        /// <summary>These pictures on these screens at once, made from the small ones: quick enough to follow your hand. Only the newest is
        /// worth making. The sharp one comes when you let go.</summary>
        public void Live(List<Frame> next)
        {
            if (!On || next.Count == 0) return;
            lock (liveLock) { liveNext = next; if (living) return; living = true; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                while (true)
                {
                    List<Frame> now;
                    lock (liveLock) { now = liveNext; liveNext = null; if (now == null) { living = false; return; } }
                    try { Veil.Show(now); } catch { }
                }
            });
        }

        /// <summary>The picture at your screen's size, kept while it is in use: an 8K picture is opened once, not at every step of a fade.</summary>
        static string Fit(Theme t, int i, string q)
        {
            string src = t.Img(i);
            bool shine = t.Shines(i), moon = t.Mooned(i);
            if (shine || moon)                                        // the same with the sun or tonight's moon in it
            {
                string plain = Fit(t, i % 1000 + (t.Shine != null ? Theme.NoSun : 0), q), sky = Path.Combine(Store.Cache, "fit-" + (plain + "|" + i + "|" + File.GetLastWriteTimeUtc(src).Ticks).GetHashCode().ToString("x8") + "m.jpg");
                if (File.Exists(sky)) return sky;
                using (var bm = Pics.Open(plain))
                {
                    var sc = Screen.AllScreens.Select(s => s.Bounds).OrderBy(r => r.Width * r.Height).Last();
                    float vw = Math.Min(bm.Width, bm.Height * sc.Width / (float)sc.Height), vh = Math.Min(bm.Height, bm.Width * sc.Height / (float)sc.Width);    // the part the screen shows
                    if (shine) SunArt.Draw(bm, t.Light[i % 1000], t.Shine, t.Mask, new RectangleF(0, 0, bm.Width, bm.Height));
                    if (moon) using (var g = Graphics.FromImage(bm)) Moon.Draw(bm, g, i, t.Moon, new RectangleF(0, 0, bm.Width, bm.Height), new RectangleF((bm.Width - vw) / 2, (bm.Height - vh) / 2, vw, vh));
                    Pics.SaveJpg(bm, sky + ".part", 96);
                }
                File.Move(sky + ".part", sky);
                return sky;
            }
            if (q == "max") return src;
            var big = Screen.AllScreens.Select(s => s.Bounds).OrderBy(r => r.Width * r.Height).Last();
            string out_ = Path.Combine(Store.Cache, "fit-" + (t.Id + "|" + i + "|" + q + "|" + big.Width + "x" + big.Height + "|" + File.GetLastWriteTimeUtc(src).Ticks).GetHashCode().ToString("x8") + ".jpg");
            if (File.Exists(out_)) return out_;
            string part = out_ + ".part";
            using (var ms = new MemoryStream(File.ReadAllBytes(src)))
            {
                // Windows' newer picture reader only unpacks what the screen needs: many times quicker than opening all of an 8K picture
                var f = System.Windows.Media.Imaging.BitmapDecoder.Create(ms, System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation, System.Windows.Media.Imaging.BitmapCacheOption.None).Frames[0];
                int h; double s_ = int.TryParse(q, out h) ? h / (double)f.PixelHeight : Math.Max(big.Width / (double)f.PixelWidth, big.Height / (double)f.PixelHeight);
                if (s_ >= 1) return src;
                int w = (int)Math.Round(f.PixelWidth * s_);
                ms.Position = 0;
                var b = new System.Windows.Media.Imaging.BitmapImage();
                b.BeginInit();
                b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                b.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile;
                b.DecodePixelWidth = w;
                b.StreamSource = ms;
                b.EndInit();
                b.Freeze();
                var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 96 };
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
                using (var o = File.Create(part)) enc.Save(o);
            }
            File.Move(part, out_);
            return out_;
        }

        [DllImport("psapi.dll")] static extern int EmptyWorkingSet(IntPtr h);

        /// <summary>Give memory back after big pictures – the helper should be nearly invisible.</summary>
        public static void Trim()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            try { EmptyWorkingSet(Process.GetCurrentProcess().Handle); } catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { Veil.Close(); tray.Dispose(); timer.Dispose(); settle.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // ---------------------------------------------------------------- the window
    /// <summary>Write and send, right here – no account needed. What is sent along is shown in the window.</summary>
    class FeedbackForm : Form
    {
        public FeedbackForm()
        {
            Text = T.R("Feedback"); Font = Fluent.UI(10f); BackColor = Fluent.Bg; ForeColor = Fluent.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.None;
            Fluent.Window(this);
            int W = D.P(460), m = D.P(22);
            string info = "Dayscape " + Engine.MyVer + " · Windows " + (Environment.OSVersion.Version.Build >= 22000 ? "11" : "10") + " (" + Environment.OSVersion.Version.Build + ")";
            var ask = new Label { Text = T.R("What is good, what is wrong, or what do you miss?"), AutoSize = true, MaximumSize = new Size(W - 2 * m, 0), Location = new Point(m, D.P(18)) };
            Color field = Fluent.Dark ? Color.FromArgb(45, 45, 45) : Color.White;
            var text = new TextBox { Multiline = true, AcceptsReturn = true, MaxLength = 5000, BorderStyle = BorderStyle.FixedSingle, BackColor = field, ForeColor = Fluent.Text,
                                     ScrollBars = ScrollBars.None, Bounds = new Rectangle(m, D.P(62), W - 2 * m, D.P(130)) };
            var l2 = new Label { Text = T.R("Email or Discord, if you want an answer (optional)"), AutoSize = true, MaximumSize = new Size(W - 2 * m, 0), Location = new Point(m, D.P(204)) };
            var who = new TextBox { MaxLength = 200, BorderStyle = BorderStyle.FixedSingle, BackColor = field, ForeColor = Fluent.Text, Bounds = new Rectangle(m, D.P(246), W - 2 * m, D.P(28)) };
            var also = new Label { Text = string.Format(T.R("Also sent: {0}"), info), AutoSize = true, MaximumSize = new Size(W - 2 * m, 0), ForeColor = Fluent.Sub, Location = new Point(m, D.P(284)) };
            var say = new Label { AutoSize = true, MaximumSize = new Size(W - 2 * m - D.P(130), 0), Location = new Point(m, D.P(336)) };
            var send = new FButton { Text = T.R("Send"), Kind = FButton.K.Accent, BackColor = Fluent.Bg, Enabled = false }.Fit();
            send.Location = new Point(W - m - send.Width, D.P(332));
            text.TextChanged += (s, a) => send.Enabled = text.Text.Trim() != "";
            var ui = SynchronizationContext.Current;
            bool sent = false;
            send.Click += (s, a) =>
            {
                if (sent) { Close(); return; }
                send.Enabled = false; say.Text = "";
                var v = new System.Collections.Specialized.NameValueCollection();
                var part = new[] { text.Text.Trim(), who.Text.Trim(), info };
                for (int i = 0; i < 3; i++) v[Engine.FeedbackFields[i]] = part[i];
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    bool ok = true;
                    try { using (var w = Engine.Web()) w.UploadValues(Engine.FeedbackUrl, v); } catch { ok = false; }
                    ui.Post(__ =>
                    {
                        if (IsDisposed) return;
                        sent = ok; send.Enabled = true;
                        say.Text = T.R(ok ? "Thank you! Your feedback has been sent" : "Couldn't send – check your internet connection");
                        if (ok) { send.Text = "OK"; text.Enabled = who.Enabled = false; }
                    }, null);
                });
            };
            KeyPreview = true;
            KeyDown += (s, a) => { if (a.KeyCode == Keys.Escape) Close(); };
            Controls.AddRange(new Control[] { ask, text, l2, who, also, say, send });
            ClientSize = new Size(W, D.P(384));
        }
    }

    /// <summary>Counts softly from 0 to 1 in 0.4 s and repaints its control on the way.</summary>
    class Glide : IDisposable
    {
        readonly Control c; readonly System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 15 };
        readonly Stopwatch w = new Stopwatch(); readonly Action end;
        public Glide(Control c, Action end)
        {
            this.c = c; this.end = end;
            t.Tick += (s, e) => { if (w.ElapsedMilliseconds >= 400) { t.Stop(); w.Reset(); on = false; if (this.end != null) this.end(); } c.Invalidate(); };
        }
        bool on;
        public void Start() { on = true; w.Reset(); t.Start(); }
        public bool On { get { return on; } }
        /// <summary>The clock starts when the first step is painted: a slow start takes nothing away from the fade.</summary>
        public double F { get { if (!on) return 1; if (!w.IsRunning) w.Start(); double x = Math.Min(1, w.Elapsed.TotalMilliseconds / 400); return x * x * (3 - 2 * x); } }
        public void Dispose() { t.Dispose(); }
    }

    class Preview : Control
    {
        // what stood here before another landscape or time was chosen, and what comes: both ready-made, so Windows only has to blend them
        IntPtr was, then; Size of; Glide glide; DateTime jumped;
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int x2, int y2, int how);
        [DllImport("msimg32.dll")] static extern bool AlphaBlend(IntPtr to, int x, int y, int w, int h, IntPtr from, int x2, int y2, int w2, int h2, int how);
        static void Drop(ref IntPtr p) { if (p != IntPtr.Zero) DeleteObject(p); p = IntPtr.Zero; }
        /// <summary>Everything as it looks now, as a bitmap Windows can blend.</summary>
        IntPtr Photo(Action<Graphics> how) { using (var b = new Bitmap(Width, Height, PixelFormat.Format32bppRgb)) { using (var g = Graphics.FromImage(b)) how(g); return b.GetHbitmap(); } }

        // While the day plays or the slider moves, each picture is drawn once with its shadows and its light, and Windows only mixes two finished ones.
        class Still { public object[] Pics; public string Rest; public IntPtr Bmp; }
        readonly List<Still> stills = new List<Still>();
        /// <summary>The day is playing, or the slider is being moved.</summary>
        public bool Moving;
        void NoStills() { foreach (var s in stills) DeleteObject(s.Bmp); stills.Clear(); }
        static bool Fades(Mon m) { return m.Over != null && m.Alpha > 0; }
        /// <summary>Do all the screens fade at the same pace? Different landscapes may not.</summary>
        bool OnePace(out double f)
        {
            f = 0; bool any = false;
            foreach (var m in Mons) { if (m.Pic == null) return false; if (!Fades(m)) continue; if (any && Math.Abs(m.Alpha - f) > 0.002) return false; f = m.Alpha; any = true; }
            return Mons.Count > 0 && Width > 8 && Height > 8;
        }
        IntPtr Finished(bool next)
        {
            var pics = Mons.Select(m => (object)(next && Fades(m) ? m.Over : m.Pic)).ToArray();
            string rest = Width + "x" + Height + "|" + string.Join(";", Mons.Select(m => m.At + "" + m.Alone + (m == hover))) + (Mons.Count > 1 ? Chosen + Fluent.Accent.ToArgb() : "");
            var old = stills.FirstOrDefault(s => s.Rest == rest && s.Pics.SequenceEqual(pics));
            if (old != null) { stills.Remove(old); stills.Add(old); return old.Bmp; }
            while (stills.Count >= 3) { DeleteObject(stills[0].Bmp); stills.RemoveAt(0); }
            var now = Mons.Select(Look).ToList();
            try
            {
                foreach (var m in Mons) { if (next && Fades(m)) { m.Pic = m.Over; m.Soft = m.SoftOver; } m.Over = m.SoftOver = null; m.Alpha = 0; }
                var made = new Still { Pics = pics, Rest = rest, Bmp = Photo(Body) };
                stills.Add(made); return made.Bmp;
            }
            finally { Wear(now); }
        }
        void Mix(Graphics g, IntPtr a, IntPtr b, double f)
        {
            IntPtr to = g.GetHdc(), dc = CreateCompatibleDC(to);
            try
            {
                var o = SelectObject(dc, a);
                BitBlt(to, 0, 0, Width, Height, dc, 0, 0, 0x00CC0020);
                if (b != IntPtr.Zero) { SelectObject(dc, b); AlphaBlend(to, 0, 0, Width, Height, dc, 0, 0, Width, Height, (int)Math.Round(f * 255) << 16); }
                SelectObject(dc, o);
            }
            finally { DeleteDC(dc); g.ReleaseHdc(to); }
        }
        static readonly Func<Mon, object[]> Look = m => new object[] { m.Pic, m.Over, m.Soft, m.SoftOver, m.Alpha };
        /// <summary>Changes the pictures. Going on to the next one is seamless; anything else fades in over what was there.</summary>
        public void Change(Action put, bool straight = false)
        {
            var old = Mons.Select(Look).ToList();
            put();
            Drop(ref then);
            bool jump = false;
            for (int i = 0; i < Mons.Count && i < old.Count; i++)
            {
                object a = old[i][0], b = old[i][1]; var m = Mons[i];
                if (a != null && m.Pic != null && m.Pic != a && m.Pic != b && (m.Over == null || (m.Over != a && m.Over != b))) jump = true;
            }
            if (!jump) return;
            bool quick = (DateTime.UtcNow - jumped).TotalMilliseconds < 120;      // dragging: straight to the picture
            jumped = DateTime.UtcNow;
            if (straight) { if (glide != null && glide.On) { Drop(ref was); Drop(ref then); } return; }
            if (quick || !Visible || Width < 9 || Height < 9) return;
            var now = Mons.Select(Look).ToList();
            IntPtr before;
            try { Wear(old); before = Photo(Draw); }
            catch { return; }
            finally { Wear(now); }
            Drop(ref was);
            was = before; of = Size;
            if (glide == null) glide = new Glide(this, () => { Drop(ref was); Drop(ref then); });
            glide.Start();
        }
        void Wear(List<object[]> l) { for (int i = 0; i < Mons.Count && i < l.Count; i++) { var m = Mons[i]; m.Pic = (Image)l[i][0]; m.Over = (Image)l[i][1]; m.Soft = (Image)l[i][2]; m.SoftOver = (Image)l[i][3]; m.Alpha = (double)l[i][4]; } }
        protected override void Dispose(bool disposing) { if (disposing) { if (glide != null) glide.Dispose(); Drop(ref was); Drop(ref then); NoStills(); } base.Dispose(disposing); }

        /// <summary>One of your screens: where it stands, and the pictures on it (they belong to the window's cache).</summary>
        public class Mon { public string Id, Name = ""; public Rectangle Real, At; public Image Pic, Over, Soft, SoftOver; public string A, B; public double Alpha; public bool Alone; public string Own; }
        public List<Mon> Mons = new List<Mon>();
        public string Big = "", SmallText = "", Chosen;          // Chosen: the screen you are choosing for (null = all)
        public event Action<Mon, MouseEventArgs> Hit;
        Mon hover; bool row;
        static readonly int Edge = D.P(5), Gap = D.P(26), Top0 = D.P(16), Foot = D.P(54);
        public Preview() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }

        /// <summary>Side by side on their stands; above each other just as they are on your desk.</summary>
        public void Place()
        {
            if (Mons.Count == 0) return;
            var by = Mons.OrderBy(x => x.Real.X).ToList();
            row = by.Zip(by.Skip(1), (a, b) => a.Real.Right <= b.Real.Left + 8).All(x => x);
            double w = Math.Max(60, Width - D.P(48)), h = Math.Max(40, Height - Top0 - Foot);
            if (row)
            {
                double sum = by.Sum(x => (double)x.Real.Width), gaps = Gap * (by.Count - 1), f = Math.Min((w - gaps) / sum, h / by.Max(x => x.Real.Height)), left = (Width - gaps - f * sum) / 2;
                foreach (var m in by)
                {
                    int mw = (int)(m.Real.Width * f), mh = (int)(m.Real.Height * f);
                    m.At = new Rectangle((int)left, Top0 + (int)h - mh, mw, mh);
                    left += m.Real.Width * f + Gap;
                }
            }
            else
            {
                var all = Mons.Select(x => x.Real).Aggregate(Rectangle.Union);
                double f = Math.Min(w / all.Width, h / all.Height), ox = (Width - all.Width * f) / 2, oy = Top0 + (h - all.Height * f) / 2;
                foreach (var m in Mons) m.At = new Rectangle((int)(ox + (m.Real.X - all.X) * f) + 3, (int)(oy + (m.Real.Y - all.Y) * f) + 3, (int)(m.Real.Width * f) - 6, (int)(m.Real.Height * f) - 6);
            }
        }
        public static Rectangle Glass(Mon m) { var r = Rectangle.Inflate(m.At, -Edge, -Edge); r.Width = Math.Max(1, r.Width); r.Height = Math.Max(1, r.Height); return r; }

        Mon Under(Point p) { return Mons.Count < 2 ? null : Mons.FirstOrDefault(x => x.At.Contains(p)); }
        protected override void OnMouseMove(MouseEventArgs e) { var m = Under(e.Location); if (m != hover) { hover = m; Cursor = m == null ? Cursors.Default : Cursors.Hand; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hover != null) { hover = null; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { var m = Mons.Count == 1 && e.Button == MouseButtons.Right ? Mons[0] : Under(e.Location); if (m != null && Hit != null) Hit(m, e); base.OnMouseClick(e); }

        /// <summary>The light of the screens, softly blurred, behind them: put together tiny and stretched.</summary>
        void Backdrop(Graphics g)
        {
            var by = Mons.OrderBy(x => x.Real.X).ToList();
            using (var tiny = new Bitmap(64, 24, PixelFormat.Format32bppPArgb))
            {
                using (var t = Graphics.FromImage(tiny))
                {
                    t.Clear(Color.FromArgb(22, 23, 27));
                    t.InterpolationMode = InterpolationMode.HighQualityBilinear; t.PixelOffsetMode = PixelOffsetMode.Half;
                    int n = by.Count;
                    for (int i = 0; i < n; i++)
                    {
                        var to = Rectangle.FromLTRB(64 * i / n, 0, 64 * (i + 1) / n, 24);
                        if (by[i].Soft != null) t.DrawImage(by[i].Soft, to);
                        if (by[i].SoftOver != null && by[i].Alpha > 0)
                            using (var ia = new ImageAttributes()) { ia.SetColorMatrix(new ColorMatrix { Matrix33 = (float)by[i].Alpha }); t.DrawImage(by[i].SoftOver, to, 0, 0, by[i].SoftOver.Width, by[i].SoftOver.Height, GraphicsUnit.Pixel, ia); }
                    }
                    t.PixelOffsetMode = PixelOffsetMode.Default;
                    using (var b = new SolidBrush(Color.FromArgb(100, 0, 0, 0))) t.FillRectangle(b, 0, 0, 64, 24);      // dimmed while it is tiny
                }
                using (var mid = new Bitmap(Math.Max(1, Width / 4), Math.Max(1, Height / 4), PixelFormat.Format32bppPArgb))
                {
                    using (var t = Graphics.FromImage(mid)) { t.InterpolationMode = InterpolationMode.HighQualityBicubic; t.DrawImage(tiny, new Rectangle(-mid.Width / 12, -mid.Height / 10, mid.Width * 7 / 6, mid.Height * 6 / 5)); }
                    using (var half = new Bitmap(Width / 2 + 5, Height / 2 + 5, PixelFormat.Format32bppPArgb))       // so soft that half the pixels are enough
                    {
                        using (var t = Graphics.FromImage(half)) { t.InterpolationMode = InterpolationMode.Bilinear; t.DrawImage(mid, new Rectangle(-2, -2, half.Width + 4, half.Height + 4)); }
                        var old = g.InterpolationMode; var po = g.PixelOffsetMode; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(half, new Rectangle(-4, -4, half.Width * 2, half.Height * 2));
                        g.InterpolationMode = old; g.PixelOffsetMode = po;
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (glide != null && glide.On && was != IntPtr.Zero && of == Size)
            {
                if (then == IntPtr.Zero) then = Photo(Draw);
                Mix(e.Graphics, was, then, glide.F);
            }
            else
            {
                double f;
                if (Moving && OnePace(out f))
                {
                    var one = Finished(false); var two = f > 0 ? Finished(true) : IntPtr.Zero;
                    Mix(e.Graphics, one, two, f);
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    Words(e.Graphics); Corners(e.Graphics);
                }
                else { NoStills(); Draw(e.Graphics); }
            }
            base.OnPaint(e);
        }

        void Draw(Graphics g)
        {
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var full = new Rectangle(0, 0, Width - 1, Height - 1);
            if (Mons.Count == 0 || Mons.All(x => x.Pic == null))
            {
                using (var path = Round(full, D.P(14))) using (var br = new SolidBrush(Fluent.Surface)) g.FillPath(br, path);      // no theme yet: say what to do
                TextRenderer.DrawText(g, T.R("Click a theme below to download it"), Font, Rectangle.Inflate(full, -D.P(12), -D.P(12)), Fluent.Sub,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            Body(g); Words(g); Corners(g);
        }

        /// <summary>The screens on their stands, in front of their own light.</summary>
        void Body(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            foreach (var m in Mons)
            {
                var r = m.At;
                if (row)
                {
                    using (var b = new SolidBrush(Color.FromArgb(38, 40, 46))) g.FillRectangle(b, r.Left + r.Width / 2 - D.P(13), r.Bottom - 1, D.P(26), D.P(13));
                    Fluent.Fill(g, new RectangleF(r.Left + r.Width / 2 - D.F(40), r.Bottom + D.F(11), D.F(80), D.F(5)), D.F(2.5), Color.FromArgb(52, 55, 62), Color.Empty);
                }
                var gl = Glass(m); var hole = Rectangle.Inflate(gl, -D.P(8), -D.P(8));               // the picture covers the middle: only what sticks out is painted
                for (int i = 4; i >= 1; i--) Ring(g, new RectangleF(r.Left - D.F(i * 2), r.Top - D.F(i * 2 - 6), r.Width + D.F(i * 4), r.Height + D.F(i * 4)), D.F(10 + i * 2), hole, Color.FromArgb(20, 0, 0, 0));
                Ring(g, r, D.F(9), m.Pic == null ? Rectangle.Empty : hole, Color.FromArgb(23, 24, 28));
                using (var path = Round(gl, D.P(5)))
                {
                    if (m.Pic != null) Pics.Paint(g, m.Pic, gl.Location, path);
                    if (m.Over != null && m.Alpha > 0) Pics.Paint(g, m.Over, gl.Location, path, m.Alpha);
                }
                if (Mons.Count < 2) continue;
                bool on = m.Id == Chosen;
                if (on || m == hover) using (var p = Fluent.Round(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), D.F(9))) using (var pen = new Pen(on ? Fluent.Accent : Color.FromArgb(200, 255, 255, 255), D.F(3))) g.DrawPath(pen, p);
                using (var f = Fluent.Strong(9f))
                {
                    string name = m.Name + (m.Alone ? " · " + T.R("left alone") : "");
                    var ts = TextRenderer.MeasureText(g, name, f, Size.Empty, TextFormatFlags.NoPadding);
                    var tag = new Rectangle(gl.Right - ts.Width - D.P(28), gl.Top + D.P(8), ts.Width + D.P(20), ts.Height + D.P(8));
                    Fluent.Fill(g, tag, tag.Height / 2f, on ? Fluent.Accent : Color.FromArgb(170, 0, 0, 0), Color.Empty);
                    using (var b = new SolidBrush(on ? Fluent.AccentText : Color.White)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(name, f, b, tag, sf);
                }
            }
        }

        static void Ring(Graphics g, RectangleF r, float round, Rectangle hole, Color c)
        {
            using (var p = Fluent.Round(r, round)) using (var b = new SolidBrush(c)) { if (hole.Width > 0 && hole.Height > 0) p.AddRectangle(hole); g.FillPath(b, p); }
        }

        void Words(Graphics g)
        {
            if (Big != "")
                using (var fb = Fluent.Strong(15f))
                using (var fs = Fluent.UI(9f))
                {
                    var s1 = g.MeasureString(Big, fb); var s2 = g.MeasureString(SmallText, fs);
                    var box = new RectangleF((Width - s1.Width - s2.Width - D.F(22)) / 2, Height - s1.Height - D.F(13), s1.Width + s2.Width + D.F(22), s1.Height + D.F(6));
                    Fluent.Fill(g, box, D.F(12), Color.FromArgb(170, 0, 0, 0), Color.Empty);
                    g.DrawString(Big, fb, Brushes.White, box.Left + D.F(9), box.Top + D.F(3));
                    using (var br = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.DrawString(SmallText, fs, br, box.Left + D.F(11) + s1.Width, box.Top + D.F(3) + (s1.Height - s2.Height) / 2);
                }
        }

        /// <summary>Rounded corners: the window's colour around them.</summary>
        void Corners(Graphics g)
        {
            var full = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Round(full, D.P(14))) using (var out_ = new Region(new Rectangle(-1, -1, Width + 2, Height + 2)))
            {
                out_.Exclude(path);
                using (var b = new SolidBrush(BackColor)) g.FillRegion(b, out_);
                using (var pen = new Pen(BackColor, 1.5f)) g.DrawPath(pen, path);
            }
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    class Card : Control
    {
        public Theme Theme;
        public Gallery.Item Item;                  // not downloaded yet
        public Image Pic;
        public bool Selected, InUse, IsAdd;
        public int Coming = -1;                    // percent, while its pictures are being downloaded
        public string Doing = "";                  // … and in words: "45 of 409 MB"
        public Gallery.Item Fresh;                 // you have it, but new pictures are waiting
        public Rectangle Pill { get; private set; }                     // …and this is the button that fetches them
        bool hover;
        Bitmap fit; Image fitOf;
        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (fit != null) fit.Dispose(); if (Pic != null) Pic.Dispose(); fit = null; Pic = null; }
            base.Dispose(disposing);
        }
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = D.Z(212, 152); Cursor = Cursors.Hand; Margin = new Padding(D.P(6));
        }
        static readonly int In = D.P(6);
        /// <summary>As wide as this: the picture keeps its shape and the name has its line.</summary>
        public void Wide(int w)
        {
            int h = (w - 2 * In) * 9 / 16 + 2 * In + D.P(32); if (Width != w || Height != h) Size = new Size(w, h);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(In, In, Width - 2 * In, (int)((Width - 2 * In) * 9 / 16.0)); var all = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Fluent.Fill(g, all, D.F(7), hover ? Fluent.CtrlHover : Fluent.Surface, Selected ? Color.Empty : Fluent.CtrlStroke);
            if (Selected) using (var pen = new Pen(Fluent.Accent, 2)) using (var p = Fluent.Round(new RectangleF(1, 1, Width - 2.5f, Height - 2.5f), D.F(7))) g.DrawPath(pen, p);
            if (IsAdd)
            {
                using (var f = Fluent.Icons(18f))
                    TextRenderer.DrawText(g, Fluent.Add, f, Rectangle.Round(all), Fluent.Sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else
            {
                using (var path = Fluent.Round(r, D.F(5)))
                {
                    if (Pic != null)
                    {
                        if (fit == null || fitOf != Pic || fit.Width != r.Width) { if (fit != null) fit.Dispose(); fit = Pics.Cover(Pic, r.Width, r.Height); fitOf = Pic; }
                        Pics.Paint(g, fit, r.Location, path);
                    }
                    else using (var b = new SolidBrush(Fluent.Ctrl)) g.FillPath(b, path);
                }
                if (InUse)
                {
                    var c = new RectangleF(r.Right - D.F(31), r.Top + D.F(7), D.F(24), D.F(24));
                    using (var b = new SolidBrush(Fluent.Accent)) g.FillEllipse(b, c);
                    using (var fi = Fluent.Icons(9.5f)) TextRenderer.DrawText(g, Fluent.Check, fi, Rectangle.Round(new RectangleF(c.X + 1, c.Y + 1, c.Width, c.Height)), Fluent.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
            if (Coming >= 0 && Theme != null && Theme.Starter)      // in use already and the rest is on its way: only a line at the bottom
                using (var small = Fluent.Strong(9f))
                {
                    var tf = TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
                    var low = new Rectangle(r.X + D.P(6), r.Y, r.Width - D.P(12), r.Height - D.P(7));
                    TextRenderer.DrawText(g, Doing, small, new Rectangle(low.X + 1, low.Y + 1, low.Width, low.Height), Color.Black, tf);
                    TextRenderer.DrawText(g, Doing, small, low, Color.White, tf);
                }
            else if (Coming >= 0)                  // the picture lights up from left to right until it is all there
            {
                float x = r.X + r.Width * Coming / 100f;
                using (var path = Fluent.Round(r, D.F(5)))
                using (var dark = new SolidBrush(Color.FromArgb(168, 0, 0, 0)))
                using (var line = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                using (var f = Fluent.Strong(15f))
                {
                    var was = g.Save();
                    g.SetClip(path);
                    g.FillRectangle(dark, x, r.Y, r.Right - x, r.Height);
                    g.FillRectangle(line, x - 1, r.Y, 2, r.Height);
                    g.Restore(was);
                    var tf = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
                    var up = new Rectangle(r.X, r.Y - D.P(9), r.Width, r.Height); var low = new Rectangle(r.X + D.P(6), r.Y + D.P(15), r.Width - D.P(12), r.Height);
                    TextRenderer.DrawText(g, Coming + " %", f, new Rectangle(up.X + 1, up.Y + 2, up.Width, up.Height), Color.Black, tf);
                    TextRenderer.DrawText(g, Coming + " %", f, up, Color.White, tf);
                    using (var small = Fluent.Strong(9f))
                    {
                        TextRenderer.DrawText(g, Doing, small, new Rectangle(low.X + 1, low.Y + 1, low.Width, low.Height), Color.Black, tf | TextFormatFlags.EndEllipsis);
                        TextRenderer.DrawText(g, Doing, small, low, Color.White, tf | TextFormatFlags.EndEllipsis);
                    }
                }
            }
            if (Fresh != null && Coming < 0)
                using (var f = Fluent.UI(9f))
                using (var fi = Fluent.Icons(9f))
                {
                    string txt = T.R(Theme != null && Theme.Starter ? "Get the rest" : "New pictures");
                    int tw = TextRenderer.MeasureText(g, txt, f, Size.Empty, TextFormatFlags.NoPadding).Width;
                    Pill = new Rectangle(r.X + (r.Width - tw - D.P(44)) / 2, r.Y + (r.Height - D.P(28)) / 2, tw + D.P(44), D.P(28));
                    Fluent.Fill(g, Pill, D.F(14), Color.FromArgb(190, 0, 0, 0), Color.FromArgb(60, 255, 255, 255));
                    TextRenderer.DrawText(g, "\uE896", fi, new Rectangle(Pill.X + D.P(12), Pill.Y, D.P(16), Pill.Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, txt, f, new Rectangle(Pill.X + D.P(32), Pill.Y, tw + D.P(4), Pill.Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            string label = IsAdd ? "" : Item != null ? Item.Name : Theme.Title;
            if (Item != null && Coming < 0)
            {
                // download mark on the picture and the size next to the name
                var badge = new RectangleF(r.Right - D.F(34), r.Bottom - D.F(34), D.F(26), D.F(26));
                using (var b = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillEllipse(b, badge);
                using (var fi = Fluent.Icons(10f))
                    TextRenderer.DrawText(g, "\uE896", fi, Rectangle.Round(badge), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                using (var f = Fluent.UI(9f))
                    TextRenderer.DrawText(g, Item.MB + " MB", f, new Rectangle(In + D.P(6), r.Bottom + D.P(9), Width - 2 * In - D.P(12), D.P(20)), Fluent.Sub, TextFormatFlags.Right | TextFormatFlags.NoPadding);
            }
            using (var f = InUse ? Fluent.Strong(9.75f) : Fluent.UI(9.75f))
            {
                var lr = new Rectangle(In + D.P(6), r.Bottom + D.P(8), Width - 2 * In - D.P(12) - (Item != null ? D.P(52) : 0), D.P(22));
                TextRenderer.DrawText(g, label, f, lr, IsAdd ? Fluent.Sub : Fluent.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
    }

    /// <summary>One picture of the day in the strip under the slider, with the time it starts.</summary>
    class Thumb : Control
    {
        public Image Pic;
        Bitmap fit, was; Glide glide;
        /// <summary>Takes over the picture that stood in this place, until its own is here and fades in.</summary>
        public void Follow(Thumb t) { if (t == null) return; was = t.fit ?? t.was; if (t.fit != null) t.fit = null; else t.was = null; }
        public void Come(Image im) { Pic = im; if (was != null) { glide = new Glide(this, () => { if (was != null) was.Dispose(); was = null; }); glide.Start(); } Invalidate(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (glide != null) glide.Dispose(); if (was != null) was.Dispose(); if (fit != null) fit.Dispose(); if (Pic != null) Pic.Dispose(); was = fit = null; Pic = null; }
            base.Dispose(disposing);
        }
        public string When = "";
        public int Index, Start;
        public bool Current, Kept;
        public Thumb() { DoubleBuffered = true; Size = D.Z(124, 90); Cursor = Cursors.Hand; Margin = new Padding(D.P(3), 0, D.P(3), 0); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(D.P(3), D.P(3), Width - D.P(6), (int)((Width - D.P(6)) * 9 / 16.0));
            using (var path = Preview.Round(r, D.P(7)))
            {
                if (was != null) Pics.Paint(g, was, r.Location, path);
                if (Pic != null)
                {
                    if (fit == null || fit.Width != r.Width) { if (fit != null) fit.Dispose(); fit = Pics.Cover(Pic, r.Width, r.Height); }
                    Pics.Paint(g, fit, r.Location, path, was != null && glide != null ? glide.F : 1);
                }
                else if (was == null) using (var b = new SolidBrush(Fluent.Surface)) g.FillPath(b, path);
                if (Current) using (var pen = new Pen(Fluent.Accent, D.F(3))) g.DrawPath(pen, path);
            }
            string label = When + (Kept ? "  ✓" : "");                 // ✓ = kept all day
            using (var f = new Font("Segoe UI", 9f, Current ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, label, f, new Rectangle(0, r.Bottom + D.P(2), Width, D.P(18)), Current ? Fluent.Text : Fluent.Sub, TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>The themes, category by category: a heading, then its cards in rows.</summary>
    class Shelf : Panel
    {
        bool placing;
        public bool Free;                          // the controls already have their places
        public Shelf() { DoubleBuffered = true; HorizontalScroll.Maximum = 0; HorizontalScroll.Visible = false; AutoScroll = true; }      // only up and down
        protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); Place(); }
        public void Place()
        {
            if (placing || Free) return;
            placing = true;
            SuspendLayout();
            int x = 0, y = 0, row = 0, W = Width - SystemInformation.VerticalScrollBarWidth - 2; var o = AutoScrollPosition;
            int many = Math.Max(2, W / D.P(252)), wide = W / many - 2 * D.P(6);           // the cards fill the row, however wide the window is
            foreach (var c in Controls.OfType<Card>()) c.Wide(wide);
            foreach (Control c in Controls)
            {
                var m = c.Margin;
                if (c is Label || (x > 0 && x + c.Width + m.Horizontal > W)) { y += row; x = row = 0; }
                c.Location = new Point(x + m.Left + o.X, y + m.Top + o.Y);
                if (c is Label) y += c.Height + m.Vertical;
                else { x += c.Width + m.Horizontal; row = Math.Max(row, c.Height + m.Vertical); }
            }
            ResumeLayout();
            AutoScrollMinSize = new Size(0, y + row);
            placing = false;
        }
    }

    class MainForm : Form
    {
        Engine en;
        Preview preview = new Preview();
        FSlider slider = new FSlider();
        FButton now = new FButton(), use = new FButton { Kind = FButton.K.Accent };
        FButton play = new FButton { Glyph = "\uE768" };
        string on;                                                   // the screen you are choosing for (null = all of them)
        System.Diagnostics.Stopwatch playing; double playFrom; bool playFollowed;
        System.Windows.Forms.Timer reel = new System.Windows.Forms.Timer { Interval = 15 };
        Label sunLbl = new Label(), status = new Label();
        FProgress prog = new FProgress();
        FSheet main = new FSheet(), page = new FSheet { Visible = false };          // the wallpapers, and the settings in the same place
        FNav home = new FNav { Glyph = "\uE72B", Small = true, Visible = false }, sets = new FNav { Glyph = Fluent.Gear, Small = true }, donate = new FNav { Glyph = "\uEB52", Tint = Color.FromArgb(240, 92, 132) }, upd = new FNav { Glyph = Fluent.Sync, Visible = false };
        readonly System.Windows.Forms.Timer tone = new System.Windows.Forms.Timer { Interval = 260 };      // the window takes the picture's colours when it rests
        Shelf cards = new Shelf();
        FTip tip = new FTip { AutoPopDelay = 15000, InitialDelay = 400 };
        Theme selected;
        Plan selPlan;
        bool following = true;
        readonly System.Windows.Forms.Timer rest = new System.Windows.Forms.Timer { Interval = 300 };      // the wheel or the keys have been still for a moment
        System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 30000 };
        Dictionary<string, Image> smalls = new Dictionary<string, Image>();

        Panel cardsBox = new Panel();
        FlowLayoutPanel strip = new FlowLayoutPanel();
        string stripKey;

        public MainForm(Engine e)
        {
            en = e;
            Text = "Dayscape";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = Fluent.UI(10f);
            AutoScaleMode = AutoScaleMode.None;
            Tone(false);
            BackColor = Fluent.Side; ForeColor = Fluent.Text; DoubleBuffered = true;
            Fluent.Window(this); HandleCreated += (s, a_) => Look.Caption(this, Fluent.Side, Fluent.Dark);
            main.BackColor = page.BackColor = Fluent.Bg;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(D.P(1240), area.Width - 40), Math.Min(D.P(920), area.Height - 30));
            MinimumSize = new Size(Math.Min(D.P(640), area.Width - 40), Math.Min(D.P(560), area.Height - 30));
            StartPosition = FormStartPosition.CenterScreen;

            tip.SetToolTip(home, T.R("Wallpaper")); home.Click += (s, a_) => { if (Settings != null) Settings.Close(); };
            sets.Text = T.R("Settings"); sets.Click += (s, a_) => { if (Settings != null) Settings.Close(); else OpenSettings(); };      // once more: back again
            tip.SetToolTip(sets, T.R("Settings") + "\n" + T.R("Your city, the moon, transitions, lock screen, language and more"));
            donate.Text = T.R("Donate"); donate.Visible = Engine.DonateUrl != "";
            donate.Click += (s, a_) => { try { Process.Start(Engine.DonateUrl); } catch { } };
            tip.SetToolTip(donate, T.R("Dayscape is free – a small gift keeps it going"));

            play.Size = D.Z(40, 36);
            play.Click += (s, a_) => { if (playing != null) StopPlay(true); else Play(); };
            tip.SetToolTip(play, T.R("Play the whole day in ten seconds"));
            reel.Tick += (s, a_) => { if (playing == null) return; if (playing.Elapsed.TotalSeconds >= 10 || WindowState == FormWindowState.Minimized) StopPlay(true); else UpdatePreview(); };
            preview.Hit += (m, a_) => { if (a_.Button == MouseButtons.Right) ScreenMenu(m, a_.Location); else if (a_.Button == MouseButtons.Left) ChooseScreen(m.Id); };

            upd.Tint = Fluent.Accent; upd.Font = Fluent.Strong(9.75f);
            tip.SetToolTip(upd, T.R("Downloads the new version and restarts Dayscape – your themes and settings stay"));
            upd.Click += (s, a_) =>
            {
                if (en.Updating) return;
                upd.Enabled = false;
                prog.Set(T.R("Downloading update – {0} %"), 0);
                en.Update(pc => prog.Set(T.R("Downloading update – {0} %"), pc),
                          ok => { if (!ok) { prog.Done(); upd.Enabled = true; upd.Text = T.R("Couldn't update – try again later"); Arrange(); } });
            };

            preview.BackColor = Fluent.Bg;
            tip.SetToolTip(preview, T.R("Your desktop at the time below") + (Screen.AllScreens.Length > 1 ? "\n" + T.R("Click to choose a landscape just for this screen · Right-click for more") : "\n" + T.R("Right-click to hide or show the moon")));

            now.Text = T.R("Automatic"); now.Fit();
            now.Click += (s, a_) =>
            {
                bool moved = rest.Enabled;
                StopPlay(false); rest.Stop(); following = true;
                string how; en.ThemeOn(on, out how);
                if (en.On && (how != "dynamic" || moved)) { en.Release(on); Sync(); } else UpdatePreview();
            };
            tip.SetToolTip(now, T.R("Follows the time right now: the slider and the picture move with the clock. Click to come back here after looking at another time."));
            slider.Page = cards; slider.Minimum = 0; slider.Maximum = 24 * 60 - 1; slider.SmallChange = 15; slider.LargeChange = 60;
            slider.Scroll += (s, a_) => { StopPlay(false); following = false; UpdatePreview(); Follow(); rest.Stop(); if (!slider.Held) rest.Start(); };
            slider.LetGo += (s, a_) => { rest.Stop(); StopHere(); };
            rest.Tick += (s, a_) => { rest.Stop(); StopHere(); };
            Disposed += (s, a_) => rest.Dispose();
            tip.SetToolTip(slider, T.R("Drag to see the whole day. The wallpaper stays where you let go"));
            sunLbl.AutoSize = true; sunLbl.ForeColor = Fluent.Sub;
            tip.SetToolTip(sunLbl, T.R("Sunrise and sunset where you are"));

            strip.WrapContents = false; strip.AutoScroll = true; strip.BackColor = Fluent.Bg;
            Fluent.Theme(strip, false);

            cards.Dock = DockStyle.Fill; cards.BackColor = Fluent.Bg;
            Fluent.Theme(cards, false);
            cardsBox.Controls.Add(cards);
            prog.Visible = false;
            prog.VisibleChanged += (s, a_) => Arrange();
            prog.Finished += () => Arrange();

            status.AutoSize = true; status.AutoEllipsis = true; status.ForeColor = Fluent.Sub; status.Font = Fluent.UI(9f); status.BackColor = Color.Transparent;
            foreach (var b in new Control[] { play, now, slider, sunLbl, prog, cardsBox, use }) b.BackColor = Fluent.Bg;
            use.Text = T.R("Use as wallpaper"); use.Height = D.P(36); use.Fit();
            use.Click += (s, a_) => UseSelected();
            tip.SetToolTip(use, T.R("Your wallpaper follows the sun with this theme – on every screen"));

            main.Controls.AddRange(new Control[] { preview, play, now, slider, sunLbl, strip, prog, cardsBox, use });
            Controls.AddRange(new Control[] { home, sets, status, upd, donate, page, main });
            Resize += (s, a_) => Arrange();
            tone.Tick += (s, a_) => { tone.Stop(); Tone(true); };

            clock.Tick += (s, a_) => { if (following && playing == null) UpdatePreview(); };
            clock.Start();
            FillScreens();
            SetUpDrop();
            FillCards();
            ready = true;
            Sync();
            LookThere();
        }

        /// <summary>Everything placed by hand from the window size – the same on any screen and any scaling.</summary>
        void Arrange()
        {
            if (WindowState == FormWindowState.Minimized || ClientSize.Width < 10) return;
            // on top: what is going on, and to the right Donate and the gear. Below it, all of the window
            int gap = D.P(8), line = D.P(36), bar = D.P(52), high = (bar - line) / 2, right = ClientSize.Width - D.P(20);
            sets.SetBounds(right -= D.P(40), high, D.P(40), line);
            foreach (var n in new[] { donate, upd }) if (n.Visible) { int wide = n.Need; n.SetBounds(right -= wide + D.P(4), high, wide, line); }
            home.SetBounds(D.P(20), high, D.P(40), line);
            int left = home.Visible ? home.Right + gap : D.P(28);
            status.Location = new Point(left, (bar - status.Height) / 2); status.MaximumSize = new Size(Math.Max(D.P(60), right - left - D.P(16)), status.Font.Height + D.P(3));
            main.SetBounds(0, bar, ClientSize.Width, ClientSize.Height - bar); page.Bounds = main.Bounds;
            Invalidate();
            int W = main.Width, H = main.Height, m = D.P(28);
            int top = D.P(16), cardsMin = D.P(H < D.P(700) ? 140 : 225);                        // room for one row of themes
            bool any = selected != null;                         // no theme yet: no slider and no strip, just the themes
            play.Visible = now.Visible = slider.Visible = strip.Visible = any;
            int stripH = !any ? 0 : D.P(strip.Controls.Count * D.P(90) > W - 2 * m ? 118 : 98);      // the day's pictures (+ room for a scrollbar)
            bool beside = W - 2 * m - play.Width - now.Width - use.Width - D.P(40) >= D.P(260);      // room for the button next to the slider
            int pvH = any ? Math.Max(D.P(110), Math.Min(D.P(440), H - top - D.P(70) - stripH - cardsMin - (beside ? 0 : D.P(44)))) : D.P(130);
            use.Visible = any;
            preview.SetBounds(m, top, W - 2 * m, pvH);
            preview.Place();
            int y = top + pvH + D.P(12);
            play.Location = new Point(m, y);
            now.Location = new Point(play.Right + gap, y); now.Height = play.Height;
            use.Location = beside ? new Point(W - m - use.Width, y) : new Point(m, y + D.P(58) + stripH);
            slider.SetBounds(now.Right + D.P(12), y, (beside ? use.Left - D.P(12) : W - m) - now.Right - D.P(12), D.P(54));
            sunLbl.Location = new Point(slider.Left + gap, y + D.P(36));
            y += D.P(any ? 58 : 4);
            strip.SetBounds(m - D.P(3), y, W - 2 * m + D.P(6), stripH - 2);
            FitStrip();
            y += stripH + (any && !beside ? D.P(44) : 0);
            if (prog.Visible) { prog.SetBounds(m, y, W - 2 * m, D.P(22)); y += D.P(30); }         // only takes room while something is downloading
            cardsBox.SetBounds(m - D.P(6), y, W - 2 * m + D.P(12), Math.Max(D.P(60), H - y));
            if (any && ready && smallSize != Shape() && smalls.Count > 0) UpdatePreview();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { Look.Behind(e.Graphics, this, Fluent.Side, Fluent.Dark); }

        /// <summary>The window's colours come from the picture on the screen you are looking at.</summary>
        void Tone(bool live)
        {
            Look.Wanted = Store.Str(en.C, "tinted", "True") == "True";
            Image pic = null; bool mine = false;
            try
            {
                if (live) { var m = preview.Mons.FirstOrDefault(x => x.Id == on) ?? preview.Mons.FirstOrDefault(x => x.Soft != null); if (m != null) pic = m.Alpha > 0.5 && m.SoftOver != null ? m.SoftOver : m.Soft; }
                else                                                       // before anything is drawn: straight from the theme, so nothing blinks
                {
                    string how; var t = en.ThemeOn(null, out how) ?? Store.AllThemes().FirstOrDefault();
                    if (t != null) { int a, b; double f, x, y; en.PlanFor(t, DateTime.Today).At(DateTime.Now.TimeOfDay.TotalSeconds, en.Cap(), out a, out b, out f, out x, out y); pic = Pics.Cover(t.SmallAt(a % 1000), 48, 27); mine = true; }
                }
                bool other = Look.Take(pic) || Look.On != toned;
                if (live && other) Fluent.Repaint(Fluent.Paint); else if (!live) Fluent.Paint(); else if (pic != null) { Look.Caption(this, Fluent.Side, Fluent.Dark); Invalidate(true); }
                toned = Look.On;
            }
            catch { } finally { if (mine && pic != null) pic.Dispose(); }
        }
        bool toned; string tonedFor; readonly Stopwatch toneAt = Stopwatch.StartNew();

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Arrange();
            if (Store.Str(en.C, "city", "") == "" || Store.Str(en.C, "seen", "") == "")
            {
                en.Place();
                en.C["seen"] = "True";
                Store.Save(en.C);
            }
        }

        public void Sync()
        {
            if (en.NewVer != null && upd.Enabled) { upd.Text = string.Format(T.R("New version {0} – update"), en.NewVer); upd.Visible = true; }
            FillScreens();
            Arrange();
            string mode; var t = en.ThemeOn(on, out mode);
            status.Text = en.On && t != null ? string.Format(T.R("Dayscape is on – {0}"), t.Title + (on != null ? " · " + ScreenName(on) : "")) : T.R("Dayscape is off – pick a theme and press “Use as wallpaper”");
            foreach (Card c in cards.Controls.OfType<Card>()) { bool lit = en.On && t != null && c.Theme != null && c.Theme.Id == t.Id; if (lit != c.InUse) { c.InUse = lit; c.Invalidate(); } }
            selPlan = null;
            UpdatePreview();
        }

        void FillCards()
        {
            cards.SuspendLayout();
            var old = cards.Controls.Cast<Control>().ToList();
            cards.Controls.Clear();
            foreach (var c in old) c.Dispose();
            var groups = new Dictionary<string, List<Card>>();
            Action<string, Card> Put = (g, c) => { if (!groups.ContainsKey(g)) groups[g] = new List<Card>(); groups[g].Add(c); };
            string how; var cur = en.ThemeOn(on, out how);
            var all = Store.AllThemes();
            var ui = SynchronizationContext.Current;
            Action<Card, Func<string>> Load = (c, file) => ThreadPool.QueueUserWorkItem(_ =>      // never on the window's own time
            {
                Image im = null;
                try { im = Pics.Open(file()); } catch { }
                if (im == null) return;
                // through the app's own queue: BeginInvoke fails when the window isn't up yet, and the cards stayed blank
                ui.Post(__ => { if (c.IsDisposed) { im.Dispose(); return; } c.Pic = im; c.Invalidate(); }, null);
            });
            foreach (var t in all)
            {
                var card = new Card { Theme = t, ForeColor = Fluent.Text };
                var th = t; var ca = card;
                Load(card, () => Pics.Card(th));
                if (t.IsOld) card.Fresh = Gallery.All.FirstOrDefault(x => x.Name == th.Name);
                if (card.Fresh != null && coming.ContainsKey(card.Fresh.Name)) { card.Coming = coming[card.Fresh.Name]; card.Doing = doing[card.Fresh.Name]; }
                Func<bool> pill = () => ca.Fresh != null && ca.Pill.Contains(ca.PointToClient(Cursor.Position));
                card.Click += (s, a) => { if (pill()) Download(ca.Fresh); else Select(th); };
                card.DoubleClick += (s, a) => { if (pill()) return; Select(th); UseSelected(); };
                var cm = new ContextMenuStrip();
                cm.Items.Add(T.R("Use as wallpaper"), null, (s, a) => { Select(th); UseSelected(); });
                cm.Items.Add(T.R("Remove theme"), null, (s, a) => Remove(th));
                FMenu.Style(cm);
                card.ContextMenuStrip = cm;
                tip.SetToolTip(card, T.R("Click to preview, double-click to use")
                               + (card.Fresh != null ? "\n" + (t.Starter ? T.R("Get the rest") + " (" + card.Fresh.MB + " MB)" : T.R("New pictures") + " (" + card.Fresh.MB + " MB): " + T.R("the light now moves in small steps, like the real sun")) : ""));
                Put(t.Group, card);
            }
            foreach (var it in Gallery.All)
            {
                if (Gallery.Have(it)) continue;
                var card = new Card { Item = it, ForeColor = Fluent.Text };
                var gi = it;
                card.Click += (s, a) => Download(gi);
                tip.SetToolTip(card, it.Res + " · " + string.Format(T.R("Click to download and use it ({0} MB)"), it.MB) + "\n" + T.R("Made by Dayscape with AI, for every time of day"));
                Put("Dayscape Originals", card);
                Load(card, () => Gallery.Thumb(gi));             // small picture from the web, only the first time
            }
            var add = new Card { IsAdd = true, ForeColor = Fluent.Sub };
            add.Click += (s, a) => AddTheme();
            tip.SetToolTip(add, T.R("Add your own pictures, a wallpaper from a Mac (.heic) or a theme (.ddw, .zip)"));
            Put("My pictures", add);
            foreach (var g in groups.OrderBy(x => { int i = Array.IndexOf(Gallery.Order, x.Key); return x.Key == "My pictures" ? 100 : i < 0 ? 99 : i; }).ThenBy(x => x.Key))
            {
                var h = new Label { Text = (g.Key == "Dayscape Originals" ? g.Key + " 2026" : T.R(g.Key == "My pictures" ? "Add Picture" : g.Key)), AutoSize = true, Font = Fluent.Strong(11.5f), ForeColor = Fluent.Text, Margin = new Padding(D.P(7), D.P(cards.Controls.Count == 0 ? 2 : 16), 0, D.P(2)) };
                if (g.Key == "Dayscape Originals") tip.SetToolTip(h, T.R("Made by Dayscape with AI, for every time of day"));
                cards.Controls.Add(h);
                cards.Controls.AddRange(g.Value.ToArray());
            }
            cards.ResumeLayout();
            cards.Place();
            var first = cur ?? all.FirstOrDefault();
            if (first != null) Select(first); else { selected = null; stripKey = null; }
        }

        // ---------- your screens ----------
        /// <summary>The screens as they are plugged in now.</summary>
        void FillScreens()
        {
            var alone = en.Alone();
            var now_ = Wall.Screens();
            if (now_.Count == 0) now_ = Screen.AllScreens.Select(x => new KeyValuePair<string, Rectangle>(x.DeviceName, x.Bounds)).ToList();
            if (on != null && now_.All(x => x.Key != on)) on = null;
            if (now_.Count < 2) on = null;
            else if (on == null && en.On && en.Differ) on = (now_.Where(x => x.Value.X == 0 && x.Value.Y == 0).Concat(now_)).First().Key;      // they differ: you see one of them
            var had = preview.Mons;
            preview.Mons = now_.Select((x, i) => { var old = had.FirstOrDefault(m => m.Id == x.Key) ?? new Preview.Mon { Id = x.Key }; old.Real = x.Value; old.Name = string.Format(T.R("Screen {0}"), i + 1); old.Alone = alone.Contains(x.Key); return old; }).ToList();
            preview.Chosen = on;
            preview.Place();
        }
        string ScreenName(string id) { var m = preview.Mons.FirstOrDefault(x => x.Id == id); return m == null ? "" : m.Name; }

        /// <summary>Is the slider moving what is on the chosen screen now, and not just a landscape you are looking at?</summary>
        bool Real()
        {
            string how; var cur = en.ThemeOn(on, out how);
            return en.On && !following && playing == null && selected != null && selPlan != null && cur != null && cur.Id == selected.Id && (on == null || !en.Alone().Contains(on));
        }

        /// <summary>The desktop itself goes along while you drag.</summary>
        void Follow()
        {
            if (!Real()) return;
            en.Live(preview.Mons.Where(m => !m.Alone && (on == null || on == m.Id) && m.A != null)
                .Select(m => new Engine.Frame { Id = m.Id, A = m.A, B = m.B, F = m.Alpha, Shape = m.Real.Width / (double)Math.Max(1, m.Real.Height) }).ToList());
        }

        /// <summary>You let go of the slider: the wallpaper stays there, on the chosen screen or on all of them, until you press Automatic.</summary>
        void StopHere()
        {
            if (!Real()) return;
            int a, b; double f, x, y;
            selPlan.At(slider.Value * 60, en.Cap(), out a, out b, out f, out x, out y);
            en.Keep(selected, b >= 0 && f > 0.5 ? b : a, on, slider.Value);
            Sync();
        }

        /// <summary>The slider goes to where this screen was stopped, or to now.</summary>
        void LookThere()
        {
            string how; var cur = en.ThemeOn(on, out how);
            int m = en.On && cur != null && selected != null && cur.Id == selected.Id ? Engine.StoppedAt(how) : -1;
            following = m < 0;
            if (m >= 0) slider.Value = m;
            UpdatePreview();
        }

        void ChooseScreen(string id)
        {
            StopPlay(false); rest.Stop();
            on = id == on && !en.Differ ? null : id;             // once more: all of them again
            string mode; var t = en.ThemeOn(on, out mode);
            Sync();
            if (t != null && en.On) Select(t);
            LookThere();
        }

        void ScreenMenu(Preview.Mon m, Point at)
        {
            var cm = new ContextMenuStrip(); bool one = preview.Mons.Count < 2;      // with one screen only the moon is left to choose here
            if (!one) cm.Items.Add(string.Format(T.R("Choose a landscape for {0}"), m.Name), null, (s, a) => { if (on != m.Id) ChooseScreen(m.Id); });
            if (!m.Alone && !one) cm.Items.Add(T.R("Same on all screens"), null, (s, a) =>
            {
                string mode = "dynamic"; var t = en.On ? en.ThemeOn(m.Id, out mode) : selected;
                if (t == null) return;
                on = null; en.Use(t);
                if (mode.StartsWith("pic:")) en.SetMode(mode);          // stopped: then they all are
                Select(t); Sync(); LookThere();
            });
            if (!one) cm.Items.Add(new ToolStripSeparator());
            if (!one || m.Alone) cm.Items.Add(T.R(m.Alone ? "Follow the sun again" : "Leave this screen alone"), null, (s, a) => { en.LeaveAlone(m.Id, !m.Alone); Sync(); });
            bool moon = en.MoonOn(m.Id), shines = en.SunOn(m.Id);
            if (!m.Alone) cm.Items.Add(T.R(moon ? "Hide the moon" : "Show the moon"), null, (s, a) => en.SetMoon(m.Id, !moon));
            if (!m.Alone) cm.Items.Add(T.R(shines ? "Hide the sun" : "Show the sun"), null, (s, a) => en.SetSun(m.Id, !shines));
            FMenu.Style(cm);
            cm.Closed += (s, a) => BeginInvoke((Action)cm.Dispose);
            cm.Show(preview, at);
        }

        // ---------- the whole day in ten seconds – only here in the window, the wallpaper stays as it is ----------
        void Play()
        {
            if (selected == null) return;
            playFollowed = following; playFrom = following ? DateTime.Now.TimeOfDay.TotalSeconds : slider.Value * 60;
            playing = Stopwatch.StartNew();
            play.Glyph = "\uE71A"; play.Invalidate();
            reel.Start();
        }

        void StopPlay(bool back)
        {
            if (playing == null) return;
            playing = null; reel.Stop();
            play.Glyph = "\uE768"; play.Invalidate();
            if (!back) return;
            following = playFollowed;
            if (!following) slider.Jump((int)(playFrom / 60));
            UpdatePreview();
        }

        void Select(Theme t)
        {
            bool first = selected == null;
            selected = t; selPlan = null;
            foreach (Card c in cards.Controls.OfType<Card>()) { bool lit = c.Theme != null && c.Theme.Id == t.Id; if (lit != c.Selected) { c.Selected = lit; c.Invalidate(); } }
            if (first) Arrange();
            UpdatePreview();
        }

        /// <summary>The preview's pictures, ready in each screen's size, with a tiny one for the light behind. Only the latest ones are kept.</summary>
        Image SmallPic(string file, Size sz, bool soft)
        {
            Image im;
            string k = file + (soft ? "|soft" : "|" + sz.Width + "x" + sz.Height);
            if (smalls.TryGetValue(k, out im)) { recent.Remove(k); recent.AddLast(k); return im; }
            smallSize = Shape();
            int max = 16 * Math.Max(1, preview.Mons.Count);
            while (recent.Count >= max)
            {
                var old = recent.First.Value; recent.RemoveFirst();
                var gone = smalls[old];
                if (preview.Mons.Any(m => m.Pic == gone || m.Over == gone || m.Soft == gone || m.SoftOver == gone)) { recent.AddLast(old); if (++spared > 8) break; continue; }
                smalls.Remove(old); gone.Dispose();
            }
            spared = 0;
            recent.AddLast(k);
            return smalls[k] = soft ? Pics.Cover(SmallPic(file, sz, false), 16, 9) : Pics.Cover(file, sz.Width, sz.Height);
        }
        readonly LinkedList<string> recent = new LinkedList<string>(); int spared;
        /// <summary>The size of everything in the preview: when it changes, the pictures are made again.</summary>
        string Shape() { return string.Join(";", preview.Mons.Select(m => m.At.Width + "x" + m.At.Height)); }
        string smallSize;
        bool ready;

        void Put(Preview.Mon m, string a, string b, double f)
        {
            try
            {
                var sz = Preview.Glass(m).Size;
                m.Pic = SmallPic(a, sz, false); m.Soft = SmallPic(a, sz, true);
                m.Over = b == null || b == a ? null : SmallPic(b, sz, false); m.SoftOver = m.Over == null ? null : SmallPic(b, sz, true);
                m.Alpha = f; m.A = a; m.B = m.Over == null ? null : b;
            }
            catch { m.Pic = m.Over = m.Soft = m.SoftOver = null; }
        }

        readonly Dictionary<string, Plan> others = new Dictionary<string, Plan>();     // the days of the other screens' themes
        /// <summary>Every screen as it will look at this time.</summary>
        void PutAll(double sec, int a, int b, double f)
        {
            string how;
            var shares = Moon.Shares(preview.Mons.Where(m => !m.Alone && en.MoonOn(m.Id)).Select(m => Tuple.Create(m.Id, m.Real, (on == null || on == m.Id || !en.On ? selected : en.ThemeOn(m.Id, out how) ?? selected).Id)));
            foreach (var m in preview.Mons)
            {
                if (m.Alone)
                {
                    string own = m.Own ?? (m.Own = Wall.Shown(m.Id));
                    if (own != "" && File.Exists(own)) Put(m, own, null, 0); else m.Pic = m.Over = m.Soft = m.SoftOver = null;
                    continue;
                }
                m.Own = null;
                string mode = "dynamic"; var t = on == null || on == m.Id || !en.On ? selected : en.ThemeOn(m.Id, out mode) ?? selected;
                int[] part; shares.TryGetValue(m.Id, out part);
                var shown = on == null || on == m.Id || !en.On ? selected : t;
                Func<int, int> sky = i => (en.MoonOn(m.Id) ? Moon.Share(i, part) : i % 1000) + (shown.Shine != null && !en.SunOn(m.Id) ? Theme.NoSun : 0);      // sun and moon as this screen has them
                if (on == null || on == m.Id || !en.On) { Put(m, selected.SmallAt(sky(a)), b >= 0 ? selected.SmallAt(sky(b)) : null, f); continue; }
                int a2, b2 = -1; double f2 = 0, x, y;
                if (mode != "dynamic" && playing == null) a2 = Engine.Fixed(t, mode);
                else
                {
                    Plan p;
                    if (!others.TryGetValue(t.Id, out p) || !p.Fits(DateTime.Today)) others[t.Id] = p = en.PlanFor(t, DateTime.Today);
                    p.At(playing != null ? sec : DateTime.Now.TimeOfDay.TotalSeconds, en.Cap(), out a2, out b2, out f2, out x, out y);
                }
                Put(m, t.SmallAt(sky(a2)), b2 >= 0 ? t.SmallAt(sky(b2)) : null, f2);
            }
        }

        void UpdatePreview()
        {
            if (!ready) return;
            if (selected == null) { foreach (var m in preview.Mons) m.Pic = m.Over = null; preview.Big = ""; preview.Invalidate(); return; }
            if (smalls.Count > 0 && smallSize != Shape()) ClearSmalls();
            var nowT = DateTime.Now;
            if (following && playing == null) slider.Value = (int)nowT.TimeOfDay.TotalMinutes;
            var day0 = nowT.Date;
            if (selPlan == null || !selPlan.Fits(day0)) selPlan = en.PlanFor(selected, day0);
            double sec = following ? nowT.TimeOfDay.TotalSeconds : slider.Value * 60;
            if (playing != null) { sec = (playFrom + playing.Elapsed.TotalSeconds * 8640) % 86400; slider.Jump((int)(sec / 60)); }
            int a, b; double f, fs, fl;
            string mode; var cur = en.ThemeOn(on, out mode);
            bool live = following && playing == null;
            if (live && en.On && cur != null && cur.Id == selected.Id && mode != "dynamic")
            {
                a = Engine.Fixed(selected, mode); b = -1; f = 0;
            }
            else selPlan.At(sec, en.Cap(), out a, out b, out f, out fs, out fl);
            FillStrip();
            int curSeg = 0;
            for (int i = 0; i < selPlan.Segs.Count; i++) if (selPlan.Segs[i].Start <= sec) curSeg = i;
            if (selected.IsLight)                                    // ring the nearest of the few that are shown
            {
                double best = 1e9; int k = 0;
                foreach (Thumb th in strip.Controls)
                {
                    double away = Math.Abs(th.Start - sec); away = Math.Min(away, 86400 - away);
                    if (away < best) { best = away; curSeg = k; }
                    k++;
                }
            }
            bool keptHere = en.On && cur != null && cur.Id == selected.Id && mode.StartsWith("pic:");
            foreach (Thumb th in strip.Controls)
            {
                int keptPic = keptHere ? Engine.Fixed(selected, mode) % 1000 : -1;
                bool c = keptHere && live ? th.Index == keptPic : th.Tag is int && (int)th.Tag == curSeg;
                bool k = keptHere && th.Index == keptPic;
                if (c != th.Current || k != th.Kept) { th.Current = c; th.Kept = k; th.Invalidate(); }
                if (c && live) strip.ScrollControlIntoView(th);
            }
            preview.Change(() => PutAll(sec, a, b, f), slider.Held || playing != null);
            var ts = TimeSpan.FromSeconds(sec);
            preview.Big = string.Format("{0:00}:{1:00}", ts.Hours, ts.Minutes);
            preview.SmallText = playing != null ? T.R("Playing your day") : T.R(Light(sec));
            preview.Moving = playing != null || slider.Held;
            preview.Invalidate();
            if (playing != null && toneAt.ElapsedMilliseconds > 330) { Tone(true); toneAt.Restart(); }
            string face = string.Join("|", preview.Mons.Select(m => m.Id == on || on == null ? (m.Alpha > 0.5 ? m.B : m.A) : "")); if (face != tonedFor) { tonedFor = face; if (slider.Held) { if (toneAt.ElapsedMilliseconds > 330) { Tone(true); toneAt.Restart(); } } if (playing == null) tone.Stop(); tone.Start(); }      // while the day plays or you drag: a few times a second, not at every picture
            if (!live) preview.Update();                        // right now, also while the slider is moving
            bool sun = selPlan.Rise >= 0 && selPlan.Set >= 0;
            slider.Sun(sun ? (int)(selPlan.Rise / 60) : -1, sun ? (int)(selPlan.Set / 60) : -1);      // the slider shows the times itself
            sunLbl.Text = sun ? "" : T.R("The sun doesn't rise or set here today");
            if (sunLbl.Visible == sun) { sunLbl.Visible = !sun; sunLbl.BringToFront(); }
        }

        /// <summary>What the light is like at that time of day, in plain words.</summary>
        string Light(double sec)
        {
            var p = en.Place(); double alt = Sun.Altitude(DateTime.Today.AddSeconds(sec), p.Lat, p.Lon);
            return alt > 6 ? "Daylight" : alt > -1 ? "Golden hour" : alt > -12 ? "Twilight" : "Night";
        }

        /// <summary>Thumbnails a little smaller when there are many, so the whole day fits without scrolling.</summary>
        void FitStrip()
        {
            int n = Math.Max(1, strip.Controls.Count), w = Math.Max(D.P(84), Math.Min(D.P(124), strip.ClientSize.Width / n - D.P(6)));
            foreach (Control c in strip.Controls) if (c.Width != w) c.Width = w;
        }

        /// <summary>One thumbnail per picture change today, in order. Rebuilt only when the theme or day changes.</summary>
        void FillStrip()
        {
            string key = selected.Id + "|" + selected.Kind + "|" + selPlan.Day0.ToString("yyyyMMdd") + "|" + selPlan.Segs.Count + "|" + en.Place().Name;
            if (key == stripKey) return;
            stripKey = key;
            strip.SuspendLayout();
            var gone = strip.Controls.Cast<Control>().ToList();
            strip.Controls.Clear();
            var where = en.Place();
            var show = selected.IsLight ? selected.KeyPictures(selPlan.Day0, where.Lat, where.Lon).Select(x => new Seg { Start = (int)x.Key, Pic = x.Value }).ToList() : selPlan.Segs;
            for (int i = 0; i < show.Count; i++)
            {
                var sg = show[i];
                int end = i + 1 < show.Count ? show[i + 1].Start : 86400;
                if (selected.IsLight) end = sg.Start;             // these have a moment, not a span
                var th = new Thumb { Index = sg.Pic, Start = sg.Start, Tag = i, ForeColor = Fluent.Text };
                var ts = TimeSpan.FromSeconds(sg.Start);
                th.When = i == 0 && sg.Start == 0 ? "00:00" : string.Format("{0:00}:{1:00}", ts.Hours, ts.Minutes);
                int mid = (sg.Start + end) / 2;                  // middle of its time: the picture on its own, no fade
                th.Click += (s, a_) => { StopPlay(false); following = false; slider.Value = Math.Min(slider.Maximum, mid / 60); UpdatePreview(); Follow(); StopHere(); };
                tip.SetToolTip(th, T.R("Stay at this picture"));
                if (i < gone.Count) th.Follow(gone[i] as Thumb);
                strip.Controls.Add(th);
            }
            FitStrip();
            strip.ResumeLayout();
            foreach (var c in gone) c.Dispose();
            var wait = strip.Controls.Cast<Thumb>().ToList();
            var of = selected; var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>                        // the pictures come one by one, the window never waits
            {
                foreach (var th in wait)
                {
                    if (th.IsDisposed) return;
                    Image im = null; var to = th;
                    try { im = Pics.Cover(of.Small(th.Index), Math.Max(240, D.P(128)), Math.Max(135, D.P(72))); } catch { }
                    if (im != null) ui.Post(__ => { if (to.IsDisposed) { im.Dispose(); return; } to.Come(im); }, null);
                }
            });
        }

        void UseSelected()
        {
            if (selected == null) return;
            StopPlay(false);
            if (on == null) en.Use(selected); else en.UseOn(on, selected);
            following = true;
            Sync();
        }

        void Remove(Theme t)
        {
            if (MessageBox.Show(this, string.Format(T.R("Remove the theme \"{0}\"?"), t.Title), "Dayscape", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            var cur = en.CurrentTheme();
            if (cur != null && cur.Id == t.Id && en.On) en.TurnOff();
            en.Forget(t.Id);
            ClearSmalls();
            Import.TryDelete(t.Dir);
            FillCards(); Sync();
        }

        /// <summary>Fetch a gallery theme with a progress bar, then show it.</summary>
        readonly Dictionary<string, string> doing = new Dictionary<string, string>();   // … and in words
        readonly Dictionary<string, int> coming = new Dictionary<string, int>();     // downloads under way: name -> percent
        string wanted;                                                               // the one to show when it's here

        void ShowComing(string name)
        {
            int pc; if (!coming.TryGetValue(name, out pc)) pc = -1;
            string words; if (!doing.TryGetValue(name, out words)) words = "";
            foreach (var c in cards.Controls.OfType<Card>())
                if ((c.Item != null && c.Item.Name == name) || (c.Fresh != null && c.Fresh.Name == name)) { c.Coming = pc; c.Doing = words; c.Invalidate(); }
        }

        /// <summary>Fetch a theme. Several can come in at once: the one you clicked last is shown when it's here.</summary>
        public void Download(Gallery.Item it, bool picked = true)
        {
            if (picked) wanted = it.Name;
            if (coming.ContainsKey(it.Name)) return;
            coming[it.Name] = 0; doing[it.Name] = T.R("Connecting…"); ShowComing(it.Name);
            var few = Store.AllThemes().FirstOrDefault(x => x.Name == it.Name && x.Starter);
            var was = few == null ? null : few.Light;                  // the pictures it started with
            Action<Theme> here = t =>
            {
                string show = wanted == it.Name || selected == null ? t.Id : selected.Id;       // picked something else since? stay there
                ClearSmalls(); stripKey = null;
                FillCards(); Select(Store.AllThemes().FirstOrDefault(x => x.Id == show) ?? t);
                Sync();
            };
            var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Theme t = null; Exception err = null; string last = null;
                try { t = Gallery.Get(it, (f, got, size, what) => { int pc = (int)(f * 100); string words = Gallery.Words(got, size, what); if (pc + words != last) { last = pc + words; ui.Post(__ => { if (!IsDisposed && coming.ContainsKey(it.Name)) { coming[it.Name] = pc; doing[it.Name] = words; ShowComing(it.Name); } }, null); } }, picked,
                                         first => { was = first.Light; ui.Post(__ => { if (!IsDisposed) here(first); }, null); }); }
                catch (Exception ex) { err = ex; }
                ui.Post(__ =>
                {
                    Engine.Trim();
                    if (err == null && was != null) en.Renumber(t.Id, was, t.Light);
                    if (IsDisposed) { if (err == null) en.Renewed(); return; }
                    coming.Remove(it.Name); doing.Remove(it.Name);
                    if (err != null)
                    {
                        ShowComing(it.Name);
                        if (picked) MessageBox.Show(this, (err is InvalidDataException || err is IOException ? err.Message : T.R("Couldn't download – check your internet connection") + "\n" + T.R("Click it again to carry on where it stopped") + "\n\n" + err.Message), "Dayscape", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    others.Clear();
                    var cur = en.CurrentTheme();
                    if (en.Own().Values.Any(v => Convert.ToString(v).Split('|')[0] == t.Id)) en.Refresh();
                    if (cur != null && cur.Id == t.Id)        // new pictures for the theme in use
                    {
                        if (was == null && Store.Str(en.C, "mode", "dynamic").StartsWith("pic:")) { en.C["mode"] = "dynamic"; Store.Save(en.C); }      // the numbers are new
                        en.Refresh();
                    }
                    here(t);
                    en.Renew();
                }, null);
            });
        }

        void AddTheme()
        {
            if (prog.Visible) return;
            string pics = string.Join(";", Photos.Ext.Select(x => "*" + x));
            string[] files;
            using (var d = new OpenFileDialog { Multiselect = true, Title = T.R("Add theme"),
                   Filter = T.R("Dynamic themes") + ", " + T.R("Pictures").ToLower() + "|*.heic;*.ddw;*.zip;" + pics })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                files = d.FileNames;
            }
            AddFiles(files);
        }

        /// <summary>Chosen or dropped files: pictures open the window for your own theme, a theme file is added as it is.</summary>
        void AddFiles(string[] files)
        {
            if (prog.Visible) return;
            files = files.SelectMany(f => Directory.Exists(f) ? Directory.GetFiles(f) : new[] { f }).ToArray();
            var pics = files.Where(Photos.Is).ToArray();
            if (pics.Length == 0)
            {
                var theme = files.FirstOrDefault(Dropped);
                if (theme != null) AddWork(f => Import.File_(theme, f));
                return;
            }
            using (var d = new PhotosForm(pics))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string name = d.ThemeName; var list = d.Files; var times = d.Times;
                AddWork(f => Photos.Make(name, list, times, f));
            }
        }
        static bool Dropped(string f) { return new[] { ".heic", ".ddw", ".zip" }.Contains(Path.GetExtension(f).ToLowerInvariant()); }

        /// <summary>While files are held over the window: say what happens if you let go.</summary>
        void SetUpDrop()
        {
            AllowDrop = true;
            var sign = new Label { Visible = false, TextAlign = ContentAlignment.MiddleCenter, BackColor = Fluent.Accent, ForeColor = Fluent.AccentText, Font = Fluent.Strong(12f), Text = T.R("Drop your pictures here") };
            Controls.Add(sign);
            DragEnter += (s, e) =>
            {
                var f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f == null || prog.Visible || !f.Any(x => Photos.Is(x) || Dropped(x) || Directory.Exists(x))) return;
                e.Effect = DragDropEffects.Copy;
                sign.Bounds = selected == null ? preview.Bounds : new Rectangle(strip.Left + D.P(3), strip.Top, strip.Width - D.P(6), D.P(74)); sign.Visible = true; sign.BringToFront();
            };
            DragLeave += (s, e) => sign.Visible = false;
            DragDrop += (s, e) =>
            {
                sign.Visible = false;
                var f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f != null) BeginInvoke((Action)(() => { Activate(); AddFiles(f); }));      // let Explorer go first
            };
        }

        void AddWork(Func<Action<double>, Theme> work)
        {
            var ui = SynchronizationContext.Current;
            string fmt = T.R("Adding theme – {0} %");
            prog.Set(fmt, 0);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Theme t = null; Exception err = null;
                int last = -1;
                try { t = work(f => { int pc = (int)(f * 100); if (pc != last) { last = pc; ui.Post(__ => { if (!IsDisposed) prog.Set(fmt, pc); }, null); } }); }
                catch (Exception ex) { err = ex; }
                ui.Post(__ =>
                {
                    if (IsDisposed) return;
                    prog.Done();
                    if (err != null) MessageBox.Show(this, T.R("Couldn't add the theme") + "\n\n" + err.Message, "Dayscape", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else { FillCards(); Select(t); }
                }, null);
            });
        }

        public SettingsForm Settings;
        void OpenSettings() { OpenSettings(0); }
        public void OpenSettings(int scroll)
        {
            if (en.Updating || Settings != null) return;
            int again = -1;
            StopPlay(true);
            var s = Settings = new SettingsForm(en, scroll) { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.None };
            Action fit = () => s.SetBounds(0, 1, page.Width, page.Height - 1);
            EventHandler sized = (a, b) => fit(); page.Resize += sized;
            s.FormClosed += (a, b) =>
            {
                page.Resize -= sized; again = s.Again; Settings = null; page.Visible = false; main.Visible = true; home.Visible = sets.On = false;
                if (en.IsGone) { BeginInvoke((Action)Close); return; }
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                if (again >= 0) { BeginInvoke((Action)(() => en.Reopen(again))); return; }
                Sync();
            };
            page.Controls.Add(s); fit(); s.Show(); page.Visible = true; main.Visible = false; page.BringToFront(); home.Visible = sets.On = true; Arrange(); s.Focus();
        }

        void ClearSmalls()
        {
            foreach (var m in preview.Mons) m.Pic = m.Over = m.Soft = m.SoftOver = null;
            foreach (var im in smalls.Values) im.Dispose();
            smalls.Clear(); recent.Clear();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            clock.Stop(); clock.Dispose(); playing = null; reel.Dispose(); tone.Dispose(); Look.Drop();
            ClearSmalls();
            if (en.On && !en.Reopening && en.Opt("tray") && Store.Str(en.C, "told", "") == "")
            {
                en.C["told"] = "True"; Store.Save(en.C);
                en.Balloon(T.R("Dayscape keeps running here and changes your wallpaper with the sun."));
            }
            base.OnFormClosed(e);
        }
    }

    /// <summary>One setting: a rounded card with a title, a line of help, and its control on the right.</summary>
    class FRow : Control
    {
        public string Title = "", Sub = "";
        public Control Ctl;
        public FRow() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Fluent.Surface; ForeColor = Fluent.Text; }
        public void Say(string title, string sub) { if (Title == title && Sub == sub) return; Title = title; Sub = sub; Invalidate(); }
        public void Put() { if (Ctl != null) Ctl.Location = new Point(Width - D.P(16) - Ctl.Width, (Height - Ctl.Height) / 2); }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Put(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Fluent.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            Fluent.Fill(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), D.F(6), Fluent.Surface, Fluent.Stroke);
            int w = Width - D.P(34) - (Ctl != null && Ctl.Visible ? Ctl.Width + D.P(12) : 0);
            var fl = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            using (var f1 = Fluent.UI(10f)) using (var f2 = Fluent.UI(8.75f))
            {
                int h1 = f1.Height + 1, h2 = Sub == "" ? 0 : f2.Height + 1, y = (Height - h1 - h2) / 2;
                TextRenderer.DrawText(g, Title, f1, new Rectangle(D.P(18), y, w, h1), Fluent.Text, fl);
                if (h2 > 0) TextRenderer.DrawText(g, Sub, f2, new Rectangle(D.P(18), y + h1, w, h2), Fluent.Sub, fl);
            }
        }
    }

    /// <summary>A text field in the Windows 11 style: accent line underneath while typing.</summary>
    class FField : Control
    {
        public TextBox Box = new TextBox { BorderStyle = BorderStyle.None };
        public FField()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Box.BackColor = Fluent.Ctrl; Box.ForeColor = Fluent.Text; Controls.Add(Box);
            Box.GotFocus += (s, a) => Invalidate(); Box.LostFocus += (s, a) => Invalidate();
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Box.SetBounds(D.P(10), (Height - Box.PreferredHeight) / 2 + 1, Width - D.P(20), Box.PreferredHeight); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; bool f = Box.Focused;
            g.Clear(Fluent.Surface); g.SmoothingMode = SmoothingMode.AntiAlias;
            Fluent.Fill(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), D.F(4), Fluent.Ctrl, Fluent.CtrlStroke);
            using (var pen = new Pen(f ? Fluent.Accent : Fluent.Sub, f ? 2 : 1)) g.DrawLine(pen, 3, Height - 1.5f, Width - 4, Height - 1.5f);
        }
    }

    /// <summary>Settings: the same ones as in the Linux app, and every change works right away.</summary>
    class SettingsForm : Form
    {
        public int Again = -1;                        // 0+ = open again (new look or language), scrolled to here
        Shelf box = new Shelf { Dock = DockStyle.Fill, Free = true };
        FTip tip = new FTip { AutoPopDelay = 15000 };
        Engine en;
        FRow top;
        int y = D.P(8);
        static readonly int W = D.P(640), Pad = D.P(20); int In = W - 2 * Pad - D.P(18);
        /// <summary>As wide as the window lets them, but never so wide that a switch is far from its words.</summary>
        void Wide()
        {
            if (!ready) return;
            int to = Math.Max(D.P(440), Math.Min(D.P(900), box.ClientSize.Width - 2 * Pad - D.P(12))), mid = Math.Max(Pad, (box.ClientSize.Width - to) / 2);
            if (to == In && mid == from) return;
            int more = to - In, step = mid - from; In = to; from = mid;
            box.SuspendLayout();
            foreach (Control c in box.Controls)
            {
                c.Left += step + (c == gone ? more : 0);
                if (!(c is FRow)) continue;
                c.Width = to; c.Invalidate();
                foreach (Control k in c.Controls) if (k is Panel && k.Dock == DockStyle.None && k.Left == D.P(18)) k.Width = to - D.P(36);
            }
            box.ResumeLayout();
        }
        int from = Pad;                               // where the rows begin: in the middle of a wide window
        bool ready; Control gone;

        /// <summary>Close and open again in the new look.</summary>
        public void Reload() { Again = -box.AutoScrollPosition.Y; Close(); }

        void Head(string text)
        {
            var l = new Label { Text = text, AutoSize = true, Font = Fluent.Strong(11f), Location = new Point(Pad, y + D.P(8)) };
            box.Controls.Add(l); y += D.P(38);
        }

        FRow Row(string title, string sub, Control right, string help)
        {
            var r = new FRow { Title = title, Sub = sub, Ctl = right, Bounds = new Rectangle(Pad, y, In, D.P(62)) };
            if (right != null) { r.Controls.Add(right); if (right.BackColor != Fluent.Ctrl) right.BackColor = Fluent.Surface; tip.SetToolTip(right, help); }
            tip.SetToolTip(r, help);
            box.Controls.Add(r); y += D.P(66);
            return r;
        }

        FRow Switch(string key, string title, string sub, string more = null)
        {
            var t = new FToggle { Checked = en.Opt(key) };
            var r = Row(title, sub, t, more ?? sub);
            r.Click += (s, a) => t.Checked = !t.Checked;
            t.CheckedChanged += (s, a) => en.SetOpt(key, t.Checked);
            return r;
        }

        /// <summary>'r' is only there while the switch 'on' is on: the rows below move up or down.</summary>
        void Under(FRow on, FRow r)
        {
            var t = (FToggle)on.Ctl;
            if (!t.Checked) { r.Visible = false; y -= D.P(66); }
            t.CheckedChanged += (s, a) =>
            {
                box.SuspendLayout();
                foreach (Control c in box.Controls) if (c != r && c.Top >= r.Top + (t.Checked ? 0 : 1)) c.Top += D.P(t.Checked ? 66 : -66);
                r.Visible = t.Checked;
                box.ResumeLayout();
            };
        }

        FCombo Choice(string title, string sub, string help, string[] items, int sel, Action<int> done)
        {
            var c = new FCombo { Width = D.P(220), Items = items };
            c.SelectedIndex = Math.Max(0, sel);
            int now = c.SelectedIndex;
            c.SelectedIndexChanged += (s, a) => { if (c.SelectedIndex == now) return; now = c.SelectedIndex; done(now); };
            Row(title, sub, c, help);
            return c;
        }

        public SettingsForm(Engine e, int scroll)
        {
            en = e;
            Text = T.R("Settings");
            Font = Fluent.UI(10f); AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Fluent.Bg; ForeColor = Fluent.Text;
            Fluent.Window(this);
            box.BackColor = Fluent.Bg; Fluent.Theme(box, false);
            Controls.Add(box);
            ClientSize = new Size(W, Math.Min(D.P(720), Screen.FromPoint(Cursor.Position).WorkingArea.Height - 90));

            var offBtn = new FButton { Text = T.R("Turn off Dayscape"), Visible = en.On }.Fit();
            offBtn.Click += (s, a) => { en.TurnOff(); Again = 0; Close(); };
            top = Row(T.R(en.On ? "Dayscape is on" : "Dayscape is off"), en.On ? string.Format(T.R("Your wallpaper follows the sun in {0}"), en.Place().Name) : T.R("Wallpaper that follows the sun"),
                en.On ? offBtn : null, T.R("Turns Dayscape off and brings back your old wallpaper"));
            Head(T.R("Settings"));
            Where();
            var fades = new[] { "slow", "medium", "quick" };
            Choice(T.R("Transitions"), T.R("How long one picture takes to fade into the next"), T.R("How long the pictures blend into each other"),
                   new[] { T.R("Slow (1 hour)"), T.R("Medium (20 min)"), T.R("Quick") }, Array.IndexOf(fades, Store.Str(en.C, "fade", "slow")), i => en.SetOpt("fade", fades[i]));
            Switch("moon", T.R("The real moon"), T.R("In your landscape when it is up where you live, with tonight's shape"), T.R("Bigger when it is close to the Earth, and red on nights with a total eclipse you can see."));
            Switch("sun", T.R("The sun"), T.R("Crosses the sky with the day, where the landscape has a travelling sun"), T.R("Off: those landscapes are shown without a sun."));
            Switch("tray", T.R("Icon by the clock"), T.R("Right-click it for Day, Night or Dynamic"));
            var auto = new FToggle { Checked = Store.Autostart };
            string atext = T.R("Dayscape starts quietly when you log in, so your wallpaper keeps following the sun");
            Row(T.R("Start with Windows"), atext, auto, atext).Click += (s, a) => auto.Checked = !auto.Checked;
            auto.CheckedChanged += (s, a) => Store.Autostart = auto.Checked;
            var daily = Switch("shuffle", T.R("New theme every day"), T.R("Picks one of your themes each morning"));
            if (Screen.AllScreens.Length > 1) Under(daily, Switch("each", T.R("Different on each screen"), T.R("Off: the same one on all screens")));
            Switch("lockscreen", T.R("Lock screen too"), T.R(LockPic.Refused && en.Opt("lockscreen") ? "Windows didn't allow it. A workplace or school may have locked it" : "The lock screen shows the same picture"));
            var sizes = new[] { "screen", "1080", "1440", "2160", "2880", "max" };
            Choice(T.R("Picture size"), T.R("Same as your screens is sharpest and lightest"),
                   T.R("How big the wallpaper pictures are made. Bigger than your screens can't look sharper, it only uses more memory – but it's your choice."),
                   new[] { T.R("Same as my screens"), "1080p", "1440p", "4K", "5K", T.R("Original") }, Array.IndexOf(sizes, Store.Str(en.C, "quality", "screen")), i => en.SetOpt("quality", sizes[i]));
            Switch("accent", T.R("Accent colour from the picture"), T.R("Buttons and highlights match your wallpaper"));
            Space();
            Updates();

            var screens = Wall.Screens();
            if (screens.Count > 1)
            {
                Head(T.R("Leave a screen alone"));
                var alone = en.Alone();
                for (int i = 0; i < screens.Count; i++)
                {
                    var sc = screens[i];
                    string about = T.R("Dayscape doesn't change the wallpaper on the screens you switch on here");
                    var on = new FToggle { Checked = alone.Contains(sc.Key) };
                    Row(string.Format(T.R("Screen {0}"), i + 1) + " · " + sc.Value.Width + "×" + sc.Value.Height + (sc.Value.X == 0 && sc.Value.Y == 0 ? " · " + T.R("Main screen") : ""),
                        T.R("On: this screen keeps its own wallpaper. Off: it follows the sun."), on, about).Click += (s, a) => on.Checked = !on.Checked;
                    on.CheckedChanged += (s, a) => en.LeaveAlone(sc.Key, on.Checked);
                }
            }

            Head(T.R("Appearance"));
            var styles = new[] { "system", "dark", "light" };
            Choice(T.R("Dark mode"), "", T.R("How this window looks. Follow the device: dark when the rest of your computer is dark"), new[] { T.R("Follow the device"), T.R("On"), T.R("Off") }, Array.IndexOf(styles, Store.Str(en.C, "style", "system")), i =>
            {
                en.C["style"] = Fluent.Style = styles[i]; Store.Save(en.C);
                bool was = Fluent.Dark; Fluent.Load();
                if (was != Fluent.Dark) Reload();
            });
            var tint = new FToggle { Checked = Store.Str(en.C, "tinted", "True") == "True" }; string about2 = T.R("The window and its buttons take the colours of your wallpaper");
            Row(T.R("Colours from the picture"), about2, tint, about2).Click += (s, a) => tint.Checked = !tint.Checked;
            tint.CheckedChanged += (s, a) => { en.C["tinted"] = tint.Checked ? "True" : "False"; Store.Save(en.C); Look.Wanted = tint.Checked; Fluent.Repaint(Fluent.Paint); };
            var codes = new[] { "system", "en", "de", "es", "fr", "pl", "pt", "ru", "sv" };
            Choice(T.R("Language"), "", T.R("The language of this app and its icon by the clock"), new[] { T.R("Follow the device"), "English", "Deutsch", "Español", "Français", "Polski", "Português", "Русский", "Svenska" },
                   Array.IndexOf(codes, Store.Str(en.C, "language", "system")), i => { en.C["language"] = codes[i]; Store.Save(en.C); T.Set(codes[i]); Reload(); });
            About();
            box.Controls.Add(new Label { Bounds = new Rectangle(0, y, 1, D.P(16)) });
            KeyPreview = true;
            KeyDown += (s, a) => { if (a.KeyCode == Keys.Escape) Close(); };
            ready = true; box.Resize += (s, a) => Wide(); Wide();
            VisibleChanged += (s, a) => { if (Visible && scroll > 0) { int to = scroll; scroll = 0; BeginInvoke((Action)(() => box.AutoScrollPosition = new Point(0, to))); } };
        }

        void Where()
        {
            var field = new FField { Size = D.Z(230, 32) };
            var find = new FButton { Kind = FButton.K.Subtle, Glyph = Fluent.Here, Size = D.Z(32, 32), Location = D.At(236, 0), BackColor = Fluent.Surface };
            var both = new Panel { Size = D.Z(268, 32) };
            both.Controls.Add(field); both.Controls.Add(find);
            var row = Row(T.R("Location"), "", both, T.R("Sunrise and sunset are worked out for this place"));
            tip.SetToolTip(field.Box, T.R("Type your city – the sun is calculated for that place"));
            tip.SetToolTip(find, T.R("Finds where you are, so the sun and moon rise at the right time"));
            var b = field.Box;
            b.AutoCompleteMode = AutoCompleteMode.SuggestAppend; b.AutoCompleteSource = AutoCompleteSource.CustomSource;
            var src = new AutoCompleteStringCollection(); src.AddRange(Cities.All.Select(c => c.ToString()).ToArray());
            b.AutoCompleteCustomSource = src;
            b.Text = Store.Str(en.C, "city", "");
            Action Sunny = () =>
            {
                var p = en.Place(); int r, s; Sun.Times(DateTime.Today, p.Lat, p.Lon, out r, out s);
                Func<int, string> hm = x => string.Format("{0:00}:{1:00}", x / 3600, x / 60 % 60);
                row.Say(T.R("Location"), r < 0 || s < 0 ? T.R(Sun.Altitude(DateTime.Now, p.Lat, p.Lon) > 0 ? "The sun stays up all day" : "The sun stays down all day")
                                                        : string.Format(T.R("Sunrise {0} · Sunset {1}"), hm(r), hm(s)));
            };
            Action<City> Go = c =>
            {
                if (c.ToString() != Store.Str(en.C, "city", "")) { en.C["lat"] = c.Lat; en.C["lon"] = c.Lon; en.SetOpt("city", c.ToString()); }
                b.Text = c.ToString(); Sunny();
                if (en.On) top.Say(top.Title, string.Format(T.R("Your wallpaper follows the sun in {0}"), en.Place().Name));
            };
            Action Done = () => { var c = Cities.Find(b.Text); if (c != null && b.Text.Trim() != "") Go(c); else b.Text = Store.Str(en.C, "city", ""); };
            bool fresh = false;                                // a click marks it all, so you can type your city straight away
            b.GotFocus += (s, a) => fresh = true;
            b.MouseUp += (s, a) => { if (fresh && b.SelectionLength == 0) b.SelectAll(); fresh = false; };
            b.LostFocus += (s, a) => Done();
            b.KeyDown += (s, a) => { if (a.KeyCode == Keys.Enter) { a.SuppressKeyPress = true; Done(); } };
            find.Click += (s, a) =>
            {
                find.Enabled = false;
                var ui = SynchronizationContext.Current;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    City near = null;
                    try
                    {
                        using (var w = new System.Device.Location.GeoCoordinateWatcher())
                        {
                            w.Start(true);
                            for (int i = 0; i < 50 && w.Position.Location.IsUnknown && w.Permission != System.Device.Location.GeoPositionPermission.Denied; i++) Thread.Sleep(200);
                            var l = w.Position.Location;
                            if (!l.IsUnknown) near = Cities.All.OrderBy(c => l.GetDistanceTo(new System.Device.Location.GeoCoordinate(c.Lat, c.Lon))).First();
                        }
                    }
                    catch { }
                    ui.Post(__ =>
                    {
                        if (IsDisposed) return;
                        find.Enabled = true;
                        if (near != null) Go(near); else row.Say(T.R("Location"), T.R("Couldn't find you – allow location in Windows' settings, or type your city"));
                    }, null);
                });
            };
            Sunny();
        }

        void Space()
        {
            var size = new Label { AutoSize = true, ForeColor = Fluent.Sub, Text = "…" };
            var row = Row(T.R("Space used"), "", size, T.R("Your themes in full size. Right-click a theme to remove it."));
            var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                long n = 0;
                try { n = new DirectoryInfo(Store.Data).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { }
                ui.Post(__ => { if (IsDisposed) return; size.Text = n > 1000000000 ? (n / 1e9).ToString("0.0") + " GB" : (n / 1000000) + " MB"; row.Put(); row.Invalidate(); }, null);
            });
        }

        /// <summary>One button that looks, downloads and restarts.</summary>
        void Updates()
        {
            var up = new FButton();
            var row = Row("Dayscape " + Engine.MyVer, "", up, T.R("Downloads the new version and restarts Dayscape – your themes and settings stay"));
            Action<string> Say = text => { up.Text = text; up.Fit(); row.Put(); row.Invalidate(); };
            Action Offer = () =>
            {
                bool have = en.NewVer != null;
                up.Kind = have ? FButton.K.Accent : FButton.K.Standard;
                Say(have ? string.Format(T.R("Update to {0}"), en.NewVer) : T.R("Check for updates"));
            };
            var bar = new Panel { Visible = false, BackColor = Fluent.Surface, Bounds = new Rectangle(D.P(18), D.P(20), In - D.P(36), D.P(22)) };
            var prog = new FProgress { Dock = DockStyle.Fill };
            bar.Controls.Add(prog); row.Controls.Add(bar);
            Action Run = () =>
            {
                if (en.Updating) return;
                string fmt = T.R("Downloading update – {0} %");
                up.Visible = false; bar.Visible = true; bar.BringToFront(); prog.Set(fmt, 0);
                en.Update(pc => { if (!IsDisposed) prog.Set(fmt, pc); },
                          ok => { if (IsDisposed) return; bar.Visible = false; up.Visible = up.Enabled = true; Say(T.R("Couldn't update – try again later")); });
            };
            up.Click += (s, a) =>
            {
                if (en.NewVer != null) { Run(); return; }
                up.Enabled = false; Say(T.R("Looking…"));
                en.CheckUpdate(true, answered =>
                {
                    if (IsDisposed) return;
                    up.Enabled = true;
                    if (en.NewVer != null) { Offer(); Run(); }
                    else Say(T.R(answered ? "You have the latest version" : "No answer – check your internet"));
                });
            };
            Offer();
            if (en.Updating) up.Enabled = false;
            else if (en.NewVer == null)                        // already look when Settings opens, so the button says "Update to …"
                en.CheckUpdate(true, answered => { if (!IsDisposed && up.Enabled && !en.Updating && en.NewVer != null) Offer(); });
        }

        void About()
        {
            var fb = new FButton { Text = T.R("Feedback") }.Fit(); string what = T.R("What is good, what is wrong, or what do you miss?");
            Row(T.R("Feedback"), what, fb, what);
            fb.Click += (s, a) => { using (var f = new FeedbackForm()) f.ShowDialog(FindForm()); };
            y += D.P(14);
            var un = new FButton { Text = T.R("Uninstall Dayscape…") }.Fit();
            un.Location = new Point(Pad + In - un.Width, y); gone = un;
            tip.SetToolTip(un, T.R("Removes Dayscape, its themes and settings, and gives you your old wallpaper back"));
            un.Click += (s, a) =>
            {
                if (MessageBox.Show(this, T.R("Dayscape goes away with all its themes and settings, and your old wallpaper comes back. Your own photos are not touched."), "Dayscape",
                                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                en.IsGone = true;
                Close();
                en.Uninstall();
            };
            un.BackColor = Fluent.Bg; box.Controls.Add(un);
            y += D.P(40);
        }
    }

    // ---------------------------------------------------------------- start
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool tray = args.Contains("--tray");
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var conf = Store.Load();
            T.Set(Store.Str(conf, "language", "system"));
            if (args.Contains("--uninstall")) { Uninstall(args.Contains("--quiet")); return; }
            if (!Path.GetDirectoryName(Application.ExecutablePath).Equals(Store.Home, StringComparison.OrdinalIgnoreCase))
            {
                Fluent.Style = Store.Str(conf, "style", "system"); Fluent.Load();
                using (var f = new SetupForm()) { f.ShowDialog(); if (!f.RunHere) return; }
            }
            else Setup.Register(false);
            bool created;
            using (var one = new Mutex(true, "Dayscape-one-" + Environment.UserName, out created))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Dayscape-open-" + Environment.UserName))
            {
                if (!created && args.Contains("--wait"))               // just updated: the old copy is closing
                {
                    try { created = one.WaitOne(20000); } catch (AbandonedMutexException) { created = true; }
                }
                if (!created) { if (!tray) wake.Set(); return; }       // already running: just open its window
                var en = new Engine(!tray);
                // a second start (from the Start menu) opens the window of the one already running
                var ctx = SynchronizationContext.Current;
                var waiter = new Thread(() => { while (true) { wake.WaitOne(); ctx.Post(_ => en.ShowWindow(), null); } }) { IsBackground = true };
                waiter.Start();
                if (tray) Engine.Trim();
                Application.Run(en);
            }
        }

        /// <summary>From Windows' list of installed apps.</summary>
        static void Uninstall(bool quiet)
        {
            if (!quiet && MessageBox.Show(T.R("Dayscape goes away with all its themes and settings, and your old wallpaper comes back. Your own photos are not touched."), "Dayscape", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Setup.CloseRunning();
            if (SynchronizationContext.Current == null) SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            new Engine(false, true).Uninstall();
            Thread.Sleep(1200);                                // every program is told about the colours in the background
        }
    }

    /// <summary>A real installation, for you only (no admin): own folder, the Start menu's All apps, and Windows' list of installed apps.</summary>
    static class Setup
    {
        public static void CloseRunning()
        {
            foreach (var p in Process.GetProcessesByName("Dayscape"))
                try
                {
                    if (p.Id == Process.GetCurrentProcess().Id || !p.MainModule.FileName.Equals(Store.Exe, StringComparison.OrdinalIgnoreCase)) continue;
                    p.Kill(); p.WaitForExit(5000);
                }
                catch { }
        }

        public static void Shortcut(string where)
        {
            var shell = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(shell);
            object lnk = shell.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { where });
            var lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { Store.Exe });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { T.R("Wallpaper that follows the sun") });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            Marshal.ReleaseComObject(lnk); Marshal.ReleaseComObject(sh);
        }

        /// <summary>Written at the first start of every version, so an update keeps Windows' list right.</summary>
        public static void Register(bool now)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Store.UnKey))
                {
                    if (!now && Convert.ToString(k.GetValue("DisplayVersion")) == Engine.MyVer) return;
                    k.SetValue("DisplayName", "Dayscape"); k.SetValue("Publisher", "Dazfasta");
                    k.SetValue("DisplayIcon", Store.Exe); k.SetValue("InstallLocation", Store.Home);
                    k.SetValue("UninstallString", "\"" + Store.Exe + "\" --uninstall"); k.SetValue("QuietUninstallString", "\"" + Store.Exe + "\" --uninstall --quiet");
                    k.SetValue("URLInfoAbout", "https://github.com/" + Engine.Repo);
                    k.SetValue("EstimatedSize", (int)(new FileInfo(Store.Exe).Length / 1024), RegistryValueKind.DWord);
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("DisplayVersion", Engine.MyVer);
                }
                if (!File.Exists(Store.StartMenu)) Shortcut(Store.StartMenu);
            }
            catch { }
        }

        public static void Install(bool desktop)
        {
            Directory.CreateDirectory(Store.Home);
            CloseRunning();
            File.Copy(Application.ExecutablePath, Store.Exe, true);
            Shortcut(Store.StartMenu);
            if (desktop) Shortcut(Store.Desktop);
            Register(true);
        }
    }

    /// <summary>The window you meet when you open the downloaded file.</summary>
    class SetupForm : Form
    {
        public bool RunHere;
        public SetupForm()
        {
            bool have = File.Exists(Store.Exe);
            Text = "Dayscape"; Font = Fluent.UI(10f); AutoScaleMode = AutoScaleMode.None;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            BackColor = Fluent.Bg; ForeColor = Fluent.Text; ClientSize = D.Z(460, 300); Fluent.Window(this);
            var pic = new PictureBox { Image = new Icon(Icon, D.P(64), D.P(64)).ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Bounds = D.R(198, 24, 64, 64) };
            var h = new Label { Text = "Dayscape " + Engine.MyVer, Font = Fluent.Strong(16f), TextAlign = ContentAlignment.MiddleCenter, Bounds = D.R(10, 94, 440, 36) };
            var t = new Label { Text = T.R("Wallpaper that follows the sun"), ForeColor = Fluent.Sub, TextAlign = ContentAlignment.TopCenter, Bounds = D.R(20, 132, 420, 44) };
            var desk = new FToggle { BackColor = Fluent.Bg, Checked = File.Exists(Store.Desktop), Location = D.At(110, 188) };
            var dl = new Label { Text = T.R("Shortcut on the desktop"), AutoSize = true, Location = D.At(162, 189) };
            dl.Click += (s, e) => desk.Checked = !desk.Checked;
            var go = new FButton { Kind = FButton.K.Accent, Text = T.R(have ? "Update" : "Install"), Bounds = D.R(130, 236, 200, 38) };
            bool done = false;
            go.Click += (s, e) =>
            {
                if (done) { Process.Start(Store.Exe, "--wait"); Close(); return; }
                try
                {
                    Setup.Install(desk.Checked);
                    done = true; desk.Visible = dl.Visible = false;
                    h.Text = T.R("Dayscape is installed"); t.Text = T.R("You find it in the Start menu, under All apps");
                    go.Text = T.R("Open Dayscape"); go.Invalidate();
                }
                catch (Exception ex)                       // couldn't copy (e.g. a locked-down PC): just run from here
                {
                    try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "dayscape-install.log"), ex.ToString()); } catch { }
                    RunHere = true; Close();
                }
            };
            Controls.AddRange(new Control[] { pic, h, t, desk, dl, go });
            AcceptButton = go; ActiveControl = go;
            Shown += (s, e) => { TopMost = true; Activate(); TopMost = false; };
        }
    }
}
