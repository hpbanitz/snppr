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
    enum Tool { None, Arrow, Frame, Text, Number, Marker, Redact, Crop, Line, Pen, Symbol }

    /// Ein eingesetztes Objekt samt Aussehen. Wird nie verändert, sondern durch eine geänderte Kopie ersetzt;
    /// so bleibt Rückgängig einfach.
    sealed class Note
    {
        public Tool Kind; public Point A, B; public string Text = "";     // bei Symbolen steht hier das Symbol
        public Point[] Pts;      // Freihand: Punkte der Linie, A ist der erste
        public Color Color = Styles.Coral;
        public float Width = 4, FontSize = 24;      // in Bildpunkten des Bildes; bei Symbolen ist Width die Kantenlänge
        public int Rough;        // Strich: 0 Vollstrich, 1 leicht rau, 2 Wachsstift, 3 Kreide, 4 Textmarker (durchscheinend)
        public float Grain;      // bis zu dieser Breite wächst das Korn rauer Striche mit; 0 = immer
        public string Font = "Segoe UI"; public bool Bold = true, Dash, Halo, Filled;
        /// Pfeil: 0 Pfeil, 1 beidseitig, 2 Linie (bis 1.3, heute eigenes Werkzeug). Rahmen: 0 eckig, 1 rund, 2 Ellipse. Text: 0 frei, 1 Kasten. Nummer: 0 Kreis, 1 Ring, 2 Quadrat.
        public int Shape;

        public Note Clone() { return (Note)MemberwiseClone(); }
        public Note With(Action<Note> change) { var n = Clone(); n.grain = null; change(n); return n; }
        public Note Moved(int dx, int dy)
        {
            var n = Clone(); n.A.Offset(dx, dy); n.B.Offset(dx, dy);      // die Körnung wandert mit
            if (Pts != null) n.Pts = Pts.Select(p => new Point(p.X + dx, p.Y + dy)).ToArray();
            return n;
        }
        public Rectangle Rect { get { return Rectangle.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y)); } }
        public bool HasEnds { get { return Kind == Tool.Arrow || Kind == Tool.Line; } }
        public bool HasCorners { get { return Kind == Tool.Frame || Kind == Tool.Marker || Kind == Tool.Redact || Kind == Tool.Symbol; } }
        public bool HasStroke { get { return Kind == Tool.Arrow || Kind == Tool.Line || Kind == Tool.Pen || Kind == Tool.Frame; } }

        static bool Bright(Color c) { return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 165; }
        Color On { get { return Bright(Color) ? Styles.Deep : Color.White; } }
        Color HaloColor { get { return Bright(Color) ? Styles.Deep : Color.White; } }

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
                if (Kind == Tool.Pen && Pts != null)
                {
                    int x = Pts.Min(p => p.X), y = Pts.Min(p => p.Y); var r = new RectangleF(x, y, Pts.Max(p => p.X) - x, Pts.Max(p => p.Y) - y); r.Inflate(Width / 2, Width / 2); return r;
                }
                return Rect;
            }
        }
        float NumberSize { get { return FontSize * (Text.Length > 2 || Text.Length == 2 && !char.IsDigit(Text[0]) ? 2f : 1.6f); } }
        static double Away(Point p, Point a, Point b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy, t = l == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l));
            double ex = p.X - a.X - t * dx, ey = p.Y - a.Y - t * dy; return Math.Sqrt(ex * ex + ey * ey);
        }

        public bool Hit(Point p, float slack)
        {
            if (HasEnds) return Away(p, A, B) <= Math.Max(Width * 1.6, slack);
            if (Kind == Tool.Pen && Pts != null)
            {
                for (int i = 0; i < Pts.Length; i++) if (Away(p, Pts[Math.Max(0, i - 1)], Pts[i]) <= Math.Max(Width, slack)) return true;
                return false;
            }
            var r = Bounds; r.Inflate(slack / 2 + (Kind == Tool.Frame ? Width / 2 : 0), slack / 2 + (Kind == Tool.Frame ? Width / 2 : 0));
            return r.Contains(p);
        }

        Pen MakePen(Color c, float w)
        {
            var p = new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (Rough == 4 && Kind != Tool.Arrow) p.StartCap = p.EndCap = LineCap.Flat;
            if (Dash) { p.DashStyle = DashStyle.Custom; p.DashPattern = new[] { 2.6f, 2.2f }; p.DashCap = DashCap.Round; }
            return p;
        }

        public void Paint(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            switch (Kind)
            {
                case Tool.Arrow: case Tool.Line: case Tool.Pen: case Tool.Frame:
                    if (Filled && Kind == Tool.Frame) using (var path = Outline()) using (var b = new SolidBrush(Color.FromArgb(60, Color))) g.FillPath(b, path);
                    if (Rough == 0) { PaintStroke(g); break; }
                    if (grain == null) grain = new Rough(Rough, Width, Grain > 0 ? Math.Min(Width, Grain) : Width, (Halo ? HaloWidth : 0) + (Kind == Tool.Arrow ? Width * 2 + 6 : 0), A, Spine(), PaintStroke);
                    grain.Draw(g, A); break;
                case Tool.Symbol: { var r = Rect; Symbols.Paint(g, Text, r, Color, On); break; }
                case Tool.Marker: using (var b = new SolidBrush(Color.FromArgb(105, Color))) g.FillRectangle(b, Rect); break;
                case Tool.Redact:
                    g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Half; g.FillRectangle(Brushes.Black, Rect); break;
                case Tool.Text: PaintText(g); break;
                case Tool.Number: PaintNumber(g); break;
            }
        }

        Rough grain;      // gerechneter rauer Strich
        float HaloWidth { get { return Math.Max(2, Width * 0.7f); } }
        void PaintStroke(Graphics g)
        {
            if (Kind == Tool.Arrow) { if (Halo) PaintArrow(g, HaloColor, HaloWidth); PaintArrow(g, Color, 0); return; }
            using (var path = Outline())
            {
                if (Halo) using (var p = MakePen(HaloColor, Width + 2 * HaloWidth)) g.DrawPath(p, path);
                using (var p = MakePen(Color, Width)) g.DrawPath(p, path);
            }
        }
        /// Verlauf des Strichs als Linienzüge.
        IEnumerable<PointF[]> Spine()
        {
            if (HasEnds) return new[] { new PointF[] { A, B } };
            using (var path = Outline()) { path.Flatten(); var p = path.PathPoints; return new[] { Kind == Tool.Frame ? p.Concat(new[] { p[0] }).ToArray() : p }; }
        }

        GraphicsPath Outline()
        {
            if (Kind == Tool.Line) { var l = new GraphicsPath(); l.AddLine(A, B); return l; }
            if (Kind == Tool.Pen) return Curve();
            var r = (RectangleF)Rect; r.Width = Math.Max(1, r.Width); r.Height = Math.Max(1, r.Height);
            if (Shape == 1) return Theme.Round(r, Math.Max(1, Math.Min(Width * 2.6f, Math.Min(r.Width, r.Height) / 2.01f)));
            var p = new GraphicsPath(); if (Shape == 2) p.AddEllipse(r); else p.AddRectangle(r); return p;
        }

        /// Freihandlinie: weiche Kurve durch die Mitten zwischen den Punkten.
        GraphicsPath Curve()
        {
            var path = new GraphicsPath(); var q = Pts != null && Pts.Length > 0 ? Pts : new[] { A }; PointF at = q[0];
            for (int i = 1; i < q.Length - 1; i++)
            {
                PointF c = q[i], to = new PointF((q[i].X + q[i + 1].X) / 2f, (q[i].Y + q[i + 1].Y) / 2f);
                path.AddBezier(at, new PointF(at.X + (c.X - at.X) * 2 / 3, at.Y + (c.Y - at.Y) * 2 / 3), new PointF(to.X + (c.X - to.X) * 2 / 3, to.Y + (c.Y - to.Y) * 2 / 3), to); at = to;
            }
            PointF end = q[q.Length - 1]; if (end == at) end.X += 0.1f; path.AddLine(at, end); return path;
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
                var tb = t.GetBounds(); using (var h = new GraphicsPath()) { h.AddString("H", f.FontFamily, (int)f.Style, f.Size, PointF.Empty, StringFormat.GenericTypographic); var hb = h.GetBounds(); tb.Y = hb.Y; tb.Height = hb.Height; }      // gemeinsame Grundlinie, auch mit Unterlängen
                float fitted = Math.Min(1, r.Width * 0.76f / Math.Max(1, tb.Width));
                using (var m = new Matrix()) { m.Translate(A.X, A.Y); m.Scale(fitted, fitted); m.Translate(-A.X, -A.Y); m.Translate(A.X - tb.X - tb.Width / 2, A.Y - tb.Y - tb.Height / 2); t.Transform(m); }
                using (var b = new SolidBrush(Shape == 1 ? Color : On)) g.FillPath(b, t);
            }
        }

        // ---------- Aussehen übernehmen und speichern ----------

        /// Dieselbe Form an derselben Stelle, aber mit dem Aussehen einer Vorlage.
        public Note Styled(Note s)
        {
            return With(n => { n.Color = s.Color; n.Width = s.Width; n.FontSize = s.FontSize; n.Font = s.Font; n.Bold = s.Bold; n.Dash = s.Dash; n.Halo = s.Halo; n.Filled = s.Filled; n.Shape = s.Shape; n.Rough = s.Rough; n.Grain = s.Grain; if (Kind == Tool.Symbol && s.Kind == Tool.Symbol) n.Text = s.Text; });
        }
        public bool SameStyle(Note s)
        {
            return Color.ToArgb() == s.Color.ToArgb() && Math.Abs(Width - s.Width) < 0.1 && Math.Abs(FontSize - s.FontSize) < 0.1 && Font == s.Font && Bold == s.Bold && Dash == s.Dash && Halo == s.Halo && Filled == s.Filled && Shape == s.Shape && Rough == s.Rough;
        }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public string Save()
        {
            return string.Join(";", new[] { Kind.ToString(), A.X.ToString(C), A.Y.ToString(C), B.X.ToString(C), B.Y.ToString(C), Color.ToArgb().ToString(C), Width.ToString(C), FontSize.ToString(C), Shape.ToString(C),
                (Bold ? "b" : "") + (Dash ? "d" : "") + (Halo ? "h" : "") + (Filled ? "f" : "") + (Rough > 0 ? Rough.ToString(C) : ""), Convert.ToBase64String(Encoding.UTF8.GetBytes(Font)), Convert.ToBase64String(Encoding.UTF8.GetBytes(Text)) })
                + (Pts == null && Rough == 0 ? "" : ";" + (Pts == null ? "" : string.Join(" ", Pts.Select(p => p.X.ToString(C) + "," + p.Y.ToString(C)).ToArray())) + ";" + Grain.ToString(C));
        }
        public static Note Load(string line)
        {
            var p = (line ?? "").Split(';'); if (p.Length != 12 && p.Length != 14) return null;
            try
            {
                var n = new Note
                {
                    Kind = (Tool)Enum.Parse(typeof(Tool), p[0]), A = new Point(int.Parse(p[1], C), int.Parse(p[2], C)), B = new Point(int.Parse(p[3], C), int.Parse(p[4], C)), Color = Color.FromArgb(int.Parse(p[5], C)),
                    Width = Math.Max(0.5f, float.Parse(p[6], C)), FontSize = Math.Max(4, float.Parse(p[7], C)), Shape = int.Parse(p[8], C), Bold = p[9].Contains("b"), Dash = p[9].Contains("d"), Halo = p[9].Contains("h"), Filled = p[9].Contains("f"),
                    Font = Encoding.UTF8.GetString(Convert.FromBase64String(p[10])), Text = Encoding.UTF8.GetString(Convert.FromBase64String(p[11])),
                    Rough = p[9].Contains("4") ? 4 : p[9].Contains("3") ? 3 : p[9].Contains("2") ? 2 : p[9].Contains("1") ? 1 : 0
                };
                if (p.Length == 14) n.Grain = float.Parse(p[13], C);
                if (p.Length == 14 && p[12] != "") n.Pts = p[12].Split(' ').Select(q => q.Split(',')).Select(q => new Point(int.Parse(q[0], C), int.Parse(q[1], C))).ToArray();
                return n;
            }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OverflowException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
        }
    }

    /// Farben, vorgefertigte Varianten je Werkzeug und das zuletzt benutzte Aussehen.
    static class Styles
    {
        // Farben zum Einzeichnen, in allen snppr-Programmen gleich (snppr/edit.js)
        public static readonly Color Coral = Color.FromArgb(0xE2, 0x4A, 0x33), Amber = Color.FromArgb(0xFF, 0xB5, 0x2E), Grass = Color.FromArgb(0x5C, 0x9E, 0x4A), Petrol = Color.FromArgb(0x0B, 0x7F, 0x86),
            Lagoon = Color.FromArgb(0x9F, 0xD3, 0xD2), Deep = Color.FromArgb(0x04, 0x36, 0x3B), Cream = Color.FromArgb(0xFF, 0xF3, 0xDC);
        public static readonly Color[] Palette = { Coral, Amber, Grass, Petrol, Lagoon, Deep, Cream };
        public static readonly string[] ColorNames = { "Koralle", "Bernstein", "Seegras", "Petrol", "Lagune", "Tiefsee", "Creme" };
        // Farben bis 1.3 und was an ihre Stelle tritt
        static readonly Dictionary<int, Color> old = new Dictionary<int, Color> { { 0xD63B2F, Coral }, { 0x3FB950, Grass }, { 0x2B5FD9, Petrol }, { 0xF05CA8, Coral }, { 0xFFDD00, Amber }, { 0x1D2B2D, Deep }, { 0xFFFFFF, Cream } };
        public static readonly float[] SymbolSizes = { 32, 52, 84, 130, 200 }, Widths = { 3, 5, 8, 16, 28 };
        public static readonly string[] SizeNames = { "klein", "mittel", "groß", "breit", "sehr breit" };
        public const float GrainWidth = 8;

        public static Note[] Presets(Tool t, float k)
        {
            Func<Color, float, Note> n = (c, w) => new Note { Kind = t, Color = c, Width = w * k, FontSize = 22 * k, Grain = GrainWidth * k };
            Func<Color, float, int, Note> raw = (c, w, r) => n(c, w).With(q => q.Rough = r);
            switch (t)
            {
                case Tool.Arrow: return new[] { n(Coral, 5), n(Coral, 8).With(q => q.Halo = true), n(Petrol, 5).With(q => q.Shape = 1), n(Coral, 3).With(q => q.Dash = true), n(Deep, 3), raw(Coral, 8, 2) };
                case Tool.Line: return new[] { n(Coral, 5), n(Petrol, 3).With(q => q.Dash = true), n(Deep, 3), raw(Coral, 8, 2), raw(Petrol, 16, 3), raw(Amber, 28, 4) };
                case Tool.Pen: return new[] { n(Coral, 5), n(Deep, 3), raw(Petrol, 5, 1), raw(Coral, 8, 2), raw(Petrol, 16, 3), raw(Amber, 28, 4) };
                case Tool.Frame: return new[] { n(Coral, 5).With(q => q.Shape = 1), n(Coral, 5).With(q => q.Shape = 2), n(Amber, 5).With(q => { q.Shape = 1; q.Filled = true; }), n(Petrol, 3).With(q => q.Dash = true), n(Coral, 5).With(q => { q.Shape = 1; q.Halo = true; }), raw(Coral, 8, 2).With(q => q.Shape = 1) };
                case Tool.Text: return new[] { n(Coral, 4), n(Coral, 4).With(q => q.Shape = 1), n(Amber, 4).With(q => q.Shape = 1), n(Petrol, 4).With(q => q.Shape = 1), n(Coral, 4).With(q => { q.Halo = true; q.FontSize = 30 * k; }), n(Deep, 4).With(q => { q.Bold = false; q.FontSize = 18 * k; }) };
                case Tool.Number: return new[] { n(Coral, 4), n(Petrol, 4), n(Amber, 4), n(Coral, 4).With(q => q.Shape = 1), n(Petrol, 4).With(q => q.Shape = 2), n(Deep, 4).With(q => q.Shape = 2) };
                case Tool.Marker: return new[] { n(Amber, 4), n(Grass, 4), n(Coral, 4), n(Lagoon, 4) };
                case Tool.Symbol: return new[] { n(Coral, SymbolSizes[1]).With(q => q.Text = "check") };
            }
            return new[] { n(Color.Black, 4) };
        }
        public static Note Current(Tool t, float k)
        {
            var n = Note.Load(Settings.Get("Stil." + t, "")); if (n == null || n.Kind != t) return Presets(t, k)[0];
            Color c; return old.TryGetValue(n.Color.ToArgb() & 0xFFFFFF, out c) ? n.With(q => q.Color = c) : n;
        }
        public static void Remember(Note n) { if (n.Kind == Tool.Redact || n.Kind == Tool.Crop) return; Settings.Set("Stil." + n.Kind, n.With(q => { if (n.Kind != Tool.Symbol) q.Text = ""; q.Pts = null; q.A = q.B = Point.Empty; }).Save()); }

        /// Zuletzt gewählte Form im Menü.
        public static Tool Form
        {
            get { string s = Settings.Get("Form", ""); return s == "Line" ? Tool.Line : s == "Pen" ? Tool.Pen : s == "Frame" ? Tool.Frame : Tool.Arrow; }
            set { Settings.Set("Form", value.ToString()); }
        }

        // ---------- Zählweise der Nummern: "1", "A" oder "a" ----------

        public static string Count
        {
            get { string s = Settings.Get("Zaehlweise", "1"); return s == "A" || s == "a" ? s : "1"; }
            set { Settings.Set("Zaehlweise", value); }
        }
        /// Eins weiter als die höchste Nummer derselben Zählweise; nach Z kommt AA.
        public static string Next(IEnumerable<Note> notes, string count)
        {
            int max = 0, zero = count == "1" ? 0 : count[0] - 1;
            foreach (var n in notes)
            {
                int v = 0; if (n.Kind != Tool.Number || n.Text == "") continue;
                if (zero == 0) { if (!int.TryParse(n.Text, out v)) continue; }
                else { if (n.Text.Length > 2 || n.Text.Any(c => c <= zero || c > zero + 26)) continue; foreach (char c in n.Text) v = v * 26 + c - zero; }
                max = Math.Max(max, v);
            }
            max++; if (zero == 0) return max.ToString();
            string s = ""; for (; max > 0; max = (max - 1) / 26) s = (char)(zero + 1 + (max - 1) % 26) + s;
            return s;
        }
    }
}
