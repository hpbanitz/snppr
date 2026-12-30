using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Snppr
{
    /// Raue und durchscheinende Objekte: Rauschen verschiebt den Rand und reißt ab Stufe 2 Löcher hinein, wie editRoughen in der Erweiterung.
    /// Gerechnet wird in Bildpunkten des Bildes und in kleinen Kacheln, damit Anzeige und Datei gleich aussehen
    /// und auch ein Rahmen um eine sehr lange Aufnahme wenig Speicher braucht.
    sealed class Rough
    {
        public static readonly string[] Names = { "Vollstrich", "Leicht rau", "Wachsstift", "Kreide", "Textmarker" };
        const int T = 128, B = 8;
        readonly HashSet<Point> wanted = new HashSet<Point>();
        readonly Dictionary<Point, int[]> done = new Dictionary<Point, int[]>();
        readonly Action<Graphics> stroke; readonly Point origin; readonly float unit, alpha; readonly int level;

        /// stroke zeichnet den glatten Strich in Bildkoordinaten, origin ist sein Anker: Beim Verschieben wandert die Körnung mit.
        /// unit: Maß für Korn und Versatz. alpha: Deckkraft des ganzen Objekts, gleichmäßig auch wo es sich kreuzt.
        public Rough(int level, float alpha, float width, float unit, float reach, Point origin, IEnumerable<PointF[]> spine, Action<Graphics> stroke)
        {
            this.level = level < 0 || level > 3 ? 0 : level; this.alpha = alpha; this.unit = unit; this.origin = origin; this.stroke = stroke;
            reach += width + T / 4;
            foreach (var line in spine)
                for (int i = 0; i < line.Length; i++)
                {
                    PointF a = line[Math.Max(0, i - 1)], b = line[i]; int n = 1 + (int)(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) / (T / 2));
                    for (int j = 0; j <= n; j++)
                    {
                        float x = a.X + (b.X - a.X) * j / n - origin.X, y = a.Y + (b.Y - a.Y) * j / n - origin.Y;
                        for (int ty = Floor(y - reach); ty <= Floor(y + reach); ty++) for (int tx = Floor(x - reach); tx <= Floor(x + reach); tx++) wanted.Add(new Point(tx, ty));
                    }
                }
        }
        static int Floor(float v) { return (int)Math.Floor(v / T); }

        /// at: heutige Lage des Ankers.
        public void Draw(Graphics g, Point at)
        {
            var clip = Rectangle.Ceiling(g.VisibleClipBounds); clip.Inflate(2, 2); clip.Offset(-at.X, -at.Y);
            var see = new List<Point>(); int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            foreach (var t in wanted)
            {
                if (!clip.IntersectsWith(new Rectangle(t.X * T, t.Y * T, T, T)) || Tile(t) == null) continue;
                see.Add(t); x0 = Math.Min(x0, t.X); y0 = Math.Min(y0, t.Y); x1 = Math.Max(x1, t.X); y1 = Math.Max(y1, t.Y);
            }
            if (see.Count == 0) return;
            float zoom; using (var m = g.Transform) zoom = m.Elements[0];
            var st = g.Save(); g.PixelOffsetMode = PixelOffsetMode.Half;
            if (Math.Abs(zoom - 1) < 0.0001f)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                foreach (var t in see) Blit(g, new Rectangle(t.X * T, t.Y * T, T, T), new[] { t }, at);
            }
            else
            {
                // Verkleinert oder vergrößert in einem Stück, sonst wären die Kachelgrenzen zu sehen.
                g.InterpolationMode = zoom < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.Bilinear;
                int rows = Math.Max(1, 24000000 / (T * T) / (x1 - x0 + 1));
                for (int y = y0; y <= y1; y += rows)
                {
                    int last = Math.Min(y1, y + rows - 1); var part = see.FindAll(t => t.Y >= y && t.Y <= last);
                    if (part.Count > 0) Blit(g, new Rectangle(x0 * T, y * T, (x1 - x0 + 1) * T, (last - y + 1) * T), part, at);
                }
            }
            g.Restore(st);
        }
        void Blit(Graphics g, Rectangle r, IEnumerable<Point> tiles, Point at)
        {
            using (var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb))
            {
                var d = b.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                foreach (var t in tiles) { var px = Tile(t); int dx = t.X * T - r.X, dy = t.Y * T - r.Y; for (int y = 0; y < T; y++) Marshal.Copy(px, y * T, new IntPtr(d.Scan0.ToInt64() + (long)(dy + y) * d.Stride + dx * 4), T); }
                b.UnlockBits(d);
                g.DrawImage(b, new Rectangle(r.X + at.X, r.Y + at.Y, r.Width, r.Height), new Rectangle(0, 0, r.Width, r.Height), GraphicsUnit.Pixel);
            }
        }

        int[] Tile(Point t) { int[] px; if (!done.TryGetValue(t, out px)) done[t] = px = Fade(Make(t)); return px; }
        int[] Fade(int[] px)
        {
            if (px != null && alpha < 1) for (int i = 0; i < px.Length; i++) { int v = px[i], o = 0; if (v == 0) continue; for (int sh = 0; sh < 32; sh += 8) o |= (int)(((v >> sh) & 255) * alpha + 0.5f) << sh; px[i] = o; }
            return px;
        }
        int[] Make(Point t)
        {
            float shift = unit * new[] { 0, 0.35f, 0.4f, 0.5f, 0 }[level], f1 = new[] { 0, 0.7f, 1, 1.3f, 0 }[level] / unit, f2 = 2.6f / unit, less = level == 2 ? 3.1f : 4.2f;
            int m = (int)Math.Ceiling(unit) + B, n = T + 2 * m; var src = new int[n * n];
            using (var b = new Bitmap(n, n, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TranslateTransform(m - t.X * T - origin.X, m - t.Y * T - origin.Y); stroke(g); }
                var d = b.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); for (int y = 0; y < n; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), src, y * n, n); b.UnlockBits(d);
            }
            if (level == 0)
            {
                var see = new int[T * T]; bool some = false;
                for (int y = 0; y < T; y++) for (int x = 0; x < T; x++) { int v = src[(y + m) * n + x + m]; if (v != 0) some = true; see[y * T + x] = v; }
                return some ? see : null;
            }
            // Felder ohne Strich in Reichweite überspringen
            int cells = n / B + 1; var used = new bool[cells, cells]; bool any = false;
            for (int y = 0, i = 0; y < n; y++) for (int x = 0; x < n; x++, i++) if (src[i] != 0) { used[x / B, y / B] = true; any = true; }
            if (!any) return null;
            var dst = new int[T * T]; int far = m / B + 1; any = false;
            for (int by = 0; by < T; by += B) for (int bx = 0; bx < T; bx += B)
            {
                bool near = false; int cx = (bx + m) / B, cy = (by + m) / B;
                for (int y = Math.Max(0, cy - far); y <= Math.Min(cells - 1, cy + far) && !near; y++) for (int x = Math.Max(0, cx - far); x <= Math.Min(cells - 1, cx + far); x++) if (used[x, y]) { near = true; break; }
                if (!near) continue;
                for (int y = by; y < by + B; y++) for (int x = bx; x < bx + B; x++)
                {
                    float wx = t.X * T + x + 0.5f, wy = t.Y * T + y + 0.5f;
                    float dx = 2 * shift * Clamp(Noise(wx * f1, wy * f1, 0)), dy = 2 * shift * Clamp(Noise(wx * f1, wy * f1, 1));
                    float a = 1; if (level > 1) { a = 9 * (Noise(wx * f2, wy * f2, 2) + 1) / 2 - less; if (a <= 0) continue; if (a > 1) a = 1; }
                    int v = Sample(src, n, x + m + dx, y + m + dy, a); dst[y * T + x] = v; if (v != 0) any = true;
                }
            }
            return any ? dst : null;
        }
        static float Clamp(float v) { return v < -0.5f ? -0.5f : v > 0.5f ? 0.5f : v; }
        static int Sample(int[] s, int n, float x, float y, float k)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); if (ix < 0 || iy < 0 || ix >= n - 1 || iy >= n - 1) return 0;
            float u = x - ix, v = y - iy; int i = iy * n + ix, p = s[i], q = s[i + 1], r = s[i + n], w = s[i + n + 1]; if ((p | q | r | w) == 0) return 0;
            float a = (1 - u) * (1 - v) * k, b = u * (1 - v) * k, c = (1 - u) * v * k, d = u * v * k; int o = 0;
            for (int sh = 0; sh < 32; sh += 8) o |= (int)(((p >> sh) & 255) * a + ((q >> sh) & 255) * b + ((r >> sh) & 255) * c + ((w >> sh) & 255) * d + 0.5f) << sh;
            return o;
        }

        // Perlin-Rauschen mit zwei Oktaven, wie feTurbulence type="fractalNoise"; Mittelwert 0
        static readonly byte[] perm = new byte[512]; static readonly float[] gx = new float[768], gy = new float[768];
        static Rough()
        {
            var rnd = new Random(3); var p = new byte[256]; for (int i = 0; i < 256; i++) p[i] = (byte)i;
            for (int i = 255; i > 0; i--) { int j = rnd.Next(i + 1); byte h = p[i]; p[i] = p[j]; p[j] = h; }
            for (int i = 0; i < 512; i++) perm[i] = p[i & 255];
            for (int i = 0; i < 768; i++) { double a = rnd.NextDouble() * 2 * Math.PI; gx[i] = (float)Math.Cos(a); gy[i] = (float)Math.Sin(a); }
        }
        static float Noise(float x, float y, int ch) { return Perlin(x, y, ch * 256) + Perlin(2 * x, 2 * y, ch * 256) / 2; }
        static float Perlin(float x, float y, int ch)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); float u = x - ix, v = y - iy; ix &= 255; iy &= 255;
            int a = perm[ix] + iy, b = perm[(ix + 1) & 255] + iy, p = ch + perm[a], q = ch + perm[b], r = ch + perm[a + 1], s = ch + perm[b + 1];
            float su = u * u * (3 - 2 * u), sv = v * v * (3 - 2 * v);
            float t = gx[p] * u + gy[p] * v; t += su * (gx[q] * (u - 1) + gy[q] * v - t);
            float w = gx[r] * u + gy[r] * (v - 1); w += su * (gx[s] * (u - 1) + gy[s] * (v - 1) - w);
            return t + sv * (w - t);
        }
    }
}
