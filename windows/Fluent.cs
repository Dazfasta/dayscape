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
    static class Fluent
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        public static bool Dark;
        public static Color Bg, Surface, Stroke, Text, Sub, Ctrl, CtrlHover, CtrlPressed, CtrlStroke,
                            SubtleHover, SubtlePressed, Accent, AccentHover, AccentPressed, AccentText, Disabled, Track, Thumb, Menu;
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
            bool changed = dark != Dark || acc != Accent;
            Dark = dark; Accent = acc;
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
            AccentHover = Mix(acc, Bg, 0.10); AccentPressed = Mix(acc, Bg, 0.20);
            return changed;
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
        public const string Chevron = "\uE70D", Gear = "\uE713", Pin = "\uE707", Add = "\uE710", Check = "\uE73E", Sync = "\uE895";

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
                int mica = 2; DwmSetWindowAttribute(h, 38, ref mica, 4);
            }
            catch { }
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

    /// <summary>Windows 11 button: Accent (filled), Standard (outlined) or Subtle (no frame until hovered). Optional icon.</summary>
    class FButton : Control, IButtonControl
    {
        public enum K { Standard, Accent, Subtle }
        public K Kind = K.Standard;
        public string Glyph = "";
        public Color Tint = Color.Empty;          // text colour for Subtle buttons (e.g. accent for a link-like button)
        protected bool hover, down;
        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        public FButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Cursor = Cursors.Hand; Height = 32; Font = Fluent.UI(10f);
        }

        /// <summary>Width from the text and icon.</summary>
        public FButton Fit()
        {
            int w = Text != "" ? TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width : 0;
            int gw = Glyph != "" ? 16 + (Text != "" ? 8 : 0) : 0;
            Width = Text == "" ? Height : w + gw + (Kind == K.Subtle ? 20 : 32);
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
                if (Tint != Color.Empty) fg = Tint;
                if (!Enabled) fg = Fluent.Sub;
            }
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Fluent.Fill(g, r, 4, fill, stroke);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 2)) using (var p = Fluent.Round(new RectangleF(1, 1, Width - 2, Height - 2), 5)) g.DrawPath(pen, p);

            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            int tw = Text != "" ? TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width : 0;
            int gw = Glyph != "" ? 16 : 0, gap = gw > 0 && tw > 0 ? 8 : 0;
            int x = (Width - (gw + gap + tw)) / 2;
            if (gw > 0) using (var fi = Fluent.Icons(10.5f))
                TextRenderer.DrawText(g, Glyph, fi, new Rectangle(x, 0, 16, Height), fg, flags | TextFormatFlags.HorizontalCenter);
            if (tw > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gw + gap, 0, tw + 2, Height), fg, flags);
        }
    }

    /// <summary>Windows 11 slider: thin rail, accent fill, round thumb that grows under the mouse.</summary>
    class FSlider : Control
    {
        public int Minimum, Maximum = 100, SmallChange = 1, LargeChange = 10;
        public event EventHandler Scroll;
        int val; bool hover, drag;

        public FSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = 32; Cursor = Cursors.Hand;
        }

        public int Value
        {
            get { return val; }
            set { int v = Math.Max(Minimum, Math.Min(Maximum, value)); if (v != val) { val = v; Invalidate(); } }
        }

        float X(int v) { return 11 + (Width - 22) * (float)(v - Minimum) / Math.Max(1, Maximum - Minimum); }

        void Set(int v)
        {
            v = Math.Max(Minimum, Math.Min(Maximum, v));
            if (v == val) return;
            Value = v;
            if (Scroll != null) Scroll(this, EventArgs.Empty);
        }

        void SetX(int x) { Set(Minimum + (int)Math.Round((x - 11) * (double)(Maximum - Minimum) / Math.Max(1, Width - 22))); }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); drag = true; Capture = true; SetX(e.X); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Set(val + (e.Delta > 0 ? SmallChange : -SmallChange)); base.OnMouseWheel(e); }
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
            float cy = Height / 2f, x = X(val);
            Fluent.Fill(g, new RectangleF(11, cy - 2, Width - 22, 4), 2, Fluent.Track, Color.Empty);
            Fluent.Fill(g, new RectangleF(11, cy - 2, Math.Max(4, x - 11), 4), 2, Fluent.Accent, Color.Empty);
            using (var b = new SolidBrush(Fluent.Thumb)) g.FillEllipse(b, x - 10, cy - 10, 20, 20);
            using (var pen = new Pen(Fluent.CtrlStroke)) g.DrawEllipse(pen, x - 10, cy - 10, 20, 20);
            float r = drag ? 4.5f : hover ? 7 : 6;
            using (var b = new SolidBrush(Fluent.Accent)) g.FillEllipse(b, x - r, cy - r, 2 * r, 2 * r);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 1.5f)) g.DrawEllipse(pen, x - 12.5f, cy - 12.5f, 25, 25);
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
            Size = new Size(42, 22); Cursor = Cursors.Hand;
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
            m.Padding = new Padding(4);
            var dm = m as ToolStripDropDownMenu; if (dm != null) { dm.ShowImageMargin = false; dm.ShowCheckMargin = true; }
            m.Font = Fluent.UI(9.75f);
            foreach (ToolStripItem it in m.Items)
                if (it is ToolStripMenuItem) it.Padding = new Padding(it.Padding.Left, 6, it.Padding.Right, 6);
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
            Fluent.Fill(e.Graphics, new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2), 4, Fluent.SubtleHover, Color.Empty);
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
            Height = 22;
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
            float x = tw + 14, w = Math.Max(60, Width - x - 2), cy = Height / 2f;
            Fluent.Fill(g, new RectangleF(x, cy - 2, w, 4), 2, Fluent.Dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(210, 210, 210), Color.Empty);
            if (pc > 0) Fluent.Fill(g, new RectangleF(x, cy - 2, Math.Max(4, w * pc / 100f), 4), 2, Fluent.Accent, Color.Empty);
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
            m.Show(this, new Point(0, Height + 2));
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
            Fluent.Fill(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4, down ? Fluent.CtrlPressed : hover ? Fluent.CtrlHover : Fluent.Ctrl, Fluent.CtrlStroke);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Fluent.Text, 2)) using (var p = Fluent.Round(new RectangleF(1, 1, Width - 2, Height - 2), 5)) g.DrawPath(pen, p);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(12, 0, Width - 44, Height), Fluent.Text, flags);
            using (var fi = Fluent.Icons(8f))
                TextRenderer.DrawText(g, Fluent.Chevron, fi, new Rectangle(Width - 30, 0, 18, Height), Fluent.Sub, flags | TextFormatFlags.HorizontalCenter);
        }
    }
}
