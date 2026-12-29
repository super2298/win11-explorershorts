// ExplorerShorts - Oberfläche
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ExplorerShorts
{
    static class Theme
    {
        public static bool Dark;
        public static Color Back, Card, CardHover, Line, Text, Sub, Accent, OnAccent;

        public static void Load()
        {
            Dark = object.Equals(Read(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme"), 0);
            Back = Dark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(243, 243, 243);
            Card = Dark ? Color.FromArgb(43, 43, 43) : Color.White;
            CardHover = Dark ? Color.FromArgb(54, 54, 54) : Color.FromArgb(233, 240, 247);
            Line = Dark ? Color.FromArgb(82, 82, 82) : Color.FromArgb(205, 205, 205);
            Text = Dark ? Color.White : Color.FromArgb(26, 26, 26);
            Sub = Dark ? Color.FromArgb(176, 176, 176) : Color.FromArgb(92, 92, 92);
            Accent = Dark ? Color.FromArgb(76, 194, 255) : Color.FromArgb(0, 95, 184);
            object a = Read(@"Software\Microsoft\Windows\DWM", "AccentColor");
            if (a is int)
            {
                int v = (int)a;
                Accent = Color.FromArgb(v & 255, (v >> 8) & 255, (v >> 16) & 255);
                // Akzentfarbe muss sich vom Hintergrund abheben.
                if (Dark && Lum(Accent) < 0.35) Accent = ControlPaint.Light(Accent, 0.6f);
                if (!Dark && Lum(Accent) > 0.6) Accent = ControlPaint.Dark(Accent, 0.1f);
            }
            OnAccent = Lum(Accent) > 0.5 ? Color.Black : Color.White;
        }

        static double Lum(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; }

        static object Read(string path, string name)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(path)) return k == null ? null : k.GetValue(name);
        }
    }

    static class Icons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint attr;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string n, IntPtr bc, out IntPtr pidl, uint i, out uint o);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(IntPtr pidl, uint attr, ref SHFILEINFO i, int cb, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconExW(string file, int idx, out IntPtr large, IntPtr small, uint n);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int PickIconDlg(IntPtr owner, StringBuilder path, int cch, ref int idx);

        static Bitmap Take(IntPtr h)
        {
            if (h == IntPtr.Zero) return null;
            try { using (var i = Icon.FromHandle(h)) return i.ToBitmap(); }
            catch (Exception) { return null; }
            finally { DestroyIcon(h); }
        }

        public static Bitmap FromClsid(string clsid)
        {
            IntPtr pidl; uint o;
            try
            {
                if (SHParseDisplayName("::" + clsid, IntPtr.Zero, out pidl, 0, out o) != 0) return null;
                var fi = new SHFILEINFO();
                SHGetFileInfoW(pidl, 0, ref fi, Marshal.SizeOf(fi), 0x108); // SHGFI_ICON | SHGFI_PIDL
                Marshal.FreeCoTaskMem(pidl);
                return Take(fi.hIcon);
            }
            catch (Exception) { return null; }
        }

        public static Bitmap FromResource(string res)
        {
            if (string.IsNullOrEmpty(res)) return null;
            string file = res; int idx = 0;
            int c = res.LastIndexOf(',');
            if (c > 0 && int.TryParse(res.Substring(c + 1), out idx)) file = res.Substring(0, c); else idx = 0;
            IntPtr h;
            try { ExtractIconExW(Environment.ExpandEnvironmentVariables(file.Trim('"')), idx, out h, IntPtr.Zero, 1); }
            catch (Exception) { return null; }
            return Take(h);
        }

        public static string Pick(IntPtr owner, string current)
        {
            var sb = new StringBuilder(@"%SystemRoot%\system32\imageres.dll", 1024);
            int idx = 0;
            if (!string.IsNullOrEmpty(current))
            {
                int c = current.LastIndexOf(',');
                string f = c > 0 && int.TryParse(current.Substring(c + 1), out idx) ? current.Substring(0, c) : current;
                if (File.Exists(Environment.ExpandEnvironmentVariables(f))) { sb.Clear(); sb.Append(f); } else idx = 0;
            }
            return PickIconDlg(owner, sb, sb.Capacity, ref idx) != 0 ? sb + "," + idx : null;
        }
    }

    class Row
    {
        public Entry E;             // null = Trennzeile "Angeheftete Ordner"
        public string Name, Icon;
        public bool Visible, IsNew, NameReset, IconReset, InPins, WasInPins;
        public Bitmap Image;
        public bool Divider { get { return E == null; } }
        public bool Changed { get { return !Divider && (IsNew || NameReset || IconReset || Name != E.Name || Icon != E.Icon || Visible != E.Visible || InPins != WasInPins); } }
    }

    /// <summary>Liste mit Ziehen, Umbenennen und Auge.</summary>
    class NavList : Control
    {
        public readonly List<Row> Rows = new List<Row>();
        public event EventHandler Edited;
        public event Action<Row, Point> MenuWanted;
        readonly float dpi;
        readonly Font sub, glyph;
        readonly TextBox box = new TextBox();
        int sel = -1, hover = -1, down = -1, drop = -1, edit = -1;
        Point downAt;
        bool drag;

        public NavList(float dpi)
        {
            this.dpi = dpi;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            sub = new Font("Segoe UI", 8.5f);
            glyph = new Font("Segoe MDL2 Assets", 11f);
            box.Visible = false; box.BorderStyle = BorderStyle.FixedSingle;
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndEdit(true); }
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(false); }
            };
            box.LostFocus += (s, e) => EndEdit(true);
            Controls.Add(box);
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Einträge der Explorer-Seitenleiste";
        }

        int S(double v) { return (int)Math.Round(v * dpi); }
        int H(int i) { return Rows[i].Divider ? S(54) : S(56); }
        public int Total { get { return Enumerable.Range(0, Rows.Count).Sum(i => H(i)) + S(2); } }
        Rectangle R(int i) { return new Rectangle(0, Enumerable.Range(0, i).Sum(k => H(k)), Width, H(i)); }
        int At(int y) { for (int i = 0; i < Rows.Count; i++) if (R(i).Contains(1, y)) return i; return -1; }
        Rectangle Eye(Rectangle r) { return new Rectangle(r.Right - S(48), r.Y, S(44), r.Height); }
        Rectangle Pen(Rectangle r) { return new Rectangle(r.Right - S(92), r.Y, S(44), r.Height); }
        public Row Selected { get { return sel >= 0 && sel < Rows.Count ? Rows[sel] : null; } }

        void Fire() { if (Edited != null) Edited(this, EventArgs.Empty); Invalidate(); }

        public void Reload() { sel = hover = down = drop = -1; drag = false; edit = -1; box.Visible = false; Height = Total; Invalidate(); }

        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics;
            g.Clear(Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            for (int i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i]; var r = R(i);
                if (!r.IntersectsWith(a.ClipRectangle)) continue;
                if (row.Divider)
                {
                    using (var p = new Pen(Theme.Line)) 
                    {
                        g.DrawLine(p, S(4), r.Y + S(7), r.Right - S(4), r.Y + S(7));
                        g.DrawLine(p, S(4), r.Bottom - S(7), r.Right - S(4), r.Bottom - S(7));
                    }
                    TextRenderer.DrawText(g, "Angeheftete Ordner (Desktop, Downloads …), im Explorer direkt verschiebbar", sub,
                        new Rectangle(S(12), r.Y, r.Width - S(24), r.Height), Theme.Sub,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    continue;
                }
                var c = new Rectangle(r.X, r.Y + S(2), r.Width - 1, r.Height - S(4));
                using (var path = Round(c, S(6)))
                using (var b = new SolidBrush(i == hover || i == sel ? Theme.CardHover : Theme.Card)) 
                {
                    g.FillPath(b, path);
                    if (i == sel && Focused) using (var p = new Pen(Theme.Accent, dpi)) g.DrawPath(p, path);
                }
                Color text = row.Visible ? Theme.Text : Theme.Sub;
                TextRenderer.DrawText(g, "\uE76F", glyph, new Rectangle(r.X + S(4), r.Y, S(28), r.Height), Theme.Sub, Center);
                var ir = new Rectangle(r.X + S(38), r.Y + (r.Height - S(26)) / 2, S(26), S(26));
                if (row.Image != null)
                {
                    using (var ia = new System.Drawing.Imaging.ImageAttributes())
                    {
                        var m = new System.Drawing.Imaging.ColorMatrix(); m.Matrix33 = row.Visible ? 1f : 0.4f;
                        ia.SetColorMatrix(m);
                        g.DrawImage(row.Image, ir, 0, 0, row.Image.Width, row.Image.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else TextRenderer.DrawText(g, "\uE8B7", glyph, ir, Theme.Sub, Center);

                int tx = r.X + S(76), tw = r.Width - S(76) - S(98);
                string line2 = row.InPins ? "Steht bei den angehefteten Ordnern" : !row.Visible ? "Ausgeblendet" : row.E.Path;
                bool two = !string.IsNullOrEmpty(line2);
                TextRenderer.DrawText(g, row.Name, Font, new Rectangle(tx, two ? r.Y + S(7) : r.Y, tw, two ? S(22) : r.Height), text, LeftMid);
                if (two) TextRenderer.DrawText(g, line2, sub, new Rectangle(tx, r.Y + S(28), tw, S(20)), Theme.Sub, LeftMid | TextFormatFlags.PathEllipsis);
                if (row.E.CanRename) TextRenderer.DrawText(g, "\uE70F", glyph, Pen(r), Theme.Sub, Center);
                TextRenderer.DrawText(g, row.Visible ? "\uE7B3" : "\uED1A", glyph, Eye(r), row.Visible ? Theme.Text : Theme.Sub, Center);
            }
            if (drag && drop >= 0)
            {
                int y = drop < Rows.Count ? R(drop).Y : Total - S(2);
                using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, Math.Max(0, y - S(1)), Width, S(3));
            }
        }

        const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        const TextFormatFlags LeftMid = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        public static GraphicsPath Round(Rectangle r, int d)
        {
            var p = new GraphicsPath(); d *= 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); EndEdit(true);
            int i = At(e.Y);
            if (i < 0 || Rows[i].Divider) return;
            sel = i; Invalidate();
            if (e.Button == MouseButtons.Right) { if (MenuWanted != null) MenuWanted(Rows[i], e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (Eye(R(i)).Contains(e.Location)) { Toggle(i); return; }
            if (Rows[i].E.CanRename && Pen(R(i)).Contains(e.Location)) { BeginEdit(i); return; }
            down = i; downAt = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Y);
            if (i >= 0 && Rows[i].Divider) i = -1;
            if (i != hover) { hover = i; Invalidate(); }
            if (down >= 0 && !drag && Math.Abs(e.Y - downAt.Y) > S(5)) { drag = true; Cursor = Cursors.SizeNS; }
            if (!drag) return;
            int d = 0;
            while (d < Rows.Count && e.Y > R(d).Y + H(d) / 2) d++;
            if (d != drop) { drop = d; Invalidate(); }
            var pane = Parent as ScrollableControl;
            if (pane != null)
            {
                int y = e.Y + Top, step = y < S(20) ? -S(12) : y > pane.ClientSize.Height - S(20) ? S(12) : 0;
                if (step != 0) pane.AutoScrollPosition = new Point(0, -pane.AutoScrollPosition.Y + step);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (drag && drop >= 0) MoveRow(down, drop > down ? drop - 1 : drop);
            down = drop = -1; drag = false; Cursor = Cursors.Default; Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int i = At(e.Y);
            if (i >= 0 && !Rows[i].Divider && e.X < Pen(R(i)).X && Rows[i].E.CanRename) { down = -1; BeginEdit(i); }
        }

        void MoveRow(int from, int to)
        {
            if (from == to || to < 0 || to >= Rows.Count) return;
            var r = Rows[from]; Rows.RemoveAt(from); Rows.Insert(to, r);
            if (PcAboveDivider()) { Rows.RemoveAt(to); Rows.Insert(from, r); return; }
            sel = to; Settle(); Show(sel); Fire();
        }

        /// <summary>
        /// Bei mehreren Clouds hält der Explorer sie nicht gemeinsam über den angehefteten Ordnern.
        /// Die Liste zeigt sie deshalb dort, wo sie landen: direkt darunter.
        /// </summary>
        public void Settle()
        {
            var clouds = Rows.Where(r => !r.Divider && r.E.Kind == Kind.Cloud && r.Visible).ToList();
            int cut = Rows.FindIndex(r => r.Divider);
            var up = Rows.Take(cut).Where(clouds.Contains).ToList();
            if (clouds.Count < 2 || up.Count == 0) return;
            var picked = sel >= 0 && sel < Rows.Count ? Rows[sel] : null;
            foreach (var r in up) Rows.Remove(r);
            Rows.InsertRange(Rows.FindIndex(r => r.Divider) + 1, up);
            if (picked != null) sel = Rows.IndexOf(picked);
        }

        // "Dieser PC" lässt Windows nicht über die angehefteten Ordner.
        bool PcAboveDivider()
        {
            int pc = Rows.FindIndex(x => !x.Divider && x.E.Clsid == Nav.ThisPc);
            return pc >= 0 && pc < Rows.FindIndex(x => x.Divider);
        }

        void Show(int i)
        {
            var p = Parent as ScrollableControl; if (p == null) return;
            var r = R(i); int y = -p.AutoScrollPosition.Y;
            if (r.Y < y) p.AutoScrollPosition = new Point(0, r.Y);
            else if (r.Bottom > y + p.ClientSize.Height) p.AutoScrollPosition = new Point(0, r.Bottom - p.ClientSize.Height);
        }

        void Toggle(int i) { Rows[i].Visible = !Rows[i].Visible; if (Rows[i].Visible) Rows[i].InPins = false; Settle(); Fire(); }

        protected override bool IsInputKey(Keys k)
        {
            var c = k & Keys.KeyCode;
            return c == Keys.Up || c == Keys.Down || base.IsInputKey(k);
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (edit < 0 && sel >= 0 && k == (Keys.Alt | Keys.Up)) { MoveRow(sel, sel - 1); return true; }
            if (edit < 0 && sel >= 0 && k == (Keys.Alt | Keys.Down)) { MoveRow(sel, sel + 1); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int d = e.KeyCode == Keys.Down ? 1 : -1, n = sel + d;
                if (n >= 0 && n < Rows.Count && Rows[n].Divider) n += d;
                if (n >= 0 && n < Rows.Count) { sel = n; Show(n); Invalidate(); }
            }
            if (sel < 0) return;
            if (e.KeyCode == Keys.F2 && Rows[sel].E.CanRename) BeginEdit(sel);
            if (e.KeyCode == Keys.Space) Toggle(sel);
        }

        public void BeginEdit(Row r) { BeginEdit(Rows.IndexOf(r)); }

        void BeginEdit(int i)
        {
            sel = i; edit = i;
            var r = R(i);
            box.Font = Font; box.BackColor = Theme.Back; box.ForeColor = Theme.Text;
            box.Text = Rows[i].Name;
            box.SetBounds(r.X + S(76), r.Y + (r.Height - box.PreferredHeight) / 2, r.Width - S(76) - S(98), box.PreferredHeight);
            box.Visible = true; box.Focus(); box.SelectAll();
        }

        public void EndEdit(bool ok)
        {
            if (edit < 0) return;
            var row = Rows[edit]; edit = -1;
            string t = Nav.CleanName(box.Text);
            box.Visible = false; Focus();
            if (ok && t.Length > 0 && t != row.Name) { row.Name = t; row.NameReset = false; Fire(); }
        }
    }

    class FlatBtn : Button
    {
        readonly bool primary;
        public FlatBtn(string text, bool primary)
        {
            this.primary = primary; Text = text; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            FlatStyle = FlatStyle.Flat; UseVisualStyleBackColor = false;
            FlatAppearance.BorderSize = 1;
            Restyle();
        }
        void Restyle()
        {
            bool p = primary && Enabled;
            BackColor = p ? Theme.Accent : Theme.Card;
            ForeColor = p ? Theme.OnAccent : Theme.Text;
            FlatAppearance.BorderColor = p ? Theme.Accent : Theme.Line;
            FlatAppearance.MouseOverBackColor = p ? ControlPaint.Light(Theme.Accent, 0.3f) : Theme.CardHover;
        }
        protected override void OnEnabledChanged(EventArgs e) { Restyle(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Enabled) return;
            // Windows zeichnet deaktivierte Schrift im dunklen Design fast schwarz.
            var r = Rectangle.Inflate(ClientRectangle, -2, -2);
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, r);
            TextRenderer.DrawText(e.Graphics, Text, Font, r, Theme.Sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    class MainForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        readonly float dpi;
        readonly NavList list;
        readonly Panel pane = new Panel();
        readonly FlatBtn apply, reset, add, server, pin;
        readonly CheckBox keep, restart;
        readonly Label status = new Label();
        List<string> startOrder = new List<string>();
        readonly List<string> removed = new List<string>();
        Config config;
        bool busy, forceOrder;

        int S(double v) { return (int)Math.Round(v * dpi); }

        public MainForm()
        {
            Theme.Load();
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            AutoScaleMode = AutoScaleMode.None;
            Text = "ExplorerShorts";
            Font = new Font("Segoe UI", 10f);
            BackColor = Theme.Back; ForeColor = Theme.Text;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(640), area.Width - S(20)), Math.Min(S(740), area.Height - S(60)));
            MinimumSize = new Size(Math.Min(S(520), area.Width), Math.Min(S(440), area.Height));
            StartPosition = FormStartPosition.CenterScreen;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(S(20), S(14), S(20), S(16)) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 6; i++) root.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

            root.Controls.Add(new Label { Text = "Explorer-Seitenleiste", Font = new Font("Segoe UI Semibold", 16f), AutoSize = true, Margin = new Padding(0) }, 0, 0);
            root.Controls.Add(new Label
            {
                Text = "Ziehen zum Sortieren, Doppelklick zum Umbenennen, Rechtsklick für mehr.",
                ForeColor = Theme.Sub, AutoSize = true, Margin = new Padding(S(2), S(2), 0, S(10))
            }, 0, 1);

            list = new NavList(dpi) { Font = Font, Location = Point.Empty };
            list.Edited += (s, e) => UpdateState();
            list.MenuWanted += ShowMenu;
            pane.Dock = DockStyle.Fill; pane.AutoScroll = true; pane.Margin = new Padding(0);
            pane.Controls.Add(list);
            pane.Resize += (s, e) => FitList();
            root.Controls.Add(pane, 0, 2);

            add = Btn("Ordner hinzufügen …", false); add.Click += (s, e) => AddFolder();
            server = Btn("Nur Servernamen zeigen", false); server.Click += (s, e) => ServerNames();
            var tools = Flow(); tools.Margin = new Padding(0, S(10), 0, S(8));
            pin = Btn("Clouds anheften", false); pin.Click += (s, e) => PinClouds();
            tools.Controls.Add(add); tools.Controls.Add(pin); tools.Controls.Add(server);
            root.Controls.Add(tools, 0, 3);

            keep = Check("Änderungen dauerhaft halten (Nextcloud setzt sie sonst beim Start zurück)");
            restart = Check("Explorer danach neu starten (laufende Kopiervorgänge brechen dabei ab)");
            keep.CheckedChanged += (s, e) => UpdateState();
            restart.Checked = true;
            var checks = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 0, S(10)) };
            checks.Controls.Add(keep); checks.Controls.Add(restart);
            root.Controls.Add(checks, 0, 4);

            var foot = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status.Dock = DockStyle.Fill; status.TextAlign = ContentAlignment.MiddleLeft; status.ForeColor = Theme.Sub; status.AutoEllipsis = true; status.Margin = new Padding(0);
            reset = Btn("Alles zurücksetzen", false); reset.Click += (s, e) => ResetAll();
            apply = Btn("Übernehmen", true); apply.Click += (s, e) => ApplyAll(); apply.Margin = new Padding(0);
            foot.Controls.Add(status, 0, 0); foot.Controls.Add(reset, 1, 0); foot.Controls.Add(apply, 2, 0);
            root.Controls.Add(foot, 0, 5);
            Controls.Add(root);
            LoadRows();
        }

        FlatBtn Btn(string t, bool p)
        {
            return new FlatBtn(t, p) { Padding = new Padding(S(10), S(4), S(10), S(4)), Margin = new Padding(0, 0, S(8), 0) };
        }
        FlowLayoutPanel Flow() { return new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) }; }
        CheckBox Check(string t) { return new CheckBox { Text = t, AutoSize = true, Margin = new Padding(0, S(2), 0, S(2)) }; }

        void FitList()
        {
            if (list == null) return;
            list.Height = list.Total;
            list.Width = pane.Width - (list.Total > pane.Height ? SystemInformation.VerticalScrollBarWidth + S(6) : 0);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Theme.Dark) return;
            int on = 1;
            try { DwmSetWindowAttribute(Handle, 20, ref on, 4); SetWindowTheme(pane.Handle, "DarkMode_Explorer", null); } catch (Exception) { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) { e.Cancel = true; return; }
            if (e.CloseReason == CloseReason.UserClosing && apply.Enabled && Dirty() &&
                MessageBox.Show(this, "Die Änderungen sind noch nicht übernommen. Trotzdem schließen?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                e.Cancel = true;
            base.OnFormClosing(e);
        }

        // ---------- Daten ----------

        void LoadRows()
        {
            try { config = Config.Load(); }
            catch (Exception ex)
            {
                config = new Config();
                MessageBox.Show("Die gespeicherten Einstellungen sind nicht lesbar und werden beim Übernehmen neu angelegt.\n\n" + ex.Message, Text);
            }
            removed.Clear();
            list.Rows.Clear();
            bool divider = false;
            foreach (var e in Nav.Scan())
            {
                if (!divider && !e.Top) { list.Rows.Add(new Row()); divider = true; }
                var saved = config.Find(e.Id);
                bool pinned = saved != null && saved.InPins && !e.Visible;
                list.Rows.Add(new Row
                {
                    InPins = pinned, WasInPins = pinned,
                    E = e, Name = e.Name, Icon = e.Icon, Visible = e.Visible,
                    Image = e.Kind == Kind.System ? Icons.FromClsid(e.Clsid) : Icons.FromResource(e.Icon) ?? Icons.FromClsid(e.Clsid)
                });
            }
            if (!divider) list.Rows.Add(new Row());
            list.Settle();
            startOrder = Order();
            var pc = config.Find(Nav.ThisPc);
            forceOrder = pc != null && pc.Sort.HasValue; // Reihenfolge aus Version 1.0 neu schreiben
            keep.Checked = config.KeepAlive;
            list.Reload(); FitList(); UpdateState();
        }

        List<string> Order() { return list.Rows.Select(r => r.Divider ? "-" : r.E.Id).ToList(); }
        bool Moved() { return forceOrder || !Order().SequenceEqual(startOrder); }
        bool Dirty() { return Moved() || removed.Count > 0 || list.Rows.Any(r => r.Changed) || (config.Items.Count > 0 && keep.Checked != config.KeepAlive); }

        void UpdateState()
        {
            if (apply == null || config == null) return;
            bool d = Dirty();
            apply.Enabled = d && !busy;
            reset.Enabled = !busy && config.Items.Count > 0;
            server.Visible = ServerPlan().Count > 0;
            pin.Visible = Clouds().Count() > 1;
            if (!busy) status.Text = d ? "Noch nicht übernommen" : Clouds().Count() > 1 ? "Mehrere Clouds stehen immer unten" : "";
        }

        IEnumerable<Row> Clouds() { return list.Rows.Where(r => !r.Divider && r.E.Kind == Kind.Cloud && r.Visible); }

        void PinClouds()
        {
            foreach (var r in Clouds().ToList()) { r.InPins = true; r.Visible = false; }
            list.Invalidate(); UpdateState();
        }

        Dictionary<Row, string> ServerPlan()
        {
            var plan = new Dictionary<Row, string>();
            foreach (var r in list.Rows.Where(r => !r.Divider && r.E.Kind == Kind.Cloud && !r.InPins))
            {
                string n = Nav.ServerFirst(r.Name, false);
                if (n != null) plan[r] = n;
            }
            // Zwei Konten auf demselben Server brauchen den Benutzernamen zur Unterscheidung.
            foreach (var g in plan.GroupBy(p => p.Value).Where(g => g.Count() > 1).SelectMany(g => g).ToList())
                plan[g.Key] = Nav.ServerFirst(g.Key.Name, true);
            return plan;
        }

        void ServerNames()
        {
            foreach (var p in ServerPlan()) { p.Key.Name = p.Value; p.Key.NameReset = false; }
            list.Invalidate(); UpdateState();
        }

        void AddFolder()
        {
            using (var d = new FolderBrowserDialog { Description = "Welcher Ordner soll in der Seitenleiste stehen?", ShowNewFolderButton = false })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string clsid = Guid.NewGuid().ToString("B").ToUpperInvariant();
                string name = Path.GetFileName(d.SelectedPath.TrimEnd('\\'));
                if (string.IsNullOrEmpty(name)) name = d.SelectedPath;
                var row = new Row
                {
                    E = new Entry { Id = "own:" + clsid, Kind = Kind.Own, Clsid = clsid, Path = d.SelectedPath, Name = name, CanRename = true, Visible = true,
                                    Icon = @"%SystemRoot%\system32\imageres.dll,-3" },
                    Name = name, Visible = true, IsNew = true
                };
                row.Icon = row.E.Icon; row.Image = Icons.FromResource(row.Icon);
                int at = list.Rows.FindIndex(r => r.Divider) + 1;
                list.Rows.Insert(at, row);
                FitList(); list.Invalidate(); UpdateState();
            }
        }

        void ShowMenu(Row r, Point p)
        {
            var m = new ContextMenuStrip { Font = Font };
            var cfg = config.Find(r.E.Id);
            if (r.E.CanRename) m.Items.Add("Umbenennen", null, (s, e) => list.BeginEdit(r));
            if (cfg != null && cfg.Name != null && r.E.Kind != Kind.Own)
                m.Items.Add("Ursprünglicher Name", null, (s, e) =>
                {
                    r.NameReset = true;
                    r.Name = cfg.OrigName ?? (r.E.Clsid == Nav.ThisPc ? "Dieser PC" : r.Name);
                    list.Invalidate(); UpdateState();
                });
            if (r.E.Kind != Kind.System)
                m.Items.Add("Symbol ändern …", null, (s, e) =>
                {
                    string i = Icons.Pick(Handle, r.Icon);
                    if (i == null) return;
                    r.Icon = i; r.IconReset = false; r.Image = Icons.FromResource(i); list.Invalidate(); UpdateState();
                });
            if (cfg != null && cfg.Icon != null && cfg.OrigIcon != null)
                m.Items.Add("Ursprüngliches Symbol", null, (s, e) =>
                {
                    r.IconReset = true; r.Icon = cfg.OrigIcon; r.Image = Icons.FromResource(r.Icon); list.Invalidate(); UpdateState();
                });
            m.Items.Add(r.Visible ? "Ausblenden" : "Einblenden", null, (s, e) => { r.Visible = !r.Visible; if (r.Visible) r.InPins = false; list.Settle(); list.Invalidate(); UpdateState(); });
            if (r.E.Kind == Kind.Cloud && !r.InPins)
                m.Items.Add("Bei den angehefteten Ordnern zeigen", null, (s, e) => { r.InPins = true; r.Visible = false; list.Invalidate(); UpdateState(); });
            if (r.E.Kind == Kind.Own)
                m.Items.Add("Aus der Seitenleiste entfernen", null, (s, e) =>
                {
                    if (!r.IsNew) removed.Add(r.E.Id);
                    list.Rows.Remove(r); list.Reload(); FitList(); UpdateState();
                });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Diagnose in die Zwischenablage kopieren", null, (s, e) => { Clipboard.SetText(Nav.Diagnose()); status.Text = "Diagnose kopiert"; });
            m.Show(list, p);
        }

        // ---------- Übernehmen ----------

        ItemConfig Item(Row r)
        {
            var i = config.Find(r.E.Id);
            if (i == null)
            {
                i = new ItemConfig { Id = r.E.Id, Kind = r.E.Kind, Clsid = r.E.Clsid, Path = r.E.Path };
                config.Items.Add(i);
            }
            Nav.Capture(i, r.E);
            return i;
        }

        void ApplyAll()
        {
            list.EndEdit(true);
            bool moved = Moved();
            if (moved && Nav.ShowAllFolders)
            {
                if (MessageBox.Show(this, "In den Explorer-Optionen ist \"Alle Ordner anzeigen\" eingeschaltet. Damit ignoriert Windows die Reihenfolge.\n\nJetzt ausschalten?",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Nav.ShowAllFolders = false;
            }
            var errors = new List<string>();
            try
            {
                foreach (var id in removed)
                {
                    var i = config.Find(id);
                    Nav.DeleteOwn(id.Substring(4));
                    if (i != null) config.Items.Remove(i);
                }
                foreach (var r in list.Rows.Where(x => x.Changed))
                {
                    var i = Item(r);
                    if (r.InPins != r.WasInPins)
                    {
                        if (Pins.Set(r.E.Path, r.InPins)) i.InPins = r.InPins;
                        else if (r.InPins)
                        {
                            // Nur ausblenden, was wirklich angeheftet ist.
                            errors.Add(r.E.Path + ": Anheften hat nicht geklappt. Der Eintrag bleibt, wie er war.");
                            r.InPins = false; r.Visible = r.E.Visible;
                        }
                        else { i.InPins = false; errors.Add(r.E.Path + ": bitte im Explorer selbst lösen (Rechtsklick auf den angehefteten Ordner)."); }
                    }
                    if (r.NameReset) { Nav.ResetName(i, r.E.Clsid); i.Name = null; }
                    else if (r.IsNew || r.Name != r.E.Name) i.Name = r.Name;
                    if (r.IconReset) { Nav.ResetIcon(i, r.E.Clsid); i.Icon = null; }
                    else if (r.IsNew || r.Icon != r.E.Icon) i.Icon = r.Icon;
                    if (r.IsNew || r.Visible != r.E.Visible) i.Visible = r.Visible;
                }
                if (moved)
                {
                    Nav.FreeThisPc(config);
                    int cut = list.Rows.FindIndex(r => r.Divider);
                    int pc = list.Rows.FindIndex(r => !r.Divider && r.E.Clsid == Nav.ThisPc) - cut - 1;
                    for (int n = 0; n < list.Rows.Count; n++)
                        if (n != cut && n - cut - 1 != pc) Item(list.Rows[n]).Sort = n < cut ? Nav.TopEnd - (cut - 1 - n) : Nav.BottomSort(n - cut - 1, pc);
                }
                config.KeepAlive = keep.Checked;
                config.Save();          // zuerst speichern: der Wächter liest dieselbe Datei
                Nav.Apply(config, errors);
                Program.SetAgent(config.KeepAlive);
            }
            catch (Exception ex) { errors.Add(ex.Message); }
            Finish(errors, "Übernommen");
        }

        void ResetAll()
        {
            if (MessageBox.Show(this, "Alle Namen, Symbole und die Reihenfolge wieder auf den ursprünglichen Stand bringen?\n\nSelbst hinzugefügte Einträge verschwinden aus der Seitenleiste. Die Ordner selbst bleiben unverändert.",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var errors = new List<string>();
            try { Program.Reset(errors); } catch (Exception ex) { errors.Add(ex.Message); }
            Finish(errors, "Zurückgesetzt");
        }

        void Finish(List<string> errors, string done)
        {
            if (errors.Count > 0)
                MessageBox.Show(this, "Nicht alles hat geklappt:\n\n" + string.Join("\n", errors), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            LoadRows();
            if (!restart.Checked) { Program.Refresh(); status.Text = done + ". Gilt für neue Explorer-Fenster."; return; }
            busy = true; UpdateState(); status.Text = "Explorer startet neu …";
            var t = new Thread(() =>
            {
                string msg = done;
                try { Program.RestartExplorer(); } catch (Exception ex) { msg = "Explorer-Neustart: " + ex.Message; }
                BeginInvoke((Action)(() => { busy = false; UpdateState(); status.Text = msg; Activate(); }));
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }
    }
}
