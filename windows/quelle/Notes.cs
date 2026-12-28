using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Snppr
{
    enum Tool { None, Arrow, Frame, Text, Number, Marker, Redact, Crop }

    /// Ein eingesetztes Objekt samt Aussehen. Wird nie verändert, sondern durch eine geänderte Kopie ersetzt;
    /// so bleibt Rückgängig einfach.
    sealed class Note
    {
        public Tool Kind; public Point A, B; public string Text = "";
        public Color Color = Theme.Red;
        public float Width = 4, FontSize = 24;      // in Bildpunkten des Bildes
        public string Font = "Segoe UI"; public bool Bold = true, Dash, Halo, Filled;
        /// Pfeil: 0 Pfeil, 1 beidseitig, 2 Linie. Rahmen: 0 eckig, 1 rund, 2 Ellipse. Text: 0 frei, 1 Kasten. Nummer: 0 Kreis, 1 Ring, 2 Quadrat.
        public int Shape;

        public Note Clone() { return (Note)MemberwiseClone(); }
        public Note With(Action<Note> change) { var n = Clone(); change(n); return n; }
        public Note Moved(int dx, int dy) { return With(n => { n.A.Offset(dx, dy); n.B.Offset(dx, dy); }); }
        public Rectangle Rect { get { return Rectangle.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y)); } }
        public bool HasEnds { get { return Kind == Tool.Arrow; } }
        public bool HasCorners { get { return Kind == Tool.Frame || Kind == Tool.Marker || Kind == Tool.Redact; } }

        static bool Bright(Color c) { return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 160; }
        Color On { get { return Bright(Color) ? Theme.Text : Color.White; } }
        Color HaloColor { get { return Bright(Color) ? Color.FromArgb(0x20, 0x2A, 0x2C) : Color.White; } }

        public Font MakeFont(float zoom = 1)
        {
            float px = Math.Max(4, FontSize * zoom);
            try { return new Font(Font, px, Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
            catch (ArgumentException) { return new Font("Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel); }
        }

        static readonly Bitmap probe = new Bitmap(1, 1);
        static StringFormat Tight() { return new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap }; }
        SizeF TextSize() { lock (probe) using (var g = Graphics.FromImage(probe)) using (var f = MakeFont()) using (var sf = Tight()) return g.MeasureString(Text == "" ? "M" : Text, f, PointF.Empty, sf); }
        float PadX { get { return Shape == 1 ? FontSize * 0.45f : 0; } }
        float PadY { get { return Shape == 1 ? FontSize * 0.22f : 0; } }

        /// Umgebendes Rechteck im Bild.
        public RectangleF Bounds
        {
            get
            {
                if (Kind == Tool.Text) { var s = TextSize(); return new RectangleF(A.X, A.Y, s.Width + 2 * PadX, s.Height + 2 * PadY); }
                if (Kind == Tool.Number) { float d = NumberSize; return new RectangleF(A.X - d / 2, A.Y - d / 2, d, d); }
                return Rect;
            }
        }
        float NumberSize { get { return FontSize * (Text.Length > 2 ? 2f : 1.6f); } }

        public bool Hit(Point p, float slack)
        {
            if (Kind == Tool.Arrow)
            {
                double dx = B.X - A.X, dy = B.Y - A.Y, l = dx * dx + dy * dy, t = l == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - A.X) * dx + (p.Y - A.Y) * dy) / l));
                double ex = p.X - A.X - t * dx, ey = p.Y - A.Y - t * dy;
                return Math.Sqrt(ex * ex + ey * ey) <= Math.Max(Width * 1.6, slack);
            }
            var r = Bounds; r.Inflate(slack / 2 + (Kind == Tool.Frame ? Width / 2 : 0), slack / 2 + (Kind == Tool.Frame ? Width / 2 : 0));
            return r.Contains(p);
        }

        Pen MakePen(Color c, float w)
        {
            var p = new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (Dash) { p.DashStyle = DashStyle.Custom; p.DashPattern = new[] { 2.6f, 2.2f }; p.DashCap = DashCap.Round; }
            return p;
        }

        public void Paint(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float halo = Math.Max(2, Width * 0.7f);
            switch (Kind)
            {
                case Tool.Arrow: if (Halo) PaintArrow(g, HaloColor, halo); PaintArrow(g, Color, 0); break;
                case Tool.Frame:
                    using (var path = Outline())
                    {
                        if (Filled) using (var b = new SolidBrush(Color.FromArgb(60, Color))) g.FillPath(b, path);
                        if (Halo) using (var p = MakePen(HaloColor, Width + 2 * halo)) g.DrawPath(p, path);
                        using (var p = MakePen(Color, Width)) g.DrawPath(p, path);
                    }
                    break;
                case Tool.Marker: using (var b = new SolidBrush(Color.FromArgb(105, Color))) g.FillRectangle(b, Rect); break;
                case Tool.Redact:
                    g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Half; g.FillRectangle(Brushes.Black, Rect); break;
                case Tool.Text: PaintText(g); break;
                case Tool.Number: PaintNumber(g); break;
            }
        }

        GraphicsPath Outline()
        {
            var r = (RectangleF)Rect; r.Width = Math.Max(1, r.Width); r.Height = Math.Max(1, r.Height);
            if (Shape == 1) return Theme.Round(r, Math.Max(1, Math.Min(Width * 2.6f, Math.Min(r.Width, r.Height) / 2.01f)));
            var p = new GraphicsPath(); if (Shape == 2) p.AddEllipse(r); else p.AddRectangle(r); return p;
        }

        void PaintArrow(Graphics g, Color c, float grow)
        {
            double dx = B.X - A.X, dy = B.Y - A.Y, len = Math.Sqrt(dx * dx + dy * dy); if (len < 2) return;
            dx /= len; dy /= len;
            double head = Shape == 2 ? 0 : Math.Min(len * (Shape == 1 ? 0.45 : 0.7), Width * 3.6 + 6), half = head * 0.52;
            PointF s = A, e = B;
            if (head > 0) e = new PointF((float)(B.X - dx * head * 0.8), (float)(B.Y - dy * head * 0.8));
            if (Shape == 1) s = new PointF((float)(A.X + dx * head * 0.8), (float)(A.Y + dy * head * 0.8));
            using (var p = MakePen(c, Width + 2 * grow)) { if (head > 0) p.EndCap = LineCap.Flat; if (Shape == 1) p.StartCap = LineCap.Flat; g.DrawLine(p, s, e); }
            if (head > 0) Head(g, c, B, dx, dy, head, half, grow);
            if (Shape == 1) Head(g, c, A, -dx, -dy, head, half, grow);
        }
        static void Head(Graphics g, Color c, PointF tip, double dx, double dy, double head, double half, float grow)
        {
            var pts = new[] { tip, new PointF((float)(tip.X - dx * head - dy * half), (float)(tip.Y - dy * head + dx * half)), new PointF((float)(tip.X - dx * head * 0.8), (float)(tip.Y - dy * head * 0.8)), new PointF((float)(tip.X - dx * head + dy * half), (float)(tip.Y - dy * head - dx * half)) };
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
            // leicht gerundete Spitze
            using (var p = new Pen(c, 1.5f + 2 * grow) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, pts);
        }

        void PaintText(Graphics g)
        {
            var r = Bounds; float x = A.X + PadX, y = A.Y + PadY;
            if (Shape == 1) using (var path = Theme.Round(r, FontSize * 0.25f)) using (var b = new SolidBrush(Color)) g.FillPath(b, path);
            using (var f = MakeFont()) using (var sf = Tight())
            {
                if (Halo && Shape == 0)
                    using (var path = new GraphicsPath()) using (var p = new Pen(HaloColor, FontSize * 0.2f) { LineJoin = LineJoin.Round })
                    { path.AddString(Text, f.FontFamily, (int)f.Style, f.Size, new PointF(x, y), sf); g.DrawPath(p, path); using (var b = new SolidBrush(Color)) g.FillPath(b, path); return; }
                using (var b = new SolidBrush(Shape == 1 ? On : Color)) g.DrawString(Text, f, b, x, y, sf);
            }
        }

        void PaintNumber(Graphics g)
        {
            var r = Bounds; float ring = Math.Max(1.5f, FontSize * 0.13f);
            using (var path = new GraphicsPath())
            {
                if (Shape == 2) using (var q = Theme.Round(r, r.Width * 0.22f)) path.AddPath(q, false); else path.AddEllipse(r);
                if (Shape == 1) { using (var p = new Pen(Color, ring) { Alignment = PenAlignment.Inset }) { g.FillPath(Brushes.White, path); g.DrawPath(p, path); } }
                else using (var b = new SolidBrush(Color)) g.FillPath(b, path);
            }
            // Ziffern über ihre Umrisse genau mittig setzen
            using (var f = MakeFont()) using (var t = new GraphicsPath())
            {
                t.AddString(Text, f.FontFamily, (int)f.Style, f.Size, PointF.Empty, StringFormat.GenericTypographic);
                var tb = t.GetBounds(); using (var m = new Matrix()) { m.Translate(A.X - tb.X - tb.Width / 2, A.Y - tb.Y - tb.Height / 2); t.Transform(m); }
                using (var b = new SolidBrush(Shape == 1 ? Color : On)) g.FillPath(b, t);
            }
        }

        // ---------- Aussehen übernehmen und speichern ----------

        /// Dieselbe Form an derselben Stelle, aber mit dem Aussehen einer Vorlage.
        public Note Styled(Note s)
        {
            return With(n => { n.Color = s.Color; n.Width = s.Width; n.FontSize = s.FontSize; n.Font = s.Font; n.Bold = s.Bold; n.Dash = s.Dash; n.Halo = s.Halo; n.Filled = s.Filled; n.Shape = s.Shape; });
        }
        public bool SameStyle(Note s)
        {
            return Color.ToArgb() == s.Color.ToArgb() && Math.Abs(Width - s.Width) < 0.1 && Math.Abs(FontSize - s.FontSize) < 0.1 && Font == s.Font && Bold == s.Bold && Dash == s.Dash && Halo == s.Halo && Filled == s.Filled && Shape == s.Shape;
        }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public string Save()
        {
            return string.Join(";", new[] { Kind.ToString(), A.X.ToString(C), A.Y.ToString(C), B.X.ToString(C), B.Y.ToString(C), Color.ToArgb().ToString(C), Width.ToString(C), FontSize.ToString(C), Shape.ToString(C),
                (Bold ? "b" : "") + (Dash ? "d" : "") + (Halo ? "h" : "") + (Filled ? "f" : ""), Convert.ToBase64String(Encoding.UTF8.GetBytes(Font)), Convert.ToBase64String(Encoding.UTF8.GetBytes(Text)) });
        }
        public static Note Load(string line)
        {
            var p = (line ?? "").Split(';'); if (p.Length != 12) return null;
            try
            {
                return new Note
                {
                    Kind = (Tool)Enum.Parse(typeof(Tool), p[0]), A = new Point(int.Parse(p[1], C), int.Parse(p[2], C)), B = new Point(int.Parse(p[3], C), int.Parse(p[4], C)), Color = Color.FromArgb(int.Parse(p[5], C)),
                    Width = Math.Max(0.5f, float.Parse(p[6], C)), FontSize = Math.Max(4, float.Parse(p[7], C)), Shape = int.Parse(p[8], C), Bold = p[9].Contains("b"), Dash = p[9].Contains("d"), Halo = p[9].Contains("h"), Filled = p[9].Contains("f"),
                    Font = Encoding.UTF8.GetString(Convert.FromBase64String(p[10])), Text = Encoding.UTF8.GetString(Convert.FromBase64String(p[11]))
                };
            }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OverflowException) { return null; }
        }
    }

    /// Vorgefertigte Varianten je Werkzeug und das zuletzt benutzte Aussehen.
    static class Styles
    {
        static readonly Color Blue = Color.FromArgb(0x2B, 0x5F, 0xD9), Green = Color.FromArgb(0x3F, 0xB9, 0x50), Pink = Color.FromArgb(0xF0, 0x5C, 0xA8), Yellow = Color.FromArgb(0xFF, 0xDD, 0x00);
        public static readonly Color[] Palette = { Theme.Red, Theme.Amber, Green, Theme.Petrol, Blue, Theme.Text, Color.White };

        public static Note[] Presets(Tool t, float k)
        {
            Func<Color, float, Note> n = (c, w) => new Note { Kind = t, Color = c, Width = w * k, FontSize = 22 * k };
            switch (t)
            {
                case Tool.Arrow: return new[] { n(Theme.Red, 4), n(Theme.Red, 7).With(q => q.Halo = true), n(Theme.Petrol, 4).With(q => q.Shape = 1), n(Theme.Red, 3).With(q => q.Dash = true), n(Theme.Text, 2), n(Theme.Amber, 3).With(q => q.Shape = 2) };
                case Tool.Frame: return new[] { n(Theme.Red, 4).With(q => q.Shape = 1), n(Theme.Red, 4).With(q => q.Shape = 2), n(Theme.Amber, 4).With(q => { q.Shape = 1; q.Filled = true; }), n(Theme.Petrol, 3).With(q => q.Dash = true), n(Theme.Red, 4).With(q => { q.Shape = 1; q.Halo = true; }), n(Theme.Text, 2) };
                case Tool.Text: return new[] { n(Theme.Red, 4), n(Theme.Red, 4).With(q => q.Shape = 1), n(Theme.Amber, 4).With(q => q.Shape = 1), n(Theme.Petrol, 4).With(q => q.Shape = 1), n(Theme.Red, 4).With(q => { q.Halo = true; q.FontSize = 30 * k; }), n(Theme.Text, 4).With(q => { q.Bold = false; q.FontSize = 18 * k; }) };
                case Tool.Number: return new[] { n(Theme.Red, 4), n(Theme.Petrol, 4), n(Theme.Amber, 4), n(Theme.Red, 4).With(q => q.Shape = 1), n(Blue, 4).With(q => q.Shape = 2), n(Theme.Text, 4).With(q => q.Shape = 2) };
                case Tool.Marker: return new[] { n(Yellow, 4), n(Green, 4), n(Pink, 4), n(Blue, 4) };
            }
            return new[] { n(Color.Black, 4) };
        }
        public static Note Current(Tool t, float k)
        {
            var n = Note.Load(Settings.Get("Stil." + t, "")); return n != null && n.Kind == t ? n : Presets(t, k)[0];
        }
        public static void Remember(Note n) { if (n.Kind == Tool.Redact || n.Kind == Tool.Crop) return; Settings.Set("Stil." + n.Kind, n.With(q => { q.Text = ""; q.A = q.B = Point.Empty; }).Save()); }
    }
}
