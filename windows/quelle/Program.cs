using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Snppr
{
    static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

        [STAThread]
        static void Main(string[] args)
        {
            bool first; Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);      // geht nur vor dem ersten Fenster
            Application.ThreadException += (s, e) => Report(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log(e.ExceptionObject);      // Fehler in Hintergrundfäden beenden das Programm, sollen aber eine Spur hinterlassen
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\snppr.beenden"))
            using (var one = new Mutex(true, @"Local\snppr.app", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\snppr.zeigen"))
            {
                if (!first && !(!args.Contains("--leise") && Replace(one, quit))) { AllowSetForegroundWindow(-1); show.Set(); return; }     // das Recht auf den Vordergrund an die laufende Fassung weitergeben
                quit.Reset();
                Settings.Load(); if (Settings.Autostart) Settings.Autostart = true;     // nach einem Update auf den neuen Ordner zeigen lassen
                using (var app = new App(!args.Contains("--leise")))
                {
                    var t = new Thread(() => { while (show.WaitOne()) app.Invoke(app.ShowMain); }) { IsBackground = true };
                    t.Start();
                    new Thread(() => { while (quit.WaitOne()) app.Invoke(app.Quit); }) { IsBackground = true }.Start();
                    Application.Run(app);
                }
                GC.KeepAlive(one);
            }
        }
        /// Läuft snppr schon aus einem anderen Ordner, ist das meist die Vorgängerversion: auf Wunsch ablösen.
        static bool Replace(Mutex one, EventWaitHandle quit)
        {
            Process old = null; string path = null; int me = Process.GetCurrentProcess().Id, session = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcessesByName("snppr"))
                try { if (p.Id != me && p.SessionId == session && !string.Equals(p.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) { old = p; path = p.MainModule.FileName; } }
                catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { }
            if (old == null) return false;
            string v = FileVersionInfo.GetVersionInfo(path).ProductVersion ?? ""; int plus = v.IndexOf('+'); if (plus > 0) v = v.Substring(0, plus);
            using (var front = new Form { TopMost = true, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterScreen, Size = Size.Empty, Opacity = 0 })
            {
                front.Show(); Native.SetForegroundWindow(front.Handle);
                if (MessageBox.Show(front, "Es läuft noch snppr " + v + " aus einem anderen Ordner:\n" + Path.GetDirectoryName(path) + "\n\nBeenden und snppr " + Application.ProductVersion.Split('+')[0] + " starten? Einstellungen und Aufnahmen bleiben erhalten. Eine laufende Videoaufnahme bitte vorher beenden.", "snppr", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return false;
            }
            try
            {
                // Ab 1.2 beendet sich snppr auf Zuruf selbst, ältere Fassungen kennen das nicht.
                quit.Set(); Version n; bool polite = Version.TryParse(v, out n) && n >= new Version(1, 2);
                if (!old.WaitForExit(polite ? 60000 : 500)) { if (polite) return false; old.Kill(); old.WaitForExit(5000); }
            }
            catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { return false; }
            try { return one.WaitOne(5000); } catch (AbandonedMutexException) { return true; }
        }
        static void Log(object e)
        {
            try { Directory.CreateDirectory(Settings.Dir); File.AppendAllText(Path.Combine(Settings.Dir, "fehler.txt"), DateTime.Now + " snppr " + Application.ProductVersion + "\r\n" + e + "\r\n\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static void Report(Exception e)
        {
            Log(e);
            MessageBox.Show("Es ist ein Fehler aufgetreten:\n" + e.Message + "\n\nEinzelheiten stehen in " + Path.Combine(Settings.Dir, "fehler.txt"), "snppr", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    sealed class App : ApplicationContext
    {
        public readonly Hotkeys Keys = new Hotkeys();
        readonly NotifyIcon tray; readonly Control ui = new Control(); readonly MainForm main;
        SettingsForm settings; ShelfForm history; RecorderBar rec; bool busy;

        public App(bool show)
        {
            var h = ui.Handle;      // Fenster für Aufrufe aus anderen Fäden
            main = new MainForm(this);
            Keys.Pressed += c => Run(c, false);
            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Segoe UI", 9f) };
            menu.Opening += (s, e) => Fill(menu); Fill(menu);
            tray = new NotifyIcon { Icon = Theme.AppIcon(SystemInformation.SmallIconSize.Width), Text = "snppr", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button != MouseButtons.Left) return; if (rec != null && rec.Busy) rec.Finish(); else ShowMain(); };
            RegisterKeys();
            if (show) ShowMain();
        }
        public void Invoke(Action a) { try { ui.BeginInvoke(a); } catch (InvalidOperationException) { } }

        void Fill(ContextMenuStrip m)
        {
            m.Items.Clear();
            if (rec != null && rec.Busy) { m.Items.Add("Aufnahme beenden", null, (s, e) => rec.Finish()); m.Items.Add(new ToolStripSeparator()); }
            foreach (var c in CommandInfo.All)
            {
                if (!c.Starts) continue;
                var id = c.Id; m.Items.Add(new ToolStripMenuItem(c.Title, null, (s, e) => Run(id, true)) { ShortcutKeyDisplayString = HotkeyText.Of(c.Current) });
                if (id == Command.Region && !Sizes.Last.IsEmpty) m.Items.Add(new ToolStripMenuItem("      Letzten wiederholen (" + Sizes.Text(Sizes.Last.Size) + ")", null, (s, e) => Run(Command.Repeat, true)) { ShortcutKeyDisplayString = HotkeyText.Of(CommandInfo.Of(Command.Repeat).Current) });
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem("Letzte Aufnahmen", null, (s, e) => ShowHistory()) { ShortcutKeyDisplayString = HotkeyText.Of(CommandInfo.Of(Command.Shelf).Current) });
            m.Items.Add("Einstellungen", null, (s, e) => ShowSettings());
            m.Items.Add("Webseite snppr.de", null, (s, e) => Theme.Open(Theme.Website));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("snppr beenden", null, (s, e) => Quit());
        }

        public void RegisterKeys() { Keys.Register(); main.Reload(); }
        public void ShowMain() { main.Show(); if (main.WindowState == FormWindowState.Minimized) main.WindowState = FormWindowState.Normal; main.Activate(); Native.SetForegroundWindow(main.Handle); }
        public void ReadFile(string f) { try { using (var s = File.OpenRead(f)) using (var i = Image.FromStream(s)) Ocr.Copy(new Bitmap(i), Invoke); } catch (IOException) { } }
        public void HideNote()
        {
            if (Settings.GetBool("HinweisGezeigt", false)) return;
            Settings.SetBool("HinweisGezeigt", true);
            tray.ShowBalloonTip(5000, "snppr läuft weiter", "Die Tastenkürzel gelten weiterhin. Das Fisch-Symbol liegt unten rechts neben der Uhr, eventuell hinter dem kleinen Pfeil.", ToolTipIcon.None);
        }
        public void ShowSettings() { if (settings == null || settings.IsDisposed) settings = new SettingsForm(this); settings.Show(); settings.Activate(); }
        public void ShowHistory() { if (history == null || history.IsDisposed) history = new ShelfForm(this); history.Quiet = false; history.Show(); if (history.WindowState == FormWindowState.Minimized) history.WindowState = FormWindowState.Normal; history.Activate(); Native.SetForegroundWindow(history.Handle); }
        public void OpenFile(string f)
        {
            foreach (Form o in Application.OpenForms) { var p = o as PreviewForm; if (p != null && p.Entry == f) { if (p.WindowState == FormWindowState.Minimized) p.WindowState = FormWindowState.Normal; p.Activate(); return; } }
            try { Rectangle crop; List<Note> notes; var b = History.Open(f, out crop, out notes); new PreviewForm(b, null, f, crop, notes).Show(); }
            catch (IOException) { if (history != null && !history.IsDisposed) history.Reload(); }
        }
        public void Quit()
        {
            if (rec != null && rec.Busy) { MessageBox.Show("Es läuft noch eine Videoaufnahme. Bitte zuerst beenden.", "snppr"); return; }
            foreach (var p in Application.OpenForms.OfType<PreviewForm>().ToArray()) p.Close();
            History.Flush(); tray.Visible = false; ExitThread();
        }

        public void Run(Command c, bool fromUi)
        {
            if (c == Command.Video && rec != null) { rec.Toggle(); return; }
            if (c == Command.VideoPause) { if (rec != null) rec.TogglePause(); return; }
            if (c == Command.Shelf) { if (!busy) ShowHistory(); return; }
            if (busy) return;
            if (c == Command.Repeat && Sizes.Last.IsEmpty) c = Command.Region;      // noch nichts zu wiederholen
            var before = Sizes.Last; busy = true; bool shelf = history != null && !history.IsDisposed && history.Visible;
            bool wait = fromUi;
            foreach (Form f in new Form[] { main, settings, history }) if (f != null && !f.IsDisposed && f.Visible) { f.Hide(); wait = true; }
            if (wait) { Application.DoEvents(); Thread.Sleep(220); }     // Fenster und Menü ausblenden lassen
            try
            {
                switch (c)
                {
                    case Command.Region: case Command.Element:
                        Bitmap b; if (Overlay.Pick(c == Command.Region ? PickMode.Region : PickMode.Element, out b) != null) Taken(b, null);
                        break;
                    case Command.Repeat:
                        var l = Sizes.Last; string bad = Sizes.Problem(l.Width, l.Height);
                        if (bad != null) MessageBox.Show("Der letzte Bereich hatte " + Sizes.Text(l.Size) + " Bildpunkte. " + bad, "snppr"); else Taken(Native.CaptureScreen(Sizes.LastPlaced()), null);
                        break;
                    case Command.Text: Bitmap tb; if (Overlay.Pick(PickMode.Text, out tb) != null) Ocr.Copy(tb, Invoke); break;
                    case Command.Screen: Taken(Native.CaptureScreen(Screen.FromPoint(Cursor.Position).Bounds), null); break;
                    case Command.Scroll: Scroll(); break;
                    case Command.Video:
                        Bitmap no; var p = Overlay.Pick(PickMode.Video, out no); if (p == null) break;
                        if (p.WholeWindow && p.Window != IntPtr.Zero) Native.SetForegroundWindow(p.Window);
                        rec = new RecorderBar(p.Rect, p.WholeWindow ? p.Window : IntPtr.Zero);
                        rec.Done += (f, n) => new VideoDoneForm(f, n).Show();
                        rec.FormClosed += (s, e) => { rec = null; if (shelf && !history.IsDisposed) { history.Reload(); history.Return(); } };
                        rec.Show(); break;
                }
            }
            finally { busy = false; if (Sizes.Last != before) main.Reload(); if (shelf && rec == null && !history.IsDisposed) history.Return(); }
        }

        void Taken(Bitmap b, string note)
        {
            string entry = History.Add(ImageOut.Part(b, 0, b.Height));
            if (Settings.GetBool("Autokopie", false)) try { Clip.Image(b); } catch (System.Runtime.InteropServices.ExternalException) { }
            new PreviewForm(b, note, entry).Show();
        }

        void Scroll()
        {
            Bitmap no; var p = Overlay.Pick(PickMode.Scroll, out no); if (p == null) return;
            if (p.Rect.Width < 40 || p.Rect.Height < 100) { MessageBox.Show("Der gewählte Ausschnitt ist zu klein zum Scrollen.", "snppr"); return; }
            if (p.Window != IntPtr.Zero) Native.SetForegroundWindow(p.Window);
            var job = new ScrollCapture(p.Rect); Bitmap result = null; Exception err = null;
            var st = new ScrollStatus(p.Rect, job.Stop); var hs = st.Handle;
            if (st.Usable) st.Show();
            job.Progress = h => Invoke(() => { if (!st.IsDisposed) st.Say(h); });
            using (var done = new ManualResetEvent(false))
            {
                var t = new Thread(() => { try { result = job.Run(p.Pointer, !p.Shift); } catch (Exception e) { err = e; } finally { done.Set(); } }) { IsBackground = true, Name = "Scrollen" };
                t.Start();
                while (!done.WaitOne(15)) Application.DoEvents();
            }
            st.Close();
            if (err != null) throw new InvalidOperationException("Die lange Aufnahme ist fehlgeschlagen: " + err.Message, err);
            Taken(result, job.Notice);
        }

        protected override void Dispose(bool d) { if (d) { Keys.Dispose(); tray.Dispose(); main.Dispose(); ui.Dispose(); } base.Dispose(d); }
    }
}
