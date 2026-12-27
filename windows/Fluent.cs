// Fluent.cs – Windows 11 look for plain WinForms: system light/dark, accent colour, rounded controls.
// Everything is drawn by hand with GDI+ (no extra libraries), so it stays as light as the rest.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Dayscape
{
    /// <summary>Everything in the window is measured for a screen at 100 %. This makes it bigger along with the text where Windows enlarges.</summary>
    static class D
    {
        public static readonly float S = Scale();
        static float Scale() { try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1, g.DpiX / 96f); } catch { return 1; } }
        public static int P(double v) { return (int)Math.Round(v * S); }
        public static float F(double v) { return (float)(v * S); }
        public static Size Z(double w, double h) { return new Size(P(w), P(h)); }
        public static Point At(double x, double y) { return new Point(P(x), P(y)); }
        public static Rectangle R(double x, double y, double w, double h) { return new Rectangle(P(x), P(y), P(w), P(h)); }
    }

    static class Fluent
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, uint how);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        public static bool Dark;
        public static string Style = "system";        // or "light" / "dark": your choice in Settings
        public static Color Bg, Surface, Stroke, Text, Sub, Ctrl, CtrlHover, CtrlPressed, CtrlStroke,
                            SubtleHover, SubtlePressed, Accent, AccentHover, AccentPressed, AccentText, Disabled, Track, Thumb, Menu, Side;      // Side: behind the menu to the left
        static string body = "Segoe UI", icons = "Segoe MDL2 Assets";
        static bool fontsChecked;

        static Color Hex(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color Mix(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        /// <summary>Reads light/dark and the accent colour from Windows. Returns true if anything changed.</summary>
        public static bool Load()
        {
            bool dark = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                { var v = k == null ? null : k.GetValue("AppsUseLightTheme"); dark = v is int && (int)v == 0; }
            }
            catch { }
            if (Style != "system") dark = Style == "dark";
            // Windows' own accent shades: buttons use a darker one on light, a lighter one on dark
            Color acc = dark ? Hex(0x60CDFF) : Hex(0x005FB8);
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (p != null && p.Length >= 32) { int i = dark ? 1 : 4; acc = Color.FromArgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]); }
                }
            }
            catch { }
            bool changed = dark != Dark || acc != usual;
            Dark = dark; usual = acc;
            Paint();
            return changed;
        }
        static Color usual;

        /// <summary>All the colours, in the tone of the picture when there is one.</summary>
        public static void Paint()
        {
            Color acc = Accent = Look.Accent(usual, Dark); bool dark = Dark;
            if (dark)
            {
                Bg = Hex(0x202020); Surface = Hex(0x2B2B2B); Stroke = Hex(0x1D1D1D); Text = Color.White; Sub = Hex(0xC5C5C5);
                Ctrl = Hex(0x2D2D2D); CtrlHover = Hex(0x323232); CtrlPressed = Hex(0x272727); CtrlStroke = Hex(0x3B3B3B);
                SubtleHover = Hex(0x2D2D2D); SubtlePressed = Hex(0x292929); AccentText = Color.Black; Disabled = Hex(0x434343);
                Track = Hex(0x9A9A9A); Thumb = Hex(0x454545); Menu = Hex(0x2C2C2C);
            }
            else
            {
                Bg = Hex(0xF3F3F3); Surface = Hex(0xFBFBFB); Stroke = Hex(0xE5E5E5); Text = Hex(0x1B1B1B); Sub = Hex(0x5F5F5F);
                Ctrl = Hex(0xFBFBFB); CtrlHover = Hex(0xF6F6F6); CtrlPressed = Hex(0xF2F2F2); CtrlStroke = Hex(0xDCDCDC);
                SubtleHover = Hex(0xE9E9E9); SubtlePressed = Hex(0xEDEDED); AccentText = Color.White; Disabled = Hex(0xC5C5C5);
                Track = Hex(0x8A8A8A); Thumb = Color.White; Menu = Hex(0xF9F9F9);
            }
            Bg = Look.Tone(Bg, dark); Surface = Look.Tone(Surface, dark); Stroke = Look.Tone(Stroke, dark); Sub = Look.Tone(Sub, dark); Ctrl = Look.Tone(Ctrl, dark); CtrlHover = Look.Tone(CtrlHover, dark); CtrlPressed = Look.Tone(CtrlPressed, dark);
            CtrlStroke = Look.Tone(CtrlStroke, dark); SubtleHover = Look.Tone(SubtleHover, dark); SubtlePressed = Look.Tone(SubtlePressed, dark); Disabled = Look.Tone(Disabled, dark); Menu = Look.Tone(Menu, dark);
            if (Look.On && dark) AccentText = Look.Tone(Hex(0x1A1A1A), true);
            Side = Look.Mix(Bg, dark ? Color.Black : Hex(0xDADADA), dark ? 0.16 : 0.20);
            AccentHover = Mix(acc, Bg, 0.10); AccentPressed = Mix(acc, Bg, 0.20);
        }

        static void CheckFonts()
        {
            if (fontsChecked) return;
            fontsChecked = true;
            foreach (var f in new[] { "Segoe UI Variable Text", "Segoe UI" })
                try { using (new FontFamily(f)) { body = f; break; } } catch { }
            foreach (var f in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                try { using (new FontFamily(f)) { icons = f; break; } } catch { }
        }

        public static Font UI(float size) { CheckFonts(); return new Font(body, size); }
        public static Font Strong(float size) { return new Font("Segoe UI Semibold", size); }
        public static Font Icons(float size) { CheckFonts(); return new Font(icons, size); }

        // Segoe Fluent Icons / MDL2 code points
        public const string Chevron = "\uE70D", Gear = "\uE713", Pin = "\uE707", Add = "\uE710", Check = "\uE73E", Sync = "\uE895", Here = "\uE81D";

        /// <summary>Rounded corners, dark title bar and Mica title bar (each ignored where Windows doesn't have it).</summary>
        public static void Window(Form f)
        {
            f.HandleCreated += (s, e) => Frame(f.Handle, 2);
            if (f.IsHandleCreated) Frame(f.Handle, 2);
        }

        public static void Frame(IntPtr h, int corners)
        {
            try
            {
                int d = Dark ? 1 : 0;
                if (DwmSetWindowAttribute(h, 20, ref d, 4) != 0) DwmSetWindowAttribute(h, 19, ref d, 4);
                DwmSetWindowAttribute(h, 33, ref corners, 4);
            }
            catch { }
        }

        static Color[] Now() { return new[] { Bg, Surface, Stroke, Text, Sub, Ctrl, CtrlStroke, Accent, AccentText, Side }; }
        /// <summary>The colours changed while windows are open: every control that wore an old one gets the new one.</summary>
        public static void Repaint(Action change)
        {
            var old = Now(); change(); var now = Now();
            Func<Color, Color> to = c => { for (int i = 0; i < old.Length; i++) if (old[i].ToArgb() == c.ToArgb()) return now[i]; return c; };
            Action<Control> walk = null;
            walk = c =>
            {
                Color b = c.BackColor, f = c.ForeColor, nb = to(b), nf = to(f);
                if (nb != b) c.BackColor = nb; if (nf != f) c.ForeColor = nf;
                var fb = c as FButton; if (fb != null && fb.Tint != Color.Empty) fb.Tint = to(fb.Tint);
                foreach (Control k in c.Controls) walk(k);
            };
            foreach (Form f in Application.OpenForms) { walk(f); Look.Caption(f, Side, Dark); if (f.IsHandleCreated) RedrawWindow(f.Handle, IntPtr.Zero, IntPtr.Zero, 0x1 | 0x80 | 0x100); }      // all of it at once, also while you drag
        }

        /// <summary>Dark scrollbars / combo boxes in dark mode.</summary>
        public static void Theme(Control c, bool field)
        {
            Action go = () => { try { SetWindowTheme(c.Handle, Dark ? (field ? "DarkMode_CFD" : "DarkMode_Explorer") : "Explorer", null); } catch { } };
            if (c.IsHandleCreated) go(); else c.HandleCreated += (s, e) => go();
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float rad, Color fill, Color stroke)
        {
            using (var p = Round(r, rad))
            {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (stroke.A > 0) using (var pen = new Pen(stroke)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>Help texts in the app's own colours, wrapped instead of running off the screen.</summary>
    class FTip : ToolTip
    {
        const TextFormatFlags How = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        static readonly Font font = Fluent.UI(9f);
        public FTip()
        {
            OwnerDraw = true;
            Popup += (s, e) => { var z = TextRenderer.MeasureText(GetToolTip(e.AssociatedControl), font, new Size(D.P(340), 0), How); e.ToolTipSize = new Size(z.Width + D.P(20), z.Height + D.P(14)); };
            Draw += (s, e) =>
            {
                using (var b = new SolidBrush(Fluent.Menu)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var p = new Pen(Fluent.CtrlStroke)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, font, new Rectangle(D.P(10), D.P(7), e.Bounds.Width - D.P(18), e.Bounds.Height - D.P(12)), Fluent.Text, How);
            };
        }
    }

    /// <summary>A symbol, with or without a word, on the coloured light at the top of the window.</summary>
    class FNav : Control
    {
        public string Glyph = ""; public Color Tint = Color.Empty; public bool Small;
        bool on, hover, down;
        public bool On { get { return on; } set { if (on == value) return; on = value; Invalidate(); } }
        /// <summary>How wide it has to be for its word.</summary>
        public int Need { get { return Small ? D.P(40) : D.P(38) + TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width + D.P(14); } }
        public FNav()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Height = D.P(38); Cursor = Cursors.Hand; Font = Fluent.UI(10f);
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); base.OnKeyUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Look.Behind(g, this, Fluent.Side, Fluent.Dark); g.SmoothingMode = SmoothingMode.AntiAlias;
            var ink = Fluent.Dark ? Color.White : Color.Black; int a = (on ? 20 : 0) + (hover && Enabled ? (down ? 8 : 14) : 0);
            if (a > 0) Fluent.Fill(g, new RectangleF(0, 0, Width - 1, Height - 1), D.F(5), Color.FromArgb(a, ink), Color.Empty);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 2)) using (var p = Fluent.Round(new RectangleF(1, 1, Width - 3, Height - 3), D.F(5))) g.DrawPath(pen, p);
            var fl = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine; var fg = !Enabled ? Fluent.Sub : Fluent.Text;
            using (var fi = Fluent.Icons(12f)) TextRenderer.DrawText(g, Glyph, fi, new Rectangle(Small ? 0 : D.P(11), 0, Small ? Width : D.P(20), Height), Tint != Color.Empty ? Tint : fg, fl | TextFormatFlags.HorizontalCenter);
            if (!Small) TextRenderer.DrawText(g, Text, Font, new Rectangle(D.P(38), 0, Width - D.P(42), Height), fg, fl | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>What lies below the light at the top.</summary>
    class FSheet : Panel
    {
        public FSheet() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(BackColor); using (var pen = new Pen(Fluent.CtrlStroke)) e.Graphics.DrawLine(pen, 0, 0, Width, 0); }
    }

    /// <summary>Windows 11 button: Accent (filled), Standard (outlined) or Subtle (no frame until hovered). Optional icon.</summary>
    class FButton : Control, IButtonControl
    {
        public enum K { Standard, Accent, Subtle }
        public K Kind = K.Standard;
        public string Glyph = "";
        const string HeartGlyph = "\uEB52";       // the heart alone has the colour, not the word beside it
        public Color Tint = Color.Empty;          // text colour for Subtle buttons (e.g. accent for a link-like button)
        protected bool hover, down;
        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        public FButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Cursor = Cursors.Hand; Height = D.P(32); Font = Fluent.UI(10f);
        }

        /// <summary>Width from the text and icon.</summary>
        public FButton Fit()
        {
            int w = Text != "" ? TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width : 0;
            int gw = Glyph != "" ? D.P(16) + (Text != "" ? D.P(8) : 0) : 0;
            Width = Text == "" ? Height : w + gw + D.P(Kind == K.Subtle ? 20 : 32);
            return this;
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) PerformClick(); base.OnKeyUp(e); }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            var f = FindForm();
            if (DialogResult != DialogResult.None && f != null) f.DialogResult = DialogResult;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill, stroke = Color.Empty, fg = Fluent.Text;
            if (Kind == K.Accent)
            {
                fill = !Enabled ? Fluent.Disabled : down ? Fluent.AccentPressed : hover ? Fluent.AccentHover : Fluent.Accent;
                fg = Enabled ? Fluent.AccentText : Fluent.Sub;
            }
            else if (Kind == K.Standard)
            {
                fill = down ? Fluent.CtrlPressed : hover ? Fluent.CtrlHover : Fluent.Ctrl; stroke = Fluent.CtrlStroke;
                if (down || !Enabled) fg = Fluent.Sub;
            }
            else
            {
                fill = down ? Fluent.SubtlePressed : hover ? Fluent.SubtleHover : Color.Empty;
                if (Tint != Color.Empty && Glyph != HeartGlyph) fg = Tint;
                if (!Enabled) fg = Fluent.Sub;
            }
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Fluent.Fill(g, r, D.F(4), fill, stroke);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 2)) using (var p = Fluent.Round(new RectangleF(1, 1, Width - 2, Height - 2), D.F(5))) g.DrawPath(pen, p);

            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            int tw = Text != "" ? TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width : 0;
            int gw = Glyph != "" ? D.P(16) : 0, gap = gw > 0 && tw > 0 ? D.P(8) : 0;
            int x = (Width - (gw + gap + tw)) / 2;
            if (gw > 0) using (var fi = Fluent.Icons(10.5f))
                TextRenderer.DrawText(g, Glyph, fi, new Rectangle(x, 0, gw, Height), Glyph == HeartGlyph ? Tint : fg, flags | TextFormatFlags.HorizontalCenter);
            if (tw > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gw + gap, 0, tw + 2, Height), fg, flags);
        }
    }

    /// <summary>Windows 11 slider: thin rail, accent fill, round thumb that grows under the mouse.</summary>
    class FSlider : Control
    {
        public int Minimum, Maximum = 100, SmallChange = 1, LargeChange = 10;
        public event EventHandler Scroll, LetGo;
        int val; bool hover, drag;
        /// <summary>Is the mouse button down on it?</summary>
        public bool Held { get { return Capture; } }
        /// <summary>Sunrise and sunset in minutes; -1 = the sun doesn't rise or set today.</summary>
        int rise = -1, set = -1;
        float shown = -1, big;                          // where the knob is drawn and how grown it is: both glide
        readonly Timer glide = new Timer { Interval = 15 };   // runs only while something moves

        public void Sun(int riseMin, int setMin) { if (riseMin == rise && setMin == set) return; rise = riseMin; set = setMin; Invalidate(); }

        static readonly Color Night = Color.FromArgb(13, 27, 61), Dusk = Color.FromArgb(43, 48, 99), Glow = Color.FromArgb(236, 138, 85), Sky = Color.FromArgb(140, 196, 240);

        /// <summary>The colour of the sky over the day, as places 0-1 along the track.</summary>
        ColorBlend Day()
        {
            float span = Math.Max(1, Maximum - Minimum);
            if (rise < 0 || set <= rise) return new ColorBlend { Colors = new[] { Night, Dusk, Sky, Dusk, Night }, Positions = new[] { 0f, 0.22f, 0.5f, 0.78f, 1f } };
            float d = Math.Min(75, (set - rise) / 3f);
            var at = new[] { 0f, rise - 110, rise, rise + d, set - d, set, set + 110, span };
            for (int i = 1; i < at.Length; i++) at[i] = Math.Max(at[i - 1] + 1, at[i]);
            for (int i = at.Length - 1; i >= 0; i--) at[i] = Math.Min(span - (at.Length - 1 - i), at[i]) / span;
            at[0] = 0; at[at.Length - 1] = 1;
            return new ColorBlend { Colors = new[] { Night, Dusk, Glow, Sky, Sky, Glow, Dusk, Night }, Positions = at };
        }

        static Color At(ColorBlend c, float t)
        {
            for (int i = 1; i < c.Positions.Length; i++)
                if (t <= c.Positions[i])
                {
                    float f = (t - c.Positions[i - 1]) / Math.Max(0.0001f, c.Positions[i] - c.Positions[i - 1]);
                    Color a = c.Colors[i - 1], b = c.Colors[i];
                    return Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
                }
            return c.Colors[c.Colors.Length - 1];
        }

        void Step()
        {
            float want = drag ? 1 : hover ? 0.5f : 0;
            if (drag) shown = val;
            shown += (val - shown) * 0.22f; big += (want - big) * 0.3f;
            if (Math.Abs(val - shown) < 0.7f && Math.Abs(want - big) < 0.03f) { shown = val; big = want; glide.Stop(); }
            Invalidate();
        }
        void Glide() { if (shown < 0 || !IsHandleCreated || !Visible) { shown = val; Invalidate(); } else if (!glide.Enabled) glide.Start(); }
        protected override void Dispose(bool all) { if (all) glide.Dispose(); base.Dispose(all); }

        public FSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = D.P(58); Cursor = Cursors.Hand;
            glide.Tick += (s, e) => Step();
        }

        public int Value
        {
            get { return val; }
            set { int v = Math.Max(Minimum, Math.Min(Maximum, value)); if (v != val) { val = v; if (drag) { shown = v; Invalidate(); } else Glide(); } }
        }

        /// <summary>There at once, without gliding.</summary>
        public void Jump(int v) { val = Math.Max(Minimum, Math.Min(Maximum, v)); shown = val; Invalidate(); }

        float X(float v) { return D.F(13) + (Width - D.F(26)) * (v - Minimum) / Math.Max(1, Maximum - Minimum); }

        void Set(int v)
        {
            v = Math.Max(Minimum, Math.Min(Maximum, v));
            if (v == val) return;
            Value = v;
            if (Capture) Update();                          // the knob stays under the pointer, also while the pictures work
            if (Scroll != null) Scroll(this, EventArgs.Empty);
        }

        void SetX(int x) { Set(Minimum + (int)Math.Round((x - D.F(13)) * (double)(Maximum - Minimum) / Math.Max(1, Width - D.F(26)))); }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); Capture = true; SetX(e.X); Glide(); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (Capture && e.Button == MouseButtons.Left) { drag = true; SetX(e.X); Glide(); } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; Glide(); base.OnMouseUp(e); if (e.Button == MouseButtons.Left && LetGo != null) LetGo(this, e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Glide(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Glide(); base.OnMouseLeave(e); }
        /// <summary>What the wheel scrolls when the pointer is over the slider (or the slider was the last thing you clicked). Never the slider itself.</summary>
        public Control Page;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20A) { if (Page != null && Page.IsHandleCreated) SendMessage(Page.Handle, m.Msg, m.WParam, m.LParam); return; }
            base.WndProc(ref m);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Set(val - SmallChange); break;
                case Keys.Right: case Keys.Up: Set(val + SmallChange); break;
                case Keys.PageDown: Set(val - LargeChange); break;
                case Keys.PageUp: Set(val + LargeChange); break;
                case Keys.Home: Set(Minimum); break;
                case Keys.End: Set(Maximum); break;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (shown < 0) shown = val;
            float cy = D.F(16), x = X(shown);
            var sky = Day();
            var track = new RectangleF(D.F(13), cy - D.F(4), Width - D.F(26), D.F(8));
            using (var path = Fluent.Round(track, D.F(4)))
            using (var br = new LinearGradientBrush(new RectangleF(D.F(12), cy - D.F(4), Width - D.F(24), D.F(8)), Night, Night, 0f)) { br.InterpolationColors = sky; g.FillPath(br, path); }
            if (Fluent.Dark) using (var path = Fluent.Round(track, D.F(4))) using (var pen = new Pen(Color.FromArgb(38, 255, 255, 255))) g.DrawPath(pen, path);   // the night end must show on dark
            if (rise >= 0 && set > rise)
            {
                string a = string.Format("\u2600 {0:00}:{1:00}", rise / 60, rise % 60), b = string.Format("\u263E {0:00}:{1:00}", set / 60, set % 60);
                const TextFormatFlags T = TextFormatFlags.NoPadding;
                int wa = TextRenderer.MeasureText(g, a, Font, Size.Empty, T).Width, wb = TextRenderer.MeasureText(g, b, Font, Size.Empty, T).Width;
                float xa = X(rise), xb = X(set);
                float la = Math.Max(0, Math.Min(Width - wa - wb - D.P(14), xa - wa / 2f)), lb = Math.Min(Width - wb, Math.Max(la + wa + D.P(14), xb - wb / 2f));
                using (var pen = new Pen(Fluent.Sub)) { g.DrawLine(pen, xa, cy + D.F(9), xa, cy + D.F(14)); g.DrawLine(pen, xb, cy + D.F(9), xb, cy + D.F(14)); }
                TextRenderer.DrawText(g, a, Font, new Point((int)la, (int)cy + D.P(17)), Fluent.Sub, T);
                TextRenderer.DrawText(g, b, Font, new Point((int)lb, (int)cy + D.P(17)), Fluent.Sub, T);
            }
            // white knob with the colour of the sky at that time
            float k = D.F(10.5f + 1.5f * big);
            for (int i = 3; i >= 1; i--) using (var b = new SolidBrush(Color.FromArgb(28, 0, 0, 0))) g.FillEllipse(b, x - k - i + 1, cy - k - i + 2, 2 * (k + i - 1), 2 * (k + i - 1));
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x - k, cy - k, 2 * k, 2 * k);
            float r = D.F(5.5f + 2 * big);
            using (var b = new SolidBrush(At(sky, (shown - Minimum) / Math.Max(1, Maximum - Minimum)))) g.FillEllipse(b, x - r, cy - r, 2 * r, 2 * r);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 1.5f)) g.DrawEllipse(pen, x - k - 2.5f, cy - k - 2.5f, 2 * k + 5, 2 * k + 5);
        }
    }

    /// <summary>Windows 11 on/off switch.</summary>
    class FToggle : Control
    {
        bool on, hover;
        public event EventHandler CheckedChanged;
        public FToggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Size = D.Z(42, 22); Cursor = Cursors.Hand;
        }
        public bool Checked
        {
            get { return on; }
            set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        }
        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyUp(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(D.S, D.S);
            var r = new RectangleF(1, 1, 40, 20);
            float k = hover ? 7 : 6;
            if (on)
            {
                Fluent.Fill(g, r, 10, hover ? Fluent.AccentHover : Fluent.Accent, Color.Empty);
                using (var b = new SolidBrush(Fluent.AccentText)) g.FillEllipse(b, 31 - k, 11 - k, 2 * k, 2 * k);
            }
            else
            {
                Fluent.Fill(g, r, 10, hover ? Fluent.SubtleHover : Color.Empty, Fluent.Sub);
                k -= 1;
                using (var b = new SolidBrush(Fluent.Sub)) g.FillEllipse(b, 11 - k, 11 - k, 2 * k, 2 * k);
            }
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 1.5f)) using (var p = Fluent.Round(new RectangleF(0, 0, 41.5f, 21.5f), 11)) g.DrawPath(pen, p);
        }
    }

    /// <summary>Windows 11 menus: rounded highlight, no icon gutter, light or dark.</summary>
    class FMenu : ToolStripProfessionalRenderer
    {
        public FMenu() { RoundedEdges = false; }

        public static void Style(ToolStripDropDown m)
        {
            m.Padding = new Padding(D.P(4));
            var dm = m as ToolStripDropDownMenu; if (dm != null) { dm.ShowImageMargin = false; dm.ShowCheckMargin = true; }
            m.Font = Fluent.UI(9.75f);
            foreach (ToolStripItem it in m.Items)
                if (it is ToolStripMenuItem) it.Padding = new Padding(it.Padding.Left, D.P(6), it.Padding.Right, D.P(6));
            m.Opened += (s, e) => Fluent.Frame(m.Handle, 3);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Fluent.Menu)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var p = new Pen(Fluent.Dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(220, 220, 220)))
                e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Fluent.Fill(e.Graphics, new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2), D.F(4), Fluent.SubtleHover, Color.Empty);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Fluent.Text : Fluent.Sub;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using (var f = Fluent.Icons(10f))
                TextRenderer.DrawText(e.Graphics, Fluent.Check, f, new Rectangle(e.ImageRectangle.X, 0, e.ImageRectangle.Width, e.Item.Height), Fluent.Accent,
                                      TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var p = new Pen(Fluent.Dark ? Color.FromArgb(60, 60, 60) : Color.FromArgb(225, 225, 225)))
                e.Graphics.DrawLine(p, -4, e.Item.Height / 2, e.Item.Width + 4, e.Item.Height / 2);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Fluent.Text; base.OnRenderArrow(e); }
    }

    /// <summary>Small progress line: "Adding theme – 45 %" and a thin bar, so you always see that something is happening.</summary>
    class FProgress : Control
    {
        string fmt = "{0} %"; int pc;
        public event Action Finished;
        public FProgress()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = D.P(22);
        }
        public void Set(string format, int percent)
        {
            fmt = format; pc = Math.Max(0, Math.Min(100, percent));
            if (!Visible) { Visible = true; BringToFront(); }
            Invalidate();
        }
        public void Done() { Visible = false; if (Finished != null) Finished(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string text = string.Format(fmt, pc);
            int tw = TextRenderer.MeasureText(g, text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            TextRenderer.DrawText(g, text, Font, new Rectangle(0, 0, tw + 2, Height), Fluent.Sub, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            float x = tw + D.P(14), w = Math.Max(D.P(60), Width - x - 2), cy = Height / 2f;
            Fluent.Fill(g, new RectangleF(x, cy - D.F(2), w, D.F(4)), D.F(2), Fluent.Dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(210, 210, 210), Color.Empty);
            if (pc > 0) Fluent.Fill(g, new RectangleF(x, cy - D.F(2), Math.Max(D.F(4), w * pc / 100f), D.F(4)), D.F(2), Fluent.Accent, Color.Empty);
        }
    }

    /// <summary>Windows 11 drop-down: a button showing the choice, opening a rounded menu.</summary>
    class FCombo : FButton
    {
        public string[] Items = new string[0];
        int sel;
        public event EventHandler SelectedIndexChanged;
        public FCombo() { Cursor = Cursors.Hand; }
        public int SelectedIndex
        {
            get { return sel; }
            set { sel = value; Text = sel >= 0 && sel < Items.Length ? Items[sel] : ""; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); }
        }
        protected override void OnClick(EventArgs e)
        {
            var m = new ContextMenuStrip();
            for (int i = 0; i < Items.Length; i++)
            {
                int k = i;
                var it = new ToolStripMenuItem(Items[i], null, (s, a) => SelectedIndex = k) { Checked = i == sel };
                m.Items.Add(it);
            }
            FMenu.Style(m);
            m.MinimumSize = new Size(Width, 0);
            m.Closed += (s, a) => BeginInvoke((Action)m.Dispose);
            m.Show(this, new Point(0, Height + D.P(2)));
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && sel < Items.Length - 1) SelectedIndex = sel + 1;
            if (e.KeyCode == Keys.Up && sel > 0) SelectedIndex = sel - 1;
            base.OnKeyDown(e);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Fluent.Fill(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), D.F(4), down ? Fluent.CtrlPressed : hover ? Fluent.CtrlHover : Fluent.Ctrl, Fluent.CtrlStroke);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 2)) using (var p = Fluent.Round(new RectangleF(1, 1, Width - 2, Height - 2), D.F(5))) g.DrawPath(pen, p);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(D.P(12), 0, Width - D.P(44), Height), Fluent.Text, flags);
            using (var fi = Fluent.Icons(8f))
                TextRenderer.DrawText(g, Fluent.Chevron, fi, new Rectangle(Width - D.P(30), 0, D.P(18), Height), Fluent.Sub, flags | TextFormatFlags.HorizontalCenter);
        }
    }
}
