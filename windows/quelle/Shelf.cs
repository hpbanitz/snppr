using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Snppr
{
    /// Dateien mit der Maus in andere Programme ziehen.
    static class DragOut
    {
        public static void Start(Control c, string[] files)
        {
            files = files.Where(File.Exists).ToArray(); if (files.Length == 0) return;
            var d = new DataObject(); var list = new System.Collections.Specialized.StringCollection(); list.AddRange(files); d.SetFileDropList(list);
            // Nur kopieren: Die Aufnahme bleibt in snppr liegen, auch wenn der Ordner lieber verschieben würde.
            try { c.DoDragDrop(d, DragDropEffects.Copy); } catch (ExternalException) { }
        }
        public static bool Far(Point a, Point b) { var s = SystemInformation.DragSize; return Math.Abs(a.X - b.X) > s.Width || Math.Abs(a.Y - b.Y) > s.Height; }
        public static void Attach(Control c, Func<string[]> files)
        {
            Point p = Point.Empty; bool down = false;
            c.MouseDown += (s, e) => { down = e.Button == MouseButtons.Left; p = e.Location; };
            c.MouseUp += (s, e) => down = false;
            c.MouseMove += (s, e) => { if (down && Far(p, e.Location)) { down = false; Start(c, files()); } };
        }
    }

    static class ShellThumb
    {
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(Size size, int flags, out IntPtr hbm); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory o);
        /// Vorschaubild, wie es der Explorer zeigt; null, wenn Windows keines hat.
        public static Bitmap Get(string file, Size size)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f; IntPtr h;
            if (SHCreateItemFromParsingName(file, IntPtr.Zero, ref iid, out f) != 0) return null;
            try { if (f.GetImage(size, 0x8, out h) != 0) return null; try { using (var b = Image.FromHbitmap(h)) return new Bitmap(b); } finally { Native.DeleteObject(h); } }
            finally { Marshal.ReleaseComObject(f); }
        }
    }

    sealed class ShelfItem { public string File; public bool Video; public DateTime Time; public long Tick; public Bitmap Thumb; public string Info = ""; public Rectangle At; }

    /// Raster der Aufnahmen: klicken öffnet, ziehen gibt sie weiter, Strg+Klick markiert mehrere.
    sealed class ShelfView : ScrollableControl
    {
        public float K = 1; public List<ShelfItem> Items = new List<ShelfItem>(); readonly HashSet<string> marked = new HashSet<string>();
        public event Action<ShelfItem> Open; public event Action<string> Said; public Action<ShelfItem[]> Remove; public Action<ShelfItem> ReadText;
        ShelfItem hover, pressed; Point down; int hoverButton = -1; readonly ToolTip tip = new ToolTip();
        static readonly string[] Glyphs = { "\uE8C8", "\uE74D" }, Names = { "Kopieren", "Löschen" };

        public ShelfView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            AutoScroll = true; BackColor = Theme.Back; TabStop = true; AccessibleName = "Letzte Aufnahmen";
        }
        int S(double v) { return (int)Math.Round(v * K); }

        public void Reload()
        {
            var old = Items.ToDictionary(i => i.File); var next = new List<ShelfItem>();
            Action<string, bool> add = (f, video) =>
            {
                try
                {
                    long tick = System.IO.File.GetLastWriteTimeUtc(f).Ticks; ShelfItem o;
                    if (old.TryGetValue(f, out o) && o.Tick == tick) { next.Add(o); old.Remove(f); return; }
                    var n = new ShelfItem { File = f, Video = video, Tick = tick, Time = History.TimeOf(f) };
                    if (video) { n.Thumb = ShellThumb.Get(f, new Size(400, 260)); n.Info = Math.Max(0.1, new FileInfo(f).Length / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " MB"; }
                    else { n.Thumb = History.Thumb(f); var s = History.SizeOf(f); n.Info = s.Width + " × " + s.Height; }
                    next.Add(n);
                }
                catch (IOException) { } catch (ArgumentException) { } catch (OutOfMemoryException) { } catch (UnauthorizedAccessException) { }
            };
            foreach (var f in History.Files()) add(f, false);
            string vd = Settings.VideoFolder; if (Directory.Exists(vd)) foreach (var f in Directory.GetFiles(vd, "snppr *.mp4").OrderByDescending(History.TimeOf).Take(10)) add(f, true);
            foreach (var o in old.Values) if (o.Thumb != null) o.Thumb.Dispose();
            Items = next.OrderByDescending(i => i.Time).ThenByDescending(i => i.File, StringComparer.Ordinal).ToList();
            marked.RemoveWhere(m => !Items.Any(i => i.File == m)); hover = null; Arrange();
        }

        void Arrange()
        {
            int gap = S(10), min = S(168), room = ClientSize.Width - gap; int cols = Math.Max(1, room / (min + gap)), w = room / cols - gap, h = w * 2 / 3 + S(26);
            for (int i = 0; i < Items.Count; i++) Items[i].At = new Rectangle(gap + i % cols * (w + gap), gap + i / cols * (h + gap), w, h);
            AutoScrollMinSize = new Size(0, Items.Count == 0 ? 0 : (Items.Count + cols - 1) / cols * (h + gap) + gap); Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }
        protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

        Rectangle Seen(ShelfItem i) { var r = i.At; r.Offset(0, AutoScrollPosition.Y); return r; }
        Rectangle ButtonAt(ShelfItem i, int n) { var r = Seen(i); int s = S(28); return new Rectangle(r.Right - S(5) - (Glyphs.Length - n) * (s + S(3)), r.Y + S(6), s, s); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (Items.Count == 0) using (var f = Theme.Ui(K, 13)) { TextRenderer.DrawText(g, "Noch keine Aufnahmen.", f, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            using (var small = Theme.Ui(K, 12)) using (var icons = Theme.Icons(K, 14)) using (var big = Theme.Icons(K, 22))
                foreach (var i in Items)
                {
                    var r = Seen(i); if (r.Bottom < 0 || r.Y > ClientSize.Height) continue;
                    bool on = marked.Contains(i.File), hot = i == hover;
                    using (var p = Theme.Round(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), 8 * K))
                    {
                        using (var b = new SolidBrush(on ? Color.FromArgb(0xD6, 0xEC, 0xEC) : Theme.Card)) g.FillPath(b, p);
                        using (var pen = new Pen(on || hot ? Theme.Petrol : Theme.Line, on ? 2 * K : 1)) g.DrawPath(pen, p);
                    }
                    var pic = new Rectangle(r.X + S(6), r.Y + S(6), r.Width - S(12), r.Height - S(34));
                    if (i.Thumb != null)
                    {
                        float z = Math.Min(1, Math.Min((float)pic.Width / i.Thumb.Width, (float)pic.Height / i.Thumb.Height)); float w = i.Thumb.Width * z, h = i.Thumb.Height * z;
                        var at = new RectangleF(pic.X + (pic.Width - w) / 2, pic.Y + (pic.Height - h) / 2, w, h); g.DrawImage(i.Thumb, at); using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0))) g.DrawRectangle(pen, at.X, at.Y, at.Width, at.Height);
                    }
                    if (i.Video)
                    {
                        var c = new Rectangle(pic.X + (pic.Width - S(40)) / 2, pic.Y + (pic.Height - S(40)) / 2, S(40), S(40));
                        using (var b = new SolidBrush(Color.FromArgb(210, Theme.PetrolDark))) g.FillEllipse(b, c); TextRenderer.DrawText(g, "\uE768", big, new Rectangle(c.X + S(1), c.Y, c.Width, c.Height), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                    var cap = new Rectangle(r.X + S(8), r.Bottom - S(25), r.Width - S(16), S(20)); bool today = i.Time.Date == DateTime.Today;
                    TextRenderer.DrawText(g, i.Time.ToString(today ? "HH:mm" : "dd.MM. HH:mm"), small, cap, Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, i.Info, small, cap, Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    if (hot) for (int n = 0; n < Glyphs.Length; n++)
                        {
                            var q = ButtonAt(i, n); using (var p = Theme.Round(q, 6 * K)) using (var b = new SolidBrush(hoverButton == n ? Theme.Petrol : Color.FromArgb(235, Theme.PetrolDark))) g.FillPath(b, p);
                            TextRenderer.DrawText(g, Glyphs[n], icons, q, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                }
        }

        ShelfItem Hit(Point p) { return Items.Find(i => Seen(i).Contains(p)); }
        ShelfItem[] Chosen(ShelfItem i) { return i != null && !marked.Contains(i.File) ? new[] { i } : Items.Where(q => marked.Contains(q.File)).ToArray(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (pressed != null)
            {
                if (!DragOut.Far(down, e.Location)) return;
                var files = Chosen(pressed).Select(i => i.File).ToArray(); pressed = null; History.Flush(); DragOut.Start(this, files); return;
            }
            var h = Hit(e.Location); int b = -1; if (h != null) for (int n = 0; n < Glyphs.Length; n++) if (ButtonAt(h, n).Contains(e.Location)) b = n;
            if (h == hover && b == hoverButton) return;
            hover = h; hoverButton = b; Cursor = h != null ? Cursors.Hand : Cursors.Default; tip.SetToolTip(this, b >= 0 ? Names[b] : h != null ? "Klicken öffnet, Ziehen gibt weiter" : ""); Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { hover = null; hoverButton = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); var h = Hit(e.Location);
            if (e.Button == MouseButtons.Right) { if (h != null) Menu(h, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (h != null && h == hover && hoverButton == 0) { CopyFiles(new[] { h }); return; }
            if (h != null && h == hover && hoverButton == 1) { Remove(new[] { h }); return; }
            pressed = h; down = e.Location; if (h == null && marked.Count > 0) { marked.Clear(); Invalidate(); Said(null); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            var i = pressed; pressed = null; if (i == null) return;
            if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) { if (!marked.Remove(i.File)) marked.Add(i.File); Invalidate(); Said(marked.Count == 0 ? null : marked.Count + " markiert. Eine davon ziehen nimmt alle mit."); return; }
            marked.Clear(); Invalidate(); Said(null); Open(i);
        }
        void CopyFiles(ShelfItem[] a)
        {
            try
            {
                History.Flush();
                if (a.Length == 1 && !a[0].Video) using (var s = System.IO.File.OpenRead(a[0].File)) using (var b = new Bitmap(s)) Clip.Image(b, a[0].File);
                else Clip.Files(a.Select(i => i.File).ToArray());
                Said("In die Zwischenablage kopiert.");
            }
            catch (ExternalException) { Said("Die Zwischenablage ist gerade belegt. Bitte noch einmal versuchen."); }
            catch (IOException) { Said("Die Datei lässt sich gerade nicht lesen."); }
        }
        void Menu(ShelfItem i, Point p)
        {
            var a = Chosen(i); var m = new ContextMenuStrip { ShowImageMargin = false };
            if (a.Length == 1) m.Items.Add(i.Video ? "Abspielen" : "Öffnen und bearbeiten", null, (s, e) => Open(i));
            m.Items.Add(a.Length == 1 ? "Kopieren" : a.Length + " Dateien kopieren", null, (s, e) => CopyFiles(a));
            if (a.Length == 1 && !i.Video) m.Items.Add("Text kopieren", null, (s, e) => ReadText(i));
            if (a.Length == 1) m.Items.Add("Im Ordner zeigen", null, (s, e) => System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + i.File + "\""));
            m.Items.Add(new ToolStripSeparator()); m.Items.Add(a.Length == 1 ? "Löschen" : a.Length + " Dateien löschen", null, (s, e) => Remove(a));
            m.Closed += (s, e) => BeginInvoke((Action)m.Dispose); m.Show(this, p);
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            var a = Items.Where(q => marked.Contains(q.File)).ToArray();
            if (k == (Keys.Control | Keys.A)) { foreach (var i in Items) marked.Add(i.File); Invalidate(); return true; }
            if (a.Length > 0 && k == Keys.Delete) { Remove(a); return true; }
            if (a.Length > 0 && k == (Keys.Control | Keys.C)) { CopyFiles(a); return true; }
            return base.ProcessCmdKey(ref m, k);
        }
        protected override void Dispose(bool d) { if (d) { foreach (var i in Items) if (i.Thumb != null) i.Thumb.Dispose(); Items.Clear(); tip.Dispose(); } base.Dispose(d); }
    }

    sealed class ShelfForm : ScaledForm
    {
        readonly App app; ShelfView view; Label msg; const string Hint = "Bild festhalten und in einen Ordner, Chat oder ein Webformular ziehen.";
        public ShelfForm(App a)
        {
            app = a; Text = "snppr – Letzte Aufnahmen"; MaximizeBox = false; ShowInTaskbar = true; TopMost = Settings.GetBool("AufnahmenVorn", true); KeyPreview = true;
            History.Changed += OnHistory;
        }
        void OnHistory() { app.Invoke(() => { if (!IsDisposed && view != null) view.Reload(); }); }
        public void Reload() { if (view != null) view.Reload(); }
        /// Nach einer Aufnahme wieder zeigen, ohne dem neuen Bild den Fokus zu nehmen.
        public bool Quiet; protected override bool ShowWithoutActivation { get { return Quiet; } }
        public void Return() { Quiet = true; Show(); }

        protected override void OnLoad(EventArgs e)
        {
            MinimumSize = new Size(S(330), S(300)); var a = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(a.Width, S(Settings.GetInt("AufnahmenBreite", 560))), Math.Min(a.Height, S(Settings.GetInt("AufnahmenHöhe", 560))));
            // unten rechts, neben dem Symbol: dort verdeckt es das Ziel am wenigsten
            Location = new Point(a.Right - Width - S(12), a.Bottom - Height - S(12)); base.OnLoad(e);
        }
        protected override void Build()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = S(40), BackColor = Theme.Card };
            top.Paint += (s, e) => { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1); };
            msg = new Label { Dock = DockStyle.Fill, Text = Hint, Font = Theme.Ui(K, 12), ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(10), 0, 0, 0), UseMnemonic = false, AutoEllipsis = true };
            top.Controls.Add(msg);
            var foot = new Panel { Dock = DockStyle.Bottom, Height = S(44), BackColor = Theme.Back }; int x = S(4);
            var pin = new CheckBox { Text = "Immer im Vordergrund", Left = S(12), Top = S(10), Width = S(170), Height = S(24), Checked = TopMost, Font = Theme.Ui(K, 12) };
            pin.CheckedChanged += (s, e) => { TopMost = pin.Checked; Settings.SetBool("AufnahmenVorn", pin.Checked); }; foot.Controls.Add(pin);
            var clear = Btn(foot, "Leeren", "\uE74D", FlatButton.Look.Link, 0, S(6), 0, S(32), () =>
            {
                if (MessageBox.Show(this, "Alle Screenshots aus dieser Liste löschen? Bereits gespeicherte oder weitergegebene Bilder und deine Videos bleiben.", "snppr", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) History.Clear();
            });
            var vids = Btn(foot, "Videoordner", "\uE838", FlatButton.Look.Link, 0, S(6), 0, S(32), () => { Directory.CreateDirectory(Settings.VideoFolder); Theme.Open(Settings.VideoFolder); });
            Action place = () => { clear.Left = foot.Width - clear.Width - x; vids.Left = clear.Left - vids.Width; vids.Visible = vids.Left > pin.Right; }; foot.SizeChanged += (s, e) => place();
            view = new ShelfView { Dock = DockStyle.Fill, K = K }; view.Open += Open; view.Said += t => msg.Text = t ?? Hint; view.Remove = Remove; view.ReadText = i => app.ReadFile(i.File);
            Controls.Add(view); Controls.Add(top); Controls.Add(foot); place(); view.Reload();
        }
        void Open(ShelfItem i) { if (i.Video) Theme.Open(i.File); else app.OpenFile(i.File); }
        void Remove(ShelfItem[] a)
        {
            foreach (var i in a)
                if (!i.Video) History.Delete(i.File);
                else try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(i.File, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch (IOException) { } catch (OperationCanceledException) { }
            if (a.Any(i => i.Video)) { view.Reload(); msg.Text = "Video liegt im Papierkorb."; }
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref m, k); }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            History.Changed -= OnHistory;
            if (WindowState == FormWindowState.Normal) { Settings.Set("AufnahmenBreite", ((int)(Width / K)).ToString()); Settings.Set("AufnahmenHöhe", ((int)(Height / K)).ToString()); }
            base.OnFormClosed(e);
        }
    }
}
