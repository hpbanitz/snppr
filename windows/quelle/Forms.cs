using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Snppr
{
    sealed class MainForm : ScaledForm
    {
        readonly App app; Bitmap logo = Theme.Logo();
        public MainForm(App a)
        {
            app = a; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; Location = Screen.PrimaryScreen.WorkingArea.Location;
        }
        bool centered;
        protected override void OnLoad(EventArgs e) { if (!centered) { Center(); centered = true; } base.OnLoad(e); }
        public void Reload() { if (IsHandleCreated) Refill(); }

        protected override void Build()
        {
            int w = S(440), p = S(18), y = S(16);
            var pic = new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Left = p, Top = y, Width = S(44), Height = S(44), BackColor = Color.Transparent };
            Controls.Add(pic);
            Lab("snppr", p + S(56), y - S(1), S(200), S(28), 20, true);
            Lab("Schnappt ein Stück Bildschirm", p + S(56), y + S(25), S(260), S(20), 12, false, Theme.Muted);
            y += S(60);
            foreach (var c in CommandInfo.All)
            {
                if (c.Id == Command.VideoPause) continue;
                var id = c.Id; bool bad = app.Keys.Conflicts.Contains(id);
                var b = Btn(this, c.Title, c.Glyph, FlatButton.Look.Tile, p, y, w - 2 * p, S(58), () => app.Run(id, true));
                b.Sub = c.Hint; string k = HotkeyText.Of(c.Current); b.Badge = bad ? "Kürzel belegt" : k; b.BadgeWarn = bad;
                y += S(64);
            }
            y += S(4); int x = p - S(6);
            x += Btn(this, "Letzte Aufnahmen", "\uE81C", FlatButton.Look.Link, x, y, 0, S(32), app.ShowHistory).Width;
            x += Btn(this, "Einstellungen", "\uE713", FlatButton.Look.Link, x, y, 0, S(32), app.ShowSettings).Width;
            var site = Btn(this, "snppr.de", "\uE774", FlatButton.Look.Link, x, y, 0, S(32), () => Theme.Open(Theme.Website));
            ClientSize = new Size(w, y + S(42));
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); app.HideNote(); }
            base.OnFormClosing(e);
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref m, k); }
    }

    /// Feld, das die nächste gedrückte Tastenkombination übernimmt.
    sealed class HotkeyBox : TextBox
    {
        public Keys Value; public event Action<Keys> Chosen; public event Action<string> Refused;
        public HotkeyBox(Keys v) { Value = v; ReadOnly = true; BackColor = Theme.Card; Text = Show(v); TextAlign = HorizontalAlignment.Center; ShortcutsEnabled = false; Cursor = Cursors.Hand; }
        static string Show(Keys k) { string s = HotkeyText.Of(k); return s == "" ? "nicht vergeben" : s; }
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); Text = "Tasten drücken …"; BackColor = Theme.Cream; }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); Text = Show(Value); BackColor = Theme.Card; }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            Keys c = k & Keys.KeyCode;
            if (c == Keys.Tab || c == Keys.PrintScreen) return base.ProcessCmdKey(ref m, k);
            if (c == Keys.Escape) { Parent.Focus(); Parent.SelectNextControl(this, true, true, false, true); return true; }
            Take(k); return true;
        }
        // Die Druck-Taste meldet Windows nur beim Loslassen.
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.PrintScreen) { Take(e.KeyData); e.Handled = true; } base.OnKeyUp(e); }
        void Take(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            if (c == Keys.ControlKey || c == Keys.ShiftKey || c == Keys.Menu || c == Keys.LWin || c == Keys.RWin || c == Keys.None) return;
            if (c == Keys.Delete && (k & Keys.Modifiers) == 0 || c == Keys.Back) k = Keys.None;
            else if (!HotkeyText.Allowed(k)) { if (Refused != null) Refused("Diese Taste würde beim Schreiben stören. Bitte mit Strg oder Alt kombinieren."); return; }
            Value = k; Text = Show(k); if (Chosen != null) Chosen(k);
        }
    }

    sealed class SettingsForm : ScaledForm
    {
        readonly App app; Label msg; string text = "";
        public SettingsForm(App a) { app = a; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; Text = "snppr – Einstellungen"; Location = Screen.PrimaryScreen.WorkingArea.Location; }
        protected override void OnShown(EventArgs e) { Center(); base.OnShown(e); }
        protected override void Build()
        {
            int w = S(520), p = S(20), y = S(16), cw = S(210);
            Lab("Tastenkürzel", p, y, w, S(24), 15, true); y += S(26);
            Lab("Feld anklicken und Tasten drücken. Entf löscht das Kürzel.", p, y, w - 2 * p, S(20), 12, false, Theme.Muted); y += S(24);
            foreach (var c in CommandInfo.All)
            {
                var info = c;
                Lab(c.Title, p, y + S(5), S(240), S(22));
                var b = new HotkeyBox(c.Current) { Left = w - p - cw, Top = y, Width = cw, Font = Theme.Ui(K, 13), AccessibleName = "Kürzel " + c.Title };
                if (app.Keys.Conflicts.Contains(c.Id)) { b.ForeColor = Theme.Red; }
                b.Enter += (s, e) => app.Keys.Unregister();
                b.Leave += (s, e) => { if (!IsDisposed) app.RegisterKeys(); };
                b.Refused += t => msg.Text = t;
                b.Chosen += k => Choose(info, k);
                Controls.Add(b); y += S(32);
            }
            msg = Lab(text != "" ? text : app.Keys.Conflicts.Count > 0 ? "Rote Kürzel sind von Windows oder einem anderen Programm belegt." : "", p, y, w - 2 * p, S(36), 12, false, Theme.Red); y += S(38);

            Lab("Video", p, y, w, S(24), 15, true); y += S(28);
            Lab("Qualität", p, y + S(4), S(100), S(22));
            var q = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = w - p - cw, Top = y, Width = cw, Font = Theme.Ui(K, 13), AccessibleName = "Videoqualität" };
            q.Items.AddRange(new object[] { "Kleine Datei", "Mittel", "Hoch" }); q.SelectedIndex = Math.Max(0, Math.Min(2, Settings.GetInt("Videoqualität", 1)));
            q.SelectedIndexChanged += (s, e) => Settings.Set("Videoqualität", q.SelectedIndex.ToString()); Controls.Add(q); y += S(34);
            y = Check("3 Sekunden herunterzählen, bevor die Aufnahme startet", y, p, w, Settings.GetBool("Vorlauf", true), v => Settings.SetBool("Vorlauf", v));
            y = Folder("Videos speichern in", y, p, w, () => Settings.VideoFolder, v => Settings.Set("Videoordner", v)); y += S(10);

            Lab("Allgemein", p, y, w, S(24), 15, true); y += S(28);
            y = Check("Screenshots sofort in die Zwischenablage kopieren", y, p, w, Settings.GetBool("Autokopie", false), v => Settings.SetBool("Autokopie", v));
            y = Check("Mit Windows starten", y, p, w, Settings.Autostart, v => { try { Settings.Autostart = v; } catch (UnauthorizedAccessException) { msg.Text = "Windows lässt den Autostart hier nicht zu."; } });
            Lab("Version " + Application.ProductVersion, p, y + S(8), S(140), S(20), 12, false, Theme.Muted);
            Btn(this, "snppr.de", "\uE774", FlatButton.Look.Link, p + S(130), y + S(1), 0, S(32), () => Theme.Open(Theme.Website));
            Btn(this, "Schließen", "", FlatButton.Look.Primary, w - p - S(100), y, S(100), S(34), Close).TabIndex = 0;
            ClientSize = new Size(w, y + S(50));
        }
        void Choose(CommandInfo info, Keys k)
        {
            text = "";
            if (k != Keys.None) foreach (var o in CommandInfo.All) if (o != info && o.Current == k) { o.Current = Keys.None; text = "„" + o.Title + "“ hatte dieses Kürzel und ist jetzt ohne."; }
            info.Current = k; app.RegisterKeys();
            if (app.Keys.Conflicts.Contains(info.Id)) text = HotkeyText.Of(k) + " ist von Windows oder einem anderen Programm belegt. Bitte ein anderes wählen.";
            BeginInvoke((Action)Refill);
        }
        int Check(string t, int y, int p, int w, bool on, Action<bool> set)
        {
            var c = new CheckBox { Text = t, Left = p, Top = y, Width = w - 2 * p, Height = S(28), Checked = on, Font = Theme.Ui(K, 13), UseMnemonic = false };
            c.CheckedChanged += (s, e) => set(c.Checked); Controls.Add(c); return y + S(30);
        }
        int Folder(string t, int y, int p, int w, Func<string> get, Action<string> set)
        {
            Lab(t, p, y + S(4), S(140), S(22));
            var l = Lab(get(), p + S(140), y + S(4), w - 2 * p - S(250), S(22), 12, false, Theme.Muted); l.AutoEllipsis = true;
            Btn(this, "Ändern", "", FlatButton.Look.Normal, w - p - S(100), y, S(100), S(30), () =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = get(), Description = t }) if (d.ShowDialog(this) == DialogResult.OK) { set(d.SelectedPath); l.Text = get(); }
            });
            return y + S(36);
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { app.RegisterKeys(); base.OnFormClosed(e); }
    }

    sealed class HistoryForm : ScaledForm
    {
        readonly App app; readonly List<Image> thumbs = new List<Image>();
        public HistoryForm(App a) { app = a; Text = "snppr – Letzte Aufnahmen"; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; Location = Screen.PrimaryScreen.WorkingArea.Location; }
        protected override void OnShown(EventArgs e) { Center(); base.OnShown(e); Activate(); }
        protected override void Build()
        {
            foreach (var t in thumbs) t.Dispose(); thumbs.Clear();
            int p = S(18), tw = S(168), th = S(112), gap = S(10), i = 0; var files = History.Files();
            foreach (var f in files)
            {
                Bitmap t; try { t = Thumb(f, tw - 2, th - 2); } catch (Exception e) when (e is IOException || e is ArgumentException || e is OutOfMemoryException) { continue; }
                thumbs.Add(t); string path = f;
                int x = p + i % 5 * (tw + gap), y = p + i / 5 * (th + S(34)); i++;
                var b = new PictureBox { Image = t, SizeMode = PictureBoxSizeMode.CenterImage, Left = x, Top = y, Width = tw, Height = th, BackColor = Theme.Card, BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
                b.Click += (s, e) => { app.OpenFile(path); };
                Controls.Add(b);
                string n = Path.GetFileNameWithoutExtension(f); DateTime d;
                if (DateTime.TryParseExact(n, "yyyy-MM-dd HH.mm.ss.fff", System.Globalization.CultureInfo.InvariantCulture, 0, out d)) n = d.ToString("dd.MM.yyyy HH:mm");
                Lab(n, x, y + th + S(4), tw, S(20), 12, false, Theme.Muted);
            }
            int rows = Math.Max(1, (i + 4) / 5), yy = p + rows * (th + S(34));
            if (i == 0) { Lab("Noch keine Aufnahmen.", p, p, S(300), S(24)); yy = p + S(40); }
            Lab("Aufbewahrt werden die letzten 10 Screenshots, nur auf diesem Rechner.", p, yy + S(8), S(460), S(20), 12, false, Theme.Muted);
            int w = 2 * p + 5 * tw + 4 * gap;
            var v = Btn(this, "Videoordner öffnen", "\uE8B7", FlatButton.Look.Normal, 0, yy, 0, S(34), () => { Directory.CreateDirectory(Settings.VideoFolder); Theme.Open(Settings.VideoFolder); }); v.Left = w - p - v.Width;
            if (i > 0) { var c = Btn(this, "Verlauf leeren", "\uE74D", FlatButton.Look.Normal, 0, yy, 0, S(34), () => { foreach (var f in History.Files()) try { File.Delete(f); } catch (IOException) { } Refill(); }); c.Left = v.Left - c.Width - S(8); }
            ClientSize = new Size(w, yy + S(50));
        }
        static Bitmap Thumb(string f, int w, int h)
        {
            using (var s = File.OpenRead(f)) using (var img = Image.FromStream(s, false, false))
            {
                // Lange Aufnahmen: oberen Teil zeigen statt eines schmalen Strichs.
                int sh = Math.Min(img.Height, img.Width * h / w * 3 / 2); double k = Math.Min(1, Math.Min((double)w / img.Width, (double)h / sh));
                var t = new Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(sh * k)));
                using (var g = Graphics.FromImage(t)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(img, new Rectangle(0, 0, t.Width, t.Height), new Rectangle(0, 0, img.Width, sh), GraphicsUnit.Pixel); }
                return t;
            }
        }
    }

    /// Kleine Anzeige während der langen Aufnahme.
    sealed class ScrollStatus : ScaledForm
    {
        Label l; readonly Action stop; readonly Rectangle area;
        public ScrollStatus(Rectangle area, Action stop)
        {
            this.area = area; this.stop = stop; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; BackColor = Theme.PetrolDark; Text = "snppr Lange Aufnahme"; Location = Screen.FromRectangle(area).WorkingArea.Location;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80 | 0x08000000; return c; } }
        public bool Usable;
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Usable = Native.ExcludeFromCapture(Handle) || !Bounds.IntersectsWith(area); }
        protected override void Build()
        {
            l = Lab("Lange Aufnahme läuft …", S(14), S(14), S(250), S(22), 13, true, Color.White);
            Btn(this, "Fertig (Esc)", "", FlatButton.Look.Dark, S(270), S(8), S(100), S(32), stop);
            ClientSize = new Size(S(380), S(48));
            var a = Screen.FromRectangle(area).WorkingArea; Location = new Point(a.X + (a.Width - Width) / 2, a.Bottom - Height - S(16));
            // Der Mauszeiger steht im oberen Viertel der Fläche und darf nicht auf dieser Anzeige landen.
            if (Bounds.Contains(new Point(Left + Width / 2, area.Top + area.Height / 4))) Top = a.Y + S(16);
        }
        public void Say(int h) { if (l != null) l.Text = "Lange Aufnahme läuft … " + h + " px"; }
    }
}
