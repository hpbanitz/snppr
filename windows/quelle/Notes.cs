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
    enum Tool { None, Arrow, Frame, Text, Number, Marker, Redact, Crop, Line, Pen, Symbol, Area }      // Marker und Redact gibt es seit 1.4 nur noch in alten Dateien; Area ist ein Rahmen, der mit Fläche beginnt
    enum Fill { None, Color, Blur, Pixel }

    /// Ein eingesetztes Objekt samt Aussehen. Wird nie verändert, sondern durch eine geänderte Kopie ersetzt;
    /// so bleibt Rückgängig einfach.
    sealed class Note
    {
        public Tool Kind; public Point A, B; public string Text = "";     // bei Symbolen steht hier das Symbol
        public Point[] Pts;      // Freihand: Punkte der Linie, A ist der erste. Rahmen: Ecken des Vielecks
        public Color Color = Styles.Coral;
        public float Width = 4, FontSize = 24;      // in Bildpunkten des Bildes; bei Symbolen ist Width die Kantenlänge
        public int Rough;        // Strich: 0 Vollstrich, 1 leicht rau, 2 Wachsstift, 3 Kreide, 4 Textmarker (gerade Enden)
        public int Alpha = 100;  // Deckkraft in Prozent, bei Rahmen die der Kontur
        public Fill Fill; public Color FillColor = Color.Black; public int FillAlpha = 100, Blur = 20; public bool Bare;      // Fläche im Rahmen; Blur: Rasterweite in Bildpunkten; Bare: ohne Kontur
        public float Grain;      // bis zu dieser Breite wächst das Korn rauer Striche mit; 0 = immer
        public string Font = "Segoe UI"; public bool Bold = true, Dash, Halo;
        /// Pfeil: 0 Pfeil, 1 beidseitig, 2 Linie (bis 1.3, heute eigenes Werkzeug). Rahmen: 0 Vieleck, 2 Ellipse. Text: 0 frei, 1 Kasten. Nummer: 0 Kreis, 1 Ring, 2 Quadrat.
        public int Shape;

        public Note Clone() { return (Note)MemberwiseClone(); }
        public Note With(Action<Note> change) { var n = Clone(); n.grain = null; change(n); if (n.Kind == Tool.Frame && n.Shape == 2 && n.Pts != null && !IsBox(n.Pts)) { var r = Rectangle.Round(n.Bounds); n.Pts = Box(r.Location, new Point(r.Right, r.Bottom)); } return n; }
        public Note Moved(int dx, int dy)
        {
            var n = Clone(); n.A.Offset(dx, dy); n.B.Offset(dx, dy);      // die Körnung wandert mit
            if (Pts != null) n.Pts = Pts.Select(p => new Point(p.X + dx, p.Y + dy)).ToArray();
            return n;
        }
        public Rectangle Rect { get { return Rectangle.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y)); } }
        public bool HasEnds { get { return Kind == Tool.Arrow || Kind == Tool.Line; } }
        public bool HasCorners { get { return Kind == Tool.Frame || Kind == Tool.Symbol; } }
        /// Verdeckt den Inhalt darunter; das liest auch die Texterkennung nicht.
        public bool Hides { get { return Kind == Tool.Frame && (Fill == Fill.Blur || Fill == Fill.Pixel || Fill == Fill.Color && FillAlpha == 100); } }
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
                if (Kind == Tool.Frame && Pts != null) { int l = Pts.Min(p => p.X), t = Pts.Min(p => p.Y); return new RectangleF(l, t, Pts.Max(p => p.X) - l, Pts.Max(p => p.Y) - t); }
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
            if (Kind == Tool.Frame)
            {
                // Ohne Fläche ist nur die Kontur greifbar, sonst wäre alles darin verdeckt.
                if (Fill != Fill.None && Inside(p)) return true; float near = Math.Max(Bare ? 0 : Width / 2, slack);
                foreach (var line in Spine()) for (int i = 1; i < line.Length; i++) if (Away(p, Point.Round(line[i - 1]), Point.Round(line[i])) <= near) return true;
                return false;
            }
            var r = Bounds; r.Inflate(slack / 2, slack / 2); return r.Contains(p);
        }
        public bool Inside(Point p) { if (Kind != Tool.Frame || Pts == null) return false; using (var path = Outline()) return path.IsVisible(p); }

        // ---------- Vieleck ----------

        public static Point[] Box(Point a, Point b) { return new[] { a, new Point(b.X, a.Y), b, new Point(a.X, b.Y) }; }
        public static bool IsBox(Point[] p)
        {
            return p.Length == 4 && (p[0].Y == p[1].Y && p[1].X == p[2].X && p[2].Y == p[3].Y && p[3].X == p[0].X || p[0].X == p[1].X && p[1].Y == p[2].Y && p[2].X == p[3].X && p[3].Y == p[0].Y);
        }
        /// Verschiebt die Ecke i. Mit Umschalt bleibt ein Rechteck ein Rechteck, sonst rastet sie auf Höhe oder Seite einer Nachbarecke ein.
        public Note Corner(int i, Point p, bool shift)
        {
            var q = (Point[])Pts.Clone(); int n = q.Length, a = (i + n - 1) % n, b = (i + 1) % n;
            if ((shift || Shape == 2) && IsBox(q))
            {
                if (q[a].X == q[i].X && q[b].Y == q[i].Y) { q[a].X = p.X; q[b].Y = p.Y; } else { q[a].Y = p.Y; q[b].X = p.X; }
            }
            else if (shift)
            {
                int x = Math.Abs(q[a].X - p.X) <= Math.Abs(q[b].X - p.X) ? q[a].X : q[b].X, y = Math.Abs(q[a].Y - p.Y) <= Math.Abs(q[b].Y - p.Y) ? q[a].Y : q[b].Y;
                if (Math.Abs(x - p.X) < Math.Abs(y - p.Y)) p.X = x; else p.Y = y;
            }
            q[i] = p; return With(m => m.Pts = q);
        }
        /// Neue Ecke zwischen i und der nächsten.
        public Note Split(int i, Point p) { return With(m => m.Pts = Pts.Take(i + 1).Concat(new[] { p }).Concat(Pts.Skip(i + 1)).ToArray()); }
        public Note Without(int i) { return With(m => m.Pts = Pts.Where((q, k) => k != i).ToArray()); }

        Pen MakePen(Color c, float w)
        {
            var p = new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (Rough == 4 && Kind != Tool.Arrow) p.StartCap = p.EndCap = LineCap.Flat;
            if (Dash) { p.DashStyle = DashStyle.Custom; p.DashPattern = new[] { 2.6f, 2.2f }; p.DashCap = DashCap.Round; }
            return p;
        }

        static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }
        /// src: die Aufnahme ohne Objekte, Grundlage für Verwischen und Verpixeln.
        public void Paint(Graphics g, Bitmap src = null)
        {
            Prepare(g);
            if (Kind == Tool.Frame)
            {
                if (Fill != Fill.None) using (var path = Outline())
                {
                    if (Fill == Fill.Color) using (var b = new SolidBrush(Color.FromArgb((int)Math.Round(FillAlpha * 2.55), FillColor))) g.FillPath(b, path);
                    else Veil.Paint(g, path, src, Blur, Fill == Fill.Pixel);
                }
                if (Bare) return;
            }
            Action<Graphics> draw = HasStroke ? PaintStroke : Kind == Tool.Symbol ? c => Symbols.Paint(c, Text, Rect, Color, On) : Kind == Tool.Text ? PaintText : Kind == Tool.Number ? (Action<Graphics>)PaintNumber : null;
            if (draw == null) return;
            if (Alpha >= 100 && (Rough == 0 || Rough == 4 || !HasStroke)) { draw(g); return; }
            if (grain == null)
            {
                float reach = HasStroke ? (Halo ? HaloWidth : 0) + (Kind == Tool.Arrow ? Width * 2 + 6 : 0) : FontSize * 0.2f + 2, w = HasStroke ? Width : 0;
                grain = new Rough(HasStroke ? Rough : 0, Alpha / 100f, w, Math.Max(0.5f, Grain > 0 ? Math.Min(w, Grain) : w), reach, A, HasStroke ? Spine() : Rows(), c => { Prepare(c); draw(c); });
            }
            grain.Draw(g, A);
        }
        /// Zeilen über die ganze Fläche des Objekts, damit alle Kacheln dabei sind.
        IEnumerable<PointF[]> Rows() { var r = Bounds; for (float y = r.Top; ; y += 32) { y = Math.Min(y, r.Bottom); yield return new[] { new PointF(r.Left, y), new PointF(r.Right, y) }; if (y >= r.Bottom) yield break; } }

        Rough grain;      // gerechneter rauer oder durchscheinender Strich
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
            var r = Pts != null ? Bounds : (RectangleF)Rect; r.Width = Math.Max(1, r.Width); r.Height = Math.Max(1, r.Height);
            var p = new GraphicsPath(FillMode.Winding); if (Shape == 2) p.AddEllipse(r); else if (Pts != null) p.AddPolygon(Pts); else p.AddRectangle(r); return p;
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
            return With(n => { n.Color = s.Color; n.Width = s.Width; n.FontSize = s.FontSize; n.Font = s.Font; n.Bold = s.Bold; n.Dash = s.Dash; n.Halo = s.Halo; n.Shape = s.Shape; n.Rough = s.Rough; n.Grain = s.Grain; n.Alpha = s.Alpha; n.Fill = s.Fill; n.FillColor = s.FillColor; n.FillAlpha = s.FillAlpha; n.Blur = s.Blur; n.Bare = s.Bare; if (Kind == Tool.Symbol && s.Kind == Tool.Symbol) n.Text = s.Text; });
        }
        public bool SameStyle(Note s)
        {
            if (Fill != s.Fill || Bare != s.Bare || Fill == Fill.Color && (FillColor.ToArgb() != s.FillColor.ToArgb() || FillAlpha != s.FillAlpha) || Fill > Fill.Color && Blur != s.Blur) return false;
            if (Bare) return Shape == s.Shape;
            return Alpha == s.Alpha && Color.ToArgb() == s.Color.ToArgb() && Math.Abs(Width - s.Width) < 0.1 && Math.Abs(FontSize - s.FontSize) < 0.1 && Font == s.Font && Bold == s.Bold && Dash == s.Dash && Halo == s.Halo && Shape == s.Shape && Rough == s.Rough;
        }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public string Save()
        {
            return string.Join(";", new[] { Kind.ToString(), A.X.ToString(C), A.Y.ToString(C), B.X.ToString(C), B.Y.ToString(C), Color.ToArgb().ToString(C), Width.ToString(C), FontSize.ToString(C), Shape.ToString(C),
                (Bold ? "b" : "") + (Dash ? "d" : "") + (Halo ? "h" : "") + (Bare ? "o" : "") + (Rough > 0 ? Rough.ToString(C) : ""), Convert.ToBase64String(Encoding.UTF8.GetBytes(Font)), Convert.ToBase64String(Encoding.UTF8.GetBytes(Text)) })
                + (Pts == null && Rough == 0 && Alpha == 100 && Fill == Fill.None ? "" : ";" + (Pts == null ? "" : string.Join(" ", Pts.Select(p => p.X.ToString(C) + "," + p.Y.ToString(C)).ToArray())) + ";" + string.Join(";", new[] { Grain.ToString(C), Alpha.ToString(C), Fill.ToString(), FillColor.ToArgb().ToString(C), FillAlpha.ToString(C), Blur.ToString(C) }));
        }
        public static Note Load(string line)
        {
            var p = (line ?? "").Split(';'); if (p.Length != 12 && p.Length != 19) return null;
            try
            {
                var n = new Note
                {
                    Kind = (Tool)Enum.Parse(typeof(Tool), p[0]), A = new Point(int.Parse(p[1], C), int.Parse(p[2], C)), B = new Point(int.Parse(p[3], C), int.Parse(p[4], C)), Color = Color.FromArgb(int.Parse(p[5], C)),
                    Width = Math.Max(0.5f, float.Parse(p[6], C)), FontSize = Math.Max(4, float.Parse(p[7], C)), Shape = int.Parse(p[8], C), Bold = p[9].Contains("b"), Dash = p[9].Contains("d"), Halo = p[9].Contains("h"), Bare = p[9].Contains("o"),
                    Font = Encoding.UTF8.GetString(Convert.FromBase64String(p[10])), Text = Encoding.UTF8.GetString(Convert.FromBase64String(p[11])),
                    Rough = p[9].Contains("4") ? 4 : p[9].Contains("3") ? 3 : p[9].Contains("2") ? 2 : p[9].Contains("1") ? 1 : 0
                };
                if (p.Length == 12) return n.Upgraded(p[9].Contains("f"));
                n.Grain = float.Parse(p[13], C); n.Alpha = Math.Max(0, Math.Min(100, int.Parse(p[14], C))); n.Fill = (Fill)Enum.Parse(typeof(Fill), p[15]); n.FillColor = Color.FromArgb(int.Parse(p[16], C)); n.FillAlpha = Math.Max(0, Math.Min(100, int.Parse(p[17], C))); n.Blur = Math.Max(2, int.Parse(p[18], C));
                if (p[12] != "") n.Pts = p[12].Split(' ').Select(q => q.Split(',')).Select(q => new Point(int.Parse(q[0], C), int.Parse(q[1], C))).ToArray();
                return n;
            }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OverflowException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
        }
        /// Rahmen, Marker und Schwärzungen aus Fassungen vor 1.4 werden zum Vieleck.
        Note Upgraded(bool filled)
        {
            if (Kind != Tool.Frame && Kind != Tool.Marker && Kind != Tool.Redact) return this;
            if (filled || Kind == Tool.Marker) { Fill = Fill.Color; FillColor = Color; FillAlpha = Kind == Tool.Marker ? 40 : 25; }
            if (Kind == Tool.Redact) { Fill = Fill.Color; FillColor = Color.Black; FillAlpha = 100; }
            Bare = Kind != Tool.Frame; if (Shape != 2 || Bare) Shape = 0; Kind = Tool.Frame; Pts = Box(A, B); return this;
        }
    }

    /// Farben, vorgefertigte Varianten je Werkzeug und das zuletzt benutzte Aussehen.
    static class Styles
    {
        // Farben zum Einzeichnen, in allen snppr-Programmen gleich (snppr/edit.js)
        public static readonly Color Coral = Color.FromArgb(0xE2, 0x4A, 0x33), Amber = Color.FromArgb(0xFF, 0xB5, 0x2E), Grass = Color.FromArgb(0x5C, 0x9E, 0x4A), Petrol = Color.FromArgb(0x0B, 0x7F, 0x86),
            Lagoon = Color.FromArgb(0x9F, 0xD3, 0xD2), Deep = Color.FromArgb(0x04, 0x36, 0x3B), Cream = Color.FromArgb(0xFF, 0xF3, 0xDC), Black = Color.FromArgb(0, 0, 0);
        public static readonly Color[] Palette = { Coral, Amber, Grass, Petrol, Lagoon, Deep, Cream, Black };
        public static readonly string[] ColorNames = { "Koralle", "Bernstein", "Seegras", "Petrol", "Lagune", "Tiefsee", "Creme", "Schwarz" };
        // Farben bis 1.3 und was an ihre Stelle tritt
        static readonly Dictionary<int, Color> old = new Dictionary<int, Color> { { 0xD63B2F, Coral }, { 0x3FB950, Grass }, { 0x2B5FD9, Petrol }, { 0xF05CA8, Coral }, { 0xFFDD00, Amber }, { 0x1D2B2D, Deep }, { 0xFFFFFF, Cream } };
        public static readonly float[] SymbolSizes = { 32, 52, 84, 130, 200 }, Widths = { 3, 5, 8, 16, 28 }, FontSizes = { 16, 24, 36, 54, 80 }, NumberSizes = { 15, 21, 32, 48, 72 };
        public static readonly string[] SizeNames = { "klein", "mittel", "groß", "breit", "sehr breit" };
        public const float GrainWidth = 8;

        public static Note[] Presets(Tool t, float k)
        {
            Func<Color, float, Note> n = (c, w) => new Note { Kind = t, Color = c, Width = w * k, FontSize = 22 * k, Grain = GrainWidth * k };
            Func<Color, float, int, Note> raw = (c, w, r) => n(c, w).With(q => SetRough(q, r));
            Func<Fill, Color, int, Note> area = (f, c, a) => n(Coral, 5).With(q => { q.Kind = Tool.Frame; q.Bare = true; q.Fill = f; q.FillColor = c; q.FillAlpha = a; q.Blur = (int)Math.Round(20 * k); });
            switch (t)
            {
                case Tool.Arrow: return new[] { n(Coral, 5), n(Coral, 8).With(q => q.Halo = true), n(Petrol, 5).With(q => q.Shape = 1), n(Coral, 3).With(q => q.Dash = true), n(Deep, 3), raw(Coral, 8, 2) };
                case Tool.Line: return new[] { n(Coral, 5), n(Petrol, 3).With(q => q.Dash = true), n(Deep, 3), raw(Coral, 8, 2), raw(Petrol, 16, 3), raw(Amber, 28, 4) };
                case Tool.Pen: return new[] { n(Coral, 5), n(Deep, 3), raw(Petrol, 5, 1), raw(Coral, 8, 2), raw(Petrol, 16, 3), raw(Amber, 28, 4) };
                case Tool.Frame: return new[] { n(Coral, 5), n(Coral, 5).With(q => q.Shape = 2), n(Amber, 5).With(q => { q.Fill = Fill.Color; q.FillColor = Amber; q.FillAlpha = 25; }), n(Petrol, 3).With(q => q.Dash = true), n(Coral, 5).With(q => q.Halo = true), raw(Coral, 8, 2) };
                case Tool.Area: return new[] { area(Fill.Color, Black, 100), area(Fill.Blur, Black, 100), area(Fill.Pixel, Black, 100), area(Fill.Color, Amber, 40), area(Fill.Color, Lagoon, 40), area(Fill.Blur, Black, 100).With(q => q.Shape = 2) };
                case Tool.Text: return new[] { n(Coral, 4), n(Coral, 4).With(q => q.Shape = 1), n(Amber, 4).With(q => q.Shape = 1), n(Petrol, 4).With(q => q.Shape = 1), n(Coral, 4).With(q => { q.Halo = true; q.FontSize = 30 * k; }), n(Deep, 4).With(q => { q.Bold = false; q.FontSize = 18 * k; }) };
                case Tool.Number: return new[] { n(Coral, 4), n(Petrol, 4), n(Amber, 4), n(Coral, 4).With(q => q.Shape = 1), n(Petrol, 4).With(q => q.Shape = 2), n(Deep, 4).With(q => q.Shape = 2) };
                case Tool.Symbol: return new[] { n(Coral, SymbolSizes[1]).With(q => q.Text = "check") };
            }
            return new[] { n(Color.Black, 4) };
        }
        public static Note Current(Tool t, float k)
        {
            var n = Note.Load(Settings.Get("Stil." + t, "")); if (n == null || n.Kind != (t == Tool.Area ? Tool.Frame : t)) return Presets(t, k)[0];
            Color c; n = n.With(q => q.Pts = null); return old.TryGetValue(n.Color.ToArgb() & 0xFFFFFF, out c) ? n.With(q => q.Color = c) : n;
        }
        public static void Remember(Tool t, Note n) { Settings.Set("Stil." + t, n.With(q => { if (n.Kind != Tool.Symbol) q.Text = ""; q.Pts = null; q.A = q.B = Point.Empty; }).Save()); }

        // ---------- Änderungen aus der Leiste, Regeln wie editStyle in der Erweiterung ----------

        /// Der Textmarker setzt die Deckkraft auf 40 %, eine andere Strichart hebt das wieder auf.
        public static void SetRough(Note n, int r) { if (r == 4) n.Alpha = 40; else if (n.Rough == 4) n.Alpha = 100; n.Rough = r; }
        public static void SetColor(Note n, Color c) { n.Color = c; n.Bare = false; }
        /// Schwarz verdeckt immer ganz, eine frisch gewählte Farbe hebt nur hervor.
        public static void SetFill(Note n, Fill f, Color c)
        {
            if (f == Fill.None) n.Bare = false;
            else if (f == Fill.Color) { if (c.ToArgb() == Black.ToArgb()) n.FillAlpha = 100; else if (n.Fill != Fill.Color || n.FillColor.ToArgb() == Black.ToArgb()) n.FillAlpha = 40; n.FillColor = c; }
            n.Fill = f;
        }
        /// Nur die Fläche zeigen. Ohne Fläche wäre nichts mehr zu sehen, dann füllt die Konturfarbe.
        public static void SetBare(Note n) { if (n.Fill == Fill.None) { n.Fill = Fill.Color; n.FillColor = n.Color; n.FillAlpha = 40; } n.Bare = true; }
        public static void SetSize(Note n, int i, float k)
        {
            n.Bare = false;
            if (n.Kind == Tool.Text) n.FontSize = FontSizes[i] * k; else if (n.Kind == Tool.Number) n.FontSize = NumberSizes[i] * k;
            else if (n.Kind != Tool.Symbol) { n.Width = Widths[i] * k; n.Grain = GrainWidth * k; }
            else
            {
                n.Width = SymbolSizes[i] * k; if (n.A == n.B) return;
                var m = new Point((n.A.X + n.B.X) / 2, (n.A.Y + n.B.Y) / 2); int q = (int)Math.Round(n.Width / 2); n.A = new Point(m.X - q, m.Y - q); n.B = new Point(m.X + q, m.Y + q);
            }
        }
        /// Größenstufe eines Objekts oder -1.
        public static int SizeOf(Note n, float k)
        {
            var all = n.Kind == Tool.Text ? FontSizes : n.Kind == Tool.Number ? NumberSizes : n.Kind == Tool.Symbol ? SymbolSizes : Widths; float v = n.Kind == Tool.Text || n.Kind == Tool.Number ? n.FontSize : n.Kind == Tool.Symbol && n.A != n.B ? n.Rect.Width : n.Width;
            return n.Bare ? -1 : Array.FindIndex(all, q => Math.Abs(q * k - v) < (n.Kind == Tool.Symbol ? 2 : 0.6f) * k);
        }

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
