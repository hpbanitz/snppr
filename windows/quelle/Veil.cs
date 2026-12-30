using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace Snppr
{
    /// Verwischte und verpixelte Flächen wie editBlur in der Erweiterung: Ins Bild kommen nur Mittelwerte eines groben,
    /// am Bild ausgerichteten Rasters, danach weich oder als Kästchen vergrößert.
    static class Veil
    {
        sealed class Patch { public Bitmap Src, Img; public Rectangle Cells; public int N; public bool Squares; }
        static readonly List<Patch> cache = new List<Patch>();
        const int Fine = 4;

        public static void Paint(Graphics g, GraphicsPath path, Bitmap src, int n, bool squares)
        {
            // Die graue Fläche darunter verdeckt das Original auch dann, wenn die Mittelwerte einmal nicht gezeichnet würden.
            using (var b = new SolidBrush(Color.FromArgb(0x8A, 0x8F, 0x94))) g.FillPath(b, path);
            if (src == null) return;
            var r = path.GetBounds(); n = Math.Max(2, n);
            int x0 = Math.Max(0, (int)Math.Floor(r.Left / n) - 1), y0 = Math.Max(0, (int)Math.Floor(r.Top / n) - 1);
            int x1 = Math.Min((src.Width + n - 1) / n, (int)Math.Ceiling(r.Right / n) + 1), y1 = Math.Min((src.Height + n - 1) / n, (int)Math.Ceiling(r.Bottom / n) + 1);
            if (x1 <= x0 || y1 <= y0) return;
            var p = Get(src, Rectangle.FromLTRB(x0, y0, x1, y1), n, squares); if (squares) { Squares(g, path, p, n); return; }
            float k = (float)n / Fine; var st = g.Save(); g.InterpolationMode = InterpolationMode.Bilinear;
            using (var b = new TextureBrush(p.Img, WrapMode.TileFlipXY)) using (var m = new Matrix(k, 0, 0, k, x0 * n, y0 * n)) { b.Transform = m; g.FillPath(b, path); }
            g.Restore(st);
        }
        /// Ein Füllmuster vergrößert GDI+ immer weich. Deshalb werden die Kästchen ausgeschrieben, in Streifen, damit auch lange Aufnahmen wenig Speicher brauchen.
        static void Squares(Graphics g, GraphicsPath path, Patch p, int n)
        {
            int rows = Math.Max(1, 480 / n), w = p.Cells.Width * n; var see = g.VisibleClipBounds; var line = new int[w];
            for (int from = 0; from < p.Cells.Height; from += rows)
            {
                int many = Math.Min(rows, p.Cells.Height - from); var band = new Rectangle(p.Cells.X * n, (p.Cells.Y + from) * n, w, many * n); if (!see.IntersectsWith(band)) continue;
                using (var b = new Bitmap(w, band.Height, PixelFormat.Format32bppPArgb))
                {
                    var d = b.LockBits(new Rectangle(0, 0, w, band.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    for (int y = 0; y < many; y++)
                    {
                        for (int x = 0; x < p.Cells.Width; x++) { int c = p.Img.GetPixel(x, from + y).ToArgb(); for (int i = 0; i < n; i++) line[x * n + i] = c; }
                        for (int i = 0; i < n; i++) Marshal.Copy(line, 0, new IntPtr(d.Scan0.ToInt64() + (long)(y * n + i) * d.Stride), w);
                    }
                    b.UnlockBits(d); var st = g.Save(); g.SetClip(band, CombineMode.Intersect);
                    using (var t = new TextureBrush(b, WrapMode.TileFlipXY)) { t.TranslateTransform(band.X, band.Y); g.FillPath(t, path); }
                    g.Restore(st);
                }
            }
        }
        /// Beim Schließen eines Bildes: was zu ihm gehört, wird nicht mehr gebraucht.
        public static void Forget(Bitmap src) { foreach (var p in cache.Where(q => q.Src == src).ToList()) { p.Img.Dispose(); cache.Remove(p); } }

        static Patch Get(Bitmap src, Rectangle cells, int n, bool squares)
        {
            var p = cache.Find(q => q.Src == src && q.Cells == cells && q.N == n && q.Squares == squares); if (p != null) return p;
            if (cache.Count >= 30) { cache[0].Img.Dispose(); cache.RemoveAt(0); }
            var mean = Means(src, cells, n); int w = cells.Width, h = cells.Height;
            p = new Patch { Src = src, Cells = cells, N = n, Squares = squares, Img = squares ? Make(w, h, (x, y, c) => mean[(y * w + x) * 3 + c]) : Make(w * Fine, h * Fine, (x, y, c) =>
            {
                float u = Math.Max(0, Math.Min(w - 1, (x + 0.5f) / Fine - 0.5f)), v = Math.Max(0, Math.Min(h - 1, (y + 0.5f) / Fine - 0.5f)); int ix = (int)u, iy = (int)v, jx = Math.Min(w - 1, ix + 1), jy = Math.Min(h - 1, iy + 1); u -= ix; v -= iy;
                return (mean[(iy * w + ix) * 3 + c] * (1 - u) + mean[(iy * w + jx) * 3 + c] * u) * (1 - v) + (mean[(jy * w + ix) * 3 + c] * (1 - u) + mean[(jy * w + jx) * 3 + c] * u) * v;
            }) };
            cache.Add(p); return p;
        }
        static float[] Means(Bitmap src, Rectangle cells, int n)
        {
            var r = Rectangle.Intersect(new Rectangle(cells.X * n, cells.Y * n, cells.Width * n, cells.Height * n), new Rectangle(0, 0, src.Width, src.Height));
            var o = new float[cells.Width * cells.Height * 3]; var line = new int[r.Width]; var sum = new long[cells.Width * 3];
            var d = src.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int cy = 0; cy < cells.Height; cy++)
                {
                    Array.Clear(sum, 0, sum.Length); int from = cy * n, to = Math.Min(r.Height, from + n);
                    for (int y = from; y < to; y++)
                    {
                        Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), line, 0, r.Width);
                        for (int x = 0, i = 0, left = n; x < line.Length; x++) { int v = line[x]; sum[i] += v & 255; sum[i + 1] += (v >> 8) & 255; sum[i + 2] += (v >> 16) & 255; if (--left == 0) { left = n; i += 3; } }
                    }
                    for (int cx = 0; cx < cells.Width; cx++) { float many = (to - from) * (float)(Math.Min(r.Width, (cx + 1) * n) - cx * n); for (int c = 0; c < 3; c++) o[(cy * cells.Width + cx) * 3 + c] = sum[cx * 3 + c] / many; }
                }
            }
            finally { src.UnlockBits(d); }
            return o;
        }
        static Bitmap Make(int w, int h, Func<int, int, int, float> at)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb); var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb); var line = new int[w];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) line[x] = unchecked((int)0xFF000000) | (int)(at(x, y, 2) + 0.5f) << 16 | (int)(at(x, y, 1) + 0.5f) << 8 | (int)(at(x, y, 0) + 0.5f);
                Marshal.Copy(line, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w);
            }
            b.UnlockBits(d); return b;
        }
    }
}
