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
[assembly: AssemblyVersion("0.1.7.0")]
[assembly: AssemblyFileVersion("0.1.7.0")]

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
        public string Id, Dir, Name, Kind, Category;
        public int Count;
        public List<double[]> Solar = new List<double[]>();          // [altitude, azimuth, picture]
        public List<double[]> Timed = new List<double[]>();          // [fraction of day, picture]
        public Dictionary<string, int[]> Phases = new Dictionary<string, int[]>();
        public List<string> Light = new List<string>();              // where in the day each picture belongs, see Moments
        public bool IsLight { get { return Kind == "light"; } }
        /// <summary>One of Dayscape's own landscapes from before the light could wander: new pictures are waiting.</summary>
        public bool IsOld { get { return Category == "Dayscape Originals" && !IsLight; } }

        public string Img(int i) { return Path.Combine(Dir, "img-" + i + ".jpg"); }
        public string Small(int i)
        {
            string s = Path.Combine(Dir, "small-" + i + ".jpg");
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
                day = all.Where(i => Light[i].StartsWith("d1:")).OrderBy(i => Math.Abs(N(Light[i].Substring(3)))).First();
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
        Theme theme;

        public static Plan Make(Theme t, double lat, double lon, DateTime day0)
        {
            var p = new Plan { Day0 = day0, theme = t };
            Sun.Times(day0, lat, lon, out p.Rise, out p.Set);
            var raw = new List<Seg>();
            for (int m = 0; m < 24 * 60; m += 2)
            {
                int pic = t.Pick(day0.AddMinutes(m), lat, lon, p.Rise, p.Set);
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
            if (theme.IsLight && cap >= 3600) return Math.Min(Len(prev), Len(i));       // the light wanders all day: always on its way to the next
            if (!theme.IsLight && cap > 3 && !theme.SameLight(Segs[prev].Pic, Segs[i].Pic)) cap = 3;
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

        public static void Set(string path)
        {
            var w = Com();
            if (w != null)
            {
                try
                {
                    w.SetPosition(4);                       // fill: covers every screen, nothing stretched
                    w.SetWallpaper(null, path);
                    Marshal.ReleaseComObject(w);
                    return;
                }
                catch { }
            }
            SystemParametersInfo(0x14, 0, path, 3);        // SPI_SETDESKWALLPAPER, save + tell everyone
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
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static Dictionary<string, object> Load()
        {
            try
            {
                var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(ConfFile, Encoding.UTF8));
                if (d != null) return d;
            }
            catch { }
            return new Dictionary<string, object>();
        }

        public static void Save(Dictionary<string, object> c)
        {
            Directory.CreateDirectory(Data);
            string tmp = ConfFile + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(c), Encoding.UTF8);
            if (File.Exists(ConfFile)) File.Replace(tmp, ConfFile, null); else File.Move(tmp, ConfFile);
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

        public static void DrawCover(Graphics g, Image im, Rectangle r)
        {
            double s = Math.Max(r.Width / (double)im.Width, r.Height / (double)im.Height);
            double w = r.Width / s, h = r.Height / s;
            g.DrawImage(im, r, new RectangleF((float)((im.Width - w) / 2), (float)((im.Height - h) / 2), (float)w, (float)h), GraphicsUnit.Pixel);
        }
    }

    // ---------------------------------------------------------------- gallery: Apple's wallpapers in 6K, fetched when picked
    static class Gallery
    {
        public class Item { public string Name; public string[] Files; public int MB; public string Day, Night, Apple, Res, Own; public int[][] Phases; }
        // popular anime and game themes, from two well-known collections on GitHub (always the same version of them)
        const string Adi = "https://raw.githubusercontent.com/adi1090x/dynamic-wallpaper/65d515de0dc0625a3c405cfb232aee4f0048c5c4/images/";
        const string Saint = "https://raw.githubusercontent.com/saint-13/Linux_Dynamic_Wallpapers/45128514ae51c6647ab3e427dda2de40c74a40e5/Dynamic_Wallpapers/";
        static Item Web(string name, int mb, string res, string where, string pattern, int[] numbers, int[] sunrise, int[] day, int[] sunset, int[] night)
        {
            var files = numbers.Select(i => where + string.Format(pattern, i)).ToArray();
            return new Item { Name = name, MB = mb, Res = res, Files = files, Phases = new[] { sunrise, day, sunset, night }, Day = files[day[day.Length / 2]], Night = files[night[night.Length / 2]] };
        }
        // Dayscape's own landscapes: 116 pictures each in 8K, in a zip that belongs to the release
        const string Rel = "https://github.com/Dazfasta/dayscape/releases/download/v0.1.6/", Pre = "https://raw.githubusercontent.com/Dazfasta/dayscape/v0.1.6/themes/";
        static Item Mine(string name, int mb, string key)
        {
            return new Item { Name = name, MB = mb, Res = "8K", Own = key, Files = new string[0], Day = Pre + key + "-day.jpg", Night = Pre + key + "-night.jpg" };
        }
        // the drawn Big Sur landscapes: one picture for every time of day, straight from Apple's own server
        const string A = "https://updates.cdn-apple.com/2025/mobileassets/072-29818/74AF556A-DC02-429B-894B-23AB61E2A5F9/com_apple_MobileAsset_DesktopPicture/";
        const string G = "https://media.512pixels.net/downloads/macos-wallpapers-6k/", U = "https://media.512pixels.net/wp-content/uploads/2025/06/";
        public const string Credit = "512pixels.net";
        public static readonly Item[] All =
        {
            Mine("Oasis", 176, "oasis"),
            Mine("Fjord", 31, "fjord"),
            Mine("Canyon", 34, "canyon"),
            Mine("Winter Lake", 54, "winter-lake"),
            Mine("Fuji", 51, "fuji"),
            Mine("Pyramids", 28, "pyramids"),
            new Item { Name = "Beach", MB = 65, Files = new[] { "The Beach.heic" }, Apple = "c854fc48a85b79733a549908eb9959b80f08ba59.zip", Day = Saint + "TheBeach/TheBeach-01.jpg", Night = Saint + "TheBeach/TheBeach-02.jpg" },
            new Item { Name = "Cliffs", MB = 78, Files = new[] { "The Cliffs.heic" }, Apple = "4ec43fc83806b6c451a59211da2824ffd353ccc9.zip", Day = Saint + "LakeTheCliff/LakeTheCliff-0.jpg", Night = Saint + "LakeTheCliff/LakeTheCliff-1.jpg" },
            new Item { Name = "Lake", MB = 81, Files = new[] { "The Lake.heic" }, Apple = "80f7969da23eae78caac64a3c7748c68c7ddf5df.zip", Day = Saint + "TheLake/TheLake-0.jpg", Night = Saint + "TheLake/TheLake-1.jpg" },
            new Item { Name = "Desert", MB = 74, Files = new[] { "The Desert.heic" }, Apple = "ae505af39585154da2b94a135c385a2b686a8016.zip", Day = Saint + "TheDesert/TheDesert-0.jpg", Night = Saint + "TheDesert/TheDesert-1.jpg" },
            new Item { Name = "Tahoe Beach", MB = 83, Files = new[] { "26-Tahoe-Beach-Dawn.png", "26-Tahoe-Beach-Day.png", "26-Tahoe-Beach-Dusk.png", "26-Tahoe-Beach-Night.png" },
                       Day = "https://media.512pixels.net/wp-content/uploads/2025/08/26-Tahoe-Beach-Day-thumb.jpeg", Night = "https://media.512pixels.net/wp-content/uploads/2025/08/26-Tahoe-Beach-Night-thumb.jpeg" },
            new Item { Name = "Tahoe", MB = 105, Files = new[] { "26-Tahoe-Light-6K.png", "26-Tahoe-Dark-6K.png" }, Day = U + "26-Tahoe-Light-6K-thumb.jpeg", Night = U + "26-Tahoe-Dark-6K-thumb.jpeg" },
            new Item { Name = "Sequoia", MB = 9, Files = new[] { "15-Sequoia-Light-6K.jpg", "15-Sequoia-Dark-6K.jpg" }, Day = U + "15-Sequoia-Light-thumbnail.jpg", Night = U + "15-Sequoia-Dark-thumbnail.jpg" },
            new Item { Name = "Sonoma", MB = 5, Files = new[] { "14-Sonoma-Light.jpg", "14-Sonoma-Dark.jpg" }, Day = U + "14-Sonoma-Light-thumb.jpg", Night = U + "14-Sonoma-Dark-thumb.jpg" },
            new Item { Name = "Ventura", MB = 10, Files = new[] { "13-Ventura-Light.jpg", "13-Ventura-Dark.jpg" }, Day = U + "13-Ventura-Light-thumb.jpg", Night = U + "13-Ventura-Dark-thumb.jpg" },
            new Item { Name = "Monterey", MB = 39, Files = new[] { "12-Monterey-Light.jpg", "12-Monterey-Dark.jpg" }, Day = U + "12-Light-thumbnail.jpg", Night = U + "12-Dark-thumbnail.jpg" },
            new Item { Name = "Big Sur", MB = 17, Files = new[] { "11-Big-Sur-Day-6k.jpg", "11-Big-Sur-Night-6k.jpg" }, Day = U + "11-0-Day-thumbnail.jpg", Night = U + "11-0-Night-thumbnail.jpg" },
            new Item { Name = "Big Sur Color", MB = 12, Files = new[] { "11-Big-Sur-Color-Day-6k.jpg", "11-Big-Sur-Color-Night-6k.jpg" }, Day = U + "11-0-Color-Day-thumbnails.jpg", Night = U + "11-0-Color-Night-thumbnails.jpg" },
            new Item { Name = "Catalina", MB = 68, Files = new[] { "10-15-Day-6k.jpg", "10-15-Night-6k.jpg" }, Day = U + "10-15-Day-thumb.jpg", Night = U + "10-15-Night-thumb.jpg" },
            new Item { Name = "Mojave", MB = 35, Files = new[] { "10-14-Day-6k.jpg", "10-14-Night-6k.jpg" },
                       Day = "https://media.512pixels.net/downloads/macos-wallpapers-thumbs/10-14-Day-Thumb.jpg", Night = "https://media.512pixels.net/downloads/macos-wallpapers-thumbs/10-14-Night-Thumb.jpg" },
            Web("Lofi Girl", 22, "4K", Saint, "LofiGirl/LofiGirl-{0}.png", Enumerable.Range(1, 6).ToArray(), new[] { 0, 1 }, new[] { 2 }, new[] { 3, 4 }, new[] { 5 }),
            Web("Tokyo Street", 2, "HD", Adi, "tokyo/{0}.jpg", new[] { 0, 6, 12 }, new[] { 1 }, new[] { 2 }, new[] { 1 }, new[] { 0 }),
            Web("Outset Island", 5, "4K", Adi, "island/{0}.jpg", new[] { 0, 5, 12, 16 }, new[] { 1 }, new[] { 2 }, new[] { 3 }, new[] { 0 }),
            Web("Cyberpunk City", 29, "4K", Saint, "cyberpunk-01/cyberpunk-01-{0}.jpg", Enumerable.Range(0, 16).ToArray(), new[] { 12, 13 }, new[] { 14, 15, 0, 1, 2, 3, 4 }, new[] { 5, 6, 7 }, new[] { 8, 9, 10, 11 }),
            Web("Firewatch", 18, "2K", Adi, "firewatch/{0}.png", Enumerable.Range(0, 24).ToArray(), new[] { 4, 5, 6, 7 }, new[] { 8, 9, 10, 11, 12, 13, 14, 15 }, new[] { 16, 17, 18, 19 }, new[] { 20, 21, 22, 23, 0, 1, 2, 3 }),
            Web("Japanese Room", 2, "HD", Adi, "room/{0}.jpg", new[] { 0, 6, 12 }, new[] { 1 }, new[] { 2 }, new[] { 1 }, new[] { 0 }),
            Web("Izakaya", 2, "HD", Adi, "street/{0}.jpg", new[] { 0, 6, 12 }, new[] { 1 }, new[] { 2 }, new[] { 1 }, new[] { 0 }),
            Web("City Corner", 3, "HD", Adi, "market/{0}.jpg", new[] { 0, 6, 12 }, new[] { 1 }, new[] { 2 }, new[] { 1 }, new[] { 0 }),
            Web("Autumn House", 3, "HD", Adi, "home/{0}.jpg", new[] { 0, 6, 12 }, new[] { 1 }, new[] { 2 }, new[] { 1 }, new[] { 0 }),
            Web("Quiet Street", 2, "HD", Adi, "colony/{0}.jpg", new[] { 0, 6, 12 }, new[] { 1 }, new[] { 2 }, new[] { 1 }, new[] { 0 }),
            Web("Summer House", 2, "HD", Saint, "ExternalHimitsuHouse/ExternalHimitsuHouse-{0}.jpg", Enumerable.Range(1, 2).ToArray(), new[] { 1, 0 }, new[] { 0 }, new[] { 0, 1 }, new[] { 1 }),
            Web("BitDay", 9, "2K", Adi, "bitday/{0}.png", new[] { 0, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 21 }, new[] { 2, 3 }, new[] { 4, 5, 6, 7, 8 }, new[] { 9, 10 }, new[] { 11, 0, 1 }),
        };

        public static bool Have(Item it)
        {
            return Store.AllThemes().Any(t => t.Name == it.Name);
        }

        /// <summary>Small day/night card for the gallery (two ≈50 kB pictures, fetched once and kept).</summary>
        static readonly object oneThumb = new object();
        public static string Thumb(Item it)
        {
            string dir = Path.Combine(Store.Cache, "thumbs"), out_ = Path.Combine(dir, Regex.Replace(it.Name.ToLowerInvariant(), "[^a-z0-9]+", "-") + "-2.jpg");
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

        /// <summary>Downloads the pictures (progress 0–1 as it goes) and makes a theme of them: Day/Light by day, Night/Dark by night.</summary>
        public static Theme Get(Item it, Action<double> progress)
        {
            Directory.CreateDirectory(Store.Themes);
            string tmp = Path.Combine(Store.Themes, ".get-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                if (it.Own != null)
                {
                    string zip = Path.Combine(tmp, "t.zip");
                    using (var w = Engine.Web())
                    using (var src = w.OpenRead(Rel + "theme-" + it.Own + ".zip"))
                    using (var dst = File.Create(zip))
                    {
                        long total = 0; long.TryParse(w.ResponseHeaders[HttpResponseHeader.ContentLength] ?? "0", out total);
                        if (total <= 0) total = (long)it.MB * 1000000;
                        var buf = new byte[1 << 16]; long got = 0; int r;
                        while ((r = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, r); got += r;
                            progress(0.9 * Math.Min(1.0, got / (double)total));
                        }
                    }
                    using (var z = ZipFile.OpenRead(zip))
                        foreach (var en in z.Entries)              // only the files a theme is made of
                            if (Regex.IsMatch(en.FullName, @"^(theme\.json|(img|small)-\d+\.jpg)$")) en.ExtractToFile(Path.Combine(tmp, en.FullName));
                    File.Delete(zip);
                    if (Theme.Load(tmp) == null) throw new InvalidDataException(T.R("Couldn't read the pictures"));
                    // an older copy gets its new pictures in the same folder, so it stays where it is used
                    var had = Store.AllThemes().FirstOrDefault(x => x.Name == it.Name && x.IsOld);
                    string home = had != null ? had.Dir : Store.Slug("dayscape-" + it.Own), away = tmp + "-old";
                    if (had != null) Directory.Move(home, away);
                    try { Directory.Move(tmp, home); }
                    catch { if (had != null) Directory.Move(away, home); throw; }
                    Import.TryDelete(away);
                    var mine = Theme.Load(home);
                    Import.MakeSmall(mine);
                    progress(1);
                    return mine;
                }
                if (it.Apple != null)
                {
                    string zip = Path.Combine(tmp, "a.zip"), heic = Path.Combine(tmp, it.Files[0]);
                    using (var w = Engine.Web())
                    using (var src = w.OpenRead(A + it.Apple))
                    using (var dst = File.Create(zip))
                    {
                        long total = 0; long.TryParse(w.ResponseHeaders[HttpResponseHeader.ContentLength] ?? "0", out total);
                        if (total <= 0) total = (long)it.MB * 1000000;
                        var buf = new byte[1 << 16]; long got = 0; int r;
                        while ((r = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, r); got += r;
                            progress(0.55 * Math.Min(1.0, got / (double)total));
                        }
                    }
                    using (var z = ZipFile.OpenRead(zip)) z.GetEntry("AssetData/" + it.Files[0]).ExtractToFile(heic);
                    File.Delete(zip);
                    return Heic.Add(heic, "gallery", f => progress(0.55 + 0.45 * f));
                }
                int n = it.Files.Length;
                for (int k = 0; k < n; k++)
                {
                    string raw = Path.Combine(tmp, "src-" + k);
                    using (var w = Engine.Web())
                    using (var src = w.OpenRead(it.Phases != null ? it.Files[k] : G + it.Files[k]))
                    using (var dst = File.Create(raw))
                    {
                        long total = 0; long.TryParse(w.ResponseHeaders[HttpResponseHeader.ContentLength] ?? "0", out total);
                        if (total <= 0) total = (long)it.MB * 1000000 / n;
                        var buf = new byte[1 << 16]; long got = 0; int r;
                        while ((r = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, r); got += r;
                            progress(0.85 * (k + Math.Min(1.0, got / (double)total)) / n);
                        }
                    }
                    using (var im = Pics.Open(raw)) Pics.SaveJpg(im, Path.Combine(tmp, "img-" + k + ".jpg"), 95);
                    File.Delete(raw);
                    GC.Collect();                                  // 6K pictures: give the memory back right away
                }
                progress(0.9);
                var e = new Dictionary<string, object>();
                if (it.Phases != null) { var q = new[] { "sunrise", "day", "sunset", "night" }; for (int k = 0; k < 4; k++) e[q[k]] = it.Phases[k]; }
                else if (n == 4) { e["sunrise"] = new[] { 0 }; e["day"] = new[] { 1 }; e["sunset"] = new[] { 2 }; e["night"] = new[] { 3 }; }
                else { e["day"] = new[] { 0 }; e["night"] = new[] { 1 }; e["sunrise"] = new[] { 1, 0 }; e["sunset"] = new[] { 0, 1 }; }
                var meta = new Dictionary<string, object> { { "name", it.Name }, { "kind", "phases" }, { "entries", e }, { "count", n },
                                                            { "source", it.Phases != null ? "web" : "gallery" }, { "category", it.Phases != null ? "GitHub" : "macOS · " + Credit } };
                File.WriteAllText(Path.Combine(tmp, "theme.json"), new JavaScriptSerializer().Serialize(meta), Encoding.UTF8);
                string dest = Store.Slug(it.Name);
                Directory.Move(tmp, dest);
                var t = Theme.Load(dest);
                Import.MakeSmall(t);
                progress(1);
                return t;
            }
            finally { Import.TryDelete(tmp); }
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
            var want = z.Entries.Where(e => e.Name != "" && Regex.IsMatch(e.Name, @"^(img|small)-\d+\.jpg$|^theme\.json$", RegexOptions.IgnoreCase)).ToList();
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
        volatile bool busy;

        public Engine(bool showWindow)
        {
            Me = this;
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            C = Store.Load();
            Fluent.Load();
            ToolStripManager.Renderer = new FMenu();
            BuildTray();
            SystemEvents.UserPreferenceChanged += (s, e) => ui.Post(_ => Restyle(), null);
            timer.Tick += (s, e) => { timer.Stop(); Tick(); };
            settle.Interval = 2000;
            settle.Tick += (s, e) => { settle.Stop(); shownKey = null; Refresh(); };
            SystemEvents.DisplaySettingsChanged += (s, e) => Later();
            SystemEvents.TimeChanged += (s, e) => Later();
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) Later(); };
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionUnlock) Later(); };
            if (On) Refresh();
            if (showWindow || !On) ShowWindow();
            try { File.Delete(Application.ExecutablePath + ".old"); } catch { }   // left from the last update
            updTimer.Interval = 90 * 1000;                     // first look a minute after start, then every 6 h (asks GitHub at most once a day)
            updTimer.Tick += (s, e) => { updTimer.Interval = 6 * 3600 * 1000; CheckUpdate(false); };
            updTimer.Start();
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

        public static WebClient Web()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2 on older Windows 10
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
            tray.BalloonTipTitle = "Dayscape";
            tray.BalloonTipText = text;
            tray.ShowBalloonTip(5000);
        }

        /// <summary>Windows switched light/dark or accent: reopen the window in the new look.</summary>
        void Restyle()
        {
            if (!Fluent.Load()) return;
            if (win == null || win.IsDisposed || win.OwnedForms.Length > 0) return;
            var b = win.Bounds; var st = win.WindowState;
            win.Close();
            ShowWindow();
            if (win != null) { win.Bounds = b; win.WindowState = st; }
        }

        void Later() { ui.Post(_ => { settle.Stop(); settle.Start(); }, null); }

        // ---------- tray ----------
        void BuildTray()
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
            quit.ToolTipText = T.R("Turns Dayscape off and brings back your old wallpaper");
            menu.Items.Add(quit);
            menu.ShowItemToolTips = true;
            FMenu.Style(menu);
            menu.Opening += (s, e) => SyncMenu();
            tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "Dayscape", ContextMenuStrip = menu, Visible = true };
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

        /// <summary>The picture for a non-dynamic mode: "day", "night" or "pic:N" (one picture kept all day).</summary>
        public static int Fixed(Theme t, string mode)
        {
            int d, n; t.DayNight(out d, out n);
            if (mode.StartsWith("pic:")) { int k; if (int.TryParse(mode.Substring(4), out k) && k >= 0 && k < t.Count) return k; return d; }
            return mode == "night" ? n : d;
        }

        /// <summary>Keep one picture of a theme all day (turns Dayscape on with that theme if needed).</summary>
        public void Keep(Theme t, int pic)
        {
            if (!On || CurrentTheme() == null || CurrentTheme().Id != t.Id) Use(t);
            SetMode("pic:" + pic);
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
            if (!On)
            {
                C["previous"] = Wall.Current().Select(x => (object)x).ToArray();
                Store.Autostart = true;
            }
            C["theme"] = t.Id;
            C["active"] = "True";
            C["mode"] = "dynamic";
            Store.Save(C);
            plan = null; shownKey = null;
            Refresh();
        }

        public void TurnOff()
        {
            timer.Stop();
            object prev;
            if (C.TryGetValue("previous", out prev) && prev is object[])
                Wall.Restore(((object[])prev).Select(o => ((object[])o).Select(x => Convert.ToString(x)).ToArray()).ToList());
            C.Remove("previous");
            C["active"] = "False";
            Store.Save(C);
            Store.Autostart = false;
            shownKey = null;
        }

        void QuitAll()
        {
            TurnOff();
            tray.Visible = false;
            if (win != null) win.Close();
            ExitThread();
        }

        public void Uninstall()
        {
            TurnOff();
            tray.Visible = false;
            try { File.Delete(Store.StartMenu); } catch { }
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
            string id = Store.Str(C, "theme", "");
            if (theme == null || theme.Id != id) { theme = Store.AllThemes().FirstOrDefault(x => x.Id == id); plan = null; }
            return theme;
        }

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
            theme = null; plan = null;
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
            if (plan == null || plan.Day0 != now.Date) plan = PlanFor(t, now.Date);
            double sec = (now - now.Date).TotalSeconds;
            string mode = Store.Str(C, "mode", "dynamic");
            int a, b; double f, fs, fl;
            double wait;
            if (mode != "dynamic")
            {
                a = Fixed(t, mode); b = -1; f = 0;
                wait = 86400 - sec + 5;
            }
            else
            {
                plan.At(sec, Cap(), out a, out b, out f, out fs, out fl);
                if (b >= 0 && fl > 30)
                {
                    int steps = Math.Max(2, Math.Min(24, (int)(fl / (t.IsLight ? 180 : 90))));
                    int k = Math.Min(steps - 1, (int)(f * steps));
                    f = (k + 1) / (double)(steps + 1);
                    wait = fs + (k + 1) * fl / steps - sec;
                }
                else
                {
                    if (b >= 0) { a = b; b = -1; }
                    wait = plan.NextFade(sec, Cap()) - sec;
                }
                double toMidnight = 86400 - sec + 5;
                if (wait > toMidnight) wait = toMidnight;
            }
            Show(t, a, b, f);
            timer.Interval = (int)Math.Max(1000, Math.Min(int.MaxValue, wait * 1000));
            timer.Start();
        }

        void Show(Theme t, int a, int b, double f)
        {
            string key = t.Id + ":" + a + ":" + b + ":" + f.ToString("0.000", CultureInfo.InvariantCulture);
            if (key == shownKey) return;
            if (busy) { pending = true; return; }
            shownKey = key;
            if (b < 0) { Wall.Set(t.Img(a)); return; }
            busy = true;
            // mixing two big pictures takes a moment – do it quietly in the background
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string path = null;
                try
                {
                    Directory.CreateDirectory(Store.Cache);
                    string pa = Fit(t, a), pb = Fit(t, b);
                    foreach (var old in Directory.GetFiles(Store.Cache, "fit-*.jpg")) if (old != pa && old != pb) try { File.Delete(old); } catch { }
                    using (var A = Pics.Open(pa))
                    using (var B = Pics.Open(pb))
                    {
                        using (var m = Pics.Mix(A, B, f, A.Width, A.Height))
                        {
                            frameFlip ^= 1;
                            path = Path.Combine(Store.Cache, "frame-" + frameFlip + ".jpg");
                            Pics.SaveJpg(m, path, 92);
                        }
                    }
                }
                catch { path = null; }
                ui.Post(__ =>
                {
                    busy = false;
                    if (path != null) Wall.Set(path); else shownKey = null;
                    Trim();
                    if (pending) { pending = false; Tick(); }
                }, null);
            });
        }

        /// <summary>The picture at your screen's size, kept while it is in use: an 8K picture is opened once, not at every step of a fade.</summary>
        static string Fit(Theme t, int i)
        {
            var big = Screen.AllScreens.Select(s => s.Bounds).OrderBy(r => r.Width * r.Height).Last();
            string src = t.Img(i), out_ = Path.Combine(Store.Cache, "fit-" + (t.Id + "|" + i + "|" + big.Width + "x" + big.Height + "|" + File.GetLastWriteTimeUtc(src).Ticks).GetHashCode().ToString("x8") + ".jpg");
            if (File.Exists(out_)) return out_;
            string part = out_ + ".part";
            using (var ms = new MemoryStream(File.ReadAllBytes(src)))
            using (var im = Image.FromStream(ms, false, false))
            {
                double s_ = Math.Min(1.0, Math.Max(big.Width / (double)im.Width, big.Height / (double)im.Height));
                using (var m = Pics.Mix(im, null, 0, (int)Math.Round(im.Width * s_), (int)Math.Round(im.Height * s_))) Pics.SaveJpg(m, part, 96);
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
            if (disposing) { tray.Dispose(); timer.Dispose(); settle.Dispose(); }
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
            StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi;
            Fluent.Window(this);
            int W = 460, m = 22;
            string info = "Dayscape " + Engine.MyVer + " · Windows " + (Environment.OSVersion.Version.Build >= 22000 ? "11" : "10") + " (" + Environment.OSVersion.Version.Build + ")";
            var ask = new Label { Text = T.R("What is good, what is wrong, or what do you miss?"), AutoSize = true, MaximumSize = new Size(W - 2 * m, 0), Location = new Point(m, 18) };
            Color field = Fluent.Dark ? Color.FromArgb(45, 45, 45) : Color.White;
            var text = new TextBox { Multiline = true, AcceptsReturn = true, MaxLength = 5000, BorderStyle = BorderStyle.FixedSingle, BackColor = field, ForeColor = Fluent.Text,
                                     ScrollBars = ScrollBars.None, Bounds = new Rectangle(m, 62, W - 2 * m, 130) };
            var l2 = new Label { Text = T.R("Email or Discord, if you want an answer (optional)"), AutoSize = true, MaximumSize = new Size(W - 2 * m, 0), Location = new Point(m, 204) };
            var who = new TextBox { MaxLength = 200, BorderStyle = BorderStyle.FixedSingle, BackColor = field, ForeColor = Fluent.Text, Bounds = new Rectangle(m, 246, W - 2 * m, 28) };
            var also = new Label { Text = string.Format(T.R("Also sent: {0}"), info), AutoSize = true, MaximumSize = new Size(W - 2 * m, 0), ForeColor = Fluent.Sub, Location = new Point(m, 284) };
            var say = new Label { AutoSize = true, MaximumSize = new Size(W - 2 * m - 130, 0), Location = new Point(m, 336) };
            var send = new FButton { Text = T.R("Send"), Kind = FButton.K.Accent, BackColor = Fluent.Bg, Enabled = false }.Fit();
            send.Location = new Point(W - m - send.Width, 332);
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
            ClientSize = new Size(W, 384);
        }
    }

    class Preview : Control
    {
        public Image Pic;
        public string Big = "", SmallText = "";
        public Preview() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            // 16:9, as big as fits, centred, rounded corners
            int w = Width, h = (int)(Width * 9 / 16.0);
            if (h > Height) { h = Height; w = (int)(h * 16 / 9.0); }
            var r = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
            using (var path = Round(r, 14))
            {
                if (Pic != null) { g.SetClip(path); Pics.DrawCover(g, Pic, r); g.ResetClip(); }
                else
                {
                    using (var br = new SolidBrush(Fluent.Surface)) g.FillPath(br, path);      // no theme yet: say what to do
                    TextRenderer.DrawText(g, T.R("Click a theme below to download it"), Font, Rectangle.Inflate(r, -12, -12), Fluent.Sub,
                                          TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                }
            }
            if (Big != "")
            {
                using (var fb = new Font("Segoe UI Semibold", 22f))
                using (var fs = new Font("Segoe UI", 9f))
                {
                    var s1 = g.MeasureString(Big, fb); var s2 = g.MeasureString(SmallText, fs);
                    var box = new RectangleF(r.Left + 16, r.Bottom - 16 - s1.Height - s2.Height - 12, Math.Max(s1.Width, s2.Width) + 20, s1.Height + s2.Height + 12);
                    using (var p2 = Round(Rectangle.Round(box), 10))
                    using (var br = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillPath(br, p2);
                    g.DrawString(Big, fb, Brushes.White, box.Left + 10, box.Top + 4);
                    using (var br = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                        g.DrawString(SmallText, fs, br, box.Left + 11, box.Top + 4 + s1.Height);
                }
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
        public Gallery.Item Fresh;                 // you have it, but new pictures are waiting
        public Rectangle Pill { get; private set; }                     // …and this is the button that fetches them
        bool hover;
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(212, 152); Cursor = Cursors.Hand; Margin = new Padding(6);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var r = new Rectangle(4, 4, Width - 8, (int)((Width - 8) * 9 / 16.0));
            if (IsAdd)
            {
                Fluent.Fill(g, r, 8, hover ? Fluent.CtrlHover : Fluent.Ctrl, Fluent.CtrlStroke);
                using (var f = Fluent.Icons(18f))
                    TextRenderer.DrawText(g, Fluent.Add, f, r, Fluent.Sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else
            {
                using (var path = Fluent.Round(r, 8))
                {
                    if (Pic != null) { g.SetClip(path); Pics.DrawCover(g, Pic, r); g.ResetClip(); }
                    else using (var b = new SolidBrush(Fluent.Surface)) g.FillPath(b, path);
                }
                if (Selected) using (var pen = new Pen(Fluent.Accent, 3)) using (var p = Fluent.Round(new RectangleF(r.X - 1.5f, r.Y - 1.5f, r.Width + 3, r.Height + 3), 9.5f)) g.DrawPath(pen, p);
                else if (hover) using (var pen = new Pen(Fluent.Sub, 1)) using (var p = Fluent.Round(new RectangleF(r.X - 0.5f, r.Y - 0.5f, r.Width + 1, r.Height + 1), 8.5f)) g.DrawPath(pen, p);
            }
            if (Fresh != null)
                using (var f = Fluent.UI(9f))
                using (var fi = Fluent.Icons(9f))
                {
                    string txt = T.R("New pictures");
                    int tw = TextRenderer.MeasureText(g, txt, f, Size.Empty, TextFormatFlags.NoPadding).Width;
                    Pill = new Rectangle(r.X + (r.Width - tw - 44) / 2, r.Y + (r.Height - 28) / 2, tw + 44, 28);
                    Fluent.Fill(g, Pill, 14, Color.FromArgb(190, 0, 0, 0), Color.FromArgb(60, 255, 255, 255));
                    TextRenderer.DrawText(g, "\uE896", fi, new Rectangle(Pill.X + 12, Pill.Y, 16, Pill.Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, txt, f, new Rectangle(Pill.X + 32, Pill.Y, tw + 4, Pill.Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            string label = IsAdd ? T.R("Add theme") : Item != null ? Item.Name : Theme.Name;
            if (Item != null)
            {
                // download mark on the picture and the size next to the name
                var badge = new RectangleF(r.Right - 34, r.Bottom - 34, 26, 26);
                using (var b = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillEllipse(b, badge);
                using (var fi = Fluent.Icons(10f))
                    TextRenderer.DrawText(g, "\uE896", fi, Rectangle.Round(badge), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                using (var f = Fluent.UI(9f))
                    TextRenderer.DrawText(g, Item.MB + " MB", f, new Rectangle(4, r.Bottom + 6, Width - 8, 22), Fluent.Sub, TextFormatFlags.Right | TextFormatFlags.NoPadding);
            }
            using (var f = InUse ? Fluent.Strong(9.75f) : Fluent.UI(9.75f))
            {
                var lr = new Rectangle(4, r.Bottom + 6, Width - 8, 22);
                TextRenderer.DrawText(g, label, f, lr, IsAdd ? Fluent.Sub : Fluent.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                if (InUse)
                {
                    int w = TextRenderer.MeasureText(g, label, f, Size.Empty, TextFormatFlags.NoPadding).Width;
                    using (var fi = Fluent.Icons(9f))
                        TextRenderer.DrawText(g, Fluent.Check, fi, new Rectangle(lr.X + w + 6, lr.Y + 1, 16, 18), Fluent.Accent, TextFormatFlags.NoPadding);
                }
            }
        }
    }

    /// <summary>One picture of the day in the strip under the slider, with the time it starts.</summary>
    class Thumb : Control
    {
        public Image Pic;                  // shared from the window's cache – not owned
        public string When = "";
        public int Index, Start;
        public bool Current, Kept, IsAdd;
        public Thumb() { DoubleBuffered = true; Size = new Size(124, 90); Cursor = Cursors.Hand; Margin = new Padding(3, 0, 3, 0); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            var r = new Rectangle(3, 3, Width - 6, (int)((Width - 6) * 9 / 16.0));
            using (var path = Preview.Round(r, 7))
            {
                if (Pic != null) { g.SetClip(path); Pics.DrawCover(g, Pic, r); g.ResetClip(); }
                if (IsAdd)
                {
                    using (var pen = new Pen(Fluent.Sub) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
                    using (var f = Fluent.Icons(15f)) TextRenderer.DrawText(g, Fluent.Add, f, r, Fluent.Sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                if (Current) using (var pen = new Pen(Fluent.Accent, 3)) g.DrawPath(pen, path);
            }
            string label = When + (Kept ? "  ✓" : "");                 // ✓ = kept all day
            using (var f = new Font("Segoe UI", 9f, Current ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, label, f, new Rectangle(0, r.Bottom + 2, Width, 18), Current ? Fluent.Text : Fluent.Sub, TextFormatFlags.HorizontalCenter);
        }
    }

    class MainForm : Form
    {
        Engine en;
        Preview preview = new Preview();
        FSlider slider = new FSlider();
        FButton now = new FButton(), use = new FButton { Kind = FButton.K.Accent }, settings = new FButton { Kind = FButton.K.Subtle, Glyph = Fluent.Gear },
                place = new FButton { Kind = FButton.K.Subtle, Glyph = Fluent.Pin };
        Label sunLbl = new Label(), status = new Label(), title = new Label();
        FProgress prog = new FProgress();
        int footY;
        FlowLayoutPanel cards = new FlowLayoutPanel();
        ToolTip tip = new ToolTip { AutoPopDelay = 15000, InitialDelay = 400 };
        Theme selected;
        Plan selPlan;
        bool following = true;
        System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 30000 };
        Dictionary<string, Image> smalls = new Dictionary<string, Image>();

        Panel cardsBox = new Panel();
        FButton upd = new FButton { Kind = FButton.K.Subtle, Glyph = Fluent.Sync };
        FlowLayoutPanel strip = new FlowLayoutPanel();
        string stripKey;
        Label head = new Label();

        public MainForm(Engine e)
        {
            en = e;
            Text = "Dayscape";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = Fluent.UI(10f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Fluent.Bg; ForeColor = Fluent.Text;
            Fluent.Window(this);
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(1000, area.Width - 40), Math.Min(800, area.Height - 30));
            MinimumSize = new Size(640, 560);
            StartPosition = FormStartPosition.CenterScreen;

            title.Text = "Dayscape"; title.Font = Fluent.Strong(16f); title.AutoSize = true;
            place.Click += (s, a_) => OpenSettings();
            tip.SetToolTip(place, T.R("Choose where you are – the sun is calculated for that place"));
            settings.Size = new Size(36, 36);
            settings.Click += (s, a_) => OpenSettings();
            tip.SetToolTip(settings, T.R("Settings"));

            upd.Visible = false; upd.Tint = Fluent.Accent; upd.Font = Fluent.Strong(9.75f);
            tip.SetToolTip(upd, T.R("Downloads the new version and restarts Dayscape – your themes and settings stay"));
            upd.Click += (s, a_) =>
            {
                if (en.Updating) return;
                upd.Enabled = false;
                prog.Set(T.R("Downloading update – {0} %"), 0);
                en.Update(pc => prog.Set(T.R("Downloading update – {0} %"), pc),
                          ok => { if (!ok) { prog.Done(); upd.Enabled = true; upd.Text = T.R("Couldn't update – try again later"); upd.Fit(); Arrange(); } });
            };

            preview.BackColor = BackColor;
            tip.SetToolTip(preview, T.R("Your desktop at the time below"));

            now.Text = T.R("Automatic"); now.Fit();
            now.Click += (s, a_) => { following = true; UpdatePreview(); };
            tip.SetToolTip(now, T.R("Follows the time right now: the slider and the picture move with the clock. Click to come back here after looking at another time."));
            slider.Minimum = 0; slider.Maximum = 24 * 60 - 1; slider.SmallChange = 15; slider.LargeChange = 60;
            slider.Scroll += (s, a_) => { following = false; UpdatePreview(); };
            tip.SetToolTip(slider, T.R("Drag to see the day – your wallpaper isn't changed"));
            sunLbl.AutoSize = true; sunLbl.ForeColor = Fluent.Sub;
            tip.SetToolTip(sunLbl, T.R("Sunrise and sunset where you are"));

            strip.WrapContents = false; strip.AutoScroll = true; strip.BackColor = BackColor;
            Fluent.Theme(strip, false);

            head.Text = T.R("Themes"); head.AutoSize = true; head.Font = Fluent.Strong(11.5f);
            cards.Dock = DockStyle.Fill; cards.AutoScroll = true; cards.BackColor = BackColor;
            Fluent.Theme(cards, false);
            cardsBox.Controls.Add(cards);
            prog.Visible = false;
            prog.Finished += () => Arrange();

            status.AutoSize = true; status.ForeColor = Fluent.Sub;
            status.BackColor = use.BackColor = Fluent.Dark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(238, 238, 238);
            use.Text = T.R("Use as wallpaper"); use.Height = 36; use.Fit();
            use.Click += (s, a_) => UseSelected();
            tip.SetToolTip(use, T.R("Your wallpaper follows the sun with this theme – on every screen"));

            Controls.AddRange(new Control[] { title, upd, place, settings, preview, now, slider, sunLbl, strip, head, prog, cardsBox, status, use });
            Resize += (s, a_) => Arrange();

            clock.Tick += (s, a_) => { if (following) UpdatePreview(); };
            clock.Start();
            SetUpDrop();
            FillCards();
            Sync();
            Arrange();
        }

        /// <summary>Everything placed by hand from the window size – the same on any screen and any scaling.</summary>
        void Arrange()
        {
            int W = ClientSize.Width, H = ClientSize.Height, m = 24;
            title.Location = new Point(m - 2, 14);
            upd.Location = new Point(title.Right + 14, 16);
            settings.Location = new Point(W - m - settings.Width + 8, 14);
            place.Location = new Point(settings.Left - place.Width - 2, 16);
            int bottomH = 68;
            footY = H - bottomH;
            use.Location = new Point(W - m - use.Width, footY + (bottomH - use.Height) / 2);
            status.Location = new Point(m, footY + (bottomH - status.Height) / 2);
            status.MaximumSize = new Size(Math.Max(100, use.Left - 2 * m), 0);
            int top = 62;
            int cardsMin = 186;                                  // room for one row of themes
            int stripH = 112;                                    // the day's pictures (+ room for a scrollbar)
            int pvH = Math.Max(110, Math.Min(440, H - top - 70 - 34 - stripH - cardsMin - bottomH));
            preview.SetBounds(m, top, W - 2 * m, pvH);
            int y = top + pvH + 12;
            now.Location = new Point(m, y);
            slider.SetBounds(m + now.Width + 12, y, W - 2 * m - now.Width - 12, 54);
            sunLbl.Location = new Point(slider.Left + 8, y + 36);
            y += 58;
            strip.SetBounds(m - 3, y, W - 2 * m + 6, stripH - 2);
            FitStrip();
            y += stripH;
            head.Location = new Point(m, y);
            prog.SetBounds(head.Right + 24, y + (head.Height - 22) / 2, Math.Min(420, W - head.Right - 24 - m), 22);
            y += head.Height + 6;
            cardsBox.SetBounds(m - 6, y, W - 2 * m + 12, Math.Max(60, footY - y));
            Invalidate(new Rectangle(0, footY - 2, W, 4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var b = new SolidBrush(Fluent.Dark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(238, 238, 238)))
                e.Graphics.FillRectangle(b, 0, footY, ClientSize.Width, ClientSize.Height - footY);
            using (var pen = new Pen(Fluent.Dark ? Color.FromArgb(50, 50, 50) : Color.FromArgb(225, 225, 225)))
                e.Graphics.DrawLine(pen, 0, footY, ClientSize.Width, footY);
        }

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
            var p = en.Place();
            place.Text = p.Name;
            if (en.NewVer != null && upd.Enabled) { upd.Text = string.Format(T.R("New version {0} – update"), en.NewVer); upd.Fit(); upd.Visible = true; }
            place.Fit();
            Arrange();
            var t = en.CurrentTheme();
            status.Text = en.On && t != null ? string.Format(T.R("Dayscape is on – {0}"), t.Name) : T.R("Dayscape is off – pick a theme and press “Use as wallpaper”");
            foreach (Card c in cards.Controls) { c.InUse = en.On && t != null && c.Theme != null && c.Theme.Id == t.Id; c.Invalidate(); }
            selPlan = null;
            UpdatePreview();
        }

        void FillCards()
        {
            foreach (Control c in cards.Controls) { var cd = c as Card; if (cd != null && cd.Pic != null) cd.Pic.Dispose(); c.Dispose(); }
            cards.Controls.Clear();
            var cur = en.CurrentTheme();
            foreach (var t in Store.AllThemes())
            {
                var card = new Card { Theme = t, ForeColor = Fluent.Text };
                try { card.Pic = Pics.Open(Pics.Card(t)); } catch { }
                var th = t; var ca = card;
                if (t.IsOld) card.Fresh = Gallery.All.FirstOrDefault(x => x.Own != null && x.Name == th.Name);
                Func<EventArgs, bool> pill = a => ca.Fresh != null && a is MouseEventArgs && ca.Pill.Contains(((MouseEventArgs)a).Location);
                card.Click += (s, a) => { if (pill(a)) Download(ca.Fresh); else Select(th); };
                card.DoubleClick += (s, a) => { if (pill(a)) return; Select(th); UseSelected(); };
                var cm = new ContextMenuStrip();
                cm.Items.Add(T.R("Use as wallpaper"), null, (s, a) => { Select(th); UseSelected(); });
                cm.Items.Add(T.R("Remove theme"), null, (s, a) => Remove(th));
                FMenu.Style(cm);
                card.ContextMenuStrip = cm;
                tip.SetToolTip(card, T.R("Click to preview, double-click to use") + (t.Category != "" ? "\n" + t.Category : "")
                               + (card.Fresh != null ? "\n" + T.R("New pictures") + " (" + card.Fresh.MB + " MB): " + T.R("the light now moves in small steps, like the real sun") : ""));
                cards.Controls.Add(card);
            }
            var ui = SynchronizationContext.Current;
            foreach (var it in Gallery.All)
            {
                if (Gallery.Have(it)) continue;
                var card = new Card { Item = it, ForeColor = Fluent.Text };
                var gi = it; var cd = card;
                card.Click += (s, a) => Download(gi);
                if (it.Phases != null || it.Own != null) tip.SetToolTip(card, it.Res + " · " + string.Format(T.R("Click to download and use it ({0} MB)"), it.MB));
                else tip.SetToolTip(card, string.Format(T.R("Apple's wallpaper in 6K ({0} MB) – click to download and use it"), it.MB) + "\n" + (it.Apple != null ? "apple.com" : Gallery.Credit));
                cards.Controls.Add(card);
                ThreadPool.QueueUserWorkItem(_ =>                 // small picture from the web, only the first time
                {
                    Image im = null;
                    try { im = Pics.Open(Gallery.Thumb(gi)); } catch { }
                    if (im == null) return;
                    // through the app's own queue: BeginInvoke fails when the window isn't up yet, and the cards stayed blank
                    ui.Post(__ => { if (cd.IsDisposed) { im.Dispose(); return; } cd.Pic = im; cd.Invalidate(); }, null);
                });
            }
            var add = new Card { IsAdd = true, ForeColor = Fluent.Sub };
            add.Click += (s, a) => AddTheme();
            tip.SetToolTip(add, T.R("Add your own pictures, a wallpaper from a Mac (.heic) or a theme (.ddw, .zip)"));
            cards.Controls.Add(add);
            var first = cur ?? Store.AllThemes().FirstOrDefault();
            if (first != null) Select(first);
        }

        void Select(Theme t)
        {
            selected = t; selPlan = null;
            foreach (Card c in cards.Controls) { c.Selected = c.Theme != null && c.Theme.Id == t.Id; c.Invalidate(); }
            UpdatePreview();
        }

        Image lastSmall;
        Image SmallPic(Theme t, int i)
        {
            string k = t.Id + "/" + i;
            Image im;
            if (smalls.TryGetValue(k, out im)) return im;
            if (smalls.Count >= 28)                                  // a day can have eighty pictures: only hold the latest ones
            {
                var used = strip.Controls.Cast<Thumb>().Select(x => x.Pic).ToList();
                foreach (var old in smalls.Where(x => !used.Contains(x.Value) && x.Value != lastSmall).Take(8).ToList()) { smalls.Remove(old.Key); old.Value.Dispose(); }
            }
            return lastSmall = smalls[k] = Pics.OpenSmall(t.Small(i), 960);
        }

        void UpdatePreview()
        {
            if (selected == null) { preview.Pic = null; preview.Invalidate(); return; }
            var nowT = DateTime.Now;
            if (following) slider.Value = (int)nowT.TimeOfDay.TotalMinutes;
            var day0 = nowT.Date;
            if (selPlan == null || selPlan.Day0 != day0) selPlan = en.PlanFor(selected, day0);
            double sec = following ? nowT.TimeOfDay.TotalSeconds : slider.Value * 60;
            int a, b; double f, fs, fl;
            string mode = Store.Str(en.C, "mode", "dynamic");
            var cur = en.CurrentTheme();
            if (following && en.On && cur != null && cur.Id == selected.Id && mode != "dynamic")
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
                    if (th.IsAdd) continue;
                    double away = Math.Abs(th.Start - sec); away = Math.Min(away, 86400 - away);
                    if (away < best) { best = away; curSeg = k; }
                    k++;
                }
            }
            bool keptHere = en.On && cur != null && cur.Id == selected.Id && mode.StartsWith("pic:");
            foreach (Thumb th in strip.Controls)
            {
                if (th.IsAdd) continue;
                int keptPic = keptHere ? Engine.Fixed(selected, mode) : -1;
                bool c = keptHere && following ? th.Index == keptPic : th.Tag is int && (int)th.Tag == curSeg;
                bool k = keptHere && th.Index == keptPic;
                if (c != th.Current || k != th.Kept) { th.Current = c; th.Kept = k; th.Invalidate(); }
                if (c && following) strip.ScrollControlIntoView(th);
            }
            var old = preview.Pic;
            var pa = lastSmall = SmallPic(selected, a);
            preview.Pic = b >= 0 ? Pics.Mix(pa, SmallPic(selected, b), f, 960, 540) : new Bitmap(pa);
            if (old != null) old.Dispose();
            var ts = TimeSpan.FromSeconds(sec);
            preview.Big = string.Format("{0:00}:{1:00}", ts.Hours, ts.Minutes);
            preview.SmallText = following ? T.R("Now") : T.R("Preview");
            preview.Invalidate();
            bool sun = selPlan.Rise >= 0 && selPlan.Set >= 0;
            slider.Sun(sun ? (int)(selPlan.Rise / 60) : -1, sun ? (int)(selPlan.Set / 60) : -1);      // the slider shows the times itself
            sunLbl.Text = sun ? "" : T.R("The sun doesn't rise or set here today");
            if (sunLbl.Visible == sun) { sunLbl.Visible = !sun; sunLbl.BringToFront(); }
        }

        /// <summary>Thumbnails a little smaller when there are many, so the whole day and the + fit without scrolling.</summary>
        void FitStrip()
        {
            int n = Math.Max(1, strip.Controls.Count), w = Math.Max(84, Math.Min(124, strip.ClientSize.Width / n - 6));
            foreach (Control c in strip.Controls) if (c.Width != w) c.Width = w;
        }

        /// <summary>One thumbnail per picture change today, in order. Rebuilt only when the theme or day changes.</summary>
        void FillStrip()
        {
            string key = selected.Id + "|" + selected.Kind + "|" + selPlan.Day0.ToString("yyyyMMdd") + "|" + selPlan.Segs.Count + "|" + en.Place().Name;
            if (key == stripKey) return;
            stripKey = key;
            strip.SuspendLayout();
            foreach (Control c in strip.Controls) c.Dispose();
            strip.Controls.Clear();
            var where = en.Place();
            var show = selected.IsLight ? selected.KeyPictures(selPlan.Day0, where.Lat, where.Lon).Select(x => new Seg { Start = (int)x.Key, Pic = x.Value }).ToList() : selPlan.Segs;
            for (int i = 0; i < show.Count; i++)
            {
                var sg = show[i];
                int end = i + 1 < show.Count ? show[i + 1].Start : 86400;
                if (selected.IsLight) end = sg.Start;             // these have a moment, not a span
                var th = new Thumb { Index = sg.Pic, Start = sg.Start, Tag = i, ForeColor = Fluent.Text };
                try { th.Pic = SmallPic(selected, sg.Pic); } catch { }
                var ts = TimeSpan.FromSeconds(sg.Start);
                th.When = i == 0 && sg.Start == 0 ? "00:00" : string.Format("{0:00}:{1:00}", ts.Hours, ts.Minutes);
                int mid = (sg.Start + end) / 2;                  // middle of its time: the picture on its own, no fade
                th.Click += (s, a_) => { following = false; slider.Value = Math.Min(slider.Maximum, mid / 60); UpdatePreview(); };
                th.DoubleClick += (s, a_) =>
                {
                    var t2 = (Thumb)s;
                    if (t2.Kept) en.SetMode("dynamic"); else en.Keep(selected, t2.Index);
                    following = true; Sync();
                };
                tip.SetToolTip(th, T.R("Click to see this picture, double-click to keep it all day"));
                strip.Controls.Add(th);
            }
            var plus = new Thumb { IsAdd = true, When = T.R("Your own"), Index = -1, Tag = null };
            plus.Click += (s_, a_) => { var f = PhotosForm.Choose(this); if (f != null) AddFiles(f); };
            tip.SetToolTip(plus, T.R("Make a theme of your own pictures – click, or drop them here"));
            strip.Controls.Add(plus);
            FitStrip();
            strip.ResumeLayout();
        }

        void UseSelected()
        {
            if (selected == null) return;
            en.Use(selected);
            following = true;
            Sync();
        }

        void Remove(Theme t)
        {
            if (MessageBox.Show(this, string.Format(T.R("Remove the theme \"{0}\"?"), t.Name), "Dayscape", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            var cur = en.CurrentTheme();
            if (cur != null && cur.Id == t.Id && en.On) en.TurnOff();
            ClearSmalls();
            Import.TryDelete(t.Dir);
            FillCards(); Sync();
        }

        /// <summary>Fetch a gallery theme with a progress bar, then show it.</summary>
        void Download(Gallery.Item it)
        {
            if (prog.Visible) return;
            var ui = SynchronizationContext.Current;
            string fmt = string.Format(T.R("Downloading {0}"), it.Name) + " – {0} %";
            prog.Set(fmt, 0);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Theme t = null; Exception err = null; int last = -1;
                try { t = Gallery.Get(it, f => { int pc = (int)(f * 100); if (pc != last) { last = pc; ui.Post(__ => { if (!IsDisposed) prog.Set(fmt, pc); }, null); } }); }
                catch (Exception ex) { err = ex; }
                ui.Post(__ =>
                {
                    Engine.Trim();
                    if (IsDisposed) return;
                    prog.Done();
                    if (err != null) MessageBox.Show(this, T.R("Couldn't download – check your internet connection") + "\n\n" + err.Message, "Dayscape", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                    {
                        var cur = en.CurrentTheme();
                        if (cur != null && cur.Id == t.Id)        // new pictures for the theme in use
                        {
                            if (Store.Str(en.C, "mode", "dynamic").StartsWith("pic:")) { en.C["mode"] = "dynamic"; Store.Save(en.C); }      // the numbers are new
                            en.Refresh();
                        }
                        ClearSmalls(); stripKey = null;
                        FillCards(); Select(t);
                        Sync();
                    }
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
                sign.Bounds = new Rectangle(strip.Left + 3, strip.Top, strip.Width - 6, 74); sign.Visible = true; sign.BringToFront();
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

        void OpenSettings()
        {
            if (en.Updating) return;
            using (var s = new SettingsForm(en)) s.ShowDialog(this);
            if (en.IsGone) { Close(); return; }
            selPlan = null;
            en.Refresh();
            Sync();
        }

        void ClearSmalls()
        {
            foreach (var im in smalls.Values) im.Dispose();
            smalls.Clear();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            clock.Stop(); clock.Dispose();
            ClearSmalls();
            if (preview.Pic != null) preview.Pic.Dispose();
            foreach (Control c in cards.Controls) { var cd = c as Card; if (cd != null && cd.Pic != null) cd.Pic.Dispose(); }
            if (en.On && Store.Str(en.C, "told", "") == "")
            {
                en.C["told"] = "True"; Store.Save(en.C);
                en.Balloon(T.R("Dayscape keeps running here and changes your wallpaper with the sun."));
            }
            base.OnFormClosed(e);
        }
    }

    /// <summary>Settings in the Windows 11 style: one rounded card per setting, control on the right.</summary>
    class SettingsForm : Form
    {
        List<Rectangle> rows = new List<Rectangle>();
        Rectangle cityBox;
        TextBox city;
        int footY;

        public SettingsForm(Engine en)
        {
            Text = T.R("Settings");
            Font = Fluent.UI(10f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Fluent.Bg; ForeColor = Fluent.Text;
            Fluent.Window(this);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            int W = 540, pad = 20, rowH = 62, y = 20;
            var tip = new ToolTip { AutoPopDelay = 15000 };

            Func<string, Rectangle, Label> RowLabel = (text, r) =>
            {
                var l = new Label { Text = text, AutoSize = true, BackColor = Fluent.Surface, ForeColor = Fluent.Text };
                l.Location = new Point(r.X + 18, r.Y + (r.Height - 20) / 2);
                Controls.Add(l); return l;
            };

            // place
            var r1 = new Rectangle(pad, y, W - 2 * pad, rowH); rows.Add(r1);
            var l1 = RowLabel(T.R("Location"), r1);
            cityBox = new Rectangle(r1.Right - 16 - 260, r1.Y + (rowH - 32) / 2, 260, 32);
            city = new TextBox { BorderStyle = BorderStyle.None, BackColor = Fluent.Ctrl, ForeColor = Fluent.Text, Font = Font };
            city.SetBounds(cityBox.X + 10, cityBox.Y + (32 - city.PreferredHeight) / 2 + 1, cityBox.Width - 20, city.PreferredHeight);
            city.AutoCompleteMode = AutoCompleteMode.SuggestAppend; city.AutoCompleteSource = AutoCompleteSource.CustomSource;
            var src = new AutoCompleteStringCollection(); src.AddRange(Cities.All.Select(c => c.ToString()).ToArray());
            city.AutoCompleteCustomSource = src;
            city.Text = Store.Str(en.C, "city", "");
            city.GotFocus += (s, a) => Invalidate(cityBox); city.LostFocus += (s, a) => Invalidate(cityBox);
            tip.SetToolTip(city, T.R("Type your city – the sun is calculated for that place")); tip.SetToolTip(l1, tip.GetToolTip(city));
            Controls.Add(city);
            y += rowH + 4;

            // transitions
            var r2 = new Rectangle(pad, y, W - 2 * pad, rowH); rows.Add(r2);
            var l2 = RowLabel(T.R("Transitions"), r2);
            var fade = new FCombo { Width = 260, BackColor = Fluent.Surface };
            fade.Location = new Point(r2.Right - 16 - 260, r2.Y + (rowH - fade.Height) / 2);
            fade.Items = new[] { T.R("Slow (1 hour)"), T.R("Medium (20 min)"), T.R("Quick") };
            fade.SelectedIndex = Array.IndexOf(new[] { "slow", "medium", "quick" }, Store.Str(en.C, "fade", "slow"));
            if (fade.SelectedIndex < 0) fade.SelectedIndex = 0;
            tip.SetToolTip(fade, T.R("How long the pictures blend into each other")); tip.SetToolTip(l2, tip.GetToolTip(fade));
            Controls.Add(fade);
            y += rowH + 4;

            // start with Windows
            var r3 = new Rectangle(pad, y, W - 2 * pad, rowH); rows.Add(r3);
            var l3 = RowLabel(T.R("Start with Windows"), r3);
            var auto = new FToggle { BackColor = Fluent.Surface, Checked = Store.Autostart };
            auto.Location = new Point(r3.Right - 18 - auto.Width, r3.Y + (rowH - auto.Height) / 2);
            l3.Click += (s, a) => auto.Checked = !auto.Checked;
            tip.SetToolTip(auto, T.R("Dayscape starts quietly when you log in, so your wallpaper keeps following the sun")); tip.SetToolTip(l3, tip.GetToolTip(auto));
            Controls.Add(auto);
            y += rowH + 4;

            // updates: one button that looks, downloads and restarts
            var r4 = new Rectangle(pad, y, W - 2 * pad, rowH); rows.Add(r4);
            var l4 = RowLabel("Dayscape " + Engine.MyVer, r4);
            var up = new FButton { BackColor = Fluent.Surface };
            tip.SetToolTip(up, T.R("Downloads the new version and restarts Dayscape – your themes and settings stay"));
            Action<string> Say = text =>
            {
                up.Text = text; up.Fit();
                up.Location = new Point(r4.Right - 16 - up.Width, r4.Y + (rowH - up.Height) / 2);
            };
            Action Offer = () =>
            {
                bool have = en.NewVer != null;
                up.Kind = have ? FButton.K.Accent : FButton.K.Standard;
                Say(have ? string.Format(T.R("Update to {0}"), en.NewVer) : T.R("Check for updates"));
            };
            var upBox = new Panel { BackColor = Fluent.Surface, Visible = false, Bounds = new Rectangle(r4.X + 18, r4.Y + 20, r4.Width - 36, 22) };
            var upProg = new FProgress { Dock = DockStyle.Fill };
            upBox.Controls.Add(upProg);
            Controls.Add(up); Controls.Add(upBox);
            Action Run = () =>
            {
                if (en.Updating) return;
                string fmt = T.R("Downloading update – {0} %");
                up.Visible = l4.Visible = false; upBox.Visible = true; upBox.BringToFront(); upProg.Set(fmt, 0);
                en.Update(pc => { if (!IsDisposed) upProg.Set(fmt, pc); },
                          ok_ => { if (IsDisposed) return; upBox.Visible = false; up.Visible = l4.Visible = true; up.Enabled = true; Say(T.R("Couldn't update – try again later")); });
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
            y += rowH + 18;

            // about
            var about = new Label { AutoSize = true, ForeColor = Fluent.Sub, Location = new Point(pad + 2, y),
                                    Text = T.R("Wallpaper that follows the sun") };
            Controls.Add(about);
            Func<string, int, LinkLabel> Link = (text, x) =>
            {
                var l = new LinkLabel { Text = text, AutoSize = true, Location = new Point(x, y + 26), LinkBehavior = LinkBehavior.HoverUnderline,
                                        LinkColor = Fluent.Accent, ActiveLinkColor = Fluent.AccentPressed, VisitedLinkColor = Fluent.Accent };
                Controls.Add(l); return l;
            };
            var gh = Link("github.com/Dazfasta/dayscape", pad + 2);
            gh.Click += (s, a) => { try { Process.Start("https://github.com/" + Engine.Repo); } catch { } };
            var rep = Link(T.R("Feedback"), gh.Right + 28);
            tip.SetToolTip(rep, T.R("What is good, what is wrong, or what do you miss?"));
            if (Engine.DonateUrl != "")
            {
                var don = Link(T.R("Donate"), rep.Right + 28);
                tip.SetToolTip(don, T.R("Dayscape is free – a small gift keeps it going"));
                don.Click += (s, a) => { try { Process.Start(Engine.DonateUrl); } catch { } };
            }
            rep.Click += (s, a) =>
            {
                if (Engine.FeedbackUrl != "") { using (var f = new FeedbackForm()) f.ShowDialog(this); return; }
                string body = "**What happened?**\n\n\n**What did you expect?**\n\n\n---\nDayscape " + Engine.MyVer + " · Windows " +
                              (Environment.OSVersion.Version.Build >= 22000 ? "11" : "10") + " (" + Environment.OSVersion.Version + ") · " + CultureInfo.CurrentUICulture.Name;
                try { Process.Start("https://github.com/" + Engine.Repo + "/issues/new?labels=windows&body=" + Uri.EscapeDataString(body)); } catch { }
            };
            y += 64;

            // footer: uninstall on the left, OK on the right
            footY = y;
            Color foot = Fluent.Dark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(238, 238, 238);
            var un = new FButton { Text = T.R("Uninstall Dayscape…"), BackColor = foot }.Fit();
            un.Location = new Point(pad, y + 18);
            tip.SetToolTip(un, T.R("Removes Dayscape, its themes and settings, and gives you your old wallpaper back"));
            un.Click += (s, a) =>
            {
                if (MessageBox.Show(this, T.R("Remove Dayscape from this PC? Your old wallpaper comes back."), "Dayscape",
                                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                en.IsGone = true;
                Close();
                en.Uninstall();
            };
            Controls.Add(un);

            var ok = new FButton { Text = "OK", Kind = FButton.K.Accent, BackColor = foot, Width = 110 };
            ok.Location = new Point(W - pad - ok.Width, y + 18);
            ok.Click += (s, a) =>
            {
                var c = Cities.Find(city.Text);
                if (city.Text.Trim() != "" && c == null)
                {
                    MessageBox.Show(this, T.R("Couldn't find that place – pick one from the list as you type."), "Dayscape");
                    return;
                }
                if (c != null) { en.C["city"] = c.ToString(); en.C["lat"] = c.Lat; en.C["lon"] = c.Lon; }
                en.C["fade"] = new[] { "slow", "medium", "quick" }[fade.SelectedIndex];
                Store.Save(en.C);
                if (en.On) Store.Autostart = auto.Checked;
                else if (!auto.Checked) Store.Autostart = false;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);
            AcceptButton = ok;
            KeyPreview = true;
            KeyDown += (s, a) => { if (a.KeyCode == Keys.Escape) Close(); };
            ClientSize = new Size(W, y + 68);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var r in rows) Fluent.Fill(g, r, 6, Fluent.Surface, Fluent.Dark ? Color.FromArgb(29, 29, 29) : Fluent.Stroke);
            // text box: rounded field, accent line underneath while typing
            Fluent.Fill(g, cityBox, 4, Fluent.Ctrl, Fluent.CtrlStroke);
            bool f = city != null && city.Focused;
            using (var pen = new Pen(f ? Fluent.Accent : Fluent.Sub, f ? 2 : 1))
                g.DrawLine(pen, cityBox.X + 3, cityBox.Bottom - (f ? 1 : 0.5f), cityBox.Right - 3, cityBox.Bottom - (f ? 1 : 0.5f));
            using (var b = new SolidBrush(Fluent.Dark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(238, 238, 238)))
                g.FillRectangle(b, 0, footY, ClientSize.Width, ClientSize.Height - footY);
            using (var pen = new Pen(Fluent.Dark ? Color.FromArgb(50, 50, 50) : Color.FromArgb(225, 225, 225)))
                g.DrawLine(pen, 0, footY, ClientSize.Width, footY);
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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Install()) return;
            bool created;
            using (var one = new Mutex(true, "Dayscape-one-" + Environment.UserName, out created))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Dayscape-open-" + Environment.UserName))
            {
                if (!created && args.Contains("--wait"))               // just updated: the old copy is closing
                {
                    try { created = one.WaitOne(20000); } catch (AbandonedMutexException) { created = true; }
                }
                if (!created) { if (!tray) wake.Set(); return; }       // already running: just open its window
                try { SetProcessDPIAware(); } catch { }
                var en = new Engine(!tray);
                // a second start (from the Start menu) opens the window of the one already running
                var ctx = SynchronizationContext.Current;
                var waiter = new Thread(() => { while (true) { wake.WaitOne(); ctx.Post(_ => en.ShowWindow(), null); } }) { IsBackground = true };
                waiter.Start();
                Engine.Trim();
                Application.Run(en);
            }
        }

        /// <summary>First start from Downloads: put Dayscape in its own folder with a Start-menu entry, then run from there.</summary>
        static bool Install()
        {
            string me = Application.ExecutablePath;
            if (Path.GetDirectoryName(me).Equals(Store.Home, StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                Directory.CreateDirectory(Store.Home);
                File.Copy(me, Store.Exe, true);
                var shell = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(shell);
                object lnk = shell.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { Store.StartMenu });
                var lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { Store.Exe });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { T.R("Wallpaper that follows the sun") });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                Marshal.ReleaseComObject(lnk); Marshal.ReleaseComObject(sh);
                Process.Start(Store.Exe);
                return true;
            }
            catch (Exception ex)               // couldn't copy (e.g. a locked-down PC): just run from here
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "dayscape-install.log"), ex.ToString()); } catch { }
                return false;
            }
        }
    }
}
