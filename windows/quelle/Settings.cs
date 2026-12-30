using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Snppr
{
    /// Einstellungen als einfache Textdatei unter %APPDATA%\snppr.
    static class Settings
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "snppr");
        static readonly string file = Path.Combine(Dir, "einstellungen.txt");
        static readonly Dictionary<string, string> v = new Dictionary<string, string>();

        public static void Load()
        {
            v.Clear();
            try
            {
                if (!File.Exists(file)) return;
                foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) v[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(file, v.OrderBy(p => p.Key).Select(p => p.Key + " = " + p.Value).ToArray(), Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static string Get(string k, string def) { string s; return v.TryGetValue(k, out s) ? s : def; }
        public static void Set(string k, string val) { v[k] = val; Save(); }
        public static bool GetBool(string k, bool def) { return Get(k, def ? "ja" : "nein") == "ja"; }
        public static void SetBool(string k, bool b) { Set(k, b ? "ja" : "nein"); }
        /// Systemton ist von Haus aus an: Ein stummes Video überrascht mehr als eines mit Ton. Das Mikrofon schaltet nur der Nutzer ein.
        public static bool SystemAudio { get { return GetBool("Systemton", true); } set { SetBool("Systemton", value); } }
        public static bool Microphone { get { return GetBool("Mikrofon", false); } set { SetBool("Mikrofon", value); } }
        public static int GetInt(string k, int def) { int i; return int.TryParse(Get(k, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out i) ? i : def; }

        static string Folder(string key, Environment.SpecialFolder root)
        {
            string s = Get(key, "");
            return s != "" ? s : Path.Combine(Environment.GetFolderPath(root), "snppr");
        }
        public static string ImageFolder { get { return Folder("Bilderordner", Environment.SpecialFolder.MyPictures); } }
        public static string VideoFolder { get { return Folder("Videoordner", Environment.SpecialFolder.MyVideos); } }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("snppr") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("snppr", "\"" + Application.ExecutablePath + "\" --leise"); else k.DeleteValue("snppr", false);
            }
        }
    }

    enum Command { Region = 1, Element, Scroll, Screen, Video, VideoPause, Shelf, Text, Repeat }

    sealed class CommandInfo
    {
        public Command Id; public string Title, Key, Hint, Glyph; public Keys Default;
        public static readonly CommandInfo[] All =
        {
            new CommandInfo { Id = Command.Region, Title = "Bereich oder Fenster", Key = "Bereich", Default = Keys.Control | Keys.PrintScreen, Glyph = "\uE7A8", Hint = "Rechteck aufziehen oder ein Fenster anklicken" },
            new CommandInfo { Id = Command.Repeat, Title = "Letzten Bereich wiederholen", Key = "Wiederholen", Default = Keys.None, Glyph = "\uE72C", Hint = "" },
            new CommandInfo { Id = Command.Element, Title = "Element", Key = "Element", Default = Keys.Shift | Keys.PrintScreen, Glyph = "\uE8B3", Hint = "Knopf, Liste oder Fensterteil; Pfeiltasten verfeinern" },
            new CommandInfo { Id = Command.Scroll, Title = "Lange Aufnahme", Key = "Lang", Default = Keys.Control | Keys.Shift | Keys.PrintScreen, Glyph = "\uE8CB", Hint = "Scrollt den Inhalt durch und setzt ihn zusammen" },
            new CommandInfo { Id = Command.Text, Title = "Text kopieren", Key = "Text", Default = Keys.Control | Keys.Shift | Keys.F8, Glyph = "\uE8E9", Hint = "Bereich aufziehen, Schrift im Bild wird zu Text" },
            new CommandInfo { Id = Command.Screen, Title = "Ganzer Bildschirm", Key = "Bildschirm", Default = Keys.None, Glyph = "\uE740", Hint = "Der Bildschirm, auf dem der Mauszeiger steht" },
            new CommandInfo { Id = Command.Video, Title = "Video", Key = "Video", Default = Keys.Control | Keys.Shift | Keys.F9, Glyph = "\uE714", Hint = "Bereich, Fenster oder Bildschirm als MP4" },
            new CommandInfo { Id = Command.VideoPause, Title = "Video: Pause/Weiter", Key = "VideoPause", Default = Keys.None, Glyph = "\uE769", Hint = "" },
            new CommandInfo { Id = Command.Shelf, Title = "Letzte Aufnahmen", Key = "Verlauf", Default = Keys.Control | Keys.Shift | Keys.F10, Glyph = "\uE81C", Hint = "" },
        };
        /// Befehle, die als Kachel und Menüpunkt für eine neue Aufnahme erscheinen.
        public bool Starts { get { return Id != Command.VideoPause && Id != Command.Shelf && Id != Command.Repeat; } }
        public static CommandInfo Of(Command c) { return All.First(i => i.Id == c); }

        public Keys Current
        {
            get { string s = Settings.Get("Kürzel." + Key, null); int i; return s != null && int.TryParse(s, out i) ? (Keys)i : Default; }
            set { Settings.Set("Kürzel." + Key, ((int)value).ToString(CultureInfo.InvariantCulture)); }
        }
    }

    static class HotkeyText
    {
        public static string Of(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            if (c == Keys.None) return "";
            var p = new List<string>();
            if ((k & Keys.Control) != 0) p.Add("Strg");
            if ((k & Keys.Alt) != 0) p.Add("Alt");
            if ((k & Keys.Shift) != 0) p.Add("Umschalt");
            p.Add(Name(c));
            return string.Join("+", p.ToArray());
        }
        static string Name(Keys c)
        {
            if (c >= Keys.D0 && c <= Keys.D9) return ((char)('0' + (c - Keys.D0))).ToString();
            if (c >= Keys.NumPad0 && c <= Keys.NumPad9) return "Num " + (c - Keys.NumPad0);
            switch (c)
            {
                case Keys.PrintScreen: return "Druck"; case Keys.Insert: return "Einfg"; case Keys.Delete: return "Entf";
                case Keys.Home: return "Pos1"; case Keys.End: return "Ende"; case Keys.PageUp: return "Bild auf"; case Keys.PageDown: return "Bild ab";
                case Keys.Space: return "Leertaste"; case Keys.Pause: return "Pause"; case Keys.Scroll: return "Rollen";
                case Keys.Up: return "Pfeil hoch"; case Keys.Down: return "Pfeil runter"; case Keys.Left: return "Pfeil links"; case Keys.Right: return "Pfeil rechts";
            }
            return c.ToString();
        }
        /// Kürzel gelten überall in Windows, deshalb nur Tasten, die beim Schreiben nicht stören.
        public static bool Allowed(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            if (c == Keys.PrintScreen || c == Keys.Pause || c == Keys.Scroll) return true;
            if (c >= Keys.F1 && c <= Keys.F24) return c != Keys.F12 || (k & Keys.Modifiers) != 0;
            return (k & (Keys.Control | Keys.Alt)) != 0;
        }
    }

    /// Unsichtbares Fenster, das die systemweiten Tastenkürzel empfängt.
    sealed class Hotkeys : NativeWindow, IDisposable
    {
        public event Action<Command> Pressed;
        public readonly HashSet<Command> Conflicts = new HashSet<Command>();
        readonly List<int> ids = new List<int>();
        public Hotkeys() { CreateHandle(new CreateParams()); }

        public void Register()
        {
            Unregister(); Conflicts.Clear();
            foreach (var c in CommandInfo.All)
            {
                Keys k = c.Current; if ((k & Keys.KeyCode) == Keys.None) continue;
                uint m = 0x4000;
                if ((k & Keys.Alt) != 0) m |= 1; if ((k & Keys.Control) != 0) m |= 2; if ((k & Keys.Shift) != 0) m |= 4;
                if (Native.RegisterHotKey(Handle, (int)c.Id, m, (uint)(k & Keys.KeyCode))) ids.Add((int)c.Id); else Conflicts.Add(c.Id);
            }
        }
        public void Unregister() { foreach (int i in ids) Native.UnregisterHotKey(Handle, i); ids.Clear(); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && Pressed != null) Pressed((Command)m.WParam.ToInt32());
            base.WndProc(ref m);
        }
        public void Dispose() { Unregister(); DestroyHandle(); }
    }
}
