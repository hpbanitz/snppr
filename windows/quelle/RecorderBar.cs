using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Snppr
{
    /// Roter Rahmen um den aufgenommenen Bereich, selbst nicht im Film.
    sealed class FrameForm : Form
    {
        readonly int t;
        public FrameForm(Rectangle r, float k)
        {
            t = Math.Max(2, (int)(3 * k));
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Amber; Enabled = false; Text = "snppr Rahmen"; Place(r);
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80 | 0x20 | 0x08000000 | 0x80000; return c; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m) { if (m.Msg == Native.WM_DPICHANGED) return; base.WndProc(ref m); }
        public void Place(Rectangle r)
        {
            r.Inflate(t, t); if (r == Bounds) return;
            bool size = r.Size != Size; Bounds = r;
            if (size) { var g = new Region(new Rectangle(0, 0, r.Width, r.Height)); g.Exclude(new Rectangle(t, t, r.Width - 2 * t, r.Height - 2 * t)); Region = g; }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Opacity = 1; Native.ExcludeFromCapture(Handle); }
    }

    /// Steuerleiste der Videoaufnahme: erst Ton wählen, dann Aufnahme, Pause, Beenden.
    sealed class RecorderBar : ScaledForm
    {
        enum Phase { Setup, Count, Running, Ending }
        Phase phase; readonly Func<Rectangle> source; readonly FrameForm frame; Recorder rec;
        readonly Timer timer = new Timer { Interval = 100 }; DateTime go; bool cancelled;
        Label time; FlatButton sys, mic, main, pause; string note; bool placed;
        public event Action<string, string> Done;      // Datei, Hinweis
        public bool Excluded;

        public RecorderBar(Rectangle area, IntPtr window)
        {
            Size size = area.Size;
            if (window == IntPtr.Zero) source = () => area;
            else
            {
                Point last = area.Location;
                source = () =>
                {
                    // Fenster verfolgen, wenn es verschoben wird; die Bildgröße bleibt.
                    if (Native.IsWindow(window) && !Native.IsIconic(window)) { var b = Native.WindowBounds(window); if (b.Width > 0) last = b.Location; }
                    return new Rectangle(last, size);
                };
            }
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = true; TopMost = true; BackColor = Theme.PetrolDark; Text = "snppr Videoaufnahme"; KeyPreview = true;
            Location = Screen.FromRectangle(area).WorkingArea.Location;
            frame = new FrameForm(area, 1);
            timer.Tick += (s, e) => Tick();
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Excluded = Native.ExcludeFromCapture(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); frame.Show(); timer.Start(); Activate(); main.Focus(); }

        protected override void Build()
        {
            int h = S(52), y = S(9), bh = S(34), x = S(14);
            bool setup = phase == Phase.Setup;
            var dot = new Panel { Left = x, Top = (h - S(12)) / 2, Width = S(12), Height = S(12) };
            dot.Paint += (s, e) => { e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using (var b = new SolidBrush(phase == Phase.Running && !rec.Clock.Paused ? Color.FromArgb(0xFF, 0x5A, 0x4A) : Color.FromArgb(150, 255, 255, 255))) e.Graphics.FillEllipse(b, 0, 0, dot.Width - 1, dot.Height - 1); };
            Controls.Add(dot); x += S(22);
            time = new Label { Left = x, Top = 0, Height = h, Width = S(phase == Phase.Running ? 74 : 150), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White, Font = Theme.Ui(K, 15, true), UseMnemonic = false };
            Controls.Add(time); x += time.Width + S(4);
            if (setup)
            {
                time.Text = "Bereit"; time.Width = S(64); x = time.Right + S(4);
                sys = Btn(this, "Systemton", Settings.GetBool("Systemton", false) ? "\uE767" : "\uE74F", FlatButton.Look.Dark, x, y, 0, bh, () => Flip("Systemton")); sys.Toggled = Settings.GetBool("Systemton", false); x += sys.Width + S(4);
                mic = Btn(this, "Mikrofon", "\uE720", FlatButton.Look.Dark, x, y, 0, bh, () => Flip("Mikrofon")); mic.Toggled = Settings.GetBool("Mikrofon", false); x += mic.Width + S(8);
                Ticks(sys); Ticks(mic);
                main = Btn(this, "Aufnahme starten", "", FlatButton.Look.Primary, x, y, 0, bh, Begin); x += main.Width + S(4);
            }
            else if (phase == Phase.Running)
            {
                pause = Btn(this, rec.Clock.Paused ? "Weiter" : "Pause", rec.Clock.Paused ? "\uE768" : "\uE769", FlatButton.Look.Dark, x, y, S(96), bh, TogglePause); x += pause.Width + S(4);
                main = Btn(this, "Beenden", "\uE71A", FlatButton.Look.Primary, x, y, 0, bh, Finish); x += main.Width + S(4);
            }
            if (phase == Phase.Setup || phase == Phase.Count)
            {
                var c = Btn(this, "", "\uE8BB", FlatButton.Look.Dark, x, y, bh, bh, Cancel); c.AccessibleName = "Abbrechen"; x += bh;
            }
            ClientSize = new Size(x + S(10), h);
            var g = Theme.Round(new RectangleF(0, 0, Width, Height), S(10)); Region = new Region(g);
            if (!placed) Place(); else Location = new Point(Math.Max(Screen.FromControl(this).WorkingArea.Left, center - Width / 2), Top);
            foreach (Control c in Controls) if (!(c is FlatButton)) Drag(c);
            Tick();
        }
        void Ticks(FlatButton b) { b.Text = (b.Toggled ? "\u2713 " : "") + b.Text; b.Width = b.Fit(); }
        void Flip(string key) { Settings.SetBool(key, !Settings.GetBool(key, false)); Refill(); }

        int center; Point grab;
        void Place()
        {
            var r = source(); var a = Screen.FromRectangle(r).WorkingArea; int gap = S(14);
            int y = r.Bottom + gap; if (y + Height > a.Bottom) y = r.Top - gap - Height; if (y < a.Top) y = a.Bottom - Height - gap;
            Location = new Point(Math.Max(a.Left + gap, Math.Min(a.Right - Width - gap, r.X + (r.Width - Width) / 2)), y); center = Left + Width / 2; placed = true;
        }
        void Drag(Control c)
        {
            c.MouseDown += (s, e) => grab = Cursor.Position;
            c.MouseMove += (s, e) => { if (e.Button != MouseButtons.Left) return; var p = Cursor.Position; Left += p.X - grab.X; Top += p.Y - grab.Y; grab = p; center = Left + Width / 2; };
        }

        void Begin()
        {
            if (phase != Phase.Setup) return;
            string file = Path.Combine(Settings.VideoFolder, "snppr " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".mp4");
            double[] q = { 0.1, 0.2, 0.35 };
            rec = new Recorder(source, new RecordOptions { File = file, SystemAudio = Settings.GetBool("Systemton", false), Microphone = Settings.GetBool("Mikrofon", false), Quality = q[Math.Max(0, Math.Min(2, Settings.GetInt("Videoqualität", 1)))] });
            Cursor = Cursors.WaitCursor;
            // Erst alles aufbauen, dann herunterzählen: Beim Start läuft der Kodierer schon.
            try { rec.Prepare(); }
            catch (Exception e)
            {
                Cursor = Cursors.Default; TopMost = false; rec = null;
                MessageBox.Show(this, "Die Aufnahme konnte nicht starten:\n" + e.Message + "\n\nBei Windows-Ausgaben mit dem Zusatz „N“ fehlt möglicherweise das kostenlose „Media Feature Pack“ von Microsoft.", "snppr", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                TopMost = true; return;
            }
            Cursor = Cursors.Default;
            rec.Started += () => Post(() => { phase = Phase.Running; Refill(); });
            rec.Finished += err => Post(() => End(err));
            go = DateTime.UtcNow.AddSeconds(Settings.GetBool("Vorlauf", true) ? 3 : 0);
            phase = Phase.Count; Refill();
            if (!Settings.GetBool("Vorlauf", true)) rec.Start();
        }
        void Post(Action a) { try { BeginInvoke(a); } catch (InvalidOperationException) { } }

        bool started;
        void Tick()
        {
            if (time == null) return;
            if (frame.IsHandleCreated) frame.Place(source());
            if (phase == Phase.Count)
            {
                double left = (go - DateTime.UtcNow).TotalSeconds;
                if (left <= 0) { time.Text = "Startet …"; if (!started) { started = true; rec.Start(); } }
                else time.Text = "Start in " + Math.Ceiling(left);
            }
            else if (phase == Phase.Running)
            {
                var t = TimeSpan.FromTicks(rec.Clock.Elapsed);
                time.Text = (t.Hours > 0 ? t.Hours + ":" : "") + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
            }
            else if (phase == Phase.Ending) time.Text = "Speichert …";
        }

        public void TogglePause()
        {
            if (phase != Phase.Running) return;
            if (rec.Clock.Paused) rec.Clock.Resume(); else rec.Clock.Pause();
            Refill();
        }
        /// Kürzel und Taskleistensymbol: je nach Stand starten, beenden oder abbrechen.
        public void Toggle() { if (phase == Phase.Setup) Begin(); else if (phase == Phase.Count) Cancel(); else Finish(); }
        public bool Busy { get { return phase == Phase.Running || phase == Phase.Ending; } }
        public void Finish() { if (phase != Phase.Running) return; phase = Phase.Ending; rec.Stop(); Refill(); }
        void Cancel() { cancelled = true; if (rec != null) { var r = rec; rec = null; r.Abort(); } Close(); }

        void End(string err)
        {
            if (cancelled || rec == null) return;
            note = err != null ? "Die Aufnahme wurde durch einen Fehler beendet: " + err : rec.AudioNotice;
            if (rec.Dropped > 30) note = (note == null ? "" : note + " ") + "Der Rechner kam nicht mit; das Video ruckelt an einigen Stellen. Ein kleinerer Bereich oder niedrigere Qualität hilft.";
            string f = rec.File; rec = null; cancelled = true; Close();
            if (Done != null) Done(f, note);
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape && phase < Phase.Running) { Cancel(); return true; } return base.ProcessCmdKey(ref m, k); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Busy && rec != null && !cancelled)
            {
                // Beim Herunterfahren oder Alt+F4 zuerst die Datei fertigschreiben.
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Finish(); return; }
                rec.Stop(); rec.WaitFinished(8000);
            }
            base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { timer.Dispose(); frame.Close(); base.OnFormClosed(e); }
    }

    sealed class VideoDoneForm : ScaledForm
    {
        readonly string file, note;
        public VideoDoneForm(string file, string note) { this.file = file; this.note = note; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; Text = "snppr – Video gespeichert"; Location = Screen.PrimaryScreen.WorkingArea.Location; }
        protected override void Build()
        {
            int w = S(500), p = S(20), y = S(18);
            Lab("Video gespeichert", p, y, w - 2 * p, S(26), 17, true); y += S(30);
            long size = File.Exists(file) ? new FileInfo(file).Length : 0;
            Lab(Path.GetFileName(file) + "  ·  " + (size / 1048576.0).ToString("0.0") + " MB", p, y, w - 2 * p, S(20)); y += S(20);
            var d = Lab(Path.GetDirectoryName(file), p, y, w - 2 * p, S(20), 12, false, Theme.Muted); d.AutoEllipsis = true; y += S(26);
            if (note != null) { var l = Lab(note, p, y, w - 2 * p, S(54), 12, false, Theme.Red); y += l.Height; }
            y += S(6); int x = p;
            x += Btn(this, "Abspielen", "\uE768", FlatButton.Look.Primary, x, y, 0, S(34), () => Theme.Open(file)).Width + S(8);
            x += Btn(this, "Im Ordner zeigen", "\uE838", FlatButton.Look.Normal, x, y, 0, S(34), () => System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\"")).Width + S(8);
            Btn(this, "Datei kopieren", "\uE8C8", FlatButton.Look.Normal, x, y, 0, S(34), () => { try { Clip.Files(file); } catch (System.Runtime.InteropServices.ExternalException) { } });
            ClientSize = new Size(w, y + S(52));
        }
        protected override void OnShown(EventArgs e) { Center(); base.OnShown(e); Activate(); }
    }
}
