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
    /// Symbole der Werkzeugleiste, alle auf demselben Raster von 20 Einheiten mit gleicher Strichstärke.
    static class ToolIcon
    {
        public static void Paint(Graphics g, Tool t, RectangleF r, Color c)
        {
            var st = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 20, r.Height / 20);
            using (var p = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) using (var b = new SolidBrush(c)) using (var soft = new SolidBrush(Color.FromArgb(70, c)))
                switch (t)
                {
                    case Tool.None: g.DrawPolygon(p, new[] { new PointF(5, 2.5f), new PointF(5, 15.5f), new PointF(8.4f, 12.4f), new PointF(10.8f, 17.4f), new PointF(13, 16.3f), new PointF(10.7f, 11.6f), new PointF(15.2f, 11.2f) }); break;
                    case Tool.Arrow: g.DrawLine(p, 3.5f, 16.5f, 16, 4); g.DrawLines(p, new[] { new PointF(8.5f, 3.5f), new PointF(16.5f, 3.5f), new PointF(16.5f, 11.5f) }); break;
                    case Tool.Frame: using (var q = Theme.Round(new RectangleF(2.5f, 4, 15, 12), 2.5f)) g.DrawPath(p, q); break;
                    case Tool.Text: g.DrawLines(p, new[] { new PointF(4, 6), new PointF(4, 3.5f), new PointF(16, 3.5f), new PointF(16, 6) }); g.DrawLine(p, 10, 3.5f, 10, 16.5f); g.DrawLine(p, 7.5f, 16.5f, 12.5f, 16.5f); break;
                    case Tool.Number: g.DrawEllipse(p, 2.5f, 2.5f, 15, 15); g.DrawLines(p, new[] { new PointF(8.3f, 7.9f), new PointF(10.4f, 6.4f), new PointF(10.4f, 13.6f) }); break;
                    case Tool.Marker: g.FillRectangle(soft, 2, 12, 16, 5.5f); g.DrawPolygon(p, new[] { new PointF(6.5f, 9.5f), new PointF(13.5f, 2.5f), new PointF(17, 6), new PointF(10, 13), new PointF(6, 13.5f) }); break;
                    case Tool.Redact: using (var q = Theme.Round(new RectangleF(2.5f, 6.5f, 15, 7), 1.5f)) { g.FillPath(b, q); g.DrawPath(p, q); } break;
                    case Tool.Crop: g.DrawLines(p, new[] { new PointF(5.5f, 2), new PointF(5.5f, 14.5f), new PointF(18, 14.5f) }); g.DrawLines(p, new[] { new PointF(2, 5.5f), new PointF(14.5f, 5.5f), new PointF(14.5f, 18) }); break;
                }
            g.Restore(st);
        }
        /// Textzeilen in Sucher-Ecken.
        public static void Read(Graphics g, RectangleF r, Color c)
        {
            var st = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 20, r.Height / 20);
            using (var p = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                foreach (int sx in new[] { 0, 1 }) foreach (int sy in new[] { 0, 1 }) { Func<float, float, PointF> q = (a, b) => new PointF(sx == 0 ? a : 20 - a, sy == 0 ? b : 20 - b); g.DrawLines(p, new[] { q(2.5f, 6), q(2.5f, 2.5f), q(6, 2.5f) }); }
                g.DrawLine(p, 6, 7.2f, 14, 7.2f); g.DrawLine(p, 6, 10.2f, 14, 10.2f); g.DrawLine(p, 6, 13.2f, 11, 13.2f);
            }
            g.Restore(st);
        }
        public static void Turn(Graphics g, RectangleF r, Color c, bool back)
        {
            var st = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 20, r.Height / 20);
            if (!back) { g.TranslateTransform(20, 0); g.ScaleTransform(-1, 1); }
            using (var p = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            { g.DrawLines(p, new[] { new PointF(6.5f, 3.5f), new PointF(3, 7), new PointF(6.5f, 10.5f) }); using (var q = new GraphicsPath()) { q.AddLine(3, 7, 12, 7); q.AddArc(7.5f, 7, 9, 9, 270, 180); q.AddLine(12, 16, 7, 16); g.DrawPath(p, q); } }
            g.Restore(st);
        }
    }

    /// Schaltfläche der Werkzeug- und Optionsleiste: Zeichnung, wahlweise mit kleiner Beschriftung darunter.
    sealed class ToolButton : Control
    {
        public Action<Graphics, RectangleF, Color> Draw; public bool On, Plain; public float K = 1; bool hover;
        public ToolButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false); BackColor = Color.Transparent; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.PushButton;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (!Plain && (On || hover && Enabled)) using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 7 * K)) using (var b = new SolidBrush(On ? Color.FromArgb(0xD6, 0xEC, 0xEC) : Color.FromArgb(0xF1, 0xF6, 0xF6))) g.FillPath(b, p);
            Color c = !Enabled ? Color.FromArgb(0xB9, 0xC2, 0xC3) : On ? Theme.PetrolDark : Theme.Text;
            if (Text == "") { if (Draw != null) Draw(g, new RectangleF(0, 0, Width, Height), c); return; }
            float s = 20 * K;
            if (Draw != null) Draw(g, new RectangleF((Width - s) / 2, 7 * K, s, s), c);
            using (var f = Theme.Ui(K, 11, On)) TextRenderer.DrawText(g, Text, f, new Rectangle(0, (int)(30 * K), Width, (int)(17 * K)), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    sealed class PreviewForm : ScaledForm
    {
        readonly Canvas canvas; readonly string notice, entry; readonly DateTime taken;
        Panel bar, options; ToolButton undo, redo; FlatButton zoom; Label status; readonly Dictionary<Tool, ToolButton> tools = new Dictionary<Tool, ToolButton>();
        ToolTip tip; Size want; Tool shown = (Tool)(-1); readonly List<Action> refresh = new List<Action>(); bool syncing, dirty;
        readonly Timer autosave = new Timer { Interval = 900 };

        /// entry: Eintrag im Verlauf, in den Änderungen fortlaufend übernommen werden.
        public PreviewForm(Bitmap img, string notice, string entry, Rectangle crop, List<Note> notes)
        {
            this.notice = notice; this.entry = entry; taken = History.TimeOf(entry); canvas = new Canvas(img, crop, notes) { Tag = Keeps }; KeyPreview = true;
            Text = "snppr – Aufnahme " + canvas.Img.Width + " × " + canvas.Img.Height;
            canvas.Changed += Sync; canvas.Edited += () => { dirty = true; autosave.Stop(); autosave.Start(); };
            autosave.Tick += (s, e) => Store();
            var a = Screen.FromPoint(Cursor.Position).WorkingArea; Location = a.Location; want = a.Size;
        }
        public PreviewForm(Bitmap img, string notice, string entry) : this(img, notice, entry, Rectangle.Empty, null) { }
        public string Entry { get { return entry; } }

        void Store()
        {
            autosave.Stop(); if (!dirty) return; dirty = false;
            if (canvas.IsEdited) History.Update(entry, canvas.Typing ? RenderQuiet() : canvas.Render(), canvas.CropRect, canvas.Notes.Select(n => n.Save()).ToArray());
            else History.Revert(entry);
        }
        // Aus dem Verlauf schon entfernt, das Fenster ist aber noch offen: Kopie zum Ziehen anlegen.
        string Loose() { string f = Path.Combine(Path.GetTempPath(), Path.GetFileName(entry)); using (var b = canvas.Render()) b.Save(f, ImageFormat.Png); return f; }
        // Während der Texteingabe nichts abschließen, nur den bisherigen Stand sichern.
        Bitmap RenderQuiet() { var b = ImageOut.Part(canvas.Img, 0, canvas.Img.Height); using (var g = Graphics.FromImage(b)) foreach (var n in canvas.Notes) n.Paint(g); return b; }
        protected override void OnFormClosing(FormClosingEventArgs e) { canvas.EndText(true); Store(); if (e.CloseReason == CloseReason.WindowsShutDown) History.Flush(); base.OnFormClosing(e); }
        protected override void OnFormClosed(FormClosedEventArgs e) { autosave.Dispose(); base.OnFormClosed(e); }

        protected override void OnLoad(EventArgs e)
        {
            MinimumSize = new Size(Math.Min(want.Width, S(1142)), Math.Min(want.Height, S(460)));
            Size = new Size(Math.Min((int)(want.Width * 0.92), Math.Max(S(1142), canvas.Img.Width + S(70))), Math.Min((int)(want.Height * 0.92), Math.Max(S(540), canvas.Img.Height + S(210))));
            Center(); base.OnLoad(e); canvas.Relayout(); Sync();
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); Native.SetForegroundWindow(Handle); canvas.Focus(); }

        protected override void Build()
        {
            canvas.K = K; tools.Clear(); shown = (Tool)(-1); if (tip != null) tip.Dispose(); tip = new ToolTip();
            var foot = new Panel { Dock = DockStyle.Bottom, Height = S(notice != null ? 34 : 28), BackColor = notice != null ? Theme.Cream : Theme.Back };
            status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 12), ForeColor = notice != null ? Theme.Text : Theme.Muted, Padding = new Padding(S(12), 0, 0, 0), UseMnemonic = false };
            foot.Controls.Add(status);
            zoom = new FlatButton { Style = FlatButton.Look.Link, Scale_ = K, Dock = DockStyle.Right, Width = S(180) };
            zoom.Click += (s, e) => canvas.SetZoom(1, !canvas.Fitted); foot.Controls.Add(zoom);

            bar = new Panel { Dock = DockStyle.Top, Height = S(62), BackColor = Theme.Card };
            int x = S(10), y = S(6), h = S(50), w = S(66);
            Action<Tool, string, string> add = (t, name, help) =>
            {
                var b = Tb(bar, name, x, y, w, h, (g, r, c) => ToolIcon.Paint(g, t, r, c), () => canvas.SetTool(canvas.Tool == t ? Tool.None : t));
                tip.SetToolTip(b, help); tools[t] = b; x += w + S(2);
            };
            add(Tool.None, "Auswählen", "Objekt anklicken, verschieben oder ändern; Entf löscht"); x += Gap(bar, x);
            add(Tool.Arrow, "Pfeil", "Pfeil ziehen; mit Umschalt gerade"); add(Tool.Frame, "Rahmen", "Rahmen aufziehen; mit Umschalt quadratisch");
            add(Tool.Text, "Text", "Stelle anklicken und schreiben; Strg+Enter übernimmt"); add(Tool.Number, "Nummer", "Fortlaufende Nummern setzen");
            add(Tool.Marker, "Marker", "Stelle farbig hervorheben"); add(Tool.Redact, "Schwärzen", "Stelle deckend schwärzen"); add(Tool.Crop, "Zuschneiden", "Ausschnitt aufziehen");
            x += Gap(bar, x);
            var ocr = Tb(bar, "Text kopieren", x, y, S(88), h, ToolIcon.Read, () => { Say("Text wird gelesen …"); Ocr.Copy(canvas.Readable(), a => { try { BeginInvoke((Action)(() => { a(); Say(notice); })); } catch (InvalidOperationException) { } }); });
            tip.SetToolTip(ocr, "Schrift im Bild erkennen und als Text in die Zwischenablage legen"); x += S(90);
            undo = Tb(bar, "", x, y + S(5), S(36), S(38), (g, r, c) => ToolIcon.Turn(g, Mid(r, 20), c, true), canvas.Undo); undo.AccessibleName = "Rückgängig"; tip.SetToolTip(undo, "Rückgängig (Strg+Z)"); x += S(38);
            redo = Tb(bar, "", x, y + S(5), S(36), S(38), (g, r, c) => ToolIcon.Turn(g, Mid(r, 20), c, false), canvas.Redo); redo.AccessibleName = "Wiederholen"; tip.SetToolTip(redo, "Wiederholen (Strg+Y)");
            int by = S(14), bh = S(34);
            var save = Btn(bar, "Speichern", "\uE74E", FlatButton.Look.Primary, 0, by, 0, bh, Save); tip.SetToolTip(save, "PNG, JPG oder PDF (Strg+S)");
            var copy = Btn(bar, "Kopieren", "\uE8C8", FlatButton.Look.Normal, 0, by, 0, bh, Copy); tip.SetToolTip(copy, "In die Zwischenablage (Strg+C)");
            var drag = Btn(bar, "Ziehen", "\uE7C2", FlatButton.Look.Normal, 0, by, 0, bh, () => Say("Taste gedrückt halten und das Bild in einen Ordner, Chat oder ein Webformular ziehen.")); drag.Cursor = Cursors.SizeAll;
            tip.SetToolTip(drag, "Festhalten und in Ordner, Chat oder Webformular ziehen"); DragOut.Attach(drag, () => { canvas.EndText(true); Store(); History.Flush(); return new[] { File.Exists(entry) ? entry : Loose() }; });
            Action place = () => { save.Left = bar.Width - save.Width - S(12); copy.Left = save.Left - copy.Width - S(6); drag.Left = copy.Left - drag.Width - S(6); bool slim = drag.Left < redo.Right + S(6); drag.Visible = !slim; };
            bar.SizeChanged += (s, e) => place();

            options = new Panel { Dock = DockStyle.Top, Height = S(48), BackColor = Theme.Back };
            options.Paint += (s, e) => { using (var p = new Pen(Theme.Line)) { e.Graphics.DrawLine(p, 0, 0, options.Width, 0); e.Graphics.DrawLine(p, 0, options.Height - 1, options.Width, options.Height - 1); foreach (Control c in options.Controls) if (c is ComboBox) e.Graphics.DrawRectangle(p, c.Left - 1, c.Top - 1, c.Width + 1, c.Height + 1); } };
            canvas.Dock = DockStyle.Fill;
            Controls.Add(canvas); Controls.Add(options); Controls.Add(bar); Controls.Add(foot); place();
            Sync();
        }
        RectangleF Mid(RectangleF r, float size) { float s = size * K; return new RectangleF(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s); }
        int Gap(Panel p, int x) { p.Controls.Add(new Panel { Left = x + S(6), Top = (p.Height - S(26)) / 2, Width = 1, Height = S(26), BackColor = Theme.Line }); return S(13); }
        ToolButton Tb(Control parent, string text, int x, int y, int w, int h, Action<Graphics, RectangleF, Color> draw, Action click)
        {
            var b = new ToolButton { Text = text, Left = x, Top = y, Width = w, Height = h, Draw = draw, K = K, AccessibleName = text };
            b.Click += (s, e) => click(); parent.Controls.Add(b); return b;
        }

        // ---------- Optionsleiste ----------

        void BuildOptions(Tool t)
        {
            shown = t; refresh.Clear(); options.SuspendLayout();
            foreach (Control c in new System.Collections.ArrayList(options.Controls)) c.Dispose();
            options.Controls.Clear();
            int x = S(12), y = S(6), h = S(36);
            if (t == Tool.None || t == Tool.Crop || t == Tool.Redact)
            {
                options.Controls.Add(new Label
                {
                    Left = x, Top = 0, Width = S(900), Height = options.Height, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 13), ForeColor = Theme.Muted, BackColor = Color.Transparent, UseMnemonic = false,
                    Text = t == Tool.Crop ? "Den Teil aufziehen, der bleiben soll." : t == Tool.Redact ? "Bereich aufziehen. Im gespeicherten Bild ist er endgültig schwarz." : "Werkzeug wählen oder ein eingesetztes Objekt anklicken, um es zu ändern. Doppelklick auf einen Text bearbeitet ihn."
                });
                options.ResumeLayout(); return;
            }
            // Vorgefertigte Varianten
            foreach (var preset in Styles.Presets(t, K))
            {
                var ps = preset;
                var b = Tb(options, "", x, y, S(46), h, (g, r, c) => Sample(g, r, ps), () => canvas.Restyle(n => Copy(ps, n)));
                b.AccessibleName = "Variante"; tip.SetToolTip(b, "Vorgefertigte Variante"); refresh.Add(() => b.On = canvas.Style.SameStyle(ps)); x += S(48);
            }
            x += Gap(options, x);
            foreach (var col in Styles.Palette)
            {
                var c0 = col; var b = Tb(options, "", x, y, S(26), h, (g, r, c) => Swatch(g, r, c0, canvas.Style.Color.ToArgb() == c0.ToArgb()), () => canvas.Restyle(n => n.Color = c0)); b.Plain = true; b.AccessibleName = "Farbe"; refresh.Add(b.Invalidate); x += S(26);
            }
            var own = Tb(options, "", x, y, S(30), h, (g, r, c) =>
            {
                bool custom = !Styles.Palette.Any(q => q.ToArgb() == canvas.Style.Color.ToArgb()); if (custom) { Swatch(g, r, canvas.Style.Color, true); return; }
                using (var p = new Pen(Theme.Muted, 1.6f * K)) { var m = Mid(r, 9); g.DrawLine(p, m.X, m.Y + m.Height / 2, m.Right, m.Y + m.Height / 2); g.DrawLine(p, m.X + m.Width / 2, m.Y, m.X + m.Width / 2, m.Bottom); }
            }, () => { using (var d = new ColorDialog { Color = canvas.Style.Color, FullOpen = true }) if (d.ShowDialog(this) == DialogResult.OK) canvas.Restyle(n => n.Color = d.Color); });
            tip.SetToolTip(own, "Eigene Farbe"); own.AccessibleName = "Eigene Farbe"; refresh.Add(own.Invalidate); x += S(30);
            if (t == Tool.Marker) { options.ResumeLayout(); return; }
            x += Gap(options, x);
            if (t == Tool.Arrow || t == Tool.Frame)
            {
                foreach (float width in new[] { 2f, 4f, 7f, 11f })
                {
                    float v = width; var b = Tb(options, "", x, y, S(32), h, (g, r, c) => { using (var p = new Pen(c, v * 0.8f * K) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { var m = Mid(r, 14); g.DrawLine(p, m.X, m.Y + m.Height / 2, m.Right, m.Y + m.Height / 2); } }, () => canvas.Restyle(n => n.Width = v * K));
                    tip.SetToolTip(b, "Strichstärke " + v); b.AccessibleName = "Strichstärke " + v; refresh.Add(() => b.On = Math.Abs(canvas.Style.Width - v * K) < 0.6f * K); x += S(33);
                }
                x += Gap(options, x);
                Func<string, Func<Note, bool>, Action<Note>, int, int> toggle = (name, get, set, wide) => { var b = Tb(options, "", x, y, S(wide), h, (g, r, c) => { using (var f = Theme.Ui(K, 12.5f)) TextRenderer.DrawText(g, name, f, Rectangle.Round(r), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }, () => canvas.Restyle(set)); b.AccessibleName = name; refresh.Add(() => b.On = get(canvas.Style)); return S(wide + 2); };
                x += toggle("Gestrichelt", n => n.Dash, n => n.Dash = !n.Dash, 78);
                x += toggle("Kontur", n => n.Halo, n => n.Halo = !n.Halo, 54);
                if (t == Tool.Frame) x += toggle("Gefüllt", n => n.Filled, n => n.Filled = !n.Filled, 54);
            }
            else
            {
                var font = new ComboBox { Left = x, Top = S(11), Width = S(150), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text, Font = Theme.Ui(K, 13), AccessibleName = "Schriftart", MaxDropDownItems = 16 };
                using (var all = new InstalledFontCollection()) font.Items.AddRange(all.Families.Where(f => f.IsStyleAvailable(FontStyle.Regular)).Select(f => (object)f.Name).ToArray());
                font.SelectedIndexChanged += (s, e) => { if (!syncing) { canvas.Restyle(n => n.Font = (string)font.SelectedItem); canvas.Focus(); } }; options.Controls.Add(font); x += font.Width + S(6);
                refresh.Add(() => { int i = font.Items.IndexOf(canvas.Style.Font); if (font.SelectedIndex != i) font.SelectedIndex = i; });
                var size = new ComboBox { Left = x, Top = S(11), Width = S(60), DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text, Font = Theme.Ui(K, 13), AccessibleName = "Schriftgröße" };
                foreach (int v in new[] { 10, 12, 14, 18, 22, 26, 30, 36, 48, 64, 96 }) size.Items.Add(v.ToString());
                Action take = () => { float v; if (!syncing && float.TryParse(size.Text, out v) && v >= 4 && v <= 400 && Math.Abs(v * K - canvas.Style.FontSize) > 0.3f) canvas.Restyle(n => n.FontSize = v * K); };
                size.SelectedIndexChanged += (s, e) => { if (size.SelectedIndex >= 0 && !syncing) BeginInvoke(take); }; size.Leave += (s, e) => take(); size.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; take(); canvas.Focus(); } };
                options.Controls.Add(size); x += size.Width + S(6); refresh.Add(() => { if (!size.Focused) size.Text = Math.Round(canvas.Style.FontSize / K).ToString(); });
                var bold = Tb(options, "", x, y, S(34), h, (g, r, c) => { using (var f = new Font("Segoe UI", 16 * K, FontStyle.Bold, GraphicsUnit.Pixel)) TextRenderer.DrawText(g, "F", f, Rectangle.Round(r), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }, () => canvas.Restyle(n => n.Bold = !n.Bold));
                tip.SetToolTip(bold, "Fett"); bold.AccessibleName = "Fett"; refresh.Add(() => bold.On = canvas.Style.Bold);
            }
            options.ResumeLayout();
        }
        static void Copy(Note s, Note n) { var q = n.Styled(s); n.Color = q.Color; n.Width = q.Width; n.FontSize = q.FontSize; n.Font = q.Font; n.Bold = q.Bold; n.Dash = q.Dash; n.Halo = q.Halo; n.Filled = q.Filled; n.Shape = q.Shape; }
        void Swatch(Graphics g, RectangleF r, Color c, bool on)
        {
            var m = Mid(r, 16); using (var b = new SolidBrush(c)) g.FillEllipse(b, m);
            if (c.GetBrightness() > 0.9f) using (var p = new Pen(Color.FromArgb(0xB8, 0xC0, 0xC0), K)) g.DrawEllipse(p, m);
            if (on) { m.Inflate(3 * K, 3 * K); using (var p = new Pen(Theme.Petrol, 1.8f * K)) g.DrawEllipse(p, m); }
        }
        /// Kleine Vorschau einer Variante.
        void Sample(Graphics g, RectangleF r, Note s)
        {
            float k = K; Func<double, double, Point> at = (px, py) => new Point((int)(r.X + r.Width * px), (int)(r.Y + r.Height * py));
            var n = s.With(q => { q.Width = Math.Min(s.Width, 5 * k); q.FontSize = s.Kind == Tool.Number ? 14 * k : Math.Min(17 * k, s.FontSize * 0.62f); });
            switch (s.Kind)
            {
                case Tool.Arrow: n.A = at(.2, .74); n.B = at(.8, .26); if (n.Width > 4 * k) n.Width = 4 * k; break;
                case Tool.Frame: n.A = at(.2, .24); n.B = at(.8, .76); n.Width = Math.Min(n.Width, 2.6f * k); break;
                case Tool.Marker: n.A = at(.16, .3); n.B = at(.84, .7); break;
                case Tool.Number: n.Text = "1"; n.A = n.B = at(.5, .5); break;
                case Tool.Text: n.Text = "Abc"; var b = n.Bounds; n.A = n.B = new Point((int)(r.X + (r.Width - b.Width) / 2), (int)(r.Y + (r.Height - b.Height) / 2)); break;
            }
            // Helle Konturen auf hellem Grund sichtbar machen
            if (n.Halo) using (var b = new SolidBrush(Color.FromArgb(0xB9, 0xC9, 0xC9))) using (var p = Theme.Round(new RectangleF(r.X + 3 * k, r.Y + 4 * k, r.Width - 7 * k, r.Height - 9 * k), 4 * k)) g.FillPath(b, p);
            n.Paint(g); if (s.Kind == Tool.Marker) using (var f = Theme.Ui(k, 12)) TextRenderer.DrawText(g, "Abc", f, Rectangle.Round(r), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void Sync()
        {
            if (undo == null || options == null || syncing) return;
            syncing = true;
            try
            {
                if (canvas.Context != shown) BuildOptions(canvas.Context);
                foreach (var a in refresh) a();
                foreach (var p in tools) { bool on = p.Key == canvas.Tool; if (p.Value.On != on) { p.Value.On = on; p.Value.Invalidate(); } }
                foreach (Control c in options.Controls) if (c is ToolButton) c.Invalidate();
                undo.Enabled = canvas.CanUndo; redo.Enabled = canvas.CanRedo; Say(notice);
                zoom.Text = (int)Math.Round(canvas.Zoom * 100) + " %  ·  " + (canvas.Fitted ? "Originalgröße" : "Einpassen");
            }
            finally { syncing = false; }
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
            bool field = ActiveControl is ComboBox;
            if (!canvas.Typing && !field)
            {
                switch (k)
                {
                    case Keys.Control | Keys.C: Copy(); return true;
                    case Keys.Control | Keys.Z: canvas.Undo(); return true;
                    case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: canvas.Redo(); return true;
                    case Keys.Control | Keys.D: canvas.Duplicate(); return true;
                    case Keys.Delete: case Keys.Back: canvas.Delete(); return true;
                    case Keys.F2: canvas.EditText(); return true;
                    case Keys.Escape: if (canvas.Selected != null) canvas.Deselect(); else canvas.SetTool(Tool.None); return true;
                }
                int step = (k & Keys.Shift) != 0 ? 10 : 1; Keys c = k & Keys.KeyCode;
                if (canvas.Selected != null && c >= Keys.Left && c <= Keys.Down) { canvas.Nudge(c == Keys.Left ? -step : c == Keys.Right ? step : 0, c == Keys.Up ? -step : c == Keys.Down ? step : 0); return true; }
            }
            if (k == (Keys.Control | Keys.S)) { Save(); return true; }
            return base.ProcessCmdKey(ref msg, k);
        }
    }

    static class Clip
    {
        public static void Image(Bitmap b, string file = null)
        {
            var d = new DataObject(); d.SetImage(b);
            // Zusätzlich als PNG, das nehmen Browser und Office ohne Qualitätsverlust.
            var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); d.SetData("PNG", false, ms);
            // Und als Datei, damit Einfügen auch im Explorer geht.
            if (file != null) { var c = new System.Collections.Specialized.StringCollection(); c.Add(file); d.SetFileDropList(c); }
            Clipboard.SetDataObject(d, true, 5, 100);
        }
        public static void Files(params string[] f) { var c = new System.Collections.Specialized.StringCollection(); c.AddRange(f); Clipboard.SetFileDropList(c); }
    }
}
