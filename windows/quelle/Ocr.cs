using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Snppr
{
    /// Texterkennung von Windows 10 und 11. Läuft nur auf diesem Rechner.
    static class Ocr
    {
        const string Missing = "In Windows ist keine Texterkennung installiert. So geht es: Windows-Einstellungen, „Zeit und Sprache“, „Sprache“, bei Deutsch die Sprachoptionen öffnen und „Optische Zeichenerkennung“ oder „Einfache Eingabe“ installieren.";
        public sealed class Unavailable : Exception { public Unavailable(string m) : base(m) { } }

        /// Liest den Text eines Bildes. Wirft Unavailable, wenn Windows das nicht kann.
        public static string Read(Bitmap b)
        {
            // Unter Windows 7 und 8 gibt es die Bausteine nicht; das zeigt sich erst beim Betreten von Run.
            try { return Run(b); }
            catch (TypeLoadException) { throw new Unavailable("Die Texterkennung gibt es erst ab Windows 10."); }
            catch (System.IO.FileNotFoundException) { throw new Unavailable("Die Texterkennung gibt es erst ab Windows 10."); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string[] Languages() { return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToArray(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static string Run(Bitmap b)
        {
            var e = OcrEngine.TryCreateFromUserProfileLanguages();
            if (e == null) { var any = OcrEngine.AvailableRecognizerLanguages.OrderBy(l => l.LanguageTag.StartsWith("de") ? 0 : 1).FirstOrDefault(); if (any != null) e = OcrEngine.TryCreateFromLanguage(any); }
            if (e == null) throw new Unavailable(Missing);
            return string.Join("\r\n", Best(Lines(e, b, First), Lines(e, b, Second)).ToArray());
        }

        /// Bildschirmschrift ist klein und wird zum Lesen vergrößert. Kommas und Punkte gehen je nach Vergrößerung verloren,
        /// deshalb zwei Durchgänge; bei fast gleicher Zeile gilt die mit mehr Zeichen.
        internal static float First = 2, Second = 3;
        internal sealed class Line { public string Text; public RectangleF At; }

        internal static List<string> Best(List<Line> a, List<Line> b)
        {
            return a.Select(x =>
            {
                Func<Line, int> size = q => q.Text.Count(c => !char.IsWhiteSpace(c));
                var y = b.Where(q => { var i = RectangleF.Intersect(q.At, x.At); return i.Width > 0.9f * Math.Max(q.At.Width, x.At.Width) && i.Height > 0.5f * x.At.Height; }).OrderByDescending(size).FirstOrDefault();
                return y != null && size(y) > size(x) && size(y) <= size(x) + 3 ? y.Text : x.Text;
            }).ToList();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static List<Line> Lines(OcrEngine e, Bitmap b, float zoom)
        {
            // Hohe Bilder in Streifen.
            int max = (int)OcrEngine.MaxImageDimension; float z = Math.Min(zoom, (float)(max - 2 * Pad) / b.Width); int strip = Math.Max(1, (int)(Math.Min(max, 4000) / z)); var all = new List<Line>();
            for (int y = 0; y < b.Height;)
            {
                int h = b.Height - y; if (h > strip) h = Quiet(b, y + strip * 3 / 4, y + strip) - y;
                using (var part = Scaled(b, y, h, z))
                {
                    var d = part.LockBits(new Rectangle(0, 0, part.Width, part.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var raw = new byte[d.Stride * d.Height];
                    try { Marshal.Copy(d.Scan0, raw, 0, raw.Length); } finally { part.UnlockBits(d); }
                    for (int i = 3; i < raw.Length; i += 4) raw[i] = 255;
                    using (var s = SoftwareBitmap.CreateCopyFromBuffer(raw.AsBuffer(), BitmapPixelFormat.Bgra8, part.Width, part.Height, BitmapAlphaMode.Premultiplied))
                        foreach (var line in e.RecognizeAsync(s).AsTask().Result.Lines)
                        {
                            var w = line.Words.Select(q => q.BoundingRect).ToArray(); if (w.Length == 0) continue;
                            float l = (float)w.Min(q => q.Left), t = (float)w.Min(q => q.Top), r = (float)w.Max(q => q.Right), u = (float)w.Max(q => q.Bottom);
                            all.Add(new Line { Text = line.Text, At = RectangleF.FromLTRB((l - Pad) / z, (t - Pad) / z + y, (r - Pad) / z, (u - Pad) / z + y) });
                        }
                }
                y += h;
            }
            return all;
        }

        const int Pad = 24;       // schmaler Rand, sonst übersieht die Erkennung Schrift direkt an der Kante
        static Bitmap Scaled(Bitmap b, int y, int h, float z)
        {
            var r = new Bitmap((int)(b.Width * z) + 2 * Pad, (int)(h * z) + 2 * Pad, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(r)) using (var ia = new ImageAttributes())
            {
                g.Clear(b.GetPixel(0, y)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(b, new Rectangle(Pad, Pad, r.Width - 2 * Pad, r.Height - 2 * Pad), 0, y, b.Width, h, GraphicsUnit.Pixel, ia);
            }
            return r;
        }

        /// Ruhigste Zeile im Bereich, damit kein Text zerschnitten wird.
        static int Quiet(Bitmap b, int from, int to)
        {
            int best = to; long low = long.MaxValue;
            using (var part = ImageOut.Part(b, from, to - from))
            {
                var d = part.LockBits(new Rectangle(0, 0, part.Width, part.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var row = new int[part.Width];
                try
                {
                    for (int y = part.Height - 1; y >= 0; y--)
                    {
                        Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length); long sum = 0;
                        for (int x = 1; x < row.Length; x++) sum += Math.Abs((row[x] >> 8 & 255) - (row[x - 1] >> 8 & 255));
                        if (sum < low) { low = sum; best = from + y; if (sum == 0) break; }
                    }
                }
                finally { part.UnlockBits(d); }
            }
            return Math.Max(from + 1, best);
        }

        /// Liest im Hintergrund, legt den Text in die Zwischenablage und zeigt ihn. Gibt das Bild danach frei.
        public static void Copy(Bitmap b, Action<Action> ui)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string text = null, problem = null;
                try { using (b) text = Read(b); }
                catch (Unavailable x) { problem = x.Message; }
                catch (AggregateException x) { problem = "Die Texterkennung ist fehlgeschlagen: " + x.GetBaseException().Message; }
                catch (COMException x) { problem = "Die Texterkennung ist fehlgeschlagen: " + x.Message; }
                catch (OutOfMemoryException) { problem = "Das Bild ist zu groß für die Texterkennung."; }
                if (problem == null && text == "") problem = "In diesem Ausschnitt wurde kein Text gefunden.";
                ui(() =>
                {
                    if (problem == null) try { Clipboard.SetDataObject(text, true, 10, 60); } catch (ExternalException) { problem = "Die Zwischenablage ist gerade von einem anderen Programm belegt. Der Text steht unten."; }
                    new TextForm(text, problem).Show();
                });
            });
        }
    }

    /// Zeigt den erkannten Text zum Prüfen. Verschwindet von selbst, wenn man sich nicht darum kümmert.
    sealed class TextForm : ScaledForm
    {
        readonly string text, problem; readonly System.Windows.Forms.Timer gone = new System.Windows.Forms.Timer { Interval = 250 }; int left = 32;
        public TextForm(string t, string p)
        {
            text = t; problem = p; Text = p == null ? "snppr – Text kopiert" : "snppr – Text kopieren"; TopMost = true; MaximizeBox = MinimizeBox = false; FormBorderStyle = FormBorderStyle.FixedSingle;
            gone.Tick += (s, e) => { if (Bounds.Contains(Cursor.Position) || ContainsFocus) { gone.Stop(); return; } if (--left <= 0) Close(); };
            if (p == null) gone.Start();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void Build()
        {
            int w = S(400), p = S(14), y = S(12);
            string head = problem ?? "In der Zwischenablage, mit Strg+V einfügen. Einzelne Zeichen können falsch gelesen sein.";
            using (var f = Theme.Ui(K, 12))
            {
                int h = TextRenderer.MeasureText(head, f, new Size(w - 2 * p, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + S(4);
                Lab(head, p, y, w - 2 * p, h, 12, false, problem == null ? Theme.Muted : Theme.Text); y += h + S(6);
            }
            if (!string.IsNullOrEmpty(text))
            {
                Controls.Add(new TextBox { Multiline = true, ReadOnly = true, Text = text, Left = p, Top = y, Width = w - 2 * p, Height = S(150), ScrollBars = ScrollBars.Vertical, Font = Theme.Ui(K, 13), BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Erkannter Text", TabStop = false });
                y += S(160);
            }
            var b = Btn(this, "Schließen", null, FlatButton.Look.Primary, 0, y, 0, S(32), Close); b.Left = w - p - b.Width;
            ClientSize = new Size(w, y + S(44));
            var a = Screen.FromPoint(Cursor.Position).WorkingArea; Location = new Point(a.Right - Width - S(12), a.Bottom - Height - S(12));
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref m, k); }
        protected override void OnFormClosed(FormClosedEventArgs e) { gone.Dispose(); base.OnFormClosed(e); }
    }
}
