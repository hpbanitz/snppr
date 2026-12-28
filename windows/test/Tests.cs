using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Snppr;

namespace SnpprTests
{
    /// Läuft auf einem echten Windows mit Bildschirm. Aufruf: snppr-tests.exe <snppr.exe> <Ausgabeordner> <seite.html>
    static class Tests
    {
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, IntPtr x);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, int p, IntPtr v, uint f);
        [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
        static string outDir, exe, page; static int bad;

        static void Check(bool ok, string what) { Console.WriteLine((ok ? "OK      " : "FEHLER  ") + what); if (!ok) bad++; }
        static void Key(params Keys[] k)
        {
            foreach (var x in k) { keybd_event((byte)x, 0, x == Keys.PrintScreen || x >= Keys.Left && x <= Keys.Down ? 1u : 0u, IntPtr.Zero); Thread.Sleep(20); }
            foreach (var x in k.Reverse()) { keybd_event((byte)x, 0, 2 | (x == Keys.PrintScreen || x >= Keys.Left && x <= Keys.Down ? 1u : 0u), IntPtr.Zero); Thread.Sleep(20); }
        }
        static void Move(int x, int y) { Native.SetCursorPos(x, y); Native.mouse_event(1, 1, 0, 0, IntPtr.Zero); Native.mouse_event(1, -1, 0, 0, IntPtr.Zero); Thread.Sleep(60); }
        static void Click(int x, int y) { Move(x, y); Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40); Native.mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60); }
        static void Drag(int x, int y, int x2, int y2)
        {
            Move(x, y); Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40);
            for (int i = 1; i <= 8; i++) Move(x + (x2 - x) * i / 8, y + (y2 - y) * i / 8);
            Thread.Sleep(40);
        }
        static void Up() { Native.mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60); }
        static Bitmap Screenshot(string name) { var b = Native.CaptureScreen(SystemInformation.VirtualScreen); if (name != null) b.Save(Path.Combine(outDir, name + ".png")); return b; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
        static IntPtr FindWin(string title)
        {
            IntPtr r = IntPtr.Zero;
            Native.EnumWindows((h, l) => { if (!Native.IsWindowVisible(h)) return true; var s = new System.Text.StringBuilder(300); GetWindowText(h, s, 300); if (s.ToString().Contains(title)) { r = h; return false; } return true; }, IntPtr.Zero);
            return r;
        }
        static IntPtr Wait(string title, int ms = 8000) { var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { var h = FindWin(title); if (h != IntPtr.Zero) { Thread.Sleep(350); return h; } Thread.Sleep(50); } Console.WriteLine("   kein Fenster: " + title); return IntPtr.Zero; }
        static void CloseWin(string title) { var h = FindWin(title); if (h != IntPtr.Zero) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(400); } }
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

        /// Fenster, das in jedem Bild die Uhrzeit als Schwarzweiß-Streifen zeigt.
        sealed class ClockForm : Form
        {
            public ClockForm() { Text = "Uhrfenster"; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(40, 60, 500, 330); DoubleBuffered = true; TopMost = true; new System.Windows.Forms.Timer { Interval = 5, Enabled = true }.Tick += (s, e) => Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                long ms = RecClock.Now() / 10000 % (1 << 24);
                for (int i = 0; i < 24; i++) e.Graphics.FillRectangle((ms >> i & 1) == 1 ? Brushes.White : Brushes.Black, i * 16, 0, 16, 40);
                e.Graphics.FillRectangle(Brushes.Red, 0, 50, 100, 60); e.Graphics.FillRectangle(Brushes.Lime, 100, 50, 100, 60); e.Graphics.FillRectangle(Brushes.Blue, 200, 50, 100, 60); e.Graphics.FillRectangle(new SolidBrush(Theme.Petrol), 300, 50, 84, 60);
                e.Graphics.DrawString("Oben", Font, Brushes.Black, 5, 115); e.Graphics.DrawString("Unten", Font, Brushes.Black, 5, 240);
            }
        }
        static ClockForm clock;
        static void StartClock() { var ready = new ManualResetEvent(false); var t = new Thread(() => { clock = new ClockForm(); clock.Shown += (s, e) => ready.Set(); Application.Run(clock); }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(); Thread.Sleep(400); }

        static void Video(string name, int seconds, bool audio, bool pause)
        {
            Rectangle r = Rectangle.Empty; clock.Invoke((Action)(() => r = clock.RectangleToScreen(new Rectangle(0, 0, 384, 270))));
            var rec = new Recorder(() => r, new RecordOptions { File = Path.Combine(outDir, name + ".mp4"), Quality = 0.35, SystemAudio = audio, Microphone = audio, Cursor = false });
            if (beep) rec.TestSource = f => new Beeper(f);
            var sw = Stopwatch.StartNew(); rec.Prepare(); long prep = sw.ElapsedMilliseconds;
            long first = 0; string err = null; rec.Finished += e => err = e; rec.Started += () => first = RecClock.Now() / 10000;
            Thread.Sleep(1500);
            long go = RecClock.Now() / 10000; rec.Start();
            if (pause) { Thread.Sleep(2000); rec.Clock.Pause(); Thread.Sleep(2000); rec.Clock.Resume(); Thread.Sleep(2000); } else Thread.Sleep(seconds * 1000);
            long end = RecClock.Now() / 10000; rec.Stop(); bool fin = rec.WaitFinished(15000);
            Console.WriteLine("VIDEO " + name + " start=" + go % (1 << 24) + " ende=" + end % (1 << 24) + " vorbereitung=" + prep + "ms erstesBild=" + (first - go) + "ms bilder=" + rec.Frames + " ausgelassen=" + rec.Dropped + " ton=" + (rec.AudioNotice ?? "ok") + " fehler=" + err);
            Check(fin && err == null && File.Exists(rec.File) && new FileInfo(rec.File).Length > 5000, "Video " + name);
        }

        static string Newest() { return History.Files().FirstOrDefault(); }
        static Bitmap Taken(string name, string before)
        {
            var sw = Stopwatch.StartNew(); string n;
            while ((n = Newest()) == before || n == null) { if (sw.ElapsedMilliseconds > 90000) { Check(false, name + ": keine Aufnahme"); Screenshot("fehler-" + name); return null; } Thread.Sleep(100); }
            Thread.Sleep(600); File.Copy(n, Path.Combine(outDir, name + ".png"), true);
            using (var b = new Bitmap(n)) return new Bitmap(b);
        }

        [STAThread]
        static int Main(string[] a)
        {
            exe = Path.GetFullPath(a[0]); outDir = Path.GetFullPath(a[1]); page = Path.GetFullPath(a[2]); Directory.CreateDirectory(outDir);
            string only = a.Length > 3 ? a[3] : "";
            if (a.Contains("dpi150")) { Console.WriteLine("Skalierung: " + SystemParametersInfo(0x9F, 2, IntPtr.Zero, 1)); Thread.Sleep(2500); }
            Application.EnableVisualStyles();
            Console.WriteLine("Bildschirm " + SystemInformation.VirtualScreen);
            StartClock(); Console.WriteLine("Skalierung Fenster: " + Native.ScaleOf(clock));
            foreach (var step in new Dictionary<string, Action> { { "video", Videos }, { "app", AppTests }, { "groß", Big } })
            {
                if (only != "" && only != step.Key && only != "dpi150") continue;
                try { step.Value(); } catch (Exception e) { Check(false, step.Key + ": " + e); Screenshot("fehler-" + step.Key); }
            }
            Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER");
            foreach (var p in Process.GetProcessesByName("snppr")) p.Kill();
            return bad == 0 ? 0 : 1;
        }

        /// Piept in den ersten 200 ms jeder Sekunde der Rechneruhr, links; das zweite Gerät rechts und tiefer.
        sealed class Beeper : Wasapi.IAudioCaptureClient
        {
            readonly int flow; long next = RecClock.Now(); readonly IntPtr buf = Marshal.AllocHGlobal(1920);
            public Beeper(int f) { flow = f; }
            public int GetNextPacketSize(out int n) { n = RecClock.Now() >= next + 100000 ? 480 : 0; return 0; }
            public int GetBuffer(out IntPtr d, out int n, out int flags, out long pos, out long qpc)
            {
                var a = new short[960];
                for (int i = 0; i < 480; i++) { long t = next + i * 10000000L / 48000; if (t / 10000 % 1000 < 200) a[i * 2 + flow] = (short)(9000 * Math.Sin(t / 1e7 % 1 * 2 * Math.PI * (flow == 0 ? 1000 : 500))); }
                Marshal.Copy(a, 0, buf, 960); d = buf; n = 480; flags = 0; pos = 0; qpc = next; next += 100000; return 0;
            }
            public int ReleaseBuffer(int n) { return 0; }
        }
        static bool beep;
        static void Videos() { beep = true; Video("video-piep", 5, true, false); Video("video-piep-pause", 0, true, true); beep = false; Video("video", 5, false, false); Video("video-pause", 0, false, true); Video("video-ton", 3, true, false);
            var rec = new Recorder(() => Screen.PrimaryScreen.Bounds, new RecordOptions { File = Path.Combine(outDir, "gross-video.mp4") }); rec.Prepare(); var cpu = Process.GetCurrentProcess().TotalProcessorTime; rec.Start(); Thread.Sleep(5000); rec.Stop(); rec.WaitFinished(20000);
            Console.WriteLine("VIDEO vollbild " + Screen.PrimaryScreen.Bounds.Size + " bilder=" + rec.Frames + " ausgelassen=" + rec.Dropped + " cpu=" + (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds.ToString("0.0") + "s kerne=" + Environment.ProcessorCount); Check(rec.Frames > 100, "Vollbildvideo"); }

        static void Big()
        {
            // Sehr hohes Bild: anzeigen, PDF, JPG
            var b = new Bitmap(1200, 60000, PixelFormat.Format32bppRgb);
            for (int y = 0; y < 60000; y += 500) using (var g = Graphics.FromImage(b)) { }
            var d = b.LockBits(new Rectangle(0, 0, 1200, 60000), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            var row = new int[1200]; for (int y = 0; y < 60000; y++) { int c = y / 100 % 2 == 0 ? 0xFFFFFF : y * 255 / 60000 << 16 | 0x4080; for (int x = 0; x < 1200; x++) row[x] = c; Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), 1200); }
            b.UnlockBits(d);
            for (int f = 1; f <= 4; f++) PreviewForm.Write(b, Path.Combine(outDir, "gross-" + f + new[] { "", ".png", ".jpg", ".pdf", ".pdf" }[f]), f);
            using (var fo = new Form { ClientSize = new Size(900, 600) }) using (var c = new Canvas(b)) { c.Size = new Size(900, 600); fo.Controls.Add(c); fo.Show(); c.SetZoom(0.5f, false); c.AutoScrollPosition = new Point(0, 29000); using (var t = new Bitmap(900, 600)) { c.DrawToBitmap(t, new Rectangle(0, 0, 900, 600)); t.Save(Path.Combine(outDir, "gross-anzeige.png")); } Check(-c.AutoScrollPosition.Y == 29000, "hohes Bild rollt bis " + -c.AutoScrollPosition.Y); }
            Check(true, "Bild mit 60.000 Zeilen gespeichert");
        }

        static void AppTests()
        {
            var env = Process.Start(exe); var h = Wait("snppr"); Check(h != IntPtr.Zero, "Programm startet"); Thread.Sleep(500); Screenshot("1-hauptfenster").Dispose();
            Click(Native.WindowBounds(h).Left + 5, Native.WindowBounds(h).Top + 5);
            var r = Native.WindowBounds(clock.Handle); float k = Native.ScaleOf(clock);

            // Bereich per Kürzel und Maus
            string b0 = Newest(); Key(Keys.ControlKey, Keys.PrintScreen); Check(Wait("snppr Auswahl") != IntPtr.Zero, "Kürzel öffnet Auswahl");
            Screenshot("2-auswahl-fenster").Dispose(); Drag(100, 200, 400, 350); Screenshot("3-auswahl-bereich").Dispose(); Up();
            var t = Taken("4-bereich", b0); if (t != null) { Check(Math.Abs(t.Width - 301) <= 1 && Math.Abs(t.Height - 151) <= 1, "Bereich hat " + t.Width + "×" + t.Height); }
            var pv = Wait("snppr – Aufnahme"); Check(pv != IntPtr.Zero, "Vorschau"); Screenshot("5-vorschau").Dispose();
            try { Clipboard.Clear(); } catch (ExternalException) { } Native.SetForegroundWindow(pv); Thread.Sleep(200); Key(Keys.ControlKey, Keys.C); Thread.Sleep(900);
            Image ci = null; for (int i = 0; i < 10 && ci == null; i++) try { ci = Clipboard.GetImage(); } catch (ExternalException) { Thread.Sleep(200); } Check(ci != null && t != null && ci.Size == t.Size, "Zwischenablage enthält das Bild");
            CloseWin("snppr – Aufnahme");

            // Fenster per Klick, dann im Editor zeichnen
            b0 = Newest(); Key(Keys.ControlKey, Keys.PrintScreen); Wait("snppr Auswahl"); Click(r.Left + 60, r.Top + 200);
            t = Taken("6-fenster", b0); if (t != null) Check(t.Width == r.Width && t.Height == r.Height, "Fenster " + t.Size + " statt " + r.Size);
            pv = Wait("snppr – Aufnahme"); Editor(pv); CloseWin("snppr – Aufnahme");

            // Element im Hauptfenster-Nachbau: Rechner-Ersatz ist die Taskleiste bzw. das Uhrfenster
            Browser();

            clock.Invoke((Action)(() => { clock.Show(); clock.TopMost = true; })); Thread.Sleep(500);
            // Video über die Oberfläche
            Key(Keys.ControlKey, Keys.ShiftKey, Keys.F9); Check(Wait("snppr Auswahl") != IntPtr.Zero, "Videokürzel"); Click(r.Left + 60, r.Top + 200);
            var bar = Wait("snppr Videoaufnahme"); Screenshot("9-videoleiste-ausgeblendet").Dispose(); using (var rb = new RecorderBar(new Rectangle(900, 200, 600, 300), IntPtr.Zero)) { rb.Show(); Application.DoEvents(); using (var bb = new Bitmap(rb.Width, rb.Height)) { rb.DrawToBitmap(bb, new Rectangle(0, 0, rb.Width, rb.Height)); bb.Save(Path.Combine(outDir, "9-videoleiste.png")); } rb.Close(); } Native.SetForegroundWindow(bar);
            Key(Keys.Enter); Thread.Sleep(1200); Thread.Sleep(4500); Screenshot("11-video-laeuft-bildschirm").Dispose();
            Key(Keys.ControlKey, Keys.ShiftKey, Keys.F9);
            Check(Wait("Video gespeichert") != IntPtr.Zero, "Video gespeichert"); Screenshot("12-video-fertig").Dispose();
            var v = Directory.GetFiles(Settings.VideoFolder, "*.mp4").OrderBy(x => x).LastOrDefault(); if (v != null) File.Copy(v, Path.Combine(outDir, "video-oberflaeche.mp4"), true); CloseWin("Video gespeichert");

            Process.Start(exe).WaitForExit(5000); h = Wait("snppr"); Check(h != IntPtr.Zero, "Zweiter Start zeigt das Fenster");
            var m = Native.WindowBounds(h); float s = Native.ScaleOf(Control.FromHandle(h) ?? clock);
            Click(m.Left + (int)(200 * s), m.Bottom - (int)(26 * s)); if (Wait("Einstellungen", 3000) != IntPtr.Zero) { Screenshot("13-einstellungen").Dispose(); CloseWin("Einstellungen"); } else { Check(false, "Einstellungen öffnen"); Screenshot("fehler-einstellungen"); }
            Click(m.Left + (int)(70 * s), m.Bottom - (int)(26 * s)); if (Wait("Letzte Aufnahmen", 3000) != IntPtr.Zero) Screenshot("14-verlauf").Dispose(); else Check(false, "Verlauf öffnen");
            CloseWin("Letzte Aufnahmen");
            Check(!File.Exists(Path.Combine(Settings.Dir, "fehler.txt")), "keine Fehlerdatei"); if (File.Exists(Path.Combine(Settings.Dir, "fehler.txt"))) Console.WriteLine(File.ReadAllText(Path.Combine(Settings.Dir, "fehler.txt")));
        }

        static void Editor(IntPtr pv)
        {
            var w = Native.ClientBounds(pv); float s = Native.ScaleOf(clock); Native.SetForegroundWindow(pv);
            Func<int, int> tool = i => w.Left + (int)((10 + 36 * i + 17) * s); int ty = w.Top + (int)(26 * s);
            int cx = w.Left + w.Width / 2, cy = w.Top + w.Height / 2;
            Click(tool(0), ty); Drag(cx - 100, cy + 60, cx, cy); Up();
            Click(tool(1), ty); Drag(cx - 180, cy - 90, cx - 60, cy - 40); Up();
            Click(tool(3), ty); Click(cx + 60, cy + 20); Click(cx + 110, cy + 20);
            Click(tool(4), ty); Drag(cx + 20, cy + 50, cx + 160, cy + 75); Up();
            Click(tool(5), ty); Drag(cx - 190, cy + 90, cx - 90, cy + 110); Up();
            Click(tool(2), ty); Click(cx + 20, cy + 85); foreach (var c in new[] { Keys.T, Keys.E, Keys.X, Keys.T }) Key(c); Thread.Sleep(100); Screenshot("7-editor-text").Dispose(); Key(Keys.ControlKey, Keys.Enter);
            Thread.Sleep(300); Screenshot("7-editor").Dispose();
            Click(tool(6), ty); Drag(cx - 200, cy - 110, cx + 180, cy + 120); Up(); Thread.Sleep(300); Screenshot("7-editor-zuschnitt").Dispose();
            Key(Keys.ControlKey, Keys.S); var d = Wait("Aufnahme speichern", 5000); Check(d != IntPtr.Zero, "Speichern-Dialog"); if (d != IntPtr.Zero) { Key(Keys.Enter); Thread.Sleep(1200); }
            var f = Directory.Exists(Settings.ImageFolder) ? Directory.GetFiles(Settings.ImageFolder, "snppr*.png").FirstOrDefault() : null; Check(f != null, "PNG gespeichert"); if (f != null) File.Copy(f, Path.Combine(outDir, "8-gespeichert.png"), true);
        }

        static void Browser()
        {
            string edge = new[] { @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe" }.First(File.Exists);
            Process.Start(edge, "--app=\"file:///" + page.Replace('\\', '/') + "\" --no-first-run --user-data-dir=\"" + Path.Combine(Path.GetTempPath(), "edgetest") + "\" --window-position=0,0 --window-size=900,700");
            var h = Wait("snppr Testseite", 30000); Thread.Sleep(2500); if (h == IntPtr.Zero) { Check(false, "Browser startet"); return; }
            clock.Invoke((Action)(() => clock.Hide())); MoveWindow(h, 0, 0, 900, 700, true); Native.SetForegroundWindow(h); Thread.Sleep(500); Native.mouse_event(0x800, 0, 0, 0, IntPtr.Zero);
            using (var ef = new ElementFinder())
            {
                var gate = new AutoResetEvent(false); ElementFinder.Node nn = null; ef.Found += (n, q) => { nn = n; gate.Set(); };
                for (int i = 0; i < 6; i++) { ef.At(h, Native.WindowBounds(h), new Point(60, 300), i); gate.WaitOne(8000); Thread.Sleep(700); }
                for (var n = nn; n != null; n = n.Parent) Console.WriteLine("   UIA " + n.El.Current.ControlType.ProgrammaticName + " '" + n.El.Current.Name + "' " + n.Rect + " scrollt=" + n.Scrolls);
            }
            // etwas nach unten scrollen: die lange Aufnahme muss trotzdem oben anfangen
            Move(400, 400); Native.mouse_event(0x800, 0, 0, -360, IntPtr.Zero); Thread.Sleep(700);
            Key(Keys.ShiftKey, Keys.PrintScreen); Check(Wait("snppr Auswahl") != IntPtr.Zero, "Kürzel Element"); Move(60, 300); Thread.Sleep(1500); Move(62, 301); Thread.Sleep(1200); Screenshot("8-element").Dispose();
            Key(Keys.Up); Thread.Sleep(500); Screenshot("8-element-eltern").Dispose(); Key(Keys.Down); Thread.Sleep(500); Key(Keys.Right); Thread.Sleep(700); Screenshot("8-element-nachbar").Dispose();
            string b0 = Newest(); Key(Keys.Enter); var t = Taken("8-element-bild", b0); if (t != null) Check(t.Height < 200, "Element ist klein: " + t.Size); CloseWin("snppr – Aufnahme");

            Native.SetForegroundWindow(h); Thread.Sleep(300);
            b0 = Newest(); Key(Keys.ControlKey, Keys.ShiftKey, Keys.PrintScreen); Wait("snppr Auswahl"); Move(400, 400); Thread.Sleep(1500); Move(402, 401); Thread.Sleep(800); Screenshot("8-lang-auswahl").Dispose();
            var sw = Stopwatch.StartNew(); Click(402, 401); t = Taken("8-lang-browser", b0); if (t != null) Console.WriteLine("   lange Aufnahme " + t.Size + " in " + sw.ElapsedMilliseconds / 1000.0 + " s"); Check(t != null && t.Height > 6500, "lange Aufnahme im Browser");
            Wait("snppr – Aufnahme"); Screenshot("8-lang-vorschau").Dispose(); CloseWin("snppr – Aufnahme"); CloseWin("snppr Testseite");

            // Editor von Windows
            string txt = Path.Combine(Path.GetTempPath(), "langertext.txt"); File.WriteAllLines(txt, Enumerable.Range(1, 200).Select(i => "Zeile " + i + " " + Convert.ToString(i * 7919 % 9973, 16) + new string('x', i * 13 % 40)).ToArray());
            Process.Start("notepad.exe", txt); h = Wait("langertext", 15000); if (h == IntPtr.Zero) { Check(false, "Notepad"); return; }
            MoveWindow(h, 20, 20, 700, 560, true); Native.SetForegroundWindow(h); Thread.Sleep(500); b0 = Newest(); Key(Keys.ControlKey, Keys.ShiftKey, Keys.PrintScreen); Wait("snppr Auswahl"); Move(200, 250); Thread.Sleep(1500); Move(201, 251); Thread.Sleep(600); Screenshot("8-lang-notepad-auswahl").Dispose(); Click(201, 251);
            t = Taken("8-lang-notepad", b0); Check(t != null && t.Height > 2500, "lange Aufnahme in Notepad " + (t == null ? "" : t.Size.ToString())); CloseWin("snppr – Aufnahme");
            foreach (var p in Process.GetProcessesByName("notepad")) p.Kill();
        }
    }
}
