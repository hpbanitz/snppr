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
            using (var p = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                switch (t)
                {
                    case Tool.None: g.DrawPolygon(p, new[] { new PointF(5, 2.5f), new PointF(5, 15.5f), new PointF(8.4f, 12.4f), new PointF(10.8f, 17.4f), new PointF(13, 16.3f), new PointF(10.7f, 11.6f), new PointF(15.2f, 11.2f) }); break;
                    case Tool.Arrow: g.DrawLine(p, 3.5f, 16.5f, 16, 4); g.DrawLines(p, new[] { new PointF(8.5f, 3.5f), new PointF(16.5f, 3.5f), new PointF(16.5f, 11.5f) }); break;
                    case Tool.Frame: using (var q = Theme.Round(new RectangleF(2.5f, 4, 15, 12), 2.5f)) g.DrawPath(p, q); break;
                    case Tool.Line: g.DrawLine(p, 3.5f, 16.5f, 16.5f, 3.5f); break;
                    case Tool.Pen: using (var q = new GraphicsPath()) { q.AddBezier(2.5f, 13.5f, 5, 6, 8, 4, 8.8f, 6.2f); q.AddBezier(8.8f, 6.2f, 9.7f, 8.6f, 5.4f, 14.6f, 8, 15); q.AddBezier(8, 15, 10.6f, 15.4f, 11.8f, 9, 13.5f, 9.4f); q.AddBezier(13.5f, 9.4f, 15, 9.8f, 12.8f, 14, 17.5f, 13.4f); g.DrawPath(p, q); } break;
                    case Tool.Text: g.DrawLines(p, new[] { new PointF(4, 6), new PointF(4, 3.5f), new PointF(16, 3.5f), new PointF(16, 6) }); g.DrawLine(p, 10, 3.5f, 10, 16.5f); g.DrawLine(p, 7.5f, 16.5f, 12.5f, 16.5f); break;
                    case Tool.Number: g.DrawEllipse(p, 2.5f, 2.5f, 15, 15); g.DrawLines(p, new[] { new PointF(8.3f, 7.9f), new PointF(10.4f, 6.4f), new PointF(10.4f, 13.6f) }); break;
                    case Tool.Crop: g.DrawLines(p, new[] { new PointF(5.5f, 2), new PointF(5.5f, 14.5f), new PointF(18, 14.5f) }); g.DrawLines(p, new[] { new PointF(2, 5.5f), new PointF(14.5f, 5.5f), new PointF(14.5f, 18) }); break;
                }
            g.Restore(st);
        }
        /// Pfade im Raster 24 x 24 wie in der Erweiterung; Strichstärke 0 heißt gefüllt.
        static void Svg(Graphics g, RectangleF r, Color c, string d, float w)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; float k = r.Width / 24;
            using (var path = Symbols.Parse(d)) using (var m = new Matrix(k, 0, 0, k, r.X, r.Y))
            {
                path.Transform(m); if (w == 0) using (var b = new SolidBrush(c)) g.FillPath(b, path);
                else using (var p = new Pen(c, w * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawPath(p, path);
            }
        }
        /// Strich: drei Linien von dünn nach dick.
        public static void Stroke(Graphics g, RectangleF r, Color c) { Svg(g, r, c, "M3.5 5H20.5", 1.5f); Svg(g, r, c, "M4 11H20", 3); Svg(g, r, c, "M5.2 18.5H18.8", 5.5f); }
        public static void NoStroke(Graphics g, RectangleF r, Color c) { for (int i = 0; i < 4; i++) Svg(g, r, c, "M" + (4 + 5 * i) + " 12h1", 1.8f); Svg(g, r, c, "M6 19 18 5", 1.8f); }
        /// Vier kleine Symbole: Ein Häkchen allein sähe nach „Fertig“ aus.
        public static void Four(Graphics g, RectangleF r, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; float s = r.Width * 0.47f; int i = 0;
            foreach (string id in new[] { "check", "star", "heart", "cross" }) { Symbols.Paint(g, id, new RectangleF(r.X + i % 2 * (r.Width - s), r.Y + i / 2 * (r.Height - s), s, s), c, Color.White); i++; }
        }
        /// Fläche: Farbeimer mit Balken in der aktuellen Füllung.
        public static void Bucket(Graphics g, RectangleF r, Color c, Note n)
        {
            Svg(g, r, c, "M9.8 1.6 16.8 8.6 10.8 14.6a1.5 1.5 0 0 1-2.1 0L3.8 9.7a1.5 1.5 0 0 1 0-2.1zM4 8.6h12.5", 1.9f);
            Svg(g, r, c, "M20 9.5c1.2 1.7 1.8 2.7 1.8 3.6a1.8 1.8 0 0 1-3.6 0c0-.9.6-1.9 1.8-3.6z", 0);
            float k = r.Width / 24; var bar = new RectangleF(r.X + 2 * k, r.Y + 18 * k, 20 * k, 5 * k); Filling(g, bar, n.Fill, n.FillColor); using (var p = new Pen(c, 1.2f * k)) g.DrawRectangle(p, bar.X, bar.Y, bar.Width, bar.Height);
        }
        /// Muster einer Füllung für Knöpfe.
        public static void Filling(Graphics g, RectangleF r, Fill f, Color c)
        {
            var st = g.Save(); g.SmoothingMode = SmoothingMode.None;
            if (f == Fill.Color) using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
            else if (f == Fill.Blur) using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.Black, Color.White, 0f)) { b.InterpolationColors = new ColorBlend { Positions = new[] { 0, 0.5f, 1 }, Colors = new[] { Theme.Muted, Color.FromArgb(0xEE, 0xF2, 0xF2), Theme.Muted } }; g.FillRectangle(b, r); }
            else if (f == Fill.Pixel)
            {
                int rows = Math.Max(2, (int)Math.Round(r.Height / (r.Width / (r.Width > 2 * r.Height ? 8 : 4)))), cols = r.Width > 2 * r.Height ? 8 : 4; float w = r.Width / cols, h = r.Height / rows;
                for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) using (var b = new SolidBrush((x + y) % 2 == 0 ? Theme.Muted : Color.FromArgb(0xCF, 0xD8, 0xD8))) g.FillRectangle(b, r.X + x * w, r.Y + y * h, w + 0.5f, h + 0.5f);
            }
            g.Restore(st);
        }
        public static void Bin(Graphics g, RectangleF r, Color c)
        {
            var st = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 20, r.Height / 20);
            using (var p = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            { g.DrawLine(p, 3.5f, 5.5f, 16.5f, 5.5f); g.DrawLines(p, new[] { new PointF(8, 5.5f), new PointF(8, 3), new PointF(12, 3), new PointF(12, 5.5f) }); g.DrawLines(p, new[] { new PointF(5, 5.5f), new PointF(5.9f, 17), new PointF(14.1f, 17), new PointF(15, 5.5f) }); }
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
        public Action<Graphics, RectangleF, Color> Draw; public bool On, Plain, Menu; public float K = 1; bool hover;
        public ToolButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);      // schnelle Klicks zählen einzeln
            BackColor = Color.Transparent; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.PushButton;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (!Plain && (On || hover && Enabled)) using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 7 * K)) using (var b = new SolidBrush(On ? Color.FromArgb(0xD6, 0xEC, 0xEC) : Color.FromArgb(0xF1, 0xF6, 0xF6))) g.FillPath(b, p);
            Color c = !Enabled ? Color.FromArgb(0xB9, 0xC2, 0xC3) : On ? Theme.PetrolDark : Theme.Text;
            if (Menu)
            {
                // kleines Dreieck: hier klappt ein Menü auf
                float mx = Text == "" ? Width - 10 * K : Width / 2f + 17 * K, my = Text == "" ? Height / 2f : 18 * K;
                using (var b = new SolidBrush(c)) g.FillPolygon(b, new[] { new PointF(mx - 3.5f * K, my - 1.8f * K), new PointF(mx + 3.5f * K, my - 1.8f * K), new PointF(mx, my + 2.2f * K) });
            }
            if (Text == "") { if (Draw != null) Draw(g, new RectangleF(0, 0, Width, Height), c); return; }
            float s = 20 * K;
            if (Draw != null) Draw(g, new RectangleF((Width - s) / 2, 7 * K, s, s), c);
            using (var f = Theme.Ui(K, 11, On)) TextRenderer.DrawText(g, Text, f, new Rectangle(0, (int)(30 * K), Width, (int)(17 * K)), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    /// Regler für Deckkraft oder Stärke in Schritten von 5 mit dem Verlauf der Farbe, die er einstellt.
    sealed class PercentSlider : Control
    {
        public float K = 1; public Color Tint = Color.Black; public int Min = 10; int value = 100; bool drag;
        public event Action<int> Picked; public event Action Done;
        public PercentSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false); BackColor = Color.Transparent; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider;
        }
        public void Show(string name, int min, int v, Color tint, bool on) { if (AccessibleName != name) AccessibleName = name; Min = min; value = v; Tint = tint; if (Enabled != on) Enabled = on; Invalidate(); }
        float Left_ { get { return 74 * K; } }
        float Room { get { return Width - Left_ - 56 * K; } }
        void Pick(int x) { int v = (int)Math.Round((Min + (x - Left_) / Room * (100 - Min)) / 5) * 5; v = Math.Max(Min, Math.Min(100, v)); if (v != value && Picked != null) { value = v; Picked(v); } Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { drag = true; Pick(e.X); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag) Pick(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (drag) { drag = false; if (Done != null) Done(); } }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (drag && !Capture) { drag = false; if (Done != null) Done(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float y = Height / 2f, h = 8 * K, d = 14 * K, x = Left_ + (value - Min) / (float)(100 - Min) * Room;
            var text = Enabled ? Theme.Muted : Color.FromArgb(0xB9, 0xC2, 0xC3); var bar = new RectangleF(Left_, y - h / 2, Room, h);
            using (var path = Theme.Round(bar, h / 2.01f)) using (var b = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), Color.White, Color.White, 0f)) using (var p = new Pen(Color.FromArgb(0xC9, 0xD3, 0xD3), K))
            { b.LinearColors = new[] { Color.FromArgb(20, Tint), Color.FromArgb(Enabled ? 255 : 60, Tint) }; g.FillPath(b, path); g.DrawPath(p, path); }
            if (Enabled) using (var b = new SolidBrush(Color.White)) using (var p = new Pen(Theme.Petrol, 2.4f * K)) { g.FillEllipse(b, x - d / 2, y - d / 2, d, d); g.DrawEllipse(p, x - d / 2, y - d / 2, d, d); }
            using (var f = Theme.Ui(K, 12.5f))
            {
                TextRenderer.DrawText(g, AccessibleName, f, new Rectangle((int)(6 * K), 0, (int)(66 * K), Height), text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, value + " %", f, new Rectangle(Width - (int)(48 * K), 0, (int)(42 * K), Height), text, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
            }
        }
    }

    /// Hinweis mit dem Namen in Fett und einer kurzen Erklärung; erscheint schnell, weil die Leiste nur Bilder zeigt.
    sealed class NameTip : ToolTip
    {
        readonly float k;
        public NameTip(float k) { this.k = k; OwnerDraw = true; InitialDelay = 150; ReshowDelay = 100; AutoPopDelay = 20000; ShowAlways = true; Popup += Measure; Draw += Paint_; }
        public void Set(Control c, string name, string help = "") { SetToolTip(c, help == "" ? name : name + "\n" + help); }
        const TextFormatFlags F = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
        void Measure(object s, PopupEventArgs e)
        {
            var t = (e.AssociatedControl == null ? "" : text ?? GetToolTip(e.AssociatedControl)).Split(new[] { '\n' }, 2); var room = new Size((int)(300 * k), 9999);
            using (var a = Theme.Ui(k, 12.5f, true)) using (var b = Theme.Ui(k, 12.5f))
            {
                var m = TextRenderer.MeasureText(t[0], a, room, F); if (t.Length > 1) { var n = TextRenderer.MeasureText(t[1], b, room, F); m = new Size(Math.Max(m.Width, n.Width), m.Height + n.Height + (int)(2 * k)); }
                e.ToolTipSize = new Size(m.Width + (int)(18 * k), m.Height + (int)(12 * k));
            }
        }
        void Paint_(object s, DrawToolTipEventArgs e)
        {
            var t = e.ToolTipText.Split(new[] { '\n' }, 2); var g = e.Graphics; var r = e.Bounds; using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r); using (var p = new Pen(Color.FromArgb(0xB9, 0xC9, 0xC9))) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            var at = new Rectangle(r.X + (int)(9 * k), r.Y + (int)(6 * k), r.Width - (int)(16 * k), r.Height);
            using (var a = Theme.Ui(k, 12.5f, true)) using (var b = Theme.Ui(k, 12.5f))
            { TextRenderer.DrawText(g, t[0], a, at, Theme.Text, F); if (t.Length > 1) { at.Y += TextRenderer.MeasureText(g, t[0], a, new Size((int)(300 * k), 9999), F).Height + (int)(2 * k); TextRenderer.DrawText(g, t[1], b, at, Theme.Muted, F); } }
        }
        string text;
        /// Hinweis an einer Stelle des Bildes.
        public void At(Control c, string t, Point p) { if (t == "") { if (text != null) Hide(c); text = null; } else { text = t; Show(t, c, p); } }
    }

    /// Schieberegler für die Ansicht: Mitte 100 %, links bis 1/8, rechts bis 8-fach.
    sealed class ZoomSlider : Control
    {
        public float K = 1; float value; bool drag; public event Action<float> Picked;
        const float End = 3;
        public ZoomSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false); BackColor = Color.Transparent; Cursor = Cursors.Hand; AccessibleName = "Größe der Ansicht"; AccessibleRole = AccessibleRole.Slider;
        }
        public float Zoom { get { return (float)Math.Pow(2, value); } set { float v = Math.Max(-End, Math.Min(End, (float)Math.Log(value, 2))); if (v == this.value) return; this.value = v; AccessibleDescription = Math.Round(value * 100) + " %"; Invalidate(); } }
        float Pad { get { return 8 * K; } }
        void Pick(int x) { float v = ((x - Pad) / (Width - 2 * Pad) * 2 - 1) * End; v = Math.Max(-End, Math.Min(End, v)); if (Math.Abs(v) < 0.2f) v = 0; if (Picked != null) Picked((float)Math.Pow(2, v)); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { drag = true; Pick(e.X); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag) Pick(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float y = Height / 2f, w = Width - 2 * Pad, x = Pad + (value / End + 1) / 2 * w, d = 12 * K;
            using (var p = new Pen(Color.FromArgb(0xC9, 0xD3, 0xD3), 3 * K) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawLine(p, Pad, y, Pad + w, y); }
            using (var p = new Pen(Color.FromArgb(0xA9, 0xB6, 0xB6), 1.5f * K)) g.DrawLine(p, Pad + w / 2, y - 6 * K, Pad + w / 2, y + 6 * K);
            using (var b = new SolidBrush(Theme.Petrol)) g.FillEllipse(b, x - d / 2, y - d / 2, d, d);
        }
    }

    sealed class PreviewForm : ScaledForm
    {
        readonly Canvas canvas; readonly string notice, entry; readonly DateTime taken;
        Panel bar, options; ToolButton undo, redo, bin, form, colour, fill; FlatButton full, whole; string pointAt; ZoomSlider slider; Label status; readonly Dictionary<Tool, ToolButton> tools = new Dictionary<Tool, ToolButton>();
        NameTip tip; Size want; Tool shown = (Tool)(-1); readonly List<Action> refresh = new List<Action>(); bool syncing, dirty;
        readonly Timer autosave = new Timer { Interval = 900 }, pointer = new Timer { Interval = 150 };

        /// entry: Eintrag im Verlauf, in den Änderungen fortlaufend übernommen werden.
        public PreviewForm(Bitmap img, string notice, string entry, Rectangle crop, List<Note> notes)
        {
            this.notice = notice; this.entry = entry; taken = History.TimeOf(entry); canvas = new Canvas(img, crop, notes) { Tag = Keeps }; KeyPreview = true;
            Text = "snppr – Aufnahme " + canvas.Img.Width + " × " + canvas.Img.Height;
            canvas.Changed += Sync; canvas.Edited += () => { dirty = true; autosave.Stop(); autosave.Start(); };
            autosave.Tick += (s, e) => Store();
            pointer.Tick += (s, e) => { pointer.Stop(); if (pointAt != "" && !IsDisposed) { var p = canvas.PointToClient(Cursor.Position); tip.At(canvas, pointAt, new Point(p.X + S(12), p.Y + S(18))); } };
            canvas.Hint += t => { pointAt = t; pointer.Stop(); tip.At(canvas, "", Point.Empty); if (t != "") pointer.Start(); };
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
        Bitmap RenderQuiet() { var b = ImageOut.Part(canvas.Img, 0, canvas.Img.Height); using (var g = Graphics.FromImage(b)) foreach (var n in canvas.Notes) n.Paint(g, canvas.Img); return b; }
        protected override void OnFormClosing(FormClosingEventArgs e) { canvas.EndText(true); Store(); if (e.CloseReason == CloseReason.WindowsShutDown) History.Flush(); base.OnFormClosing(e); }
        protected override void OnFormClosed(FormClosedEventArgs e) { autosave.Dispose(); pointer.Dispose(); base.OnFormClosed(e); }

        protected override void OnLoad(EventArgs e)
        {
            MinimumSize = new Size(Math.Min(want.Width, S(1180)), Math.Min(want.Height, S(460)));
            Size = new Size(Math.Min((int)(want.Width * 0.92), Math.Max(S(1180), canvas.Img.Width + S(70))), Math.Min((int)(want.Height * 0.92), Math.Max(S(540), canvas.Img.Height + S(210))));
            Center(); base.OnLoad(e); canvas.Relayout(); canvas.AutoScrollPosition = Point.Empty; Sync();
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); Native.SetForegroundWindow(Handle); canvas.Focus(); }

        protected override void Build()
        {
            canvas.K = K; tools.Clear(); shown = (Tool)(-1); if (tip != null) tip.Dispose(); tip = new NameTip(K);
            var foot = new Panel { Dock = DockStyle.Bottom, Height = S(notice != null ? 34 : 28), BackColor = notice != null ? Theme.Cream : Theme.Back };
            status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 12), ForeColor = notice != null ? Theme.Text : Theme.Muted, Padding = new Padding(S(12), 0, 0, 0), UseMnemonic = false };
            foot.Controls.Add(status);
            var view = new Panel { Dock = DockStyle.Right, Width = S(372), BackColor = Color.Transparent }; foot.Controls.Add(view); int fh = foot.Height;
            Action<int, string, string, Action> step = (left, sign, name, go) =>
            {
                var b = Tb(view, "", left, S(1), S(26), fh - S(2), (g, r, c) => { using (var p = new Pen(c, 1.7f * K)) { var m = Mid(r, 10); float cy = m.Y + m.Height / 2, cx = m.X + m.Width / 2; g.DrawLine(p, m.X, cy, m.Right, cy); if (sign == "+") g.DrawLine(p, cx, m.Y, cx, m.Bottom); } }, go);
                b.AccessibleName = name; tip.Set(b, name, sign == "+" ? "Strg+Plus" : "Strg+Minus");
            };
            step(0, "-", "Ansicht verkleinern", () => canvas.StepZoom(false));
            slider = new ZoomSlider { K = K, Left = S(28), Top = 0, Width = S(140), Height = fh }; slider.Picked += z => canvas.SetZoom(z, false); view.Controls.Add(slider); tip.Set(slider, "Größe der Ansicht", "Das gespeicherte Bild ändert sich nicht");
            step(S(170), "+", "Ansicht vergrößern", () => canvas.StepZoom(true));
            full = new FlatButton { Style = FlatButton.Look.Link, Scale_ = K, Left = S(200), Width = S(74), Height = fh, AccessibleName = "Originalgröße", FixedName = true }; full.Click += (s, e) => canvas.SetZoom(1, false); tip.Set(full, "Originalgröße", "Strg+0"); view.Controls.Add(full);
            whole = new FlatButton { Style = FlatButton.Look.Link, Scale_ = K, Left = S(276), Width = S(90), Height = fh, Text = "Einpassen", AccessibleName = "Einpassen" }; whole.Click += (s, e) => canvas.SetZoom(1, true); tip.Set(whole, "Einpassen", "Das ganze Bild im Fenster zeigen"); view.Controls.Add(whole);

            bar = new Panel { Dock = DockStyle.Top, Height = S(54), BackColor = Theme.Card };
            // Nur Bilder, Namen und Erklärung erscheinen beim Überfahren (Vorbild: Erweiterung 1.18.1)
            int x = S(10), y = S(8), w = S(38), h = S(38);
            Func<string, string, bool, Action<Graphics, RectangleF, Color>, Action<ToolButton>, ToolButton> icon = (name, help, menu, draw, go) =>
            {
                ToolButton b = null; int wide = menu ? S(50) : w; b = Tb(bar, "", x, y, wide, h, (g, r, c) => draw(g, Mid(menu ? new RectangleF(r.X, r.Y, r.Width - 12 * K, r.Height) : r, 22), c), () => go(b));
                b.Menu = menu; b.AccessibleName = name; tip.Set(b, name, help); x += wide + S(2); return b;
            };
            Action<Tool, string, string> add = (t, name, help) => tools[t] = icon(name, help, false, (g, r, c) => ToolIcon.Paint(g, t, r, c), b => canvas.SetTool(canvas.Tool == t ? Tool.None : t));
            add(Tool.None, "Auswählen", "Objekt anklicken, verschieben oder ändern; Entf löscht"); x += Gap(bar, x);
            // Werkzeuge mit Menü: Der Klick wählt sie aus und klappt die Auswahl auf.
            form = icon("Form", "Pfeil, Linie, Freihand oder Rahmen", true, (g, r, c) => ToolIcon.Paint(g, Styles.Form, r, c), b => { if (!Forms.Any(q => q.Key == canvas.Tool)) canvas.SetTool(Styles.Form); FormMenu(b); });
            icon("Strich", "Größe und Strichart wählen", true, ToolIcon.Stroke, StrokeMenu);
            colour = icon("Farbe", "Für Linien, Konturen, Text, Nummern und Symbole", true, (g, r, c) => Swatch(g, r, canvas.Style.Color, false), ColorMenu);
            tools[Tool.Area] = fill = icon("Fläche", "Schwärzen, verwischen, verpixeln oder farbig hervorheben", true, (g, r, c) => ToolIcon.Bucket(g, r, c, FillStyle), b => { if (canvas.Style.Kind != Tool.Frame || canvas.Selected == null) canvas.SetTool(Tool.Area); FillMenu(b); }); x += Gap(bar, x);
            add(Tool.Text, "Text", "Stelle anklicken und schreiben; Strg+Enter übernimmt, Doppelklick ändert");
            tools[Tool.Number] = icon("Nummer", "Nummern oder Buchstaben setzen, zählt von selbst weiter; Doppelklick ändert", true, (g, r, c) => CountIcon(g, r, c, Styles.Count), b => { canvas.SetTool(Tool.Number); CountMenu(b); });
            tools[Tool.Symbol] = icon("Symbol", "Symbol setzen: anklicken oder aufziehen", true, ToolIcon.Four, b => { canvas.SetTool(Tool.Symbol); SymbolMenu(b); }); x += Gap(bar, x);
            add(Tool.Crop, "Zuschneiden", "Den Teil aufziehen, der bleiben soll"); x += Gap(bar, x);
            undo = icon("Rückgängig", "Strg+Z", false, (g, r, c) => ToolIcon.Turn(g, r, c, true), b => canvas.Undo());
            redo = icon("Wiederholen", "Strg+Y", false, (g, r, c) => ToolIcon.Turn(g, r, c, false), b => canvas.Redo());
            bin = icon("Löschen", "Entf löscht das ausgewählte Objekt", false, ToolIcon.Bin, b => canvas.Delete());
            int by = S(10), bh = S(34);
            var save = Btn(bar, "Speichern", "\uE74E", FlatButton.Look.Primary, 0, by, 0, bh, Save); tip.Set(save, "Speichern", "PNG, JPG oder PDF (Strg+S)");
            var copy = Btn(bar, "Kopieren", "\uE8C8", FlatButton.Look.Normal, 0, by, 0, bh, Copy); tip.Set(copy, "Kopieren", "In die Zwischenablage (Strg+C)");
            var drag = Btn(bar, "Ziehen", "\uE8DE", FlatButton.Look.Normal, 0, by, 0, bh, () => Say("Taste gedrückt halten und das Bild in einen Ordner, Chat oder ein Webformular ziehen.")); drag.Cursor = Cursors.SizeAll;
            tip.Set(drag, "Ziehen", "Festhalten und in Ordner, Chat oder Webformular ziehen"); DragOut.Attach(drag, () => { canvas.EndText(true); Store(); History.Flush(); return new[] { File.Exists(entry) ? entry : Loose() }; });
            var ocr = Btn(bar, "Text kopieren", "\uE8D2", FlatButton.Look.Normal, 0, by, 0, bh, () => { Say("Text wird gelesen …"); Ocr.Copy(canvas.Readable(), a => { try { BeginInvoke((Action)(() => { a(); Say(notice); })); } catch (InvalidOperationException) { } }); });
            tip.Set(ocr, "Text kopieren", "Schrift im Bild erkennen und in die Zwischenablage legen; Verdecktes wird nicht gelesen");
            Action place = () => { save.Left = bar.Width - save.Width - S(12); copy.Left = save.Left - copy.Width - S(6); drag.Left = copy.Left - drag.Width - S(6); ocr.Left = drag.Left - ocr.Width - S(6); ocr.Visible = ocr.Left >= bin.Right + S(6); };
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

        // ---------- Menüs ----------

        static readonly KeyValuePair<Tool, string>[] Forms = { new KeyValuePair<Tool, string>(Tool.Arrow, "Pfeil"), new KeyValuePair<Tool, string>(Tool.Line, "Linie"), new KeyValuePair<Tool, string>(Tool.Pen, "Freihand"), new KeyValuePair<Tool, string>(Tool.Frame, "Rahmen") };
        ToolStripDropDown menuOpen; ToolButton closedBy; int closedAt; readonly List<Action> menuRefresh = new List<Action>();

        /// Klappt unter dem Knopf ein Menü auf; ein zweiter Klick auf den Knopf schließt es.
        void Drop(ToolButton at, int w, int h, Action<Panel> fill)
        {
            if (closedBy == at && unchecked(Environment.TickCount - closedAt) < 300) { closedBy = null; return; }
            var p = new Panel { Size = new Size(w, h), BackColor = Theme.Card }; p.Paint += (s, e) => { using (var q = new Pen(Color.FromArgb(0xC9, 0xD3, 0xD3))) e.Graphics.DrawRectangle(q, 0, 0, w - 1, h - 1); }; menuRefresh.Clear(); fill(p); foreach (var a in menuRefresh) a();
            var d = new ToolStripDropDown { Text = "snppr Menü", Padding = Padding.Empty, Margin = Padding.Empty, BackColor = Theme.Card, DropShadowEnabled = true };
            d.Items.Add(new ToolStripControlHost(p) { AutoSize = false, Size = p.Size, Margin = Padding.Empty, Padding = Padding.Empty });
            d.Closed += (s, e) => { closedBy = at.ClientRectangle.Contains(at.PointToClient(Cursor.Position)) ? at : null; closedAt = Environment.TickCount; if (menuOpen == d) { menuOpen = null; menuRefresh.Clear(); } if (IsHandleCreated) BeginInvoke((Action)d.Dispose); };
            menuOpen = d; d.Show(at, new Point(0, at.Height + S(2)));
        }
        void Shut() { if (menuOpen != null) menuOpen.Close(); }
        ToolButton Item(Panel p, string name, int x, int y, int w, int h, Action<Graphics, RectangleF, Color> draw, Func<bool> on, Action click, string help = "")
        {
            var b = Tb(p, "", x, y, w, h, draw, click); b.AccessibleName = name; tip.Set(b, name, help); menuRefresh.Add(() => { b.On = on(); b.Invalidate(); }); return b;
        }
        void FormMenu(ToolButton at)
        {
            Drop(at, S(8) + Forms.Length * S(68), S(58), p =>
            {
                int x = S(5);
                foreach (var f in Forms) { var t = f.Key; var b = Item(p, f.Value, x, S(4), S(66), S(50), (g, r, c) => ToolIcon.Paint(g, t, r, c), () => canvas.Tool == t, () => { Shut(); canvas.SetTool(t); }); b.Text = f.Value; x += S(68); }
            });
        }
        void CountMenu(ToolButton at)
        {
            Drop(at, S(8) + 3 * S(68), S(44), p =>
            {
                int x = S(5);
                foreach (string count in new[] { "1", "A", "a" })
                {
                    string c0 = count, label = count == "1" ? "1 2 3" : count == "A" ? "A B C" : "a b c";
                    Item(p, count == "1" ? "Zahlen" : count == "A" ? "Große Buchstaben" : "Kleine Buchstaben", x, S(4), S(66), S(36), (g, r, c) => Words(g, r, c, label), () => Styles.Count == c0, () => { Shut(); Styles.Count = c0; Sync(); foreach (Control q in bar.Controls) q.Invalidate(); }); x += S(68);
                }
            });
        }
        void SymbolMenu(ToolButton at)
        {
            Drop(at, S(8) + 8 * S(40), S(8) + 2 * S(40), p =>
            {
                int i = 0;
                foreach (string id in Symbols.Ids)
                {
                    string s0 = id; Item(p, Symbols.NameOf(id), S(4) + i % 8 * S(40), S(4) + i / 8 * S(40), S(39), S(39), (g, r, c) => Symbols.Paint(g, s0, Mid(r, 24), c, Color.White), () => canvas.StyleOf(Tool.Symbol).Text == s0,
                        () => { Shut(); if (canvas.Context != Tool.Symbol) canvas.SetTool(Tool.Symbol); canvas.Restyle(n => n.Text = s0); foreach (Control q in bar.Controls) q.Invalidate(); }); i++;
                }
            });
        }
        /// Farbe, Fläche und Strich wählt man oft in mehreren Schritten, diese Menüs bleiben dabei offen.
        PercentSlider Slide(Panel p, int y, Action<int, bool> pick)
        {
            var s = new PercentSlider { K = K, Left = S(4), Top = y, Width = p.Width - S(8), Height = S(34) }; s.Picked += v => pick(v, true); s.Done += canvas.LiveDone; p.Controls.Add(s); return s;
        }
        static bool Same(Color a, Color b) { return a.ToArgb() == b.ToArgb(); }
        void Plus(Graphics g, RectangleF r) { using (var q = new Pen(Theme.Muted, 1.6f * K)) { var m = Mid(r, 11); g.DrawLine(q, m.X, m.Y + m.Height / 2, m.Right, m.Y + m.Height / 2); g.DrawLine(q, m.X + m.Width / 2, m.Y, m.X + m.Width / 2, m.Bottom); } }
        void Ask(Color now, Action<Color> take) { Shut(); using (var d = new ColorDialog { Color = now, FullOpen = true }) if (d.ShowDialog(this) == DialogResult.OK) take(d.Color); }
        void ColorMenu(ToolButton at)
        {
            Drop(at, S(8) + 9 * S(34), S(80), p =>
            {
                int x = S(4); Action<Color> pick = c => canvas.Choose(n => Styles.SetColor(n, c), false);
                for (int i = 0; i < Styles.Palette.Length; i++) { var c0 = Styles.Palette[i]; Item(p, Styles.ColorNames[i], x, S(4), S(34), S(34), (g, r, c) => Swatch(g, r, c0, Same(canvas.Style.Color, c0)), () => false, () => pick(c0)).Plain = true; x += S(34); }
                Item(p, "Eigene Farbe", x, S(4), S(34), S(34), (g, r, c) => { if (Styles.Palette.Any(q => Same(q, canvas.Style.Color))) Plus(g, r); else Swatch(g, r, canvas.Style.Color, true); }, () => false, () => Ask(canvas.Style.Color, pick));
                // Die Deckkraft des Textmarkers gilt nur für Striche.
                var s = Slide(p, S(42), (v, live) => canvas.Choose(n => n.Alpha = v, canvas.Style.HasStroke && canvas.Style.Rough == 4, live)); menuRefresh.Add(() => s.Show("Deckkraft", 10, canvas.Style.Alpha, canvas.Style.Color, true));
            });
        }
        /// Fläche, die der Knopf zeigt: die des gewählten Vielecks, sonst die zuletzt benutzte.
        Note FillStyle { get { var n = canvas.Selected; return n != null && n.Kind == Tool.Frame && n.Fill != Fill.None ? n : canvas.StyleOf(Tool.Area); } }
        void FillMenu(ToolButton at)
        {
            const string warn = "Für Passwörter und Kontonummern lieber Schwarz, das lässt sich nicht zurückrechnen";
            Drop(at, S(8) + 6 * S(38), S(4) + 2 * S(38) + S(40), p =>
            {
                int i = 0; Func<Note> now = () => canvas.Style;
                Action<string, Fill, Color, string> add = (name, f, c0, help) =>
                {
                    Item(p, name, S(4) + i % 6 * S(38), S(4) + i / 6 * S(38), S(38), S(38), (g, r, c) => Patch(g, r, f, c0, now().Kind == Tool.Frame && now().Fill == f && (f != Fill.Color || Same(now().FillColor, c0))), () => false, () => canvas.PickFill(f, c0), help).Plain = true; i++;
                };
                add("Keine Fläche", Fill.None, Color.Black, "Nur die Kontur zeigen"); add("Schwarz", Fill.Color, Styles.Black, "Deckt ganz ab, im gespeicherten Bild ist der Inhalt weg"); add("Verwischen", Fill.Blur, Color.Black, warn); add("Verpixeln", Fill.Pixel, Color.Black, warn);
                for (int j = 0; j < Styles.Palette.Length - 1; j++) add(Styles.ColorNames[j], Fill.Color, Styles.Palette[j], "");
                Item(p, "Eigene Farbe", S(4) + 5 * S(38), S(4) + S(38), S(38), S(38), (g, r, c) => { var n = now(); if (n.Kind != Tool.Frame || n.Fill != Fill.Color || Styles.Palette.Any(q => Same(q, n.FillColor))) Plus(g, r); else Patch(g, r, Fill.Color, n.FillColor, true); }, () => false, () => Ask(FillStyle.FillColor, c => canvas.PickFill(Fill.Color, c)));
                Func<bool> hidden = () => now().Fill == Fill.Blur || now().Fill == Fill.Pixel;
                var s = Slide(p, S(4) + 2 * S(38) + S(2), (v, live) => { bool h = hidden(); canvas.Restyle(n => { if (h) n.Blur = (int)Math.Round((12 + v * 0.32f) * K); else n.FillAlpha = v; }, live); });
                menuRefresh.Add(() => { var n = now(); bool on = n.Kind == Tool.Frame && n.Fill != Fill.None; if (on && hidden()) s.Show("Stärke", 0, Math.Max(0, Math.Min(100, (int)Math.Round((n.Blur / K - 12) / 0.32f / 5) * 5)), Theme.Muted, true); else s.Show("Deckkraft", 10, n.FillAlpha, n.FillColor, on); });
            });
        }
        void Patch(Graphics g, RectangleF r, Fill f, Color c, bool on)
        {
            var m = Mid(r, 20); if (f != Fill.None) ToolIcon.Filling(g, m, f, c); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Color.FromArgb(0xB8, 0xC0, 0xC0), K)) g.DrawRectangle(p, m.X, m.Y, m.Width, m.Height);
            if (f == Fill.None) using (var p = new Pen(Theme.Red, 2 * K)) g.DrawLine(p, m.X + 2 * K, m.Bottom - 2 * K, m.Right - 2 * K, m.Y + 2 * K);
            if (on) { m.Inflate(4 * K, 4 * K); using (var path = Theme.Round(m, 4 * K)) using (var p = new Pen(Theme.Petrol, 1.8f * K)) g.DrawPath(p, path); }
        }
        void StrokeMenu(ToolButton at)
        {
            int left = S(76), w = S(50), h = S(36);
            Drop(at, left + 6 * (w + S(2)) + S(4), 2 * h + S(12), p =>
            {
                foreach (int row in new[] { 0, 1 }) p.Controls.Add(new Label { Text = row == 0 ? "Größe" : "Strichart", Left = S(6), Top = S(4) + row * (h + S(4)), Width = left - S(8), Height = h, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 12.5f), ForeColor = Theme.Muted });
                var none = Item(p, "Ohne Kontur", left, S(4), w, h, (g, r, c) => ToolIcon.NoStroke(g, Mid(r, 22), c), () => canvas.Context == Tool.Area && canvas.Style.Bare, () => canvas.Restyle(Styles.SetBare), "Nur die Fläche zeigen, für Rahmen"); menuRefresh.Add(() => none.Enabled = canvas.Context == Tool.Frame || canvas.Context == Tool.Area);
                for (int i = 0; i < 5; i++)
                {
                    int n0 = i;
                    Item(p, "Größe " + Styles.SizeNames[i], left + (i + 1) * (w + S(2)), S(4), w, h, (g, r, c) => StrokeSample(g, r, c, new[] { 2f, 4, 7, 11, 16 }[n0], 0), () => Styles.SizeOf(canvas.Style, K) == n0, () => canvas.Resize(n0));
                    Item(p, Rough.Names[i], left + i * (w + S(2)), S(8) + h, w, h, (g, r, c) => StrokeSample(g, r, c, n0 == 4 ? 12 : 6, n0), () => canvas.Style.HasStroke && canvas.Style.Rough == n0, () => canvas.Choose(n => { Styles.SetRough(n, n0); n.Grain = Styles.GrainWidth * K; }, true), n0 == 4 ? "Durchscheinender Strich mit geraden Enden" : "");
                }
            });
        }
        void StrokeSample(Graphics g, RectangleF r, Color c, float width, int rough)
        {
            var m = Mid(r, 26); int y = (int)(r.Y + r.Height / 2); new Note { Kind = Tool.Line, A = new Point((int)m.X, y), B = new Point((int)m.Right, y), Color = c, Width = width * K, Rough = rough, Alpha = rough == 4 ? 40 : 100, Grain = Styles.GrainWidth * K }.Paint(g);
        }
        void Words(Graphics g, RectangleF r, Color c, string s) { using (var f = Theme.Ui(K, 12.5f)) TextRenderer.DrawText(g, s, f, Rectangle.Round(r), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
        void CountIcon(Graphics g, RectangleF r, Color c, string s)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; using (var b = new SolidBrush(c)) g.FillEllipse(b, r.X + K, r.Y + K, r.Width - 2 * K, r.Height - 2 * K);
            using (var f = Theme.Ui(K, 13, true)) TextRenderer.DrawText(g, s, f, Rectangle.Round(new RectangleF(r.X, r.Y - (s == "a" ? K : 0), r.Width + K, r.Height)), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // ---------- Optionsleiste ----------

        void BuildOptions(Tool t)
        {
            shown = t; refresh.Clear(); options.SuspendLayout(); options.Invalidate();
            foreach (Control c in new System.Collections.ArrayList(options.Controls)) c.Dispose();
            options.Controls.Clear();
            int x = S(12), y = S(6), h = S(36);
            if (t == Tool.None || t == Tool.Crop)
            {
                options.Controls.Add(new Label
                {
                    Left = x, Top = 0, Width = S(900), Height = options.Height, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 13), ForeColor = Theme.Muted, BackColor = Color.Transparent, UseMnemonic = false,
                    Text = t == Tool.Crop ? "Den Teil aufziehen, der bleiben soll." : "Werkzeug wählen oder ein eingesetztes Objekt anklicken, um es zu ändern. Doppelklick auf einen Text bearbeitet ihn."
                });
                options.ResumeLayout(); return;
            }
            // Vorgefertigte Varianten
            if (t != Tool.Symbol) foreach (var preset in Styles.Presets(t, K))
            {
                var ps = preset;
                var b = Tb(options, "", x, y, S(46), h, (g, r, c) => Sample(g, r, ps), () => canvas.Restyle(n => Copy(ps, n)));
                b.AccessibleName = "Variante"; tip.Set(b, "Vorgefertigte Variante"); refresh.Add(() => b.On = canvas.Style.SameStyle(ps)); x += S(48);
            }
            if (t == Tool.Symbol)
            {
                for (int i = 0; i < Styles.SymbolSizes.Length; i++)
                {
                    int i0 = i; var b = Tb(options, "", x, y, S(36), h, (g, r, c) => Symbols.Paint(g, canvas.Style.Text, Mid(r, 10 + 4.5f * i0), c, Color.White), () => canvas.Resize(i0));
                    b.AccessibleName = "Größe " + Styles.SizeNames[i].Replace("sehr breit", "riesig").Replace("breit", "sehr groß"); tip.Set(b, b.AccessibleName); refresh.Add(() => b.On = Styles.SizeOf(canvas.Style, K) == i0); x += S(38);
                }
                options.ResumeLayout(); return;
            }
            if (t == Tool.Area)
            {
                options.Controls.Add(new Label { Left = x + S(8), Top = 0, Width = S(700), Height = options.Height, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui(K, 13), ForeColor = Theme.Muted, BackColor = Color.Transparent, UseMnemonic = false, Text = "Aufziehen, danach Ecken ziehen, hinzufügen oder löschen. Sicher verdeckt nur Schwarz." });
                options.ResumeLayout(); return;
            }
            x += Gap(options, x);
            if (t != Tool.Text && t != Tool.Number)
            {
                Func<string, Func<Note, bool>, Action<Note>, int, int> toggle = (name, get, set, wide) => { var b = Tb(options, "", x, y, S(wide), h, (g, r, c) => { using (var f = Theme.Ui(K, 12.5f)) TextRenderer.DrawText(g, name, f, Rectangle.Round(r), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }, () => canvas.Restyle(set)); b.AccessibleName = name; refresh.Add(() => b.On = get(canvas.Style)); return S(wide + 2); };
                x += toggle("Gestrichelt", n => n.Dash, n => n.Dash = !n.Dash, 78);
                x += toggle("Außenrand", n => n.Halo, n => n.Halo = !n.Halo, 78);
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
                tip.Set(bold, "Fett"); bold.AccessibleName = "Fett"; refresh.Add(() => bold.On = canvas.Style.Bold);
            }
            options.ResumeLayout();
        }
        static void Copy(Note s, Note n) { var q = n.Styled(s); n.Color = q.Color; n.Width = q.Width; n.FontSize = q.FontSize; n.Font = q.Font; n.Bold = q.Bold; n.Dash = q.Dash; n.Halo = q.Halo; n.Shape = q.Shape; n.Rough = q.Rough; n.Grain = q.Grain; n.Alpha = q.Alpha; n.Fill = q.Fill; n.FillColor = q.FillColor; n.FillAlpha = q.FillAlpha; n.Blur = q.Blur; n.Bare = q.Bare; }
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
                case Tool.Arrow: case Tool.Line: n.A = at(.2, .74); n.B = at(.8, .26); if (n.Width > 4 * k && s.Rough != 4) n.Width = 4 * k; if (s.Rough == 4) { n.Width = 10 * k; n.A = at(.16, .5); n.B = at(.84, .5); } break;
                case Tool.Pen: n.Width = s.Rough == 4 ? 9 * k : Math.Min(n.Width, 4 * k); n.Pts = Enumerable.Range(0, 13).Select(i => at(.16 + .68 * i / 12, .5 - .22 * Math.Sin(i * Math.PI / 6))).ToArray(); n.A = n.Pts[0]; break;
                case Tool.Frame: n.Pts = Note.Box(at(.2, .24), at(.8, .76)); n.A = n.Pts[0]; n.Width = Math.Min(n.Width, 2.6f * k); break;
                case Tool.Number: n.Text = Styles.Count; n.A = n.B = at(.5, .5); break;
                case Tool.Text: n.Text = "Abc"; var b = n.Bounds; n.A = n.B = new Point((int)(r.X + (r.Width - b.Width) / 2), (int)(r.Y + (r.Height - b.Height) / 2)); break;
            }
            // Helle Konturen auf hellem Grund sichtbar machen
            if (n.Halo) using (var b = new SolidBrush(Color.FromArgb(0xB9, 0xC9, 0xC9))) using (var p = Theme.Round(new RectangleF(r.X + 3 * k, r.Y + 4 * k, r.Width - 7 * k, r.Height - 9 * k), 4 * k)) g.FillPath(b, p);
            if (s.Kind == Tool.Frame && (s.Fill == Fill.Blur || s.Fill == Fill.Pixel))
            {
                var box = Rectangle.FromLTRB(n.Pts[0].X, n.Pts[0].Y, n.Pts[2].X, n.Pts[2].Y); var st = g.Save();
                using (var path = new GraphicsPath()) { if (s.Shape == 2) path.AddEllipse(box); else path.AddRectangle(box); g.SetClip(path); ToolIcon.Filling(g, box, s.Fill, Color.Black); } g.Restore(st); return;
            }
            if (s.Bare && s.FillAlpha < 100) using (var f = Theme.Ui(k, 12)) TextRenderer.DrawText(g, "Abc", f, Rectangle.Round(r), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            n.Paint(g);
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
                form.On = Forms.Any(q => q.Key == canvas.Tool); form.Invalidate(); colour.Invalidate(); fill.Invalidate();
                foreach (var a in menuRefresh) a();
                bin.Enabled = canvas.Selected != null;
                undo.Enabled = canvas.CanUndo; redo.Enabled = canvas.CanRedo; Say(notice);
                slider.Zoom = canvas.Zoom; string percent = (int)Math.Round(canvas.Zoom * 100) + " %"; if (full.Text != percent) { full.Text = percent; full.Invalidate(); }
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
                    case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: canvas.StepZoom(true); return true;
                    case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: canvas.StepZoom(false); return true;
                    case Keys.Control | Keys.D0: case Keys.Control | Keys.NumPad0: canvas.SetZoom(1, false); return true;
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
