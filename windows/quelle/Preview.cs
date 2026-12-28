using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Snppr
{
    enum Tool { None, Arrow, Frame, Text, Marker, Number, Redact, Crop }

    sealed class Note
    {
        public Tool Kind; public Point A, B; public string Text; public Color Color; public float Size;
        public Rectangle Rect { get { return Rectangle.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y)); } }
        public Note Moved(int dx, int dy) { return new Note { Kind = Kind, A = new Point(A.X + dx, A.Y + dy), B = new Point(B.X + dx, B.Y + dy), Text = Text, Color = Color, Size = Size }; }

        public void Paint(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float w = Size * 0.16f;
            switch (Kind)
            {
                case Tool.Arrow:
                    double dx = B.X - A.X, dy = B.Y - A.Y, len = Math.Sqrt(dx * dx + dy * dy); if (len < 2) return;
                    dx /= len; dy /= len; double head = Math.Min(len * 0.6, w * 5), hw = head * 0.55;
                    var neck = new PointF((float)(B.X - dx * head * 0.85), (float)(B.Y - dy * head * 0.85));
                    using (var p = new Pen(Color, w) { StartCap = LineCap.Round }) g.DrawLine(p, A, neck);
                    using (var b = new SolidBrush(Color))
                        g.FillPolygon(b, new[] { new PointF(B.X, B.Y), new PointF((float)(B.X - dx * head - dy * hw), (float)(B.Y - dy * head + dx * hw)), new PointF((float)(B.X - dx * head + dy * hw), (float)(B.Y - dy * head - dx * hw)) });
                    break;
                case Tool.Frame:
                    using (var p = new Pen(Color, w) { LineJoin = LineJoin.Round }) g.DrawRectangle(p, Rect); break;
                case Tool.Marker:
                    using (var b = new SolidBrush(Color.FromArgb(95, Color))) g.FillRectangle(b, Rect); break;
                case Tool.Redact:
                    g.SmoothingMode = SmoothingMode.None; g.FillRectangle(Brushes.Black, Rect); break;
                case Tool.Text:
                    using (var f = MakeFont()) using (var b = new SolidBrush(Color)) g.DrawString(Text, f, b, A.X, A.Y, StringFormat.GenericTypographic); break;
                case Tool.Number:
                    float d = Size * 1.5f;
                    using (var b = new SolidBrush(Color)) g.FillEllipse(b, A.X - d / 2, A.Y - d / 2, d, d);
                    using (var f = new Font("Segoe UI Semibold", Size * 0.85f, GraphicsUnit.Pixel)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var b = new SolidBrush(Color.GetBrightness() > 0.6f ? Theme.Text : Color.White))
                        g.DrawString(Text, f, b, new RectangleF(A.X - d, A.Y - d + Size * 0.03f, d * 2, d * 2), sf);
                    break;
            }
        }
        public Font MakeFont() { return new Font("Segoe UI Semibold", Size, GraphicsUnit.Pixel); }
    }

    /// Bildfläche mit Zoom, Rollbalken und Zeichenwerkzeugen.
    sealed class Canvas : ScrollableControl
    {
        sealed class State { public Bitmap Img; public List<Note> Notes; }
        public Bitmap Img; public List<Note> Notes = new List<Note>();
        readonly Stack<State> undo = new Stack<State>();
        readonly List<Bitmap> owned = new List<Bitmap>();
        public Tool Tool; public Color Ink = Theme.Red; public float NoteSize = 24;
        public float Zoom = 1; bool fit = true;
        Bitmap cache; Point cacheAt; float cacheZoom; Bitmap cacheImg;
        Note live; TextBox box; Point boxAt;
        public event Action Changed;

        public Canvas(Bitmap b)
        {
            Img = b; owned.Add(b); AutoScroll = true; BackColor = Color.FromArgb(0xEC, 0xE8, 0xDE);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true; AccessibleName = "Bild";
        }
        public bool CanUndo { get { return undo.Count > 0; } }

        public void SetTool(Tool t) { EndText(true); Tool = t; Cursor = t == Tool.None ? Cursors.Default : t == Tool.Text ? Cursors.IBeam : Cursors.Cross; }
        void Push() { undo.Push(new State { Img = Img, Notes = new List<Note>(Notes) }); }
        void Fire() { Invalidate(); if (Changed != null) Changed(); }
        public void Undo() { if (box != null) { EndText(false); return; } if (undo.Count == 0) return; var s = undo.Pop(); Img = s.Img; Notes = s.Notes; Relayout(); Fire(); }

        const int Pad = 16;
        public void Relayout()
        {
            if (fit)
            {
                int room = ClientSize.Width - 2 * Pad + (VScroll ? SystemInformation.VerticalScrollBarWidth : 0);
                float z = Math.Min(1f, (float)room / Img.Width);
                if (Img.Height * z > ClientSize.Height - 2 * Pad)
                {
                    float whole = (float)(ClientSize.Height - 2 * Pad) / Img.Height;
                    // Normale Bilder ganz zeigen, lange Aufnahmen auf Breite und zum Rollen.
                    z = Img.Height <= Img.Width * 1.6 ? Math.Min(z, whole) : Math.Min(1f, (float)(room - SystemInformation.VerticalScrollBarWidth) / Img.Width);
                }
                Zoom = Math.Max(0.02f, z);
            }
            AutoScrollMinSize = new Size((int)(Img.Width * Zoom) + 2 * Pad, (int)(Img.Height * Zoom) + 2 * Pad);
            Invalidate();
        }
        public void SetZoom(float z, bool fitMode) { fit = fitMode; if (!fit) Zoom = Math.Max(0.05f, Math.Min(8, z)); Relayout(); if (Changed != null) Changed(); }
        public bool Fitted { get { return fit; } }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (Img != null) Relayout(); }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0) { SetZoom(Zoom * (e.Delta > 0 ? 1.2f : 1 / 1.2f), false); return; }
            base.OnMouseWheel(e); Invalidate();
        }

        Point Origin
        {
            get
            {
                int w = (int)(Img.Width * Zoom), h = (int)(Img.Height * Zoom);
                return new Point(Math.Max(Pad, (ClientSize.Width - w) / 2) + AutoScrollPosition.X, Math.Max(Pad, (ClientSize.Height - h) / 2) + AutoScrollPosition.Y);
            }
        }
        Point ToImage(Point p)
        {
            var o = Origin;
            return new Point(Math.Max(0, Math.Min(Img.Width, (int)((p.X - o.X) / Zoom))), Math.Max(0, Math.Min(Img.Height, (int)((p.Y - o.Y) / Zoom))));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var o = Origin;
            if (cache == null || cache.Size != ClientSize || cacheAt != o || cacheZoom != Zoom || cacheImg != Img)
            {
                if (cache != null) cache.Dispose();
                cache = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppPArgb);
                cacheAt = o; cacheZoom = Zoom; cacheImg = Img;
                using (var g = Graphics.FromImage(cache)) { g.Clear(BackColor); PaintImage(g, o); }
            }
            e.Graphics.DrawImageUnscaled(cache, 0, 0);
            var st = e.Graphics.Save();
            e.Graphics.SetClip(new RectangleF(o.X, o.Y, Img.Width * Zoom, Img.Height * Zoom), CombineMode.Intersect);
            e.Graphics.TranslateTransform(o.X, o.Y); e.Graphics.ScaleTransform(Zoom, Zoom);
            foreach (var n in Notes) n.Paint(e.Graphics);
            if (live != null)
            {
                if (live.Kind == Tool.Crop)
                {
                    using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) using (var rg = new Region(new Rectangle(0, 0, Img.Width, Img.Height))) { rg.Exclude(live.Rect); e.Graphics.FillRegion(b, rg); }
                    using (var p = new Pen(Theme.Amber, 2 / Zoom)) e.Graphics.DrawRectangle(p, live.Rect);
                }
                else live.Paint(e.Graphics);
            }
            e.Graphics.Restore(st);
        }

        void PaintImage(Graphics g, Point o)
        {
            // Nur den sichtbaren Teil zeichnen, als eigenes kleines Bild: hält auch 60.000 Zeilen aus.
            int y0 = Math.Max(0, (int)Math.Floor(-o.Y / Zoom) - 2), y1 = Math.Min(Img.Height, (int)Math.Ceiling((ClientSize.Height - o.Y) / Zoom) + 2);
            if (y1 <= y0) return;
            var dst = new RectangleF(o.X, o.Y + y0 * Zoom, Img.Width * Zoom, (y1 - y0) * Zoom);
            using (var part = ImageOut.Part(Img, y0, y1 - y0)) using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = Zoom == 1 ? InterpolationMode.NearestNeighbor : Zoom > 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                g.DrawImage(part, new[] { dst.Location, new PointF(dst.Right, dst.Y), new PointF(dst.X, dst.Bottom) }, new RectangleF(0, 0, part.Width, part.Height), GraphicsUnit.Pixel, ia);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (box != null) { EndText(true); return; }
            if (e.Button != MouseButtons.Left || Tool == Tool.None) return;
            var p = ToImage(e.Location);
            if (Tool == Tool.Text) { BeginText(p); return; }
            if (Tool == Tool.Number)
            {
                Push(); Notes.Add(new Note { Kind = Tool.Number, A = p, B = p, Color = Ink, Size = NoteSize, Text = (Notes.Count(n => n.Kind == Tool.Number) + 1).ToString() }); Fire(); return;
            }
            live = new Note { Kind = Tool, A = p, B = p, Color = Ink, Size = NoteSize }; Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (live != null) { live.B = ToImage(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (live == null) return;
            var n = live; live = null; n.B = ToImage(e.Location);
            if (Math.Abs(n.A.X - n.B.X) + Math.Abs(n.A.Y - n.B.Y) < 5) { Invalidate(); return; }
            if (n.Kind == Tool.Crop)
            {
                var r = Rectangle.Intersect(n.Rect, new Rectangle(0, 0, Img.Width, Img.Height));
                if (r.Width < 4 || r.Height < 4) { Invalidate(); return; }
                Push(); Img = ImageOut.Crop(Img, r); owned.Add(Img); Notes = Notes.Select(q => q.Moved(-r.X, -r.Y)).ToList(); Relayout();
            }
            else { Push(); Notes.Add(n); }
            Fire();
        }

        void BeginText(Point p)
        {
            boxAt = p; var o = Origin;
            box = new TextBox
            {
                Multiline = true, BorderStyle = BorderStyle.FixedSingle, ForeColor = Ink, WordWrap = false, AcceptsReturn = true,
                Font = new Font("Segoe UI Semibold", Math.Max(9, NoteSize * Zoom), GraphicsUnit.Pixel), Location = new Point(o.X + (int)(p.X * Zoom), o.Y + (int)(p.Y * Zoom))
            };
            if (Ink.GetBrightness() > 0.75f) box.BackColor = Theme.Text;
            Action size = () => { var s = TextRenderer.MeasureText(box.Text + "MM", box.Font); box.Size = new Size(Math.Max(120, s.Width + 12), Math.Max(box.Font.Height, s.Height) + 10); };
            box.TextChanged += (q, a) => size(); size();
            box.KeyDown += (q, a) => { if (a.KeyCode == Keys.Escape) { a.SuppressKeyPress = true; EndText(false); } if (a.KeyCode == Keys.Enter && a.Control) { a.SuppressKeyPress = true; EndText(true); } };
            Controls.Add(box); box.Focus();
        }
        public bool Typing { get { return box != null; } }
        public void EndText(bool keep)
        {
            if (box == null) return;
            var b = box; box = null; string t = b.Text.TrimEnd(); Controls.Remove(b); b.Dispose(); Focus();
            if (keep && t != "") { Push(); Notes.Add(new Note { Kind = Tool.Text, A = boxAt, B = boxAt, Color = Ink, Size = NoteSize, Text = t }); }
            Fire();
        }

        /// Fertiges Bild mit allen Zeichnungen; der Aufrufer gibt es frei.
        public Bitmap Render()
        {
            EndText(true);
            var b = ImageOut.Part(Img, 0, Img.Height);
            using (var g = Graphics.FromImage(b)) foreach (var n in Notes) n.Paint(g);
            return b;
        }
        protected override void Dispose(bool d)
        {
            if (d) { foreach (var b in owned) b.Dispose(); owned.Clear(); if (cache != null) cache.Dispose(); cache = null; }
            base.Dispose(d);
        }
    }

    sealed class PreviewForm : ScaledForm
    {
        readonly Canvas canvas; readonly string notice; readonly DateTime taken = DateTime.Now;
        Panel bar; FlatButton undo, zoom; Label status; readonly Dictionary<Tool, FlatButton> tools = new Dictionary<Tool, FlatButton>();
        readonly List<FlatButton> inks = new List<FlatButton>(); ToolTip tip;
        Size want;

        public PreviewForm(Bitmap img, string notice)
        {
            this.notice = notice; canvas = new Canvas(img); KeyPreview = true; Text = "snppr – Aufnahme " + img.Width + " × " + img.Height;
            canvas.Changed += Sync;
            var a = Screen.FromPoint(Cursor.Position).WorkingArea; Location = a.Location;
            want = a.Size;
        }
        protected override void OnLoad(EventArgs e)
        {
            canvas.NoteSize = 22 * K; canvas.Ink = Theme.Red;
            MinimumSize = new Size(Math.Min(want.Width, S(860)), Math.Min(want.Height, S(420)));
            Size = new Size(Math.Min((int)(want.Width * 0.92), Math.Max(S(900), canvas.Img.Width + S(70))), Math.Min((int)(want.Height * 0.92), Math.Max(S(480), canvas.Img.Height + S(150))));
            Center(); base.OnLoad(e); canvas.Relayout(); Sync();
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); Native.SetForegroundWindow(Handle); canvas.Focus(); }

        protected override void Build()
        {
            tools.Clear(); inks.Clear(); if (tip != null) tip.Dispose(); tip = new ToolTip();
            var foot = new Panel { Dock = DockStyle.Bottom, Height = S(notice != null ? 34 : 28), BackColor = notice != null ? Theme.Cream : Theme.Back };
            status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 12), ForeColor = notice != null ? Theme.Text : Theme.Muted, Padding = new Padding(S(12), 0, 0, 0), UseMnemonic = false };
            foot.Controls.Add(status);
            zoom = new FlatButton { Style = FlatButton.Look.Link, Scale_ = K, Dock = DockStyle.Right, Width = S(130) };
            zoom.Click += (s, e) => canvas.SetZoom(1, !canvas.Fitted); foot.Controls.Add(zoom);
            bar = new Panel { Dock = DockStyle.Top, Height = S(52), BackColor = Theme.Card };
            bar.Paint += (s, e) => { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, bar.Height - 1, bar.Width, bar.Height - 1); };
            int x = S(10), y = S(9), h = S(34);
            x = ToolBtn(Tool.Arrow, "Pfeil", x, y, h, (g, r, c) => { using (var p = new Pen(c, r.Width / 9f) { EndCap = LineCap.ArrowAnchor, CustomEndCap = new AdjustableArrowCap(3.2f, 3.2f) }) g.DrawLine(p, r.X + 2, r.Bottom - 2, r.Right - 2, r.Y + 2); });
            x = ToolBtn(Tool.Frame, "Rahmen", x, y, h, (g, r, c) => { using (var p = new Pen(c, r.Width / 9f)) g.DrawRectangle(p, r.X + 1, r.Y + r.Height / 6, r.Width - 3, r.Height * 2 / 3); });
            x = ToolBtn(Tool.Text, "Text (Strg+Enter übernimmt)", x, y, h, (g, r, c) => { using (var f = Theme.Ui(K, 18, true)) TextRenderer.DrawText(g, "T", f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); });
            x = ToolBtn(Tool.Number, "Nummern setzen", x, y, h, (g, r, c) => { using (var p = new Pen(c, r.Width / 11f)) g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3); using (var f = Theme.Ui(K, 11, true)) TextRenderer.DrawText(g, "1", f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); });
            x = ToolBtn(Tool.Marker, "Markieren", x, y, h, (g, r, c) => { using (var b = new SolidBrush(Color.FromArgb(120, c))) g.FillRectangle(b, r.X, r.Y + r.Height / 3, r.Width, r.Height / 2); using (var p = new Pen(c, r.Width / 11f)) g.DrawLine(p, r.X, r.Bottom - 2, r.Right, r.Bottom - 2); });
            x = ToolBtn(Tool.Redact, "Schwärzen", x, y, h, (g, r, c) => { using (var b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y + r.Height / 4, r.Width, r.Height / 2); });
            x = ToolBtn(Tool.Crop, "Zuschneiden", x, y, h, null, "\uE7A8");
            x += S(6);
            foreach (var c in new[] { Theme.Red, Theme.Amber, Theme.Petrol, Color.FromArgb(0x2B, 0x5F, 0xD9), Theme.Text, Color.White })
            {
                var col = c; var b = Btn(bar, "", "", FlatButton.Look.Tool, x, y, S(26), h, () => { canvas.Ink = col; Sync(); });
                b.Swatch = c == Color.White ? Color.FromArgb(0xD8, 0xD8, 0xD8) : c; b.Tag = c; b.AccessibleName = "Farbe"; inks.Add(b); x += S(26);
            }
            x += S(6);
            undo = Btn(bar, "", "\uE7A7", FlatButton.Look.Tool, x, y, h, h, canvas.Undo); undo.AccessibleName = "Rückgängig"; tip.SetToolTip(undo, "Rückgängig (Strg+Z)");
            var save = Btn(bar, "Speichern", "\uE74E", FlatButton.Look.Primary, 0, y, 0, h, Save); tip.SetToolTip(save, "PNG, JPG oder PDF (Strg+S)");
            var copy = Btn(bar, "Kopieren", "\uE8C8", FlatButton.Look.Normal, 0, y, 0, h, Copy); tip.SetToolTip(copy, "In die Zwischenablage (Strg+C)");
            Action place = () => { save.Left = bar.Width - save.Width - S(12); copy.Left = save.Left - copy.Width - S(8); };
            bar.SizeChanged += (s, e) => place(); place();
            canvas.Dock = DockStyle.Fill;
            Controls.Add(canvas); Controls.Add(bar); Controls.Add(foot);
            Sync();
        }
        int ToolBtn(Tool t, string name, int x, int y, int h, Action<Graphics, Rectangle, Color> draw, string glyph = "")
        {
            var b = Btn(bar, "", glyph, FlatButton.Look.Tool, x, y, h, h, () => { canvas.SetTool(canvas.Tool == t ? Tool.None : t); Sync(); });
            b.Draw = draw; b.AccessibleName = name; tip.SetToolTip(b, name); tools[t] = b; return x + h + S(2);
        }
        void Sync()
        {
            if (undo == null) return;
            foreach (var p in tools) { p.Value.Toggled = p.Key == canvas.Tool; p.Value.Invalidate(); }
            foreach (var b in inks) { b.Toggled = (Color)b.Tag == canvas.Ink; b.Invalidate(); }
            undo.Enabled = canvas.CanUndo;
            Say(notice);
            zoom.Text = (int)Math.Round(canvas.Zoom * 100) + " %  ·  " + (canvas.Fitted ? "Originalgröße" : "Einpassen");
        }
        void Say(string t) { status.Text = t ?? canvas.Img.Width + " × " + canvas.Img.Height + " Bildpunkte"; }

        void Copy()
        {
            try { using (var b = canvas.Render()) Clip.Image(b); Say("In die Zwischenablage kopiert."); }
            catch (System.Runtime.InteropServices.ExternalException) { Say("Die Zwischenablage ist gerade von einem anderen Programm belegt. Bitte noch einmal versuchen."); }
            catch (OutOfMemoryException) { Say("Das Bild ist zu groß für die Zwischenablage. Bitte speichern."); }
        }
        void Save()
        {
            canvas.EndText(true);
            using (var d = new SaveFileDialog())
            {
                d.Filter = "PNG-Bild|*.png|JPG-Bild|*.jpg|PDF, eine lange Seite|*.pdf|PDF auf A4-Seiten|*.pdf";
                d.FilterIndex = Math.Max(1, Math.Min(4, Settings.GetInt("Format", 1)));
                d.FileName = "snppr " + taken.ToString("yyyy-MM-dd HH.mm.ss"); d.Title = "Aufnahme speichern";
                string dir = Settings.ImageFolder; try { Directory.CreateDirectory(dir); d.InitialDirectory = dir; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Cursor = Cursors.WaitCursor;
                    using (var b = canvas.Render()) Write(b, d.FileName, d.FilterIndex);
                    Settings.Set("Format", d.FilterIndex.ToString()); Settings.Set("Bilderordner", Path.GetDirectoryName(d.FileName));
                    Say("Gespeichert: " + d.FileName);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Runtime.InteropServices.ExternalException)
                { MessageBox.Show(this, "Speichern hat nicht geklappt:\n" + e.Message, "snppr", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                finally { Cursor = Cursors.Default; }
            }
        }
        public static void Write(Bitmap b, string file, int format)
        {
            switch (format)
            {
                case 2: using (var f = File.Create(file)) ImageOut.Jpeg(b, f, 92); break;
                case 3: ImageOut.Pdf(b, file, false); break;
                case 4: ImageOut.Pdf(b, file, true); break;
                default: b.Save(file, ImageFormat.Png); break;
            }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (!canvas.Typing)
            {
                if (k == (Keys.Control | Keys.C)) { Copy(); return true; }
                if (k == (Keys.Control | Keys.Z)) { canvas.Undo(); return true; }
                if (k == Keys.Escape && canvas.Tool != Tool.None) { canvas.SetTool(Tool.None); Sync(); return true; }
            }
            if (k == (Keys.Control | Keys.S)) { Save(); return true; }
            return base.ProcessCmdKey(ref msg, k);
        }
    }

    static class Clip
    {
        public static void Image(Bitmap b)
        {
            var d = new DataObject(); d.SetImage(b);
            // Zusätzlich als PNG, das nehmen Browser und Office ohne Qualitätsverlust.
            var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); d.SetData("PNG", false, ms);
            Clipboard.SetDataObject(d, true, 5, 100);
        }
        public static void Files(string f) { var c = new System.Collections.Specialized.StringCollection(); c.Add(f); Clipboard.SetFileDropList(c); }
    }
}
