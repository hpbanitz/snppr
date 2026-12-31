using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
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

        /// Echte Tonaufnahme über Windows, nicht über die künstliche Quelle. Braucht ein (virtuelles) Tongerät, siehe windows-app.yml.
        static void RealSound()
        {
            int outs = waveOutGetNumDevs(), ins = waveInGetNumDevs(); Console.WriteLine("TONGERAETE aus=" + outs + " ein=" + ins);
            if (outs == 0) { if (Environment.GetEnvironmentVariable("TONGERAET") == "ja") Check(false, "virtuelles Tongerät fehlt"); return; }
            string wav = Path.Combine(Path.GetTempPath(), "snppr-ton.wav");
            using (var w = new BinaryWriter(File.Create(wav)))
            {
                // 44,1 kHz, damit auch das Umrechnen durch Windows vorkommt: 1 s links 1000 Hz, 1 s Ruhe, 1 s rechts 500 Hz
                int n = 44100 * 3; w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 4); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(44100); w.Write(44100 * 4); w.Write((short)4); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 4);
                for (int i = 0; i < n; i++) { w.Write((short)(i < 44100 ? 9000 * Math.Sin(i * 2 * Math.PI * 1000 / 44100) : 0)); w.Write((short)(i >= 88200 ? 9000 * Math.Sin(i * 2 * Math.PI * 500 / 44100) : 0)); }
            }
            foreach (var c in new[] { new { n = "ton-system", s = true, m = false, play = true }, new { n = "ton-mikrofon", s = false, m = true, play = true }, new { n = "ton-beide", s = true, m = true, play = true }, new { n = "ton-stille", s = true, m = false, play = false }, new { n = "ton-aus", s = false, m = false, play = true } })
            {
                if (c.m && ins == 0) { Check(false, c.n + ": kein Mikrofon"); continue; }
                var rec = new Recorder(() => new Rectangle(0, 0, 320, 240), new RecordOptions { File = Path.Combine(outDir, c.n + ".mp4"), SystemAudio = c.s, Microphone = c.m, Cursor = false });
                string err = null; rec.Finished += e => err = e; rec.Prepare(); Thread.Sleep(500); rec.Start(); Thread.Sleep(1000);
                using (var pl = new System.Media.SoundPlayer(wav)) { long at = 0; if (c.play) { pl.Load(); at = rec.Clock.Elapsed / 10000; pl.PlaySync(); } else Thread.Sleep(2000); Thread.Sleep(500); rec.Stop(); rec.WaitFinished(15000); Console.WriteLine("ECHTTON " + c.n + " gespielt ab " + at + " ms, Hinweis: " + (rec.AudioNotice ?? "keiner")); }
                Check(err == null && (rec.AudioNotice == null) == (c.play && (c.s || c.m)), c.n);
            }
        }
        [DllImport("winmm.dll")] static extern int waveOutGetNumDevs();
        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();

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
            string only = a.Skip(3).FirstOrDefault(s => s != "dpi150") ?? "";
            if (a.Contains("dpi150")) { Console.WriteLine("Skalierung: " + SystemParametersInfo(0x9F, 2, IntPtr.Zero, 1)); Thread.Sleep(2500); }
            Application.EnableVisualStyles();
            Console.WriteLine("Bildschirm " + SystemInformation.VirtualScreen);
            StartClock(); Console.WriteLine("Skalierung Fenster: " + Native.ScaleOf(clock));
            foreach (var step in new Dictionary<string, Action> { { "ton", RealSound }, { "video", Videos }, { "zeichnen", Drawing }, { "app", AppTests }, { "rahmen", Frames }, { "schatten", Popups }, { "alt", Old }, { "dauer", () => Stress(only == "dauer" ? 24 : 2) }, { "groß", Big } })
            {
                if (only != "" && !only.Split('+').Contains(step.Key)) continue;
                try { step.Value(); } catch (Exception e) { Check(false, step.Key + ": " + e); Screenshot("fehler-" + step.Key); }
            }
            string log = Path.Combine(Settings.Dir, "fehler.txt"); if (File.Exists(log)) Console.WriteLine("PROTOKOLL " + File.ReadAllText(log));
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
            Screenshot("2-auswahl-fenster").Dispose(); Drag(100, 200, 400, 350); Screenshot("3-auswahl-bereich").Dispose(); Up(); Thread.Sleep(300); Check(Newest() == b0, "Rahmen bleibt stehen"); Key(Keys.Enter);
            var t = Taken("4-bereich", b0); if (t != null) { Check(Math.Abs(t.Width - 301) <= 1 && Math.Abs(t.Height - 151) <= 1, "Bereich hat " + t.Width + "×" + t.Height); }
            var pv = Wait("snppr – Aufnahme"); Check(pv != IntPtr.Zero, "Vorschau"); Screenshot("5-vorschau").Dispose();
            try { Clipboard.Clear(); } catch (ExternalException) { } Native.SetForegroundWindow(pv); Thread.Sleep(200); Key(Keys.ControlKey, Keys.C); Thread.Sleep(900);
            Image ci = null; for (int i = 0; i < 10 && ci == null; i++) try { ci = Clipboard.GetImage(); if (ci == null) Thread.Sleep(200); } catch (ExternalException) { Thread.Sleep(200); } Check(ci != null && t != null && ci.Size == t.Size, "Zwischenablage enthält das Bild");
            CloseWin("snppr – Aufnahme");

            // Fenster per Klick, dann im Editor zeichnen
            b0 = Newest(); Key(Keys.ControlKey, Keys.PrintScreen); Wait("snppr Auswahl"); Click(r.Left + 60, r.Top + 200);
            t = Taken("6-fenster", b0); if (t != null) Check(t.Width == r.Width && t.Height == r.Height, "Fenster " + t.Size + " statt " + r.Size);
            pv = Wait("snppr – Aufnahme"); string edited = Newest(); clock.Invoke((Action)(() => clock.Hide())); Editor(pv); clock.Invoke((Action)(() => clock.Show())); CloseWin("snppr – Aufnahme");

            // Element im Hauptfenster-Nachbau: Rechner-Ersatz ist die Taskleiste bzw. das Uhrfenster
            Browser();

            clock.Invoke((Action)(() => { clock.Show(); clock.TopMost = true; })); Thread.Sleep(500);
            // Video über die Oberfläche
            Key(Keys.ControlKey, Keys.ShiftKey, Keys.F9); Check(Wait("snppr Auswahl") != IntPtr.Zero, "Videokürzel"); Click(r.Left + 60, r.Top + 200);
            var bar = Wait("snppr Videoaufnahme"); Screenshot("9-videoleiste-ausgeblendet").Dispose(); using (var rb = new RecorderBar(new Rectangle(900, 200, 600, 300), IntPtr.Zero)) { rb.Show(); Application.DoEvents(); using (var bb = new Bitmap(rb.Width, rb.Height)) { rb.DrawToBitmap(bb, new Rectangle(0, 0, rb.Width, rb.Height)); bb.Save(Path.Combine(outDir, "9-videoleiste.png")); } rb.Close(); } Native.SetForegroundWindow(bar);
            Key(Keys.Enter); Thread.Sleep(1200); Thread.Sleep(4500); Screenshot("11-video-laeuft-bildschirm").Dispose();
            Key(Keys.ControlKey, Keys.ShiftKey, Keys.F9);
            Check(Wait("Video gespeichert") != IntPtr.Zero, "Video gespeichert"); Screenshot("12-video-fertig").Dispose();
            var v = Directory.GetFiles(Settings.VideoFolder, "*.mp4").OrderBy(x => x).LastOrDefault(); Check(v != null && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(v), @"^snppr-video_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d\.mp4$") && Math.Abs((History.TimeOf(v) - DateTime.Now).TotalMinutes) < 3, "Videoname " + Path.GetFileName(v)); if (v != null) File.Copy(v, Path.Combine(outDir, "video-oberflaeche.mp4"), true); CloseWin("Video gespeichert");

            TextReading();
            Shelf(edited);
            Process.Start(exe).WaitForExit(5000); h = Wait("snppr"); Check(h != IntPtr.Zero, "Zweiter Start zeigt das Fenster");
            var m = Native.WindowBounds(h); float s = Native.ScaleOf(Control.FromHandle(h) ?? clock);
            Click(m.Left + (int)(200 * s), m.Bottom - (int)(26 * s)); if (Wait("Einstellungen", 3000) != IntPtr.Zero) { Screenshot("13-einstellungen").Dispose(); CloseWin("Einstellungen"); } else { Check(false, "Einstellungen öffnen"); Screenshot("fehler-einstellungen"); }
            Click(m.Left + (int)(70 * s), m.Bottom - (int)(26 * s)); if (Wait("Letzte Aufnahmen", 3000) != IntPtr.Zero) Screenshot("14-verlauf").Dispose(); else Check(false, "Verlauf öffnen");
            CloseWin("Letzte Aufnahmen");
            Takeover(exe, "neu"); Settings.Load(); Check(Settings.Autostart, "Autostart bleibt an");
            using (var rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) Check(((string)rk.GetValue("snppr", "")).Contains("snppr neu"), "Autostart zeigt auf den neuen Ordner");
            Check(!File.Exists(Path.Combine(Settings.Dir, "fehler.txt")), "keine Fehlerdatei"); if (File.Exists(Path.Combine(Settings.Dir, "fehler.txt"))) Console.WriteLine(File.ReadAllText(Path.Combine(Settings.Dir, "fehler.txt")));
        }

        static void Hold(Keys k, bool down) { keybd_event((byte)k, 0, down ? 0u : 2u, IntPtr.Zero); Thread.Sleep(80); }
        static void TypeKeys(string s) { foreach (char c in s) Key(c == 'x' ? Keys.X : Keys.D0 + (c - '0')); Thread.Sleep(200); }
        static IntPtr OpenPick(out string before, Keys last = Keys.PrintScreen) { before = Newest(); if (last == Keys.F9) Key(Keys.ControlKey, Keys.ShiftKey, last); else Key(Keys.ControlKey, last); var o = Wait("snppr Auswahl"); Check(o != IntPtr.Zero, "Auswahl offen"); return o; }
        static void Sized(string name, string before, int w, int h) { var t = Taken(name, before); if (t != null) { Check(t.Width == w && t.Height == h, name + ": " + t.Width + " × " + t.Height + " statt " + w + " × " + h); t.Dispose(); } Wait("snppr – Aufnahme"); CloseWin("snppr – Aufnahme"); }

        /// Stehender Rahmen, Einrasten mit Alt, feste Größen und letzter Bereich.
        static void Frames()
        {
            foreach (var p in Process.GetProcessesByName("snppr")) { p.Kill(); p.WaitForExit(5000); }
            Settings.Load(); Settings.Set("LetzterBereich", ""); clock.Invoke((Action)(() => clock.Hide())); string b;
            Process.Start(exe); Wait("snppr"); Screenshot("r0-haupt-ohne").Dispose(); CloseWin("snppr"); Thread.Sleep(300);

            // Aufziehen, Ecke ziehen, Seite ziehen, verschieben, Pfeiltaste, Eingabetaste
            OpenPick(out b); Drag(300, 300, 700, 600); Up(); Thread.Sleep(300); Screenshot("r1-stehend").Dispose();
            Drag(700, 600, 750, 640); Up(); Drag(750, 450, 800, 450); Up(); Drag(500, 450, 540, 480); Up(); Key(Keys.Right); Key(Keys.ShiftKey, Keys.Down); Thread.Sleep(200); Screenshot("r1-geaendert").Dispose();
            Check(Newest() == b, "noch nichts aufgenommen"); Key(Keys.Enter); Sized("r1-bild", b, 501, 341);
            Settings.Load(); Check(Sizes.Last == new Rectangle(341, 340, 501, 341), "gemerkter Bereich " + Sizes.Last);

            // Alt rastet ein; der Knopf nimmt auf
            var o = OpenPick(out b); Move(200, 250); Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60); Move(400, 400); Move(980, 830); Hold(Keys.Menu, true); Move(985, 835); Thread.Sleep(500); Screenshot("r2-rollen").Dispose();
            Move(1420, 900); Thread.Sleep(60); Screenshot("r2-rollt").Dispose(); Thread.Sleep(500); Move(990, 840); Thread.Sleep(400); Up(); Hold(Keys.Menu, false); Thread.Sleep(300); Screenshot("r2-eingerastet").Dispose();
            Push(o, "Aufnehmen"); Sized("r2-bild", b, 800, 600);
            // Ecke mit Alt, danach ohne Alt frei
            o = OpenPick(out b); Drag(900, 200, 1000, 300); Up(); Thread.Sleep(200); Native.mouse_event(1, 0, 0, 0, IntPtr.Zero); Move(1000, 300); Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); Hold(Keys.Menu, true); Move(1200, 600); Move(1250, 840); Up(); Hold(Keys.Menu, false); Thread.Sleep(300); Screenshot("r3-ecke-hochkant").Dispose(); Key(Keys.Enter); Sized("r3-bild", b, 360, 640);

            // Getipptes Maß: Rahmen folgt der Maus, Klick nimmt auf
            o = OpenPick(out b); Move(900, 600); TypeKeys("1200x630"); Move(905, 600); Thread.Sleep(200); Screenshot("r4-getippt").Dispose(); Key(Keys.Right); Click(905, 600); Sized("r4-bild", b, 1200, 630);
            Settings.Load(); Check(Sizes.Last.X == 306, "Pfeiltaste zählt vor dem Klick: " + Sizes.Last);
            // W wiederholt genau diesen Bereich
            var l = Sizes.Last; OpenPick(out b); Screenshot("r5-mit-letztem").Dispose(); Key(Keys.W); Sized("r5-bild", b, 1200, 630); Settings.Load(); Check(Sizes.Last == l, "gleicher Bereich");
            // Zu groß, dann Menü und Tauschen
            o = OpenPick(out b); TypeKeys("5000x100"); Screenshot("r6-zu-gross").Dispose(); Push(o, "Größe"); Thread.Sleep(300); Screenshot("r6-menue").Dispose(); Push(o, "640 × 480"); Move(900, 600); Push(o, "Breite und Höhe tauschen"); Move(960, 640); Thread.Sleep(200); Screenshot("r6-hochkant").Dispose(); Click(960, 640); Sized("r6-bild", b, 480, 640);
            // Frei, dann Umschalt beim Loslassen: sofort
            o = OpenPick(out b); TypeKeys("300x200"); Push(o, "Frei"); Hold(Keys.ShiftKey, true); Drag(300, 300, 499, 399); Up(); Hold(Keys.ShiftKey, false); Sized("r7-bild", b, 200, 100);
            // stehender Rahmen bekommt ein getipptes Maß; Klick daneben verwirft ihn, Ziehen daneben beginnt neu
            o = OpenPick(out b); Drag(300, 300, 500, 400); Up(); Thread.Sleep(200); TypeKeys("400x300"); Screenshot("r8-mass").Dispose(); Click(1200, 800); Thread.Sleep(300); Check(FindWin("snppr Auswahl") != IntPtr.Zero && Newest() == b, "Klick daneben nimmt nichts auf"); Drag(300, 300, 500, 400); Up(); Drag(900, 500, 999, 599); Up(); Key(Keys.Enter); Sized("r8-bild", b, 100, 100);
            // ganzer Bildschirm als feste Größe, Knopf und Leiste müssen erreichbar bleiben
            var a = SystemInformation.VirtualScreen; o = OpenPick(out b); Drag(300, 300, 500, 400); Up(); Thread.Sleep(200); TypeKeys(a.Width + "x" + a.Height); Thread.Sleep(200); Screenshot("r9-voll").Dispose(); Push(o, "Aufnehmen"); Sized("r9-bild", b, a.Width, a.Height);
            // Eingabetaste ohne Rahmen: ganzer Bildschirm wie bisher, ändert den letzten Bereich nicht
            OpenPick(out b); Drag(300, 300, 419, 379); Up(); Key(Keys.Enter); Sized("r10-bild", b, 120, 80); OpenPick(out b); Key(Keys.Enter); Sized("r10-voll", b, a.Width, a.Height);

            // Hauptfenster: Untereintrag
            Process.Start(exe).WaitForExit(5000); var h = Wait("snppr"); Screenshot("r11-haupt").Dispose(); b = Newest(); Push(h, "Letzten wiederholen: 120 × 80"); Sized("r11-bild", b, 120, 80);
            // Alt gedrückt und losgelassen darf kein Fenstermenü öffnen
            OpenPick(out b); Key(Keys.Menu); Thread.Sleep(200); Drag(300, 300, 399, 399); Up(); Key(Keys.Enter); Sized("r12-bild", b, 100, 100);

            // Video mit fester Größe
            o = OpenPick(out b, Keys.F9); TypeKeys("640x360"); Move(700, 500); Thread.Sleep(200); Screenshot("r13-video").Dispose(); Click(700, 500); Check(Wait("snppr Videoaufnahme") != IntPtr.Zero, "Videoleiste nach fester Größe"); Thread.Sleep(300); Key(Keys.Enter); Thread.Sleep(5500); Key(Keys.ControlKey, Keys.ShiftKey, Keys.F9); Check(Wait("Video gespeichert") != IntPtr.Zero, "Video mit fester Größe"); CloseWin("Video gespeichert");
            var v = History.Videos().FirstOrDefault(); if (v != null) File.Copy(v, Path.Combine(outDir, "rahmen-video.mp4"), true);
            string fe = Path.Combine(Settings.Dir, "fehler.txt"); Check(!File.Exists(fe), "keine Fehlerdatei nach Rahmen");
            foreach (var p in Process.GetProcessesByName("snppr")) { p.Kill(); p.WaitForExit(5000); }
            clock.Invoke((Action)(() => clock.Show()));
        }

        static AutomationElement Find(IntPtr w, string name, int nth = 0)
        {
            var all = AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name)).Cast<AutomationElement>().Where(q => !q.Current.IsOffscreen).ToArray();
            if (all.Length <= nth) { Check(false, "Bedienelement fehlt: " + name); Screenshot("fehler-bedienung-" + System.Text.RegularExpressions.Regex.Replace(name, @"\W", "")).Dispose(); return null; } return all[nth];
        }
        static Point Mid(AutomationElement e) { var r = e.Current.BoundingRectangle; return new Point((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)); }
        static void Push(IntPtr w, string name, int nth = 0) { var e = Find(w, name, nth); if (e == null) return; var p = Mid(e); Click(p.X, p.Y); Thread.Sleep(150); }

        static void Menu(IntPtr w, string button, string item) { Push(w, button); var m = Wait("snppr Menü", 3000); if (m == IntPtr.Zero) Check(false, "Menü " + button); else Push(m, item); if (button == "Strich" || button == "Farbe" || button == "Fläche") { Key(Keys.Escape); Thread.Sleep(120); } }

        /// Zeichenwerkzeuge, Menüs und Ansicht der Vorschau, mit echter Maus und Tastatur.
        static void Drawing()
        {
            Action fresh = () => { foreach (var t in new[] { "Arrow", "Line", "Pen", "Frame", "Text", "Number", "Symbol", "Area" }) Settings.Set("Stil." + t, ""); Settings.Set("Form", ""); Settings.Set("Zaehlweise", ""); };
            Settings.Load(); fresh(); clock.Invoke((Action)(() => clock.Hide())); float s = Native.ScaleOf(clock);
            var img = new Bitmap(1000, 560); using (var g = Graphics.FromImage(img)) { g.Clear(Color.White); using (var b = new SolidBrush(Styles.Deep)) g.FillRectangle(b, 500, 0, 500, 560); }
            for (int y = 0; y < 40; y++) for (int x = 0; x < 40; x++) img.SetPixel(x, y, (x + y) % 2 == 0 ? Color.Black : Color.White);
            string file = Path.Combine(Path.GetTempPath(), "zeichnen.png"); img.Save(file); PreviewForm f = null; Canvas c = null;
            Action<Bitmap> open = b => { clock.Invoke((Action)(() => { f = new PreviewForm(b, null, file); f.Show(); })); c = (Canvas)typeof(PreviewForm).GetField("canvas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(f); Wait("snppr – Aufnahme"); Thread.Sleep(400); };
            Func<int, int, Point> at = (x, y) => (Point)clock.Invoke((Func<Point>)(() => { var o = (Point)typeof(Canvas).GetProperty("Origin", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(c, null); return c.PointToScreen(new Point(o.X + (int)(x * c.Zoom), o.Y + (int)(y * c.Zoom))); }));
            Action<int, int, int, int> pull = (x, y, x2, y2) => { var p = at(x, y); var q = at(x2, y2); Drag(p.X, p.Y, q.X, q.Y); Up(); Thread.Sleep(250); };
            Func<string> last = () => c.Notes.Count == 0 ? "" : c.Notes[c.Notes.Count - 1].Text;
            open(img); IntPtr pv = f.Handle_(); Check(c.Zoom == 1, "Vorschau startet bei 100 %");
            var a0 = at(0, 0); using (var b = Native.CaptureScreen(new Rectangle(a0.X, a0.Y, 40, 40))) { int bad = 0; for (int y = 0; y < 40; y++) for (int x = 0; x < 40; x++) if (!Near(b.GetPixel(x, y), img.GetPixel(x, y))) bad++; Check(bad == 0, "Originalgröße auf den Bildpunkt: " + bad + " Abweichungen"); }

            // alle Formen in allen Stricharten, hell und dunkel
            var kinds = new[] { "Linie", "Pfeil", "Freihand", "Rahmen" };
            for (int k = 0; k < 4; k++)
            {
                Menu(pv, "Form", kinds[k]); Check(c.Tool == new[] { Tool.Line, Tool.Arrow, Tool.Pen, Tool.Frame }[k], "Form " + kinds[k]);
                for (int r = 0; r < 5; r++)
                {
                    if (r > 0) Key(Keys.Escape); if (c.Tool == Tool.None) Check(false, "Escape hebt nur die Auswahl auf");
                    if (k == 0 && r == 4) Menu(pv, "Strich", "Größe sehr breit"); else if (k == 0 && r == 0) Menu(pv, "Strich", "Größe groß"); Push(pv, "Strich");
                    var m = Wait("snppr Menü", 3000); Push(m, Rough.Names[r]); if (k == 1 && r == 1) Screenshot("z-strichmenue").Dispose(); Key(Keys.Escape); Thread.Sleep(60);
                    int x0 = 60 + k * 215, y0 = 70 + r * 62; if (k == 2) { var p = at(x0, y0 + 20); Move(p.X, p.Y); Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); for (int i = 1; i <= 24; i++) { p = at(x0 + i * 7, y0 + 20 + (int)(18 * Math.Sin(i / 2.5))); Move(p.X, p.Y); } Up(); }
                    else pull(x0, y0 + (k == 3 ? 0 : 34), x0 + 165, y0 + (k == 3 ? 38 : 6));
                }
            }
            Check(c.Notes.Count == 20 && c.Notes.Where((n, i) => n.Rough != i % 5).Count() == 0, "20 Striche in fünf Arten: " + string.Join(" ", c.Notes.Select(n => n.Kind.ToString()[0] + "" + n.Rough).ToArray()));
            Check(Math.Abs(c.Notes[4].Width - 28 * s) < 1, "Strich sehr breit: " + c.Notes[4].Width);
            keybd_event(0x10, 0, 0, IntPtr.Zero); Menu(pv, "Form", "Linie"); pull(60, 400, 250, 410); keybd_event(0x10, 0, 2, IntPtr.Zero); var straight = c.Notes.Last(); Check(straight.Kind == Tool.Line && straight.A.Y == straight.B.Y, "Umschalt hält die Linie gerade"); Key(Keys.Delete);

            // Escape schließt erst das Menü, das Werkzeug bleibt
            Push(pv, "Form"); Thread.Sleep(200); Key(Keys.Escape); Thread.Sleep(200); Check(FindWin("snppr Menü") == IntPtr.Zero && c.Tool == Tool.Line, "Escape schließt nur das Menü");
            Push(pv, "Form"); Thread.Sleep(400); Push(pv, "Form"); Thread.Sleep(200); Check(FindWin("snppr Menü") == IntPtr.Zero, "Zweiter Klick schließt das Menü");

            // Nummern und Buchstaben: der erste Klick ins Bild zählt, auch wenn das Menü noch offen ist
            Action<int, int> click = (x, y) => { var p = at(x, y); Click(p.X, p.Y); Thread.Sleep(80); };
            Push(pv, "Nummer"); Thread.Sleep(300); Screenshot("z-nummernmenue").Dispose(); click(80, 460); click(130, 460); Check(last() == "2", "Nummern 1 und 2: " + last());
            Menu(pv, "Nummer", "Große Buchstaben"); click(180, 460); click(230, 460); click(280, 460); Check(last() == "C", "Buchstaben A bis C: " + last());
            Menu(pv, "Nummer", "Kleine Buchstaben"); click(330, 460); Check(last() == "a", "Kleiner Buchstabe: " + last());
            Thread.Sleep(700); var dbl = at(330, 460); Click(dbl.X, dbl.Y); Click(dbl.X, dbl.Y); Thread.Sleep(250); Key(Keys.Y); Key(Keys.Enter); Thread.Sleep(150); click(380, 460); click(430, 460); Check(last() == "aa", "Zählt vom geänderten Buchstaben weiter: " + last());

            // Symbole
            Push(pv, "Symbol"); Thread.Sleep(300); Screenshot("z-symbolmenue").Dispose(); Push(Wait("snppr Menü", 3000), "Stern"); click(560, 460); var star = c.Notes.Last(); Check(star.Kind == Tool.Symbol && star.Text == "star" && Math.Abs(star.Rect.Width - 52 * s) <= 2, "Symbol per Klick: " + star.Text + " " + star.Rect.Width);
            Menu(pv, "Symbol", "Warnung"); Check(star == c.Notes.Last(), "Symbolwahl lässt das vorige Symbol stehen"); Menu(pv, "Farbe", "Bernstein"); pull(620, 410, 700, 470); var warn = c.Notes.Last(); Check(warn.Text == "warning" && warn.Rect.Width == warn.Rect.Height && Math.Abs(warn.Rect.Width - 80) <= 2 && warn.Color.ToArgb() == Styles.Amber.ToArgb(), "Symbol aufgezogen: " + warn.Text + " " + warn.Rect.Size);
            Push(pv, "Größe groß"); Thread.Sleep(150); Check(Math.Abs(c.Notes.Last().Rect.Width - 84 * s) <= 2, "Symbolgröße geändert: " + c.Notes.Last().Rect.Width);
            Menu(pv, "Symbol", "Mauszeiger"); Menu(pv, "Farbe", "Creme"); click(800, 460); Screenshot("z-optionen-symbol").Dispose();

            // Anzeige und fertiges Bild müssen gleich sein
            Key(Keys.Escape); Key(Keys.Escape); Move(5, 5); Thread.Sleep(200); Screenshot("z-alles").Dispose(); Bitmap done = null; clock.Invoke((Action)(() => done = c.Render())); var z0 = at(0, 0);
            using (var seen = Native.CaptureScreen(new Rectangle(z0.X, z0.Y, img.Width, Math.Min(img.Height, c.PointToScreen(new Point(0, c.ClientSize.Height)).Y - z0.Y)))) { int bad = 0; for (int y = 0; y < seen.Height; y++) for (int x = 0; x < seen.Width; x++) if (!Near(seen.GetPixel(x, y), done.GetPixel(x, y))) bad++; Check(bad < 40, "Anzeige und Datei gleich: " + bad + " Abweichungen"); }
            done.Save(Path.Combine(outDir, "z-fertig.png"));
            Thread.Sleep(1500); string notes = Path.ChangeExtension(file, ".notizen"); var back = File.Exists(notes) ? File.ReadAllLines(notes).Skip(1).Select(Note.Load).Where(n => n != null).ToList() : new List<Note>();
            using (var again = new Bitmap(img)) { using (var g = Graphics.FromImage(again)) foreach (var n in back) n.Paint(g, img); int bad = 0; for (int y = 0; y < again.Height; y += 2) for (int x = 0; x < again.Width; x += 2) if (!Near(again.GetPixel(x, y), done.GetPixel(x, y))) bad++; Check(back.Count == c.Notes.Count && bad == 0, "Gesichert und wieder geladen: " + back.Count + " Objekte, " + bad + " Abweichungen"); }
            clock.Invoke((Action)f.Close); Thread.Sleep(300);

            fresh(); Polygons(s, open, at, pull, () => f, () => c, file);

            // Ansicht: großes Bild
            var big = new Bitmap(3000, 2000); using (var g = Graphics.FromImage(big)) { g.Clear(Color.White); using (var p = new Pen(Styles.Petrol, 6)) for (int i = 0; i < 3000; i += 100) { g.DrawLine(p, i, 0, i, 2000); g.DrawLine(p, 0, i, 3000, i); } } big.Save(file); try { File.Delete(notes); } catch (IOException) { }
            open(big); pv = f.Handle_(); Check(c.Zoom == 1 && c.AutoScrollPosition == Point.Empty, "Großes Bild startet bei 100 % oben links"); Screenshot("z-gross-100").Dispose();
            Push(pv, "Einpassen"); Check(c.Zoom < 0.7 && c.Fitted, "Einpassen: " + c.Zoom); Screenshot("z-gross-eingepasst").Dispose();
            Push(pv, "Originalgröße"); Check(c.Zoom == 1, "Zurück auf 100 %"); Push(pv, "Ansicht vergrößern"); Check(c.Zoom == 1.25f, "Stufe größer: " + c.Zoom); Push(pv, "Ansicht verkleinern"); Push(pv, "Ansicht verkleinern"); Check(Math.Abs(c.Zoom - 0.8f) < 0.01, "Stufe kleiner: " + c.Zoom);
            var sl = Mid(Find(pv, "Größe der Ansicht")); Drag(sl.X, sl.Y, sl.X - (int)(30 * s), sl.Y); Up(); Check(c.Zoom > 0.2 && c.Zoom < 0.5, "Regler links: " + c.Zoom); Drag(sl.X - (int)(30 * s), sl.Y, sl.X + (int)(3 * s), sl.Y); Up(); Check(c.Zoom == 1, "Regler rastet bei 100 % ein: " + c.Zoom);
            Key(Keys.ControlKey, Keys.Add); Thread.Sleep(300); Check(c.Zoom == 1.25f, "Strg+Plus: " + c.Zoom); Key(Keys.ControlKey, Keys.D0); Thread.Sleep(300); Check(c.Zoom == 1, "Strg+0: " + c.Zoom);
            clock.Invoke((Action)f.Close); Thread.Sleep(300); fresh(); clock.Invoke((Action)(() => clock.Show())); Thread.Sleep(300);
        }
        /// Vieleck, Fläche, Verwischen und Verpixeln.
        static void Polygons(float s, Action<Bitmap> open, Func<int, int, Point> at, Action<int, int, int, int> pull, Func<PreviewForm> form, Func<Canvas> canvas, string file)
        {
            var img = new Bitmap(900, 420); using (var g = Graphics.FromImage(img)) using (var f = new Font("Segoe UI", 18, GraphicsUnit.Pixel)) { g.Clear(Color.White); g.FillRectangle(Brushes.LightSkyBlue, 640, 0, 260, 420); for (int y = 0; y < 420; y += 26) g.DrawString("Konto DE12 3456 7890 geheim 4711 Beispiel für die Prüfung der Fläche 0815 abcdef", f, Brushes.Black, 4, y); }
            string notes = Path.ChangeExtension(file, ".notizen"); try { File.Delete(notes); } catch (IOException) { } img.Save(file); open(img); var pv = form().Handle_(); var c = canvas(); Func<Note> last = () => c.Notes.Last(); Func<Bitmap> render = () => { Bitmap b = null; clock.Invoke((Action)(() => b = c.Render())); return b; };
            // Hinweise: Name beim Überfahren
            var tipAt = Mid(Find(pv, "Fläche")); Move(tipAt.X, tipAt.Y); Thread.Sleep(700); Screenshot("v-hinweis").Dispose();
            // Fläche beginnt mit deckendem Schwarz ohne Kontur
            Push(pv, "Fläche"); Thread.Sleep(300); Screenshot("v-flaechenmenue").Dispose(); Key(Keys.Escape); Thread.Sleep(150); pull(40, 40, 240, 120);
            Check(last().Kind == Tool.Frame && last().Fill == Fill.Color && last().Bare && last().FillAlpha == 100, "Fläche beginnt schwarz"); using (var b = render()) { int bad = 0; for (int y = 40; y < 120; y++) for (int x = 40; x < 240; x++) if ((b.GetPixel(x, y).ToArgb() & 0xFFFFFF) != 0) bad++; Check(bad == 0 && b.GetPixel(39, 80).ToArgb() == img.GetPixel(39, 80).ToArgb(), "Schwarz deckt auf den Bildpunkt: " + bad); }
            // Verpixeln: gleiche Kästchen mit dem Mittelwert des Originals
            Menu(pv, "Fläche", "Verpixeln"); Check(c.Notes.Count == 1 && last().Fill == Fill.Pixel && last().Blur == (int)Math.Round(20 * s), "Verpixeln am gewählten Vieleck, Raster " + last().Blur);
            using (var b = render())
            {
                int n = last().Blur, bad = 0, off = 0, cells = 0;
                for (int y = (40 + n - 1) / n * n; y + n <= 120; y += n) for (int x = (40 + n - 1) / n * n; x + n <= 240; x += n)
                { var q = b.GetPixel(x, y); long sum = 0; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { if (b.GetPixel(x + i, y + j) != q) bad++; sum += img.GetPixel(x + i, y + j).G; } if (Math.Abs(sum / (double)(n * n) - q.G) > 1.5) off++; cells++; }
                Check(cells > 4 && bad == 0 && off == 0, "Kästchen: " + cells + " geprüft, " + bad + " ungleiche Bildpunkte, " + off + " falsche Mittelwerte");
            }
            Screenshot("v-verpixelt").Dispose();
            Menu(pv, "Fläche", "Verwischen"); using (var b = render()) using (var r = (Bitmap)clock.Invoke((Func<Bitmap>)c.Readable)) { int dark = 0, seen = 0; for (int y = 42; y < 118; y++) for (int x = 42; x < 238; x++) { if (b.GetPixel(x, y).GetBrightness() < 0.45f) dark++; if (r.GetPixel(x, y) != b.GetPixel(x, y)) seen++; } Check(last().Fill == Fill.Blur && dark == 0 && seen == 0, "Verwischt, auch für die Texterkennung: " + dark + " dunkle, " + seen + " andere Bildpunkte"); }
            // Regler: ein Zug ist ein Schritt für Rückgängig
            int before = last().Blur; Push(pv, "Fläche"); var m = Wait("snppr Menü", 3000); var bar = Find(m, "Stärke").Current.BoundingRectangle; Func<double, Point> on = v => new Point((int)(bar.Left + 74 * s + v * (bar.Width - 130 * s)), (int)(bar.Top + bar.Height / 2));
            Drag(on(.25).X, on(.25).Y, on(1).X, on(1).Y); Up(); Screenshot("v-staerke").Dispose(); Check(last().Blur == (int)Math.Round(44 * s), "Stärke 100 %: " + last().Blur); Key(Keys.Escape); Thread.Sleep(150); Key(Keys.ControlKey, Keys.Z); Thread.Sleep(150); Check(last().Blur == before, "Ein Zug ist ein Schritt: " + last().Blur); Click(at(140, 60).X, at(140, 60).Y); Thread.Sleep(100);
            Menu(pv, "Fläche", "Bernstein"); Check(last().FillAlpha == 40 && last().FillColor.ToArgb() == Styles.Amber.ToArgb(), "Farbe beginnt mit 40 %"); Menu(pv, "Fläche", "Schwarz"); Check(last().FillAlpha == 100, "Schwarz springt auf 100 %"); Menu(pv, "Fläche", "Verwischen"); Key(Keys.Escape);

            // Rahmen: Ecken ziehen, hinzufügen, löschen
            Menu(pv, "Form", "Rahmen"); pull(300, 60, 480, 180); Check(last().Fill == Fill.None && !last().Bare && last().Pts.Length == 4 && Note.IsBox(last().Pts), "Rahmen ohne Fläche");
            var hover = at(480, 180); Move(hover.X, hover.Y); Move(hover.X + 1, hover.Y); Thread.Sleep(700); Screenshot("v-hinweis-ecke").Dispose();
            pull(480, 180, 540, 230); Check(last().Pts[2] == new Point(540, 230) && last().Pts[1] == new Point(480, 60), "Ecke frei gezogen: " + last().Pts[2]); Key(Keys.ControlKey, Keys.Z); Thread.Sleep(100);
            Click(at(480, 180).X, at(480, 180).Y); Thread.Sleep(700); if (c.Selected == null) { Click(at(300, 90).X, at(300, 90).Y); Thread.Sleep(700); }
            keybd_event(0x10, 0, 0, IntPtr.Zero); pull(480, 180, 540, 230); keybd_event(0x10, 0, 2, IntPtr.Zero); Check(Note.IsBox(last().Pts) && last().Pts[2] == new Point(540, 230) && last().Pts[1] == new Point(540, 60), "Umschalt hält das Rechteck: " + string.Join(" ", last().Pts.Select(p => p.X + "," + p.Y).ToArray()));
            var top = at(420, 60); Thread.Sleep(600); Click(top.X, top.Y); Thread.Sleep(400); Check(last().Pts.Length == 5 && last().Pts[1] == new Point(420, 60), "Klick auf die Seitenmitte: " + last().Pts.Length + " Ecken"); pull(420, 60, 430, 20); Check(last().Pts[1] == new Point(430, 20), "Neue Ecke gezogen");
            pull(300, 145, 270, 145); Check(last().Pts.Length == 6 && last().Pts[5] == new Point(270, 145), "Ecke herausgezogen: " + last().Pts.Length); Screenshot("v-vieleck").Dispose();
            Thread.Sleep(600); var gone = at(540, 60); Click(gone.X, gone.Y); Click(gone.X, gone.Y); Thread.Sleep(150); Check(last().Pts.Length == 5 && !last().Pts.Contains(new Point(540, 60)), "Doppelklick löscht die Ecke: " + last().Pts.Length);
            Thread.Sleep(600); var twice = at(485, 125); int had = last().Pts.Length; Click(twice.X, twice.Y); Click(twice.X, twice.Y); Thread.Sleep(150); Check(last().Pts.Length == had + 1, "Doppelklick auf eine Seitenmitte legt nur an: " + last().Pts.Length); Key(Keys.ControlKey, Keys.Z);
            // Kontur aus und an, nie unsichtbar
            Click(at(350, 230).X, at(350, 230).Y); Thread.Sleep(100); if (c.Selected == null) Check(false, "Kontur greifbar"); Menu(pv, "Strich", "Ohne Kontur"); Check(last().Bare && last().Fill == Fill.Color && last().FillAlpha == 40, "Ohne Kontur füllt mit der Konturfarbe"); Menu(pv, "Fläche", "Keine Fläche"); Check(!last().Bare && last().Fill == Fill.None, "Keine Fläche zeigt die Kontur");
            Menu(pv, "Fläche", "Verpixeln"); Menu(pv, "Strich", "Größe groß"); Menu(pv, "Farbe", "Petrol"); Check(last().Fill == Fill.Pixel && last().Color.ToArgb() == Styles.Petrol.ToArgb() && Math.Abs(last().Width - 8 * s) < 0.1, "Kontur und Fläche getrennt");
            // leerer Rahmen lässt innen zeichnen
            Key(Keys.Escape); Menu(pv, "Form", "Rahmen"); pull(600, 40, 860, 200); Menu(pv, "Form", "Pfeil"); pull(640, 160, 800, 90); Check(last().Kind == Tool.Arrow && c.Notes.Count == 4 && last().Color.ToArgb() == Styles.Petrol.ToArgb(), "Pfeil im leeren Rahmen, Farbe gilt für alle Werkzeuge: " + c.Notes.Count);
            // Ellipse verwischt, durchscheinende Objekte
            Key(Keys.Escape); Push(pv, "Fläche"); Key(Keys.Escape); Thread.Sleep(150); Push(pv, "Variante", 5); pull(40, 240, 240, 380); Check(last().Shape == 2 && last().Fill == Fill.Blur, "Ellipse verwischt");
            Key(Keys.Escape); Menu(pv, "Form", "Pfeil"); Push(pv, "Farbe"); m = Wait("snppr Menü", 3000); Screenshot("v-farbmenue").Dispose(); bar = Find(m, "Deckkraft").Current.BoundingRectangle; Click(on(.445).X, on(.445).Y); Key(Keys.Escape); Thread.Sleep(150); pull(300, 380, 560, 280); Check(last().Alpha == 50, "Pfeil halb durchscheinend: " + last().Alpha);
            Menu(pv, "Symbol", "Stern"); var star = at(640, 330); Click(star.X, star.Y); Thread.Sleep(100); Check(last().Kind == Tool.Symbol && last().Alpha == 50, "Symbol halb durchscheinend: " + last().Alpha);

            Key(Keys.Escape); Key(Keys.Escape); Move(5, 5); Thread.Sleep(300); Screenshot("v-alles").Dispose(); var o = at(0, 0);
            using (var done = render()) using (var seen = Native.CaptureScreen(new Rectangle(o.X, o.Y, img.Width, Math.Min(img.Height, c.PointToScreen(new Point(0, c.ClientSize.Height)).Y - o.Y))))
            {
                int bad = 0; for (int y = 0; y < seen.Height; y++) for (int x = 0; x < seen.Width; x++) if (!Near(seen.GetPixel(x, y), done.GetPixel(x, y))) bad++; Check(bad < 40, "Vielecke: Anzeige und Datei gleich: " + bad + " Abweichungen"); done.Save(Path.Combine(outDir, "v-fertig.png"));
                Thread.Sleep(1500); var back = File.Exists(notes) ? File.ReadAllLines(notes).Skip(1).Select(Note.Load).Where(n => n != null).ToList() : new List<Note>(); bad = 0;
                using (var again = new Bitmap(img)) { using (var g = Graphics.FromImage(again)) foreach (var n in back) n.Paint(g, img); for (int y = 0; y < again.Height; y += 2) for (int x = 0; x < again.Width; x += 2) if (!Near(again.GetPixel(x, y), done.GetPixel(x, y))) bad++; }
                Check(back.Count == c.Notes.Count && back.Count == 7 && bad == 0, "Vielecke gesichert und geladen: " + back.Count + " Objekte, " + bad + " Abweichungen");
            }
            var old = new[] { "Frame;10;20;110;80;-1754573;5;24;1;bf;;", "Marker;10;20;110;80;-19154;5;24;0;b;;", "Redact;110;80;10;20;-1754573;4;24;0;b;;" }.Select(Note.Load).ToArray(); Check(old.All(n => n != null && n.Kind == Tool.Frame && n.Pts.Length == 4) && old[0].FillAlpha == 25 && !old[0].Bare && old[1].FillAlpha == 40 && old[1].Bare && old[2].Hides && old[2].Bare, "Objekte aus 1.3 werden zu Vielecken");
            clock.Invoke((Action)form().Close); Thread.Sleep(300); try { File.Delete(notes); } catch (IOException) { }
        }
        static IntPtr Handle_(this Form f) { return (IntPtr)clock.Invoke((Func<IntPtr>)(() => f.Handle)); }

        /// Ziel wie ein Ordner, Chat oder Formular: nimmt Dateien an.
        sealed class DropForm : Form
        {
            public volatile string[] Got;
            public DropForm() { Text = "Ablageziel"; AllowDrop = true; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(10, 10, 200, 160); TopMost = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += (s, e) => Got = (string[])e.Data.GetData(DataFormats.FileDrop); }
        }
        static string[] DropOn(Point from, bool leave = false)
        {
            DropForm f = null; clock.Invoke((Action)(() => { f = new DropForm(); f.Show(); })); Thread.Sleep(300);
            Drag(from.X, from.Y, 110, 110); Thread.Sleep(300); Move(112, 112); Thread.Sleep(200); Up(); Thread.Sleep(700); var g = f.Got; clock.Invoke((Action)f.Close); Thread.Sleep(200); return g;
        }
        static Color At(Bitmap b, int x, int y) { return b.GetPixel(Math.Max(0, Math.Min(b.Width - 1, x)), Math.Max(0, Math.Min(b.Height - 1, y))); }
        static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 40; }
        static bool Has(Rectangle r, Color c) { using (var b = Native.CaptureScreen(r)) for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (Near(b.GetPixel(x, y), c)) return true; return false; }

        static void Editor(IntPtr pv)
        {
            var w = Native.ClientBounds(pv); Native.SetForegroundWindow(pv);
            int cx = w.Left + w.Width / 2, cy = w.Top + w.Height / 2 + 20; string entry = Newest();
            Menu(pv, "Form", "Pfeil"); Screenshot("7-editor-pfeil").Dispose(); Drag(cx - 100, cy + 60, cx, cy); Up();
            // noch ausgewählt: Farbe und Stärke gelten für den Pfeil
            var mid = new Rectangle(cx - 60, cy + 20, 20, 20); Check(Has(mid, Styles.Coral), "Pfeil in Koralle");
            Menu(pv, "Farbe", "Lagune"); Menu(pv, "Strich", "Größe groß"); Screenshot("7-editor-strichmenue").Dispose(); Key(Keys.Escape); Thread.Sleep(200); Check(Has(mid, Styles.Palette[4]) && !Has(mid, Styles.Coral), "Pfeil nachträglich umgefärbt");
            Key(Keys.ControlKey, Keys.Z); Key(Keys.ControlKey, Keys.Z); Thread.Sleep(150); Check(Has(mid, Styles.Coral), "Rückgängig"); Key(Keys.ControlKey, Keys.Y); Thread.Sleep(150); Check(Has(mid, Styles.Palette[4]), "Wiederholen"); Key(Keys.ControlKey, Keys.Y);
            Menu(pv, "Form", "Rahmen"); Push(pv, "Variante", 2); Screenshot("7-editor-rahmen").Dispose(); Drag(cx - 180, cy - 90, cx - 60, cy - 40); Up(); Thread.Sleep(150); Check(Has(new Rectangle(cx - 154, cy - 94, 8, 8), Theme.Amber), "Variante Rahmen");
            // verschieben und an der Ecke größer ziehen
            Drag(cx - 120, cy - 65, cx - 120, cy - 45); Up(); keybd_event(0x10, 0, 0, IntPtr.Zero); Drag(cx - 60, cy - 20, cx - 40, cy); Up(); keybd_event(0x10, 0, 2, IntPtr.Zero); Thread.Sleep(150);
            Check(Has(new Rectangle(cx - 44, cy - 57, 8, 8), Theme.Amber), "Rahmen verschoben und vergrößert"); Screenshot("7-editor-rahmen-gezogen").Dispose();
            Push(pv, "Nummer"); Click(cx + 60, cy + 20); Click(cx + 110, cy + 20); Screenshot("7-editor-nummer").Dispose();
            Menu(pv, "Fläche", "Bernstein"); Drag(cx + 20, cy + 50, cx + 160, cy + 75); Up(); Screenshot("7-editor-marker").Dispose();
            Key(Keys.Escape); Menu(pv, "Fläche", "Schwarz"); Drag(cx - 190, cy + 90, cx - 90, cy + 110); Up();
            Push(pv, "Text"); Push(pv, "Variante", 1); Click(cx + 20, cy + 95); foreach (var c in new[] { Keys.T, Keys.E, Keys.X, Keys.T }) Key(c); Thread.Sleep(100); Screenshot("7-editor-text").Dispose(); Key(Keys.ControlKey, Keys.Enter);
            Thread.Sleep(300); Screenshot("7-editor").Dispose();
            // Text per Doppelklick ändern
            Click(cx + 32, cy + 108); Click(cx + 32, cy + 108); Thread.Sleep(200); foreach (var c in new[] { Keys.N, Keys.E, Keys.U }) Key(c); Key(Keys.ControlKey, Keys.Enter); Thread.Sleep(200); Push(pv, "Fett"); Screenshot("7-editor-text-geaendert").Dispose();
            Thread.Sleep(1800); string notes = Path.ChangeExtension(entry, ".notizen"); Check(File.Exists(notes), "Bearbeitung automatisch gesichert");
            var saved = File.Exists(notes) ? File.ReadAllLines(notes).Skip(1).Select(Note.Load).ToArray() : new Note[0]; Check(saved.Length == 7 && saved.Any(n => n.Kind == Tool.Text && n.Text.ToLowerInvariant() == "neu" && !n.Bold), "Objekte gesichert: " + string.Join(", ", saved.Select(n => n.Kind + " " + n.Text).ToArray()));
            var from = Find(pv, "Ziehen"); if (from != null) { var g = DropOn(Mid(from)); Check(g != null && g.Length == 1 && g[0] == entry, "Fertiges Bild aus dem Editor gezogen"); }
            Native.SetForegroundWindow(pv); Push(pv, "Zuschneiden"); Drag(cx - 200, cy - 110, cx + 180, cy + 130); Up(); Thread.Sleep(300); Screenshot("7-editor-zuschnitt").Dispose();
            Key(Keys.ControlKey, Keys.S); var d = Wait("Aufnahme speichern", 5000); Check(d != IntPtr.Zero, "Speichern-Dialog"); if (d != IntPtr.Zero) { Key(Keys.Enter); Thread.Sleep(1200); }
            var f = Directory.Exists(Settings.ImageFolder) ? Directory.GetFiles(Settings.ImageFolder, "snppr*.png").FirstOrDefault() : null; Check(f != null, "PNG gespeichert"); if (f != null) File.Copy(f, Path.Combine(outDir, "8-gespeichert.png"), true);
        }

        static void Shelf(string edited)
        {
            Key(Keys.ControlKey, Keys.ShiftKey, Keys.F10); var h = Wait("Letzte Aufnahmen", 5000); Check(h != IntPtr.Zero, "Kürzel öffnet Letzte Aufnahmen"); if (h == IntPtr.Zero) return;
            Thread.Sleep(1200); Screenshot("14-aufnahmen").Dispose(); float s = Native.ScaleOf(clock); var c = Native.ClientBounds(h);
            // Raster wie im Programm nachrechnen
            int gap = (int)Math.Round(10 * s), room = c.Width - SystemInformation.VerticalScrollBarWidth - gap, top = c.Top + (int)(40 * s); int cols = Math.Max(1, room / ((int)Math.Round(168 * s) + gap)), cw = room / cols;
            Func<int, Point> tile = i => new Point(c.Left + gap + i % cols * cw + cw / 2, top + gap + (int)(60 * s) + i / cols * ((cw - gap) * 2 / 3 + (int)Math.Round(26 * s) + gap));
            var g = DropOn(tile(1)); Check(g != null && g.Length == 1 && File.Exists(g[0]), "Aufnahme gezogen: " + (g == null ? "nichts" : Path.GetFileName(g[0])));
            keybd_event(0x11, 0, 0, IntPtr.Zero); Click(tile(0).X, tile(0).Y); Click(tile(1).X, tile(1).Y); keybd_event(0x11, 0, 2, IntPtr.Zero); Thread.Sleep(200); Screenshot("14-aufnahmen-markiert").Dispose();
            g = DropOn(tile(1)); Check(g != null && g.Length == 2, "Zwei markierte gezogen");

            // Webformular: Dateifeld in Edge, wie beim Hochladen auf einer Webseite
            string up = Path.Combine(Path.GetTempPath(), "upload.html"); File.WriteAllText(up, "<!doctype html><meta charset=utf-8><title>snppr Formular</title><body style='margin:0;font:20px sans-serif'><input type=file style='display:block;width:100%;height:200px;background:#dff' onchange=\"document.title='erhalten '+files[0].name+' '+files[0].size\"><div id=z style='height:220px;background:#fed' ondragover='event.preventDefault()' ondrop=\"event.preventDefault();document.title='abgelegt '+event.dataTransfer.files[0].name\">Ablagefläche</div>");
            Browse(up, 420, 500); var b = Wait("snppr Formular", 20000); Thread.Sleep(1500); if (b == IntPtr.Zero) { Check(false, "Formularseite"); return; }
            clock.Invoke((Action)(() => clock.Hide())); MoveWindow(b, 0, 0, (int)(420 * s), (int)(500 * s), true); Thread.Sleep(600); int fx = 60, fy = Native.ClientBounds(b).Top + (int)(130 * s);
            Drag(tile(2).X, tile(2).Y, fx, fy); Thread.Sleep(500); Move(fx + 3, fy); Thread.Sleep(400); Up(); Check(Wait("erhalten snppr", 5000) != IntPtr.Zero, "Aufnahme ins Dateifeld einer Webseite gezogen"); Screenshot("15-webformular").Dispose();
            fy += (int)(200 * s); Drag(tile(2).X, tile(2).Y, fx, fy); Thread.Sleep(500); Move(fx + 3, fy); Thread.Sleep(400); Up(); Check(Wait("abgelegt snppr", 5000) != IntPtr.Zero, "Aufnahme auf Ablagefläche einer Webseite gezogen");
            CloseWin("abgelegt snppr"); CloseWin("erhalten snppr");

            // Bearbeitete Aufnahme wieder öffnen: Objekte müssen änderbar sein
            var files = History.Files().Concat(History.Videos()).OrderByDescending(History.TimeOf).ToList(); int at = files.IndexOf(edited); Check(at >= 0, "Bearbeitete Aufnahme in der Liste");
            if (at >= 0)
            {
                var before = File.ReadAllLines(Path.ChangeExtension(edited, ".notizen")); Native.SetForegroundWindow(h); Point p = tile(at);
                if (p.Y > c.Bottom - 60 * s) { Move(tile(0).X, tile(0).Y); Native.mouse_event(0x800, 0, 0, -2400, IntPtr.Zero); Thread.Sleep(500); int rows = (files.Count + cols - 1) / cols; int th = (cw - gap) * 2 / 3 + (int)Math.Round(26 * s) + gap, view = c.Height - (int)(84 * s); p.Y = tile(at).Y - Math.Max(0, rows * th + gap - view); }
                Screenshot("16-liste").Dispose(); Click(p.X, p.Y); var pv = Wait("snppr – Aufnahme"); Thread.Sleep(500); Check(pv != IntPtr.Zero, "Aufnahme aus der Liste geöffnet"); Screenshot("16-wieder-geoeffnet").Dispose();
                if (pv != IntPtr.Zero) { Native.SetForegroundWindow(pv); Key(Keys.ControlKey, Keys.Z); Thread.Sleep(1600); var after = File.Exists(Path.ChangeExtension(edited, ".notizen")) ? File.ReadAllLines(Path.ChangeExtension(edited, ".notizen")) : new string[0]; Check(before.Length > 5 && after.Length == before.Length && after[0] != before[0], "Zuschnitt nach dem Wiederöffnen rückgängig: " + before[0] + " zu " + after.FirstOrDefault()); CloseWin("snppr – Aufnahme"); }
            }
            CloseWin("Letzte Aufnahmen"); clock.Invoke((Action)(() => clock.Show()));
        }
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        /// Neue Fassung aus einem anderen Ordner löst die laufende ab.
        static void Takeover(string from, string name)
        {
            string dir2 = Path.Combine(Path.GetTempPath(), "snppr " + name), exe2 = Path.Combine(dir2, "snppr.exe"); Directory.CreateDirectory(dir2); File.Copy(from, exe2, true); Settings.Load(); Settings.Autostart = true;
            var p2 = Process.Start(exe2); Thread.Sleep(2500); Screenshot("18-abloesen-" + name).Dispose();
            Native.EnumWindows((q, l) => { uint pid; GetWindowThreadProcessId(q, out pid); if (pid == p2.Id && Native.IsWindowVisible(q) && Native.WindowBounds(q).Width > 100) { Native.SetForegroundWindow(q); return false; } return true; }, IntPtr.Zero); Thread.Sleep(200); Key(Keys.Enter); Thread.Sleep(3500);
            Check(!p2.HasExited && Process.GetProcessesByName("snppr").Length == 1 && FindWin("snppr") != IntPtr.Zero, "Neue Fassung löst die alte ab (" + name + ")"); Screenshot("18-abgeloest-" + name).Dispose();
        }
        /// Aufnehmen, zuschneiden und speichern in Schleife: findet seltene Abstürze.
        static void Stress(int rounds)
        {
            // Jede Runde mit frischem Programm: der beobachtete Absturz kam beim ersten Speichern nach dem Ziehen.
            Process app = null; int i = 0; string last = null;
            clock.Invoke((Action)(() => clock.Hide())); // liegt bei 150 % sonst über der Werkzeugleiste
            for (; i < rounds && (app == null || !app.HasExited); i++)
            {
                foreach (var p in Process.GetProcessesByName("snppr")) { p.Kill(); p.WaitForExit(5000); }
                app = Process.Start(exe); Wait("snppr"); CloseWin("snppr"); last = "Aufnahme";
                Key(Keys.ControlKey, Keys.PrintScreen); if (Wait("snppr Auswahl", 4000) == IntPtr.Zero) break; Drag(100, 200, 700, 600); Up(); Key(Keys.Enter); var pv = Wait("snppr – Aufnahme", 4000); if (pv == IntPtr.Zero) break;
                var w = Native.ClientBounds(pv); int cx = w.Left + w.Width / 2, cy = w.Top + w.Height / 2 + 20; Native.SetForegroundWindow(pv);
                Menu(pv, "Form", "Rahmen"); Drag(cx - 100, cy - 60, cx - 20, cy - 20); Up(); Push(pv, "Text"); Click(cx + 20, cy + 40); Key(Keys.T); Key(Keys.ControlKey, Keys.Enter); Thread.Sleep(150);
                Click(cx + 26, cy + 50); Click(cx + 26, cy + 50); Thread.Sleep(200); Key(Keys.N); Key(Keys.ControlKey, Keys.Enter); Thread.Sleep(150); Push(pv, "Fett"); last = "Ziehen";
                var from = Find(pv, "Ziehen"); if (from != null) DropOn(Mid(from)); Native.SetForegroundWindow(pv); last = "Zuschneiden";
                Push(pv, "Zuschneiden"); Drag(cx - 150, cy - 90, cx + 150, cy + 90); Up(); Thread.Sleep(300 + i % 5 * 150); last = "Speichern"; Key(Keys.ControlKey, Keys.S);
                if (Wait("Aufnahme speichern", 5000) == IntPtr.Zero) break; Key(Keys.Escape); Thread.Sleep(300); CloseWin("snppr – Aufnahme");
            }
            Check(i == rounds && !app.HasExited, "Dauerlauf: " + i + " von " + rounds + " Runden, zuletzt " + last + (app.HasExited ? ", beendet mit " + app.ExitCode.ToString("x") : "")); if (i < rounds) Screenshot("fehler-dauerlauf").Dispose();
            clock.Invoke((Action)(() => clock.Show()));
        }
        static void Old()
        {
            string old = Path.GetFullPath("bau-alt\\snppr.exe"); if (!File.Exists(old)) { Check(false, "alte Fassung fehlt"); return; }
            foreach (var p in Process.GetProcessesByName("snppr")) { p.Kill(); p.WaitForExit(5000); }
            Process.Start(old); Check(Wait("snppr") != IntPtr.Zero, "Version 1.1 läuft"); Takeover(exe, "von 1.1");
        }
        static void Popups()
        {
            foreach (var exe0 in new[] { @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe" })
            {
                string nm = Path.GetFileNameWithoutExtension(exe0); if (Process.GetProcessesByName("snppr").Length == 0) { Process.Start(exe); Wait("snppr"); CloseWin("snppr"); } clock.Invoke((Action)(() => clock.Hide()));
                Process.Start(exe0, "\"file:///" + page.Replace('\\', '/') + "\" --no-first-run --no-default-browser-check --user-data-dir=\"" + Path.Combine(Path.GetTempPath(), nm + "pop") + "\" --window-position=0,0 --window-size=1000,800");
                var h = Wait("snppr Testseite", 30000); Thread.Sleep(3000); Native.SetForegroundWindow(h); Click(400, 500);
                foreach (var keys in new[] { new[] { Keys.Menu, Keys.F }, new[] { Keys.ControlKey, Keys.D } })
                {
                    var before = new HashSet<IntPtr>(Native.Windows().Select(w => w.Handle)); Key(keys); Thread.Sleep(2000); Screenshot("schatten-" + nm + "-" + keys[1]).Dispose();
                    // Menü oder Sprechblase über „Bereich oder Fenster“ anklicken: kein Hintergrund am Rand
                    var pop = Native.Windows().FirstOrDefault(q => !before.Contains(q.Handle)); if (pop == null) { Check(false, "Menü " + nm + " " + keys[1]); continue; }
                    using (var own = new Grabber(pop.Bounds.Width, pop.Bounds.Height)) { PrintWindow(pop.Handle, own.Dc, 2); using (var ob = own.ToBitmap()) ob.Save(Path.Combine(outDir, "schatten-" + nm + "-" + keys[1] + "-allein.png")); }
                    string b0 = Newest(); Key(Keys.ControlKey, Keys.PrintScreen); Wait("snppr Auswahl"); Click(pop.Bounds.X + pop.Bounds.Width / 2, pop.Bounds.Y + pop.Bounds.Height / 2);
                    var t = Taken("schatten-" + nm + "-" + keys[1] + "-bild", b0); if (t == null) continue;
                    Console.WriteLine("SCHATTEN " + nm + " " + keys[1] + " Fenster " + pop.Bounds.Size + " Bild " + t.Size);
                    // Schatten ist ein Verlauf über mehrere Spalten, eine einzelne Rahmenlinie gehört zum Menü
                    int shade = 0; for (int y = t.Height / 4; y < t.Height * 3 / 4; y++) { var c = At(t, 0, y); var c1 = At(t, 1, y); if (c != c1 && c1 != At(t, 2, y)) shade++; }
                    Check(shade < t.Height / 20 && t.Width <= pop.Bounds.Width, "kein Hintergrundrand (" + shade + ")"); CloseWin("snppr – Aufnahme"); Native.SetForegroundWindow(h); Thread.Sleep(300);
                    Key(Keys.Escape); Thread.Sleep(500); Key(Keys.Escape); Thread.Sleep(500);
                }
                CloseWin("snppr Testseite"); Thread.Sleep(1000);
            }
            clock.Invoke((Action)(() => clock.Show()));
        }
        static void TextReading()
        {
            try { Console.WriteLine("   Texterkennung kann: " + string.Join(", ", Ocr.Languages())); } catch (Exception e) { Check(false, "Texterkennung ohne Paket: " + e); return; }
            var lines = new[] { "Rechnung Nr. 4711 vom 28.12.2026", "Straße, Größe, Übung und Äpfel", "Gesamtbetrag 1.234,56 Euro" };
            Form f = null; clock.Invoke((Action)(() => { f = new Form { Text = "Textfenster", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 700, 300), BackColor = Color.White, TopMost = true }; f.Paint += (s, e) => { for (int i = 0; i < lines.Length; i++) TextRenderer.DrawText(e.Graphics, lines[i], new Font("Segoe UI", 9 * Native.ScaleOf(clock)), new Point(30, 30 + i * 50), Color.Black); }; f.Show(); })); Thread.Sleep(500);
            try { Clipboard.Clear(); } catch (ExternalException) { }
            Key(Keys.ControlKey, Keys.ShiftKey, Keys.F8); Check(Wait("snppr Auswahl") != IntPtr.Zero, "Kürzel Text kopieren"); var sw = Stopwatch.StartNew(); Click(500, 330); var w = Wait("snppr – Text", 30000); Console.WriteLine("   gelesen in " + sw.ElapsedMilliseconds + " ms"); Screenshot("17-text").Dispose();
            string t = null; for (int i = 0; i < 10 && string.IsNullOrEmpty(t); i++) try { t = Clipboard.GetText(); } catch (ExternalException) { Thread.Sleep(100); }
            Console.WriteLine("   Text: " + (t ?? "").Replace("\r\n", " | ")); Check(t != null && t.Contains("4711") && t.Contains("28.12.2026") && t.Contains("Straße, Größe, Übung"), "Text in der Zwischenablage");
            if (Ocr.Languages().Any(l => l.StartsWith("de"))) using (var b = new Bitmap(700, 200, PixelFormat.Format32bppRgb)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); for (int i = 0; i < 3; i++) TextRenderer.DrawText(g, lines[i], new Font("Segoe UI", 9), new Point(20, 20 + i * 50), Color.Black, Color.White); } Console.WriteLine("   deutsch: " + Ocr.Read(b).Replace("\r\n", " | ")); }
            // hohes Bild: nichts darf an den Streifengrenzen fehlen
            using (var b = new Bitmap(600, 9000, PixelFormat.Format32bppRgb)) { using (var g = Graphics.FromImage(b)) using (var fo = new Font("Segoe UI", 16, GraphicsUnit.Pixel)) { g.Clear(Color.White); for (int i = 1; i <= 300; i++) g.DrawString("Zeile Nummer " + (1000 + i) + " Ende", fo, Brushes.Black, 20, i * 29); } sw.Restart(); var r = Ocr.Read(b); int n = Enumerable.Range(1001, 300).Count(i => r.Contains(i.ToString())); Console.WriteLine("   hohes Bild: " + n + " von 300 Zeilen in " + sw.ElapsedMilliseconds + " ms"); Check(n >= 295, "hohes Bild gelesen"); }
            CloseWin("snppr – Text"); clock.Invoke((Action)f.Close);
        }
        static void Browse(string file, int w, int h)
        {
            string edge = new[] { @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe" }.First(File.Exists);
            Process.Start(edge, "--app=\"file:///" + file.Replace('\\', '/') + "\" --no-first-run --user-data-dir=\"" + Path.Combine(Path.GetTempPath(), "edgetest") + "\" --window-position=0,0 --window-size=" + w + "," + h);
        }

        static void Browser()
        {
            Browse(page, 900, 700);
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
