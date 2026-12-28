using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Snppr
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public Rectangle ToRect() { return Rectangle.FromLTRB(L, T, R, B); } }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT pos; }
        [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public int fIcon, xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("gdi32.dll", SetLastError = true)] public static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
        [DllImport("gdi32.dll", SetLastError = true)] public static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint rop);
        [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
        [DllImport("user32.dll")] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, int data, IntPtr extra);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint p);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint p);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] public static extern void CopyMemory(IntPtr d, IntPtr s, IntPtr n);

        public const uint SRCCOPY = 0x00CC0020;
        public const int WM_HOTKEY = 0x0312, WM_DPICHANGED = 0x02E0;

        /// Nimmt ein eigenes Fenster aus jeder Aufnahme heraus. Wirkt ab Windows 10 Version 2004.
        public static bool ExcludeFromCapture(IntPtr h)
        {
            var v = Environment.OSVersion.Version;
            if (v.Major < 10 || v.Build < 19041) return false;
            return SetWindowDisplayAffinity(h, 0x11);
        }

        public static float ScaleOf(System.Windows.Forms.Control c)
        {
            try { uint d = GetDpiForWindow(c.Handle); if (d > 0) return d / 96f; } catch (EntryPointNotFoundException) { }
            using (var g = c.CreateGraphics()) return g.DpiX / 96f;
        }

        public static Rectangle WindowBounds(IntPtr h)
        {
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) == 0 && r.R > r.L) return r.ToRect();
            GetWindowRect(h, out r);
            return r.ToRect();
        }

        public static Rectangle ClientBounds(IntPtr h)
        {
            RECT r; POINT p = new POINT();
            if (!GetClientRect(h, out r) || !ClientToScreen(h, ref p)) return WindowBounds(h);
            return new Rectangle(p.X, p.Y, r.R, r.B);
        }

        public class Win { public IntPtr Handle; public Rectangle Bounds; }

        /// Sichtbare Fenster, das vorderste zuerst.
        public static List<Win> Windows()
        {
            var list = new List<Win>();
            Rectangle all = System.Windows.Forms.SystemInformation.VirtualScreen;
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                int ex = GetWindowLong(h, -20);
                if ((ex & 0x20) != 0) return true;            // durchklickbare Überlagerungen
                Rectangle b = Rectangle.Intersect(WindowBounds(h), all);
                if (b.Width < 4 || b.Height < 4) return true;
                list.Add(new Win { Handle = h, Bounds = b });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static Bitmap CaptureScreen(Rectangle r)
        {
            using (var g = new Grabber(r.Width, r.Height))
            {
                g.Grab(r.X, r.Y, r.Width, r.Height, false);
                return g.ToBitmap();
            }
        }
    }

    /// Wiederverwendbarer Speicher für Bildschirmabzüge (32 Bit, oberste Zeile zuerst).
    sealed class Grabber : IDisposable
    {
        public readonly int W, H;
        public IntPtr Bits;
        public IntPtr Dc { get { return mem; } }
        IntPtr mem, bmp, old;

        public Grabber(int w, int h)
        {
            W = w; H = h;
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            mem = Native.CreateCompatibleDC(IntPtr.Zero);
            bmp = Native.CreateDIBSection(mem, ref bi, 0, out Bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) { Native.DeleteDC(mem); throw new OutOfMemoryException("Bildspeicher " + w + "×" + h); }
            old = Native.SelectObject(mem, bmp);
        }

        public bool Grab(int x, int y, int w, int h, bool cursor)
        {
            IntPtr scr = Native.GetDC(IntPtr.Zero);
            bool ok;
            if (w == W && h == H) ok = Native.BitBlt(mem, 0, 0, W, H, scr, x, y, Native.SRCCOPY);
            else
            {
                Native.SetStretchBltMode(mem, 4);
                ok = Native.StretchBlt(mem, 0, 0, W, H, scr, x, y, w, h, Native.SRCCOPY);
            }
            Native.ReleaseDC(IntPtr.Zero, scr);
            if (cursor) DrawCursor(x, y, (float)W / w, (float)H / h);
            Native.GdiFlush();
            return ok;
        }

        void DrawCursor(int ox, int oy, float fx, float fy)
        {
            var ci = new Native.CURSORINFO(); ci.cbSize = Marshal.SizeOf(ci);
            if (!Native.GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return;
            Native.ICONINFO ii;
            if (!Native.GetIconInfo(ci.hCursor, out ii)) return;
            if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
            if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
            Native.DrawIconEx(mem, (int)((ci.pos.X - ox) * fx) - ii.xHotspot, (int)((ci.pos.Y - oy) * fy) - ii.yHotspot, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3);
        }

        public int[] ToArray()
        {
            var a = new int[W * H];
            Marshal.Copy(Bits, a, 0, a.Length);
            return a;
        }

        public unsafe Bitmap ToBitmap()
        {
            var b = new Bitmap(W, H, PixelFormat.Format32bppRgb);
            var d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < H; y++) Native.CopyMemory(d.Scan0 + y * d.Stride, Bits + y * W * 4, (IntPtr)(W * 4));
            b.UnlockBits(d);
            return b;
        }

        public void Dispose()
        {
            if (mem == IntPtr.Zero) return;
            Native.SelectObject(mem, old); Native.DeleteObject(bmp); Native.DeleteDC(mem); mem = IntPtr.Zero;
        }
    }
}
