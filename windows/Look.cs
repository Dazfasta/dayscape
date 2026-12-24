// Look.cs – the window takes its colours from the picture: a soft, blurred light behind the menu, and buttons in the same tone.
// Works the same on Windows 10 and 11, because the app paints it itself. Nothing runs while nothing changes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Dayscape
{
    static class Look
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public static bool Wanted = true;
        /// <summary>The picture's colours: hue and strength of all of it, and of the part that catches the eye.</summary>
        static double h, s, ah, asat; static bool have;
        static Bitmap tiny;                                 // 16x10 of the picture: this is all that is kept of it
        static readonly object gate = new object();

        public static void Hsl(Color c, out double H, out double S, out double L) { H = c.GetHue(); S = c.GetSaturation(); L = c.GetBrightness(); }
        public static Color Hsl(double H, double S, double L)
        {
            H = ((H % 360) + 360) % 360 / 60; S = Math.Max(0, Math.Min(1, S)); L = Math.Max(0, Math.Min(1, L));
            double c = (1 - Math.Abs(2 * L - 1)) * S, x = c * (1 - Math.Abs(H % 2 - 1)), m = L - c / 2, r = 0, g = 0, b = 0;
            if (H < 1) { r = c; g = x; } else if (H < 2) { r = x; g = c; } else if (H < 3) { g = c; b = x; } else if (H < 4) { g = x; b = c; } else if (H < 5) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }
        public static Color Mix(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        /// <summary>Looks at a picture (a small one is enough). True when the colours are clearly others than before.</summary>
        public static bool Take(Image pic)
        {
            if (pic == null) return false;
            double x = 0, y = 0, sum = 0, sat = 0; var bins = new double[36]; var bx = new double[36]; var by = new double[36]; var bs = new double[36];
            var t = new Bitmap(16, 10, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(t)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(pic, new Rectangle(0, 0, 16, 10)); }
            using (var m = new Bitmap(48, 27, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(m)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(pic, new Rectangle(0, 0, 48, 27)); }
                for (int j = 0; j < m.Height; j++) for (int i = 0; i < m.Width; i++)
                {
                    var c = m.GetPixel(i, j); double H, S, L; Hsl(c, out H, out S, out L);
                    double chroma = (Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B))) / 255.0, a = H * Math.PI / 180;
                    x += Math.Cos(a) * chroma; y += Math.Sin(a) * chroma; sat += chroma; sum++;
                    int k = (int)(H / 10) % 36; double w = chroma * chroma * (0.25 + L);          // bright and clear counts most
                    bins[k] += w; bx[k] += Math.Cos(a) * w; by[k] += Math.Sin(a) * w; bs[k] += chroma * w;
                }
            }
            int best = 0; double most = -1;
            for (int k = 0; k < 36; k++) { double w = bins[(k + 35) % 36] * 0.6 + bins[k] + bins[(k + 1) % 36] * 0.6; if (w > most) { most = w; best = k; } }
            double nh = Math.Atan2(y, x) * 180 / Math.PI, ns = sat / Math.Max(1, sum), X = 0, Y = 0, W = 0, Z = 0;
            for (int d = 35; d <= 37; d++) { int k = (best + d) % 36; X += bx[k]; Y += by[k]; W += bins[k]; Z += bs[k]; }
            double nah = W > 0 ? Math.Atan2(Y, X) * 180 / Math.PI : nh, nas = W > 0 ? Z / W : 0;
            lock (gate) { if (tiny != null) tiny.Dispose(); tiny = t; }
            bool other = !have || Far(nh, h) * Math.Min(ns, s) > 1.2 || Math.Abs(ns - s) > 0.05 || Far(nah, ah) > 7 || Math.Abs(nas - asat) > 0.12;
            if (other) { h = nh; s = ns; ah = nah; asat = nas; }
            have = true; Version++;
            return other;
        }
        static double Far(double a, double b) { double d = Math.Abs(a - b) % 360; return d > 180 ? 360 - d : d; }
        public static void Forget() { have = false; lock (gate) { if (tiny != null) tiny.Dispose(); tiny = null; } Version++; }
        public static bool On { get { return Wanted && have; } }
        public static int Version;

        /// <summary>Orange and yellow turn brown when they get dark, so of those there is only a hint.</summary>
    static bool Warm { get { return h > -25 && h < 75 || h > 335; } }
    /// <summary>A grey with a breath of the picture's colour, just as light as before.</summary>
        public static Color Tone(Color grey, bool dark) { return !On ? grey : Hsl(h, dark ? Math.Min(Warm ? 0.10 : 0.26, s * 0.95) : Math.Min(0.42, s * 1.5), grey.GetBrightness()); }
        public static Color Accent(Color usual, bool dark)
        {
            if (!On || asat < 0.06) return usual;
            double sat = Math.Min(1, 0.45 + asat * 0.8);
            // yellow and green look lighter than blue: the text on the button has to be readable on all of them
            double lift = dark ? 0.74 : 0.34; if (!dark && ah > 40 && ah < 200) lift = 0.27; if (dark && (ah > 215 && ah < 290)) lift = 0.78;
            return Hsl(ah, dark ? sat : sat * 0.85, lift);
        }

        // ---------- the light behind the menu ----------
        static Bitmap sheet; static int sheetVersion = -1; static Size sheetFor; static Color sheetBg;
        /// <summary>The colour at the very top: the title bar gets the same one, so it looks like one piece.</summary>
        public static Color Top;

        static void Make(Size z, Color bg, bool dark)
        {
            if (sheet != null && sheetVersion == Version && sheetFor == z && sheetBg == bg) return;
            if (sheet != null) sheet.Dispose();
            int w = Math.Max(1, z.Width / 6), hh = Math.Max(1, z.Height / 6);
            sheet = new Bitmap(w, hh, PixelFormat.Format32bppPArgb); sheetVersion = Version; sheetFor = z; sheetBg = bg;
            using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(bg);
                lock (gate) if (On && tiny != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(tiny, new Rectangle(-w / 8, -hh / 8, w * 5 / 4, hh * 5 / 4), 0, 0, tiny.Width, tiny.Height, GraphicsUnit.Pixel, ia); }
                    using (var b = new SolidBrush(Color.FromArgb(dark ? 186 : 180, bg))) g.FillRectangle(b, 0, 0, w, hh);
                }
                Top = bg;
                if (On)
                {
                    long r = 0, gr = 0, bl = 0; for (int i = 0; i < w; i++) { var c = sheet.GetPixel(i, 0); r += c.R; gr += c.G; bl += c.B; }
                    Top = Color.FromArgb((int)(r / w), (int)(gr / w), (int)(bl / w));
                    int fade = Math.Max(2, Math.Min(hh, 26));
                    using (var b = new LinearGradientBrush(new Rectangle(0, -1, w, fade + 1), Top, Color.FromArgb(0, Top), 90f)) g.FillRectangle(b, 0, 0, w, fade);
                }
            }
        }

        /// <summary>Paints the part of the light that lies behind this control.</summary>
        public static void Behind(Graphics g, Control c, Color bg, bool dark)
        {
            var f = c.FindForm(); while (f != null && !f.TopLevel && f.ParentForm != null) f = f.ParentForm;
            if (f == null || f.ClientSize.Width < 1) { g.Clear(bg); return; }
            Make(f.ClientSize, bg, dark);
            var at = c == f ? Point.Empty : f.PointToClient(c.PointToScreen(Point.Empty));
            var old = g.InterpolationMode; var po = g.PixelOffsetMode; g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(sheet, new Rectangle(-at.X, -at.Y, f.ClientSize.Width, f.ClientSize.Height), 0, 0, sheet.Width, sheet.Height, GraphicsUnit.Pixel, ia); }
            g.InterpolationMode = old; g.PixelOffsetMode = po;
        }

        /// <summary>The title bar in the same colour (Windows 11; Windows 10 keeps its own).</summary>
        public static void Caption(Form f, Color bg, bool dark)
        {
            if (!f.IsHandleCreated || f.ClientSize.Width < 1) return;
            try { Make(f.ClientSize, bg, dark); int v = Top.R | Top.G << 8 | Top.B << 16; DwmSetWindowAttribute(f.Handle, 35, ref v, 4); } catch { }
        }
        public static void Drop() { if (sheet != null) sheet.Dispose(); sheet = null; }
    }
}
