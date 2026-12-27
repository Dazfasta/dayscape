// Your own pictures: drop them in, then let Dayscape spread them over the day or choose a time for each.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Dayscape
{
    static class Photos
    {
        public static readonly string[] Ext = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };
        public static bool Is(string f) { return Ext.Contains(Path.GetExtension(f).ToLowerInvariant()); }
        public static readonly string[] Parts = { "sunrise", "day", "sunset", "night" };

        /// <summary>Minutes after midnight the photo belongs to: a time in its name (beach_16_45.jpg) or the camera's own time. -1 = unknown.</summary>
        public static int Taken(string path)
        {
            var m = Regex.Match(Path.GetFileNameWithoutExtension(path), @"(?<!\d)([01]?\d|2[0-3])[_.:-]([0-5]\d)(?:[_.:-]([0-5]\d))?(?!\d)");
            if (m.Success) return int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value);
            try
            {
                using (var fs = File.OpenRead(path))
                using (var im = Image.FromStream(fs, false, false))
                    foreach (int id in new[] { 0x9003, 0x0132 })
                        if (im.PropertyIdList.Contains(id))
                        {
                            var t = Regex.Match(Encoding.ASCII.GetString(im.GetPropertyItem(id).Value), @" (\d\d):(\d\d)");
                            if (t.Success) return int.Parse(t.Groups[1].Value) * 60 + int.Parse(t.Groups[2].Value);
                        }
            }
            catch { }
            return -1;
        }

        /// <summary>Which part of the day picture i of n gets when they're spread out: the first at sunrise, the last at night.</summary>
        public static int Part(int i, int n)
        {
            if (n == 2) return i == 0 ? 1 : 3;
            for (int k = 0; k < 4; k++) if (i < (k + 1) * n / 4) return k;
            return 3;
        }

        /// <summary>times: minutes for each picture, or null = follow the sun in this order.</summary>
        public static Theme Make(string name, IList<string> files, int[] times, Action<double> progress)
        {
            Directory.CreateDirectory(Store.Themes);
            string tmp = Path.Combine(Store.Themes, ".new-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                for (int i = 0; i < files.Count; i++)
                {
                    using (var im = Upright(Pics.Open(files[i]), files[i])) Pics.SaveJpg(im, Path.Combine(tmp, "img-" + i + ".jpg"), 95);
                    GC.Collect();                              // big photos: give the memory back right away
                    progress(0.8 * (i + 1) / files.Count);
                }
                object entries; string kind;
                if (times != null)
                {
                    kind = "time";
                    entries = times.Select((t, i) => new object[] { t / 1440.0, i }).OrderBy(x => (double)x[0]).ToArray();
                }
                else
                {
                    kind = "phases";
                    var e = Parts.ToDictionary(p => p, p => (object)Enumerable.Range(0, files.Count).Where(i => Parts[Part(i, files.Count)] == p).ToArray());
                    if (((int[])e["sunrise"]).Length == 0) e["sunrise"] = new[] { files.Count - 1, 0 };
                    if (((int[])e["sunset"]).Length == 0) { var d = (int[])e["day"]; e["sunset"] = new[] { d[d.Length - 1], files.Count - 1 }; }
                    entries = e;
                }
                File.WriteAllText(Path.Combine(tmp, "theme.json"), new JavaScriptSerializer().Serialize(new Dictionary<string, object> {
                    { "name", name }, { "kind", kind }, { "entries", entries }, { "count", files.Count }, { "source", "photos" }, { "category", T.R("My pictures") } }), Encoding.UTF8);
                string dest = Store.Slug(name);
                Directory.Move(tmp, dest);
                var t2 = Theme.Load(dest);
                if (t2 == null) { Import.TryDelete(dest); throw new InvalidDataException(T.R("Couldn't read the pictures")); }
                Import.MakeSmall(t2);
                progress(1);
                return t2;
            }
            finally { Import.TryDelete(tmp); }
        }

        /// <summary>Turns a phone photo the right way up.</summary>
        public static Bitmap Upright(Bitmap bm, string file)
        {
            try
            {
                using (var fs = File.OpenRead(file))
                using (var im = Image.FromStream(fs, false, false))
                    if (im.PropertyIdList.Contains(0x0112))
                        switch (im.GetPropertyItem(0x0112).Value[0])
                        {
                            case 3: bm.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                            case 6: bm.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                            case 8: bm.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                        }
            }
            catch { }
            return bm;
        }

        /// <summary>"7", "730", "7:30", "07.30" -> minutes; -1 = not a time.</summary>
        public static int Parse(string s)
        {
            var m = Regex.Match(s.Trim(), @"^(\d{1,2})(?:[:. ]?(\d\d))?$");
            if (!m.Success) return -1;
            int h = int.Parse(m.Groups[1].Value), min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            return h < 24 && min < 60 ? h * 60 + min : -1;
        }
        public static string Text(int min) { return string.Format("{0:00}:{1:00}", min / 60, min % 60); }
    }

    /// <summary>One of your pictures in the window: drag it to another place, × takes it away.</summary>
    class PhotoCard : Control
    {
        public string FilePath; public Image Pic; public string Caption = ""; public bool Bad;
        public readonly TextBox Time = new TextBox { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, MaxLength = 5 };
        public event Action Remove;
        bool hover; Point from;
        Rectangle PicBox { get { return new Rectangle(D.P(4), D.P(4), Width - D.P(8), (Width - D.P(8)) * 9 / 16); } }
        Rectangle Cross { get { return new Rectangle(Width - D.P(30), D.P(10), D.P(20), D.P(20)); } }
        Rectangle Field { get { return new Rectangle(Width / 2 - D.P(36), PicBox.Bottom + D.P(8), D.P(72), D.P(28)); } }

        public PhotoCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = D.Z(168, 138); Margin = new Padding(D.P(4)); Cursor = Cursors.SizeAll; Font = Fluent.UI(10f);
            Time.Font = Font; Time.BackColor = Fluent.Ctrl; Time.ForeColor = Fluent.Text; Time.Visible = false; Time.Cursor = Cursors.IBeam;
            Time.SetBounds(Field.X + D.P(6), Field.Y + D.P(5), Field.Width - D.P(12), D.P(20));
            Time.GotFocus += (s, e) => { Invalidate(); BeginInvoke((Action)Time.SelectAll); }; Time.LostFocus += (s, e) => Invalidate();
            Controls.Add(Time);
        }
        protected override void Dispose(bool all) { if (all && Pic != null) { Pic.Dispose(); Pic = null; } base.Dispose(all); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { from = e.Location; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Cross.Contains(e.Location) && Cross.Contains(from) && Remove != null) Remove(); else base.OnMouseUp(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = Cross.Contains(e.Location) ? Cursors.Hand : Cursors.SizeAll;
            if (e.Button == MouseButtons.Left && !Cross.Contains(from) && Math.Abs(e.X - from.X) + Math.Abs(e.Y - from.Y) > 6) DoDragDrop(this, DragDropEffects.Move);
            base.OnMouseMove(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            using (var path = Fluent.Round(PicBox, D.F(8)))
            {
                if (Pic != null) { g.SetClip(path); Pics.DrawCover(g, Pic, PicBox); g.ResetClip(); }
                else using (var b = new SolidBrush(Fluent.Surface)) g.FillPath(b, path);
                if (hover) using (var pen = new Pen(Fluent.Sub)) g.DrawPath(pen, path);
            }
            if (hover)
            {
                using (var b = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillEllipse(b, Cross);
                using (var pen = new Pen(Color.White, D.F(1.6))) { var c = Cross; g.DrawLine(pen, c.X + D.P(7), c.Y + D.P(7), c.Right - D.P(7), c.Bottom - D.P(7)); g.DrawLine(pen, c.Right - D.P(7), c.Y + D.P(7), c.X + D.P(7), c.Bottom - D.P(7)); }
            }
            if (Time.Visible) Fluent.Fill(g, Field, D.F(4), Fluent.Ctrl, Bad ? Color.FromArgb(230, 80, 70) : Time.Focused ? Fluent.Accent : Fluent.CtrlStroke);
            else TextRenderer.DrawText(g, Caption, Font, new Rectangle(0, PicBox.Bottom + D.P(8), Width, D.P(26)), Fluent.Sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    class PhotosForm : Form
    {
        readonly FlowLayoutPanel flow = new FlowLayoutPanel { AutoScroll = true, AllowDrop = true };
        readonly FButton auto = new FButton(), own = new FButton(), more = new FButton(), cancel = new FButton(), make = new FButton { Kind = FButton.K.Accent };
        readonly Label help = new Label(), nameLbl = new Label();
        readonly TextBox name = new TextBox { BorderStyle = BorderStyle.None };
        readonly Rectangle nameBox; readonly int footY; bool ownTimes;
        IEnumerable<PhotoCard> Cards { get { return flow.Controls.OfType<PhotoCard>(); } }

        public string ThemeName { get { return name.Text.Trim() == "" ? T.R("My pictures") : name.Text.Trim(); } }
        public List<string> Files { get { return Cards.Select(c => c.FilePath).ToList(); } }
        public int[] Times { get { return ownTimes ? Cards.Select(c => Photos.Parse(c.Time.Text)).ToArray() : null; } }

        public PhotosForm(IEnumerable<string> files)
        {
            Text = T.R("Your own pictures"); Font = Fluent.UI(10f);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            BackColor = Fluent.Bg; ForeColor = Fluent.Text; AllowDrop = true; Fluent.Window(this);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            int W = D.P(762), pad = D.P(20);
            var tip = new FTip { AutoPopDelay = 15000 };

            nameLbl.Text = T.R("Name"); nameLbl.AutoSize = true; nameLbl.ForeColor = Fluent.Sub; nameLbl.Location = new Point(pad, D.P(26)); Controls.Add(nameLbl);
            nameBox = new Rectangle(pad + nameLbl.PreferredWidth + D.P(12), D.P(20), D.P(230), D.P(32));
            name.BackColor = Fluent.Ctrl; name.ForeColor = Fluent.Text; name.Font = Font; name.Text = T.R("My pictures"); name.MaxLength = 40;
            name.SetBounds(nameBox.X + D.P(10), nameBox.Y + (nameBox.Height - name.PreferredHeight) / 2, nameBox.Width - D.P(20), name.PreferredHeight); Controls.Add(name);

            own.Text = T.R("My own times"); own.Fit(); own.Location = new Point(W - pad - own.Width, D.P(20));
            auto.Text = T.R("Automatic"); auto.Fit(); auto.Location = new Point(own.Left - D.P(6) - auto.Width, D.P(20));
            tip.SetToolTip(auto, T.R("Dayscape spreads the pictures from sunrise to night, and follows the sun all year"));
            tip.SetToolTip(own, T.R("You choose when each picture comes on"));
            auto.Click += (s, e) => Mode(false); own.Click += (s, e) => Mode(true);
            Controls.Add(auto); Controls.Add(own);

            help.AutoSize = false; help.ForeColor = Fluent.Sub; help.SetBounds(pad, D.P(64), W - 2 * pad, D.P(22)); Controls.Add(help);
            flow.SetBounds(pad - D.P(4), D.P(92), W - 2 * pad + D.P(8), D.P(300)); flow.BackColor = BackColor; Fluent.Theme(flow, false); Controls.Add(flow);
            footY = D.P(404); ClientSize = new Size(W, footY + D.P(68));
            Color foot = Fluent.Side;
            more.Text = T.R("Add pictures…"); more.BackColor = foot; more.Fit(); more.Location = new Point(pad, footY + D.P(18));
            more.Click += (s, e) => { var f = Choose(this); if (f != null) Add(f); };
            make.Text = T.R("Create theme"); make.BackColor = foot; make.Fit(); make.Location = new Point(W - pad - make.Width, footY + D.P(18));
            make.Click += (s, e) => { if (Check()) { DialogResult = DialogResult.OK; Close(); } };
            cancel.Text = T.R("Cancel"); cancel.BackColor = foot; cancel.Fit(); cancel.Location = new Point(make.Left - D.P(8) - cancel.Width, footY + D.P(18));
            cancel.Click += (s, e) => Close();
            Controls.AddRange(new Control[] { more, cancel, make });
            KeyPreview = true; KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };

            DragEventHandler over = (s, e) =>
            {
                var c = e.Data.GetData(typeof(PhotoCard)) as PhotoCard;
                if (c == null) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; return; }
                e.Effect = DragDropEffects.Move;
                var at = flow.PointToClient(new Point(e.X, e.Y));
                var to = flow.GetChildAtPoint(at) as PhotoCard;
                if (to != null && to != c) { flow.Controls.SetChildIndex(c, flow.Controls.GetChildIndex(to)); Label_(); }
            };
            DragEventHandler drop = (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) Add(f); };
            flow.DragEnter += over; flow.DragOver += over; flow.DragDrop += drop; DragEnter += over; DragDrop += drop;
            Shown += (s, e) => Add(files);                     // the window is up: thumbnails arrive one by one
            Mode(false);
        }

        public static string[] Choose(IWin32Window owner)
        {
            using (var d = new OpenFileDialog { Multiselect = true, Title = T.R("Your own pictures"), Filter = T.R("Pictures") + "|" + string.Join(";", Photos.Ext.Select(x => "*" + x)) })
                return d.ShowDialog(owner) == DialogResult.OK ? d.FileNames : null;
        }

        void Add(IEnumerable<string> files)
        {
            var ui = SynchronizationContext.Current;
            var have = new HashSet<string>(Files, StringComparer.OrdinalIgnoreCase);
            var fresh = new List<PhotoCard>();
            foreach (var f in files.Where(Photos.Is).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase))
            {
                if (!have.Add(f)) continue;
                var c = new PhotoCard { FilePath = f };
                c.Remove += () => { flow.Controls.Remove(c); c.Dispose(); Label_(); };
                c.Time.TextChanged += (s, e) => { if (c.Bad) { c.Bad = false; c.Invalidate(); } };
                fresh.Add(c); flow.Controls.Add(c);
            }
            if (ownTimes) { Fill(); foreach (var c in fresh) c.Time.Visible = true; }
            Label_();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                foreach (var c in fresh)
                {
                    Bitmap b = null; int t = -1;
                    try { b = Photos.Upright(Pics.OpenSmall(c.FilePath, 400), c.FilePath); t = Photos.Taken(c.FilePath); } catch { }
                    ui.Post(__ =>
                    {
                        if (c.IsDisposed) { if (b != null) b.Dispose(); return; }
                        if (b == null) { flow.Controls.Remove(c); c.Dispose(); Label_(); return; }       // not a picture after all
                        c.Pic = b; c.Tag = t; c.Invalidate();
                    }, null);
                }
            });
        }

        void Mode(bool o)
        {
            ownTimes = o;
            auto.Kind = o ? FButton.K.Standard : FButton.K.Accent; own.Kind = o ? FButton.K.Accent : FButton.K.Standard;
            auto.Invalidate(); own.Invalidate();
            if (o) Fill();
            foreach (var c in Cards) { c.Time.Visible = o; c.Bad = false; c.Invalidate(); }
            Label_();
        }

        /// <summary>Times to start from: the photo's own if every photo has one, else evenly from 06:00 to 22:00.</summary>
        void Fill()
        {
            var l = Cards.ToList();
            bool known = l.Count > 0 && l.All(c => c.Tag is int && (int)c.Tag >= 0) && l.Select(c => (int)c.Tag).Distinct().Count() == l.Count;
            for (int i = 0; i < l.Count; i++)
                if (l[i].Time.Text == "") l[i].Time.Text = Photos.Text(known ? (int)l[i].Tag : 360 + (l.Count > 1 ? 960 * i / (l.Count - 1) / 15 * 15 : 0));
        }

        void Label_()
        {
            var l = Cards.ToList();
            var words = new[] { T.R("Sunrise"), T.R("Day"), T.R("Sunset"), T.R("Night") };
            for (int i = 0; i < l.Count; i++) { l[i].Caption = words[Photos.Part(i, l.Count)]; l[i].Invalidate(); }
            help.Text = l.Count < 2 ? T.R("Drop at least two pictures here") : T.R(ownTimes ? "Type when each picture comes on, for example 07:30" : "Drag the pictures into the order you want, from sunrise to night");
            make.Enabled = l.Count >= 2;
        }

        bool Check()
        {
            if (!ownTimes) return true;
            var seen = new HashSet<int>(); PhotoCard first = null;
            foreach (var c in Cards)
            {
                int t = Photos.Parse(c.Time.Text);
                c.Bad = t < 0 || !seen.Add(t); c.Invalidate();
                if (c.Bad && first == null) first = c;
            }
            if (first == null) return true;
            help.Text = T.R("Each picture needs its own time, for example 07:30");
            flow.ScrollControlIntoView(first); first.Time.Focus();
            return false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Fluent.Fill(g, nameBox, D.F(4), Fluent.Ctrl, Fluent.CtrlStroke);
            using (var b = new SolidBrush(Fluent.Side)) g.FillRectangle(b, 0, footY, ClientSize.Width, ClientSize.Height - footY);
            using (var pen = new Pen(Fluent.Dark ? Color.FromArgb(50, 50, 50) : Color.FromArgb(225, 225, 225))) g.DrawLine(pen, 0, footY, ClientSize.Width, footY);
        }
    }
}
