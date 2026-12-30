using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Snppr
{
    /// Die letzten Aufnahmen, nur lokal. Je Aufnahme: "snppr <Zeit>.png" ist das fertige Bild; wurde es bearbeitet,
    /// liegen das Original (.urbild) und die Objekte (.notizen) daneben, damit alles änderbar bleibt.
    static class History
    {
        public const int Keep = 30;
        const string Stamp = "yyyy-MM-dd HH.mm.ss";
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "snppr", "verlauf");
        public static event Action Changed;        // aus einem Hintergrundfaden

        static readonly object l = new object();
        static Task tail = Task.FromResult(0);
        /// Alle Schreibvorgänge nacheinander, damit sich Aufnahme und Bearbeitung nicht überholen.
        static void Post(Action a)
        {
            lock (l) tail = tail.ContinueWith(_ =>
            {
                try { a(); }
                catch (IOException) { } catch (UnauthorizedAccessException) { } catch (System.Runtime.InteropServices.ExternalException) { } catch (OutOfMemoryException) { }
                var c = Changed; if (c != null) c();
            }, TaskScheduler.Default);
        }
        public static void Flush() { Task t; lock (l) t = tail; t.Wait(60000); }

        static string Side(string entry, string ext) { return Path.ChangeExtension(entry, ext); }

        public static string[] Files()
        {
            if (!Directory.Exists(Dir)) return new string[0];
            return Directory.GetFiles(Dir, "*.png").OrderByDescending(TimeOf).ThenByDescending(f => f, StringComparer.Ordinal).ToArray();
        }

        /// Zeitpunkt aus dem Dateinamen, auch für Einträge aus Version 1.0.
        public static DateTime TimeOf(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file); if (n.StartsWith("snppr ", StringComparison.Ordinal)) n = n.Substring(6);
            else if (n.StartsWith(VideoName, StringComparison.Ordinal) && n.Length >= VideoName.Length + Stamp.Length) n = n.Substring(VideoName.Length, 10) + " " + n.Substring(VideoName.Length + 11).Replace('-', '.');
            DateTime d; if (n.Length >= Stamp.Length && DateTime.TryParseExact(n.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return File.Exists(file) ? File.GetLastWriteTime(file) : DateTime.Now;
        }

        /// Videos heißen seit 1.3 wie in der Browsererweiterung: snppr-video_2026-12-29_19-38-21.mp4. Ältere heißen "snppr <Zeit>.mp4".
        public const string VideoName = "snppr-video_";
        public static IEnumerable<string> Videos()
        {
            string d = Settings.VideoFolder; if (!Directory.Exists(d)) return new string[0];
            return Directory.GetFiles(d, "snppr*.mp4").Where(f => { string n = Path.GetFileName(f); return n.StartsWith("snppr ", StringComparison.Ordinal) || n.StartsWith(VideoName, StringComparison.Ordinal); }).OrderByDescending(TimeOf);
        }

        static readonly HashSet<string> given = new HashSet<string>();
        static string NewPath()
        {
            string b = Path.Combine(Dir, "snppr " + DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture)), f = b + ".png";
            for (int i = 2; File.Exists(f) || !given.Add(f); i++) f = b + " (" + i + ").png";
            return f;
        }

        /// Legt eine neue Aufnahme an. Gibt das Bild danach frei.
        public static string Add(Bitmap img)
        {
            string f = NewPath();
            Post(() =>
            {
                using (img) { Directory.CreateDirectory(Dir); Write(img, f); SaveThumb(img, f); }
                foreach (var old in Files().Skip(Keep)) Remove(old);
            });
            return f;
        }

        /// Übernimmt eine Bearbeitung. Gibt das Bild danach frei.
        public static void Update(string entry, Bitmap rendered, Rectangle crop, string[] notes)
        {
            Post(() =>
            {
                using (rendered)
                {
                    if (!File.Exists(entry)) return;        // inzwischen gelöscht
                    if (!File.Exists(Side(entry, ".urbild"))) File.Copy(entry, Side(entry, ".urbild"));
                    var c = CultureInfo.InvariantCulture;
                    File.WriteAllLines(Side(entry, ".notizen"), new[] { string.Join(";", new[] { crop.X, crop.Y, crop.Width, crop.Height }.Select(v => v.ToString(c)).ToArray()) }.Concat(notes).ToArray(), Encoding.UTF8);
                    Write(rendered, entry); SaveThumb(rendered, entry);
                }
            });
        }

        /// Alle Bearbeitungen wurden rückgängig gemacht.
        public static void Revert(string entry)
        {
            Post(() =>
            {
                string o = Side(entry, ".urbild"); if (!File.Exists(entry) || !File.Exists(o)) return;
                File.Copy(o, entry, true); File.Delete(o); File.Delete(Side(entry, ".notizen")); File.Delete(Side(entry, ".vorschau"));
            });
        }

        /// Lädt das unbearbeitete Bild samt Ausschnitt und Objekten.
        public static Bitmap Open(string entry, out Rectangle crop, out List<Note> notes)
        {
            Flush(); crop = Rectangle.Empty; notes = new List<Note>();
            string o = Side(entry, ".urbild"), n = Side(entry, ".notizen"); bool edited = File.Exists(o) && File.Exists(n);
            if (edited)
            {
                var lines = File.ReadAllLines(n, Encoding.UTF8); var p = lines.Length > 0 ? lines[0].Split(';') : new string[0]; int x, y, w, h;
                if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h)) crop = new Rectangle(x, y, w, h);
                notes.AddRange(lines.Skip(1).Select(Note.Load).Where(q => q != null));
            }
            using (var s = File.OpenRead(edited ? o : entry)) using (var i = Image.FromStream(s)) return new Bitmap(i);
        }

        static void Write(Bitmap b, string f)
        {
            string t = f + ".teil"; b.Save(t, ImageFormat.Png);
            if (File.Exists(f)) { File.Copy(t, f, true); File.Delete(t); } else File.Move(t, f);
        }

        static void Remove(string entry) { foreach (var x in new[] { ".png", ".urbild", ".notizen", ".vorschau" }) File.Delete(Side(entry, x)); }
        public static void Delete(string entry) { Post(() => Remove(entry)); }
        public static void Clear() { Post(() => { foreach (var f in Files()) Remove(f); }); }

        // ---------- kleine Vorschau ----------

        const int TW = 400, TH = 260;
        static void SaveThumb(Image img, string entry) { using (var t = Shrink(img)) t.Save(Side(entry, ".vorschau"), ImageFormat.Png); }
        static Bitmap Shrink(Image img)
        {
            // Lange Aufnahmen: oberen Teil zeigen statt eines schmalen Strichs.
            int sh = Math.Max(1, Math.Min(img.Height, img.Width * TH / TW * 5 / 4)); double k = Math.Min(1, Math.Min((double)TW / img.Width, (double)TH / sh));
            var t = new Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(sh * k)));
            using (var g = Graphics.FromImage(t)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(img, new Rectangle(0, 0, t.Width, t.Height), new Rectangle(0, 0, img.Width, sh), GraphicsUnit.Pixel); }
            return t;
        }
        public static Bitmap Thumb(string entry)
        {
            string v = Side(entry, ".vorschau");
            if (!File.Exists(v)) using (var s = File.OpenRead(entry)) using (var i = Image.FromStream(s, false, false)) { var t = Shrink(i); try { t.Save(v, ImageFormat.Png); } catch (System.Runtime.InteropServices.ExternalException) { } return t; }
            using (var s = File.OpenRead(v)) using (var i = Image.FromStream(s)) return new Bitmap(i);
        }
        /// Bildgröße aus dem Dateikopf, ohne das Bild zu laden.
        public static Size SizeOf(string png)
        {
            var b = new byte[24]; using (var s = File.OpenRead(png)) if (s.Read(b, 0, 24) < 24) return Size.Empty;
            return new Size(b[16] << 24 | b[17] << 16 | b[18] << 8 | b[19], b[20] << 24 | b[21] << 16 | b[22] << 8 | b[23]);
        }
    }
}
