using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Snppr
{
    /// Vorgefertigte Symbole im Raster 24 x 24, dieselben Pfade wie in der Erweiterung (snppr/edit.js, EDIT_SYMBOLS).
    static class Symbols
    {
        sealed class Part { public string D; public char Fill, Pen; public float W; }
        sealed class Symbol { public string Name; public Part[] Parts; }
        // F = gewählte Farbe, G = Zeichnung darauf
        static Part Fill(string d, float edge = 0) { return new Part { D = d, Fill = 'F', Pen = edge > 0 ? 'F' : '\0', W = edge }; }
        static Part Line(string d, char pen = 'G', float w = 2.8f) { return new Part { D = d, Pen = pen, W = w }; }
        static Part Disc(string x, string y, string r, char fill = 'F') { return new Part { D = "M" + x + " " + y + "m-" + r + " 0a" + r + " " + r + " 0 1 0 " + 2 * float.Parse(r, C) + " 0a" + r + " " + r + " 0 1 0 -" + (2 * float.Parse(r, C)).ToString(C) + " 0z", Fill = fill }; }
        static Part Dot(string y) { return Disc("12", y, "1.7", 'G'); }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        static readonly Dictionary<string, Symbol> all = new Dictionary<string, Symbol>();
        static readonly List<string> names = new List<string>();
        static void Add(string id, string name, params Part[] parts) { all[id] = new Symbol { Name = name, Parts = parts }; names.Add(id); }
        static Symbols()
        {
            Func<Part> disc = () => Disc("12", "12", "11"); Func<Part[]> face = () => new[] { disc(), Disc("8.2", "9.3", "1.6", 'G'), Disc("15.8", "9.3", "1.6", 'G') };
            Add("check", "Häkchen", disc(), Line("M7 12.6l3.4 3.4L17.2 8.6"));
            Add("cross", "Falsch", disc(), Line("M8 8l8 8M16 8l-8 8"));
            Add("exclaim", "Ausrufezeichen", disc(), Line("M12 6v7.2"), Dot("17.4"));
            Add("question", "Fragezeichen", disc(), Line("M8.8 9.2a3.2 3.2 0 1 1 4.7 2.8c-1 .6-1.5 1-1.5 2"), Dot("18"));
            Add("info", "Info", disc(), Line("M12 11.2V17.6"), Dot("7"));
            Add("warning", "Warnung", Fill("M12 3 22 20.5H2z", 2.4f), Line("M12 9v5"), Dot("18"));
            Add("smile", "Lächeln", face().Concat(new[] { Line("M7.2 14c2 3.6 7.6 3.6 9.6 0") }).ToArray());
            Add("sad", "Traurig", face().Concat(new[] { Line("M7.6 17c2-3 6.8-3 8.8 0") }).ToArray());
            Add("star", "Stern", Fill("M12 1.8l3.1 6.5 7.1.9-5.2 4.9 1.3 7.1L12 17.8l-6.3 3.4L7 14.1 1.8 9.2l7.1-.9z", 1));
            Add("heart", "Herz", Fill("M12 21.5C5 16.6 1.5 13 1.5 8.6A5.6 5.6 0 0 1 12 5.9a5.6 5.6 0 0 1 10.5 2.7c0 4.4-3.5 8-10.5 12.9z"));
            Add("bolt", "Blitz", Fill("M14 1.5 4 13.8h6.6L9.4 22.5 20 9.6h-7z", 1));
            Add("flag", "Fahne", Line("M5 2v20.5", 'F', 2.4f), Fill("M6 3h14.5l-3.6 5 3.6 5H6z", 1));
            Add("bulb", "Idee", Fill("M12 1.5a7.3 7.3 0 0 0-4.2 13.3c.7.5 1 1.2 1 2h6.4c0-.8.3-1.5 1-2A7.3 7.3 0 0 0 12 1.5z"), Line("M9.3 19.2h5.4M10.5 22h3", 'F', 1.8f));
            Add("lock", "Schloss", Line("M7.5 11V7.5a4.5 4.5 0 0 1 9 0V11", 'F', 2.6f), Fill("M6.2 10.4h11.6a2.4 2.4 0 0 1 2.4 2.4v7.2a2.4 2.4 0 0 1-2.4 2.4h-11.6a2.4 2.4 0 0 1-2.4-2.4v-7.2a2.4 2.4 0 0 1 2.4-2.4z"), Line("M12 15v3", 'G', 2.6f));
            Add("zoom", "Lupe", new Part { D = Disc("10", "10", "7").D, Pen = 'F', W = 2.8f }, Line("M15.4 15.4 21.5 21.5", 'F', 3.6f));
            Add("pointer", "Mauszeiger", new Part { D = "M5 1.8v18.4l4.6-4.3 2.9 6.6 3.3-1.4-2.9-6.5h6.3z", Fill = 'F', Pen = 'G', W = 1.2f });
        }
        public static IEnumerable<string> Ids { get { return names; } }
        public static bool Known(string id) { return id != null && all.ContainsKey(id); }
        public static string NameOf(string id) { return all[id].Name; }

        public static void Paint(Graphics g, string id, RectangleF r, Color fill, Color on)
        {
            Symbol s; if (!all.TryGetValue(id ?? "", out s)) s = all["check"];
            float k = r.Width / 24;
            foreach (var part in s.Parts)
                using (var path = Parse(part.D)) using (var m = new Matrix(k, 0, 0, k, r.X, r.Y))
                {
                    path.Transform(m);
                    if (part.Fill != 0) using (var b = new SolidBrush(part.Fill == 'F' ? fill : on)) g.FillPath(b, path);
                    if (part.Pen != 0) using (var p = new Pen(part.Pen == 'F' ? fill : on, part.W * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawPath(p, path);
                }
        }

        // ---------- kleine Auswahl der SVG-Pfadsprache: M L H V C A Z, groß und klein ----------

        static readonly Regex token = new Regex(@"[a-zA-Z]|-?(?:\d+\.?\d*|\.\d+)");
        public static GraphicsPath Parse(string d)
        {
            var t = token.Matches(d).Cast<Match>().Select(m => m.Value).ToArray(); int i = 0; char cmd = 'M';
            var path = new GraphicsPath(FillMode.Winding); float x = 0, y = 0, sx = 0, sy = 0; Func<float> num = () => float.Parse(t[i++], C);
            while (i < t.Length)
            {
                if (char.IsLetter(t[i][0])) cmd = t[i++][0];
                bool rel = char.IsLower(cmd); float ox = rel ? x : 0, oy = rel ? y : 0, nx = x, ny = y;
                switch (char.ToUpperInvariant(cmd))
                {
                    case 'M': x = sx = ox + num(); y = sy = oy + num(); path.StartFigure(); cmd = rel ? 'l' : 'L'; continue;
                    case 'Z': path.CloseFigure(); x = sx; y = sy; continue;
                    case 'L': nx = ox + num(); ny = oy + num(); path.AddLine(x, y, nx, ny); break;
                    case 'H': nx = ox + num(); path.AddLine(x, y, nx, y); break;
                    case 'V': ny = oy + num(); path.AddLine(x, y, x, ny); break;
                    case 'C': { float a = ox + num(), b = oy + num(), c = ox + num(), e = oy + num(); nx = ox + num(); ny = oy + num(); path.AddBezier(x, y, a, b, c, e, nx, ny); break; }
                    case 'A': { float r = num(); num(); num(); bool large = num() != 0, sweep = num() != 0; nx = ox + num(); ny = oy + num(); Arc(path, x, y, nx, ny, r, large, sweep); break; }
                    default: throw new FormatException(d);
                }
                x = nx; y = ny;
            }
            return path;
        }
        static void Arc(GraphicsPath path, double x1, double y1, double x2, double y2, double r, bool large, bool sweep)
        {
            // Kreisbogen aus Endpunkten; ovale Bögen kommen in den Symbolen nicht vor.
            double hx = (x1 - x2) / 2, hy = (y1 - y2) / 2, q = hx * hx + hy * hy; r = Math.Max(r, Math.Sqrt(q));
            double f = Math.Sqrt(Math.Max(0, (r * r - q) / q)) * (large == sweep ? -1 : 1), cx = f * hy + (x1 + x2) / 2, cy = -f * hx + (y1 + y2) / 2;
            double a = Math.Atan2(y1 - cy, x1 - cx), da = Math.Atan2(y2 - cy, x2 - cx) - a;
            if (sweep && da < 0) da += 2 * Math.PI; if (!sweep && da > 0) da -= 2 * Math.PI;
            path.AddArc((float)(cx - r), (float)(cy - r), (float)(2 * r), (float)(2 * r), (float)(a * 180 / Math.PI), (float)(da * 180 / Math.PI));
        }
    }
}
