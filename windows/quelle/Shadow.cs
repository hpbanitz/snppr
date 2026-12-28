using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Snppr
{
    /// Menüs und Sprechblasen von Browsern zeichnen ihren Schatten selbst in den durchsichtigen Rand ihres Fensters.
    /// Windows meldet diesen Rand als Teil des Fensters, im Bild wäre dort der Hintergrund zu sehen.
    static class Shadow
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);

        /// Schneidet bei Fenstern ohne Titelleiste den Schattenrand ab. screen zeigt den Bildschirm ab area.Location.
        public static void Trim(List<Native.Win> windows, Grabber screen, Rectangle area)
        {
            int looked = 0;
            foreach (var w in windows)
            {
                if ((GetWindowLong(w.Handle, -16) & 0x00C40000) != 0) continue;       // Titelleiste oder normaler Rahmen
                var mon = System.Windows.Forms.Screen.FromRectangle(w.Bounds).Bounds;
                if (w.Bounds.Width < 40 || w.Bounds.Height < 40 || w.Bounds.Width >= mon.Width || w.Bounds.Height >= mon.Height || IsHungAppWindow(w.Handle)) continue;
                if (++looked > 8) return;
                Native.RECT full; if (!Native.GetWindowRect(w.Handle, out full) || full.ToRect() != w.Bounds) continue;
                using (var own = new Grabber(w.Bounds.Width, w.Bounds.Height)) if (PrintWindow(w.Handle, own.Dc, 2)) w.Bounds = Inner(own, screen, w.Bounds, area);
            }
        }

        /// Für sich allein gezeichnet ist der Rand schwarz, auf dem Bildschirm scheint dort der Hintergrund durch.
        /// Deckende Stellen sehen in beiden Bildern gleich aus.
        static unsafe Rectangle Inner(Grabber own, Grabber screen, Rectangle b, Rectangle area)
        {
            int* p = (int*)own.Bits, s = (int*)screen.Bits; int ox = b.X - area.X, oy = b.Y - area.Y;
            Func<int, int, int> kind = (x, y) =>      // 1 deckend, 2 Schatten oder durchsichtig, 0 unklar
            {
                int a = p[y * b.Width + x], c = s[(y + oy) * area.Width + x + ox];
                int d = Math.Max(Math.Abs((a & 255) - (c & 255)), Math.Max(Math.Abs((a >> 8 & 255) - (c >> 8 & 255)), Math.Abs((a >> 16 & 255) - (c >> 16 & 255))));
                if (d <= 6) return 1; return Math.Max(a & 255, Math.Max(a >> 8 & 255, a >> 16 & 255)) < 90 ? 2 : 0;
            };
            // Wie viele Reihen von einer Kante aus sind Schatten? -1, wenn das Bild nicht dazu passt.
            Func<int, int, Func<int, int, int>, int> depth = (length, across, at) =>
            {
                for (int d = 0; d < Math.Min(64, across / 3); d++)
                {
                    int solid = 0, soft = 0, n = 0; for (int i = length / 5; i < length * 4 / 5; i++, n++) { int k = at(i, d); if (k == 1) solid++; else if (k == 2) soft++; }
                    if (solid * 10 >= n * 6) return d;
                    if (soft * 10 < n * 6) return -1;
                }
                return -1;
            };
            int w = b.Width, h = b.Height;
            int l = depth(h, w, (i, d) => kind(d, i)), r = depth(h, w, (i, d) => kind(w - 1 - d, i)), t = depth(w, h, (i, d) => kind(i, d)), u = depth(w, h, (i, d) => kind(i, h - 1 - d));
            return l < 0 || r < 0 || t < 0 || u < 0 ? b : Rectangle.FromLTRB(b.X + l, b.Y + t, b.Right - r, b.Bottom - u);
        }
    }
}
