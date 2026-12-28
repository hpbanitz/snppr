using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace Snppr
{
    /// Lange Aufnahme: scrollt einen Bildschirmausschnitt mit dem Mausrad und setzt die Abzüge zusammen.
    sealed class ScrollCapture
    {
        public const int MaxHeight = 60000;
        public const long MaxPixels = 100L * 1000 * 1000;

        public string Notice;              // Hinweis für die Vorschau, wenn etwas nicht vollständig ist
        public Action<int> Progress;       // bisherige Höhe
        volatile bool stop;
        readonly Rectangle area;
        Grabber grab;

        public ScrollCapture(Rectangle area) { this.area = area; }
        public void Stop() { stop = true; }

        bool Stopped()
        {
            if ((Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) stop = true;
            return stop;
        }

        static void Wheel(int notches) { Native.mouse_event(0x0800, 0, 0, notches * 120, IntPtr.Zero); }

        int[] Shot() { grab.Grab(area.X, area.Y, area.Width, area.Height, false); return grab.ToArray(); }

        /// Wartet, bis sich das Bild nicht mehr bewegt, höchstens anderthalb Sekunden.
        int[] Settled(int firstWait)
        {
            Thread.Sleep(firstWait);
            int[] a = Shot(); var sw = Stopwatch.StartNew(); int calm = 0;
            while (sw.ElapsedMilliseconds < 1500)
            {
                Thread.Sleep(45);
                int[] b = Shot();
                calm = Differs(a, b) ? 0 : calm + 1;
                a = b;
                if (calm >= 2) break;
            }
            return a;
        }

        /// Kleine Änderungen (blinkende Schreibmarke, Fortschrittsanzeige) gelten als ruhig.
        static bool Differs(int[] a, int[] b)
        {
            int n = 0, limit = a.Length / 7 / 200;
            for (int i = 0; i < a.Length; i += 7) if (a[i] != b[i] && ++n > limit) return true;
            return false;
        }

        public Bitmap Run(Point pointer, bool fromTop)
        {
            Native.POINT before; Native.GetCursorPos(out before);
            using (grab = new Grabber(area.Width, area.Height))
            {
                try
                {
                    // Zeiger ins obere Viertel: neue Streifen kommen von unten und bleiben frei von Hover-Effekten.
                    int px = Math.Max(area.Left + 2, Math.Min(area.Right - 3, pointer.X));
                    Native.SetCursorPos(px, area.Top + area.Height / 4);
                    Thread.Sleep(120);

                    int[] cur = Settled(60);
                    if (fromTop)
                    {
                        var sw = Stopwatch.StartNew();
                        while (!Stopped() && sw.ElapsedMilliseconds < 20000)
                        {
                            Wheel(15);
                            int[] n = Settled(90);
                            if (!Differs(cur, n)) { cur = n; break; }
                            cur = n;
                        }
                    }

                    var st = new Stitcher(area.Width, area.Height, cur);
                    int notches = 1, idle = 0; double perNotch = 0;
                    while (!Stopped())
                    {
                        Wheel(-notches);
                        var r = st.Add(Settled(90), (int)(notches * perNotch));
                        if (r == Stitcher.Result.NoMatch && notches > 1)
                        {
                            // zu weit gescrollt: halb zurück und noch einmal vergleichen
                            int back = notches - Math.Max(1, notches / 3);
                            Wheel(back); notches -= back;
                            r = st.Add(Settled(120), (int)(notches * perNotch));
                        }
                        if (r == Stitcher.Result.NoMatch)
                        {
                            if (st.Height > area.Height)
                                Notice = "Die Aufnahme endet hier, weil der nächste Abschnitt nicht zum vorigen passte.";
                            else Notice = "Der Inhalt ließ sich beim Scrollen nicht zusammensetzen. Zu sehen ist nur der sichtbare Ausschnitt.";
                            break;
                        }
                        if (r == Stitcher.Result.NoMove)
                        {
                            if (++idle >= 2)
                            {
                                if (st.Blank) Notice = "Die Aufnahme endet auf einer leeren Fläche. Falls darunter noch etwas kommt, dort mit Umschalt+Klick eine zweite Aufnahme beginnen.";
                                break;
                            }
                            Thread.Sleep(350);         // nachladende Inhalte abwarten
                            continue;
                        }
                        idle = 0;
                        if (Progress != null) Progress(st.Height);
                        if (st.Height >= MaxHeight || (long)st.Height * area.Width >= MaxPixels)
                        {
                            Notice = "Die Aufnahme endet hier, weil die größte Bildhöhe erreicht ist.";
                            break;
                        }
                        double now = (double)st.LastShift / notches;
                        if (now > perNotch) perNotch = now;      // am Seitenende ist der letzte Schritt kürzer
                        notches = Math.Max(1, Math.Min(30, (int)(st.Usable * 0.6 / Math.Max(1, perNotch))));
                    }
                    if (stop) Notice = "Die Aufnahme wurde vorzeitig beendet.";
                    else if (st.Height == area.Height && Notice == null) Notice = "Hier ließ sich nichts scrollen. Zu sehen ist der sichtbare Ausschnitt.";
                    return ToBitmap(st);
                }
                finally { Native.SetCursorPos(before.X, before.Y); }
            }
        }

        static Bitmap ToBitmap(Stitcher st)
        {
            int total = 0; foreach (var p in st.Parts()) total += p.Length / st.W;
            var bmp = new Bitmap(st.W, total, PixelFormat.Format32bppRgb);
            var d = bmp.LockBits(new Rectangle(0, 0, st.W, total), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            long off = 0;
            foreach (var p in st.Parts()) { Marshal.Copy(p, 0, new IntPtr(d.Scan0.ToInt64() + off), p.Length); off += p.Length * 4L; }
            bmp.UnlockBits(d);
            return bmp;
        }
    }
}
