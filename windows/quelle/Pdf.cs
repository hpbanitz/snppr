using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Snppr
{
    static class ImageOut
    {
        public static void Jpeg(Image img, Stream s, long quality)
        {
            var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using (var p = new EncoderParameters(1))
            {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                img.Save(s, enc, p);
            }
        }

        /// PDF ohne Fremdbibliothek: jede Seite ist ein JPEG. a4 = auf A4-Seiten verteilt, sonst eine lange Seite.
        public static void Pdf(Bitmap img, string file, bool a4)
        {
            var c = CultureInfo.InvariantCulture;
            using (var f = File.Create(file))
            {
                var offs = new List<long>();
                Action<string> w = t => { var b = Encoding.ASCII.GetBytes(t); f.Write(b, 0, b.Length); };
                Action begin = () => { offs.Add(f.Position); w(offs.Count + " 0 obj\n"); };

                const double A4W = 595.28, A4H = 841.89, M = 28;
                int slice = a4 ? Math.Max(1, (int)((A4H - 2 * M) * img.Width / (A4W - 2 * M))) : img.Height;
                int pages = (img.Height + slice - 1) / slice;

                w("%PDF-1.4\n%\u003f\u003f\n");
                begin(); w("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                begin(); w("<< /Type /Pages /Count " + pages + " /Kids [" + string.Join(" ", Enumerable.Range(0, pages).Select(i => (3 + i * 3) + " 0 R")) + "] >>\nendobj\n");
                for (int i = 0; i < pages; i++)
                {
                    int y = i * slice, h = Math.Min(slice, img.Height - y);
                    double pw, ph, iw, ih, ix, iy;
                    if (a4) { pw = A4W; ph = A4H; iw = A4W - 2 * M; ih = iw * h / img.Width; ix = M; iy = A4H - M - ih; }
                    else
                    {
                        double k = Math.Min(0.75, 14400.0 / Math.Max(img.Width, img.Height));
                        pw = iw = img.Width * k; ph = ih = h * k; ix = iy = 0;
                    }
                    int page = 3 + i * 3;
                    begin(); w(string.Format(c, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.##} {1:0.##}] /Contents {2} 0 R /Resources << /XObject << /B {3} 0 R >> >> >>\nendobj\n", pw, ph, page + 1, page + 2));
                    string cs = string.Format(c, "q {0:0.###} 0 0 {1:0.###} {2:0.###} {3:0.###} cm /B Do Q", iw, ih, ix, iy);
                    begin(); w("<< /Length " + cs.Length + " >>\nstream\n" + cs + "\nendstream\nendobj\n");
                    byte[] jpg;
                    using (var part = a4 ? Part(img, y, h) : null)
                    using (var ms = new MemoryStream()) { Jpeg(part ?? img, ms, 92); jpg = ms.ToArray(); }
                    begin(); w("<< /Type /XObject /Subtype /Image /Width " + img.Width + " /Height " + h + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n");
                    f.Write(jpg, 0, jpg.Length); w("\nendstream\nendobj\n");
                }
                long xref = f.Position;
                w("xref\n0 " + (offs.Count + 1) + "\n0000000000 65535 f \n");
                foreach (long o in offs) w(o.ToString("0000000000") + " 00000 n \n");
                w("trailer\n<< /Size " + (offs.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            }
        }

        public static Bitmap Part(Bitmap src, int y, int h) { return Crop(src, new Rectangle(0, y, src.Width, h)); }

        /// Zeilenweise kopiert, weil GDI+ bei sehr hohen Bildern ungenau zeichnet.
        public static Bitmap Crop(Bitmap src, Rectangle r)
        {
            var dst = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
            var a = src.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var b = dst.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int i = 0; i < r.Height; i++)
                Native.CopyMemory(new IntPtr(b.Scan0.ToInt64() + (long)i * b.Stride), new IntPtr(a.Scan0.ToInt64() + (long)i * a.Stride), (IntPtr)(r.Width * 4));
            src.UnlockBits(a); dst.UnlockBits(b);
            return dst;
        }
    }
}
