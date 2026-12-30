using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Snppr
{
    /// Übliche Bildschirmgrößen in Bildpunkten, jeweils auch hochkant. Alle snppr-Varianten verwenden
    /// dieselbe Liste und dieselbe Regel (Vorbild: snppr/picker.js der Browsererweiterung).
    static class Sizes
    {
        public sealed class Format { public string Name; public Size[] List; }
        public struct Item { public int W, H; public string Name; public bool Fits; }
        public sealed class Fit { public Item[] List; public int Index; public Item Best { get { return List[Index]; } } }

        static Format F(string name, params int[] v) { return new Format { Name = name, List = Enumerable.Range(0, v.Length / 2).Select(i => new Size(v[2 * i], v[2 * i + 1])).ToArray() }; }
        public static readonly Format[] Formats =
        {
            F("4:3", 320, 240, 400, 300, 640, 480, 800, 600, 1024, 768, 1280, 960, 1600, 1200),
            F("3:2", 480, 320, 720, 480, 960, 640, 1200, 800, 1500, 1000, 2160, 1440, 2256, 1504, 3000, 2000),
            F("16:10", 640, 400, 960, 600, 1280, 800, 1440, 900, 1680, 1050, 1920, 1200, 2560, 1600),
            F("16:9", 320, 180, 480, 270, 640, 360, 854, 480, 960, 540, 1280, 720, 1366, 768, 1600, 900, 1920, 1080, 2560, 1440, 3840, 2160),
            F("21:9", 1280, 540, 1720, 720, 2560, 1080, 3440, 1440),
        };
        static readonly Item[] sorted = Formats.SelectMany(f => f.List.Select(s => new Item { W = s.Width, H = s.Height, Name = f.Name })).OrderBy(i => (long)i.W * i.H).ToArray();
        public static string Flip(string name) { return string.Join(":", name.Split(':').Reverse().ToArray()); }

        /// Die Größe, deren Ecke dem Mauszeiger am nächsten liegt. Was von der Startecke aus nicht passt, scheidet aus.
        /// Passt hochkant nichts mehr, gilt quer und umgekehrt. Null, wenn gar nichts passt.
        public static Fit Snap(int w, int h, int maxW, int maxH)
        {
            foreach (bool up in new[] { h > w, h <= w })
            {
                var l = new Item[sorted.Length]; int best = -1; double near = 0;
                for (int i = 0; i < l.Length; i++)
                {
                    var s = sorted[i]; l[i] = up ? new Item { W = s.H, H = s.W, Name = Flip(s.Name) } : s;
                    l[i].Fits = l[i].W <= maxW && l[i].H <= maxH; if (!l[i].Fits) continue;
                    double dx = l[i].W - w, dy = l[i].H - h, off = dx * dx + dy * dy;
                    if (best < 0 || off < near) { best = i; near = off; }
                }
                if (best >= 0) return new Fit { List = l, Index = best };
            }
            return null;
        }

        /// Grund, warum eine Größe nicht geht, sonst null.
        public static string Problem(int w, int h)
        {
            var a = SystemInformation.VirtualScreen;
            if (w > a.Width) return "Passt nicht: Der Bildschirm ist nur " + a.Width + " Bildpunkte breit.";
            if (h > a.Height) return "Passt nicht: Der Bildschirm ist nur " + a.Height + " Bildpunkte hoch.";
            return w < 10 || h < 10 ? "Mindestens 10 × 10 Bildpunkte." : null;
        }

        public static Rectangle Clamp(Rectangle r, Rectangle into)
        {
            r.X = Math.Max(into.X, Math.Min(r.X, into.Right - r.Width)); r.Y = Math.Max(into.Y, Math.Min(r.Y, into.Bottom - r.Height));
            return r;
        }

        // ---------- letzter Bereich ----------

        public static string Text(Size s) { return s.Width + " × " + s.Height; }
        /// Zuletzt aufgenommener Bereich, leer, wenn es noch keinen gibt.
        public static Rectangle Last
        {
            get
            {
                var m = Regex.Match(Settings.Get("LetzterBereich", ""), @"^(-?\d{1,6});(-?\d{1,6});(\d{1,6});(\d{1,6})$"); if (!m.Success) return Rectangle.Empty;
                var v = Enumerable.Range(1, 4).Select(i => int.Parse(m.Groups[i].Value)).ToArray(); return new Rectangle(v[0], v[1], v[2], v[3]);
            }
            set { Settings.Set("LetzterBereich", value.X + ";" + value.Y + ";" + value.Width + ";" + value.Height); }
        }
        /// Wo der letzte Bereich jetzt liegt. Seitdem kann ein Bildschirm fehlen oder kleiner geworden sein.
        public static Rectangle LastPlaced()
        {
            var r = Last; if (Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(r))) return Clamp(r, SystemInformation.VirtualScreen);
            return Clamp(r, SystemInformation.VirtualScreen.Contains(Clamp(r, Screen.PrimaryScreen.Bounds)) ? Screen.PrimaryScreen.Bounds : SystemInformation.VirtualScreen);
        }
    }

    /// Leiste in der Auswahl: feste Größe aus dem Menü oder getippt, tauschen, frei, letzter Bereich.
    /// Die Eingabe läuft über die Tasten der Auswahl, deshalb nimmt hier nichts den Fokus.
    sealed class SizeBar : Panel
    {
        readonly float k; readonly Label field, why; readonly FlatButton pick, again; readonly Panel menu;
        string typed = ""; bool fresh, tall;
        public Size Target { get; private set; }                     // leer = frei
        public event Action Changed, Free, Repeat; public event Action<bool> Preview;
        public event Action Resized;

        int S(double v) { return (int)Math.Round(v * k); }
        public SizeBar(float scale)
        {
            k = scale; BackColor = Theme.PetrolDark; Cursor = Cursors.Default; TabStop = false;
            int x = S(6), y = S(6), h = S(30);
            pick = B(this, "Größe \u25BE", x, y, h, () => Open(!menu.Visible)); pick.AccessibleName = "Größe"; x = pick.Right + S(4);
            field = new Label { Left = x, Top = y, Width = S(164), Height = h, Font = Theme.Ui(k, 13), TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.FromArgb(0x05, 0x4A, 0x4F), UseMnemonic = false };
            Controls.Add(field); x = field.Right + S(4);
            var turn = B(this, "\u21C4", x, y, h, Turn); turn.AccessibleName = "Breite und Höhe tauschen"; x = turn.Right + S(2);
            var free = B(this, "Frei", x, y, h, () => { Open(false); Set("", false); Raise(Free); }); x = free.Right + S(2);
            var last = Sizes.Last;
            again = B(this, "\u21BB " + Sizes.Text(last.Size) + "  (W)", x, y, h, () => TryRepeat()); again.AccessibleName = "Letzten Bereich wiederholen"; again.Visible = !last.IsEmpty;
            again.MouseEnter += (s, e) => { if (Preview != null) Preview(true); }; again.MouseLeave += (s, e) => { if (Preview != null) Preview(false); };
            if (!last.IsEmpty) x = again.Right;
            Width = x + S(6);
            why = new Label { Left = S(6), Top = y + h + S(3), Width = Width - S(12), Height = S(22), Font = Theme.Ui(k, 12.5f), ForeColor = Color.FromArgb(0xFF, 0xC9, 0xC2), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Visible = false };
            Controls.Add(why);
            menu = new Panel { Left = 0, Top = y + h + S(6), Visible = false, BackColor = Theme.PetrolDark }; Controls.Add(menu);
            Show(null); Fold();
        }
        static void Raise(Action a) { if (a != null) a(); }
        FlatButton B(Control parent, string text, int x, int y, int h, Action click)
        {
            var b = new FlatButton { Text = text, Style = FlatButton.Look.Dark, Scale_ = k, Left = x, Top = y, Height = h, TabStop = false };
            b.Width = b.Fit() - S(8); if (click != null) b.Click += (s, e) => click(); parent.Controls.Add(b); return b;
        }
        int BarWidth { get { return S(6) + (again.Visible || !Sizes.Last.IsEmpty ? again.Right : again.Left - S(2)); } }

        void Fold()
        {
            int w = BarWidth, h = S(42);
            if (why.Visible) { why.Top = h - S(3); h += S(24); why.Width = Math.Max(w, S(430)) - S(12); w = Math.Max(w, S(430)); }
            if (menu.Visible) { menu.Top = h; h += menu.Height + S(6); w = Math.Max(w, menu.Width); }
            Size = new Size(w, h);
            using (var p = Theme.Round(new RectangleF(0, 0, w, h), S(9))) { var old = Region; Region = new Region(p); if (old != null) old.Dispose(); }
            Raise(Resized);
        }
        public void Open(bool on)
        {
            if (on == menu.Visible) return;
            if (on) Fill();
            menu.Visible = on; pick.Text = on ? "Größe \u25B4" : "Größe \u25BE"; pick.AccessibleName = "Größe"; Fold();
        }
        void Fill()
        {
            menu.SuspendLayout(); foreach (Control c in new System.Collections.ArrayList(menu.Controls)) c.Dispose();
            int y = 0, right = 0;
            foreach (var f in Sizes.Formats)
            {
                int x = S(62), row = S(28);
                menu.Controls.Add(new Label { Text = tall ? Sizes.Flip(f.Name) : f.Name, Left = S(10), Top = y, Width = S(50), Height = row, Font = Theme.Ui(k, 13, true), ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft });
                foreach (var s in f.List)
                {
                    var z = tall ? new Size(s.Height, s.Width) : s; string bad = Sizes.Problem(z.Width, z.Height);
                    var b = B(menu, Sizes.Text(z), x, y, row, () => { Open(false); Set(z.Width + "×" + z.Height, true); });
                    if (b.Right > S(640)) { x = S(62); y += row; b.Location = new Point(x, y); }
                    b.Enabled = bad == null; b.Toggled = Target == z; x = b.Right; right = Math.Max(right, x);
                }
                y += row + S(2);
            }
            menu.Controls.Add(new Label { Text = "Blass: größer als der Bildschirm", Left = S(10), Top = y, Width = S(400), Height = S(22), Font = Theme.Ui(k, 12), ForeColor = Color.FromArgb(0xB9, 0xD6, 0xD8), TextAlign = ContentAlignment.MiddleLeft });
            menu.Size = new Size(right + S(8), y + S(22)); menu.ResumeLayout();
        }
        void Turn()
        {
            tall = !tall; var m = Regex.Match(typed, @"^(\d+)×(\d+)$");
            if (m.Success) Set(m.Groups[2].Value + "×" + m.Groups[1].Value, true);
            else if (menu.Visible) { Fill(); Fold(); }
        }
        public void TryRepeat()
        {
            var l = Sizes.Last; if (l.IsEmpty) return;
            string bad = Sizes.Problem(l.Width, l.Height); if (bad != null) { Show(bad); Fold(); return; }
            Raise(Repeat);
        }
        void Show(string bad)
        {
            field.Text = typed == "" ? "z. B. 1200x630 tippen" : typed.Replace("×", " × "); field.ForeColor = typed == "" ? Color.FromArgb(0xB9, 0xD6, 0xD8) : Color.White;
            why.Text = bad ?? ""; why.Visible = bad != null;
        }
        /// Eingabe vergessen, ohne etwas auszulösen: Der Rahmen wurde von Hand geändert.
        public void Forget() { typed = ""; Target = Size.Empty; Show(null); Fold(); }

        void Set(string text, bool keep)
        {
            typed = text; fresh = keep; Target = Size.Empty; string bad = null;
            var m = Regex.Match(text, @"^(\d+)×(\d+)$");
            if (m.Success)
            {
                int w = int.Parse(m.Groups[1].Value), h = int.Parse(m.Groups[2].Value);
                if (w < 10 || h >= 10) bad = Sizes.Problem(w, h);       // über eine unfertige Höhe noch nicht meckern
                if (bad == null && h >= 10) { Target = new Size(w, h); if (w != h) tall = h > w; }
            }
            Show(bad); if (menu.Visible) Fill(); Fold(); Raise(Changed);
        }
        /// Ziffern, x und Rücktaste. Falsch, wenn die Taste hier nichts bedeutet.
        public bool Type(Keys c)
        {
            string b = fresh ? "" : typed; int n = c >= Keys.D0 && c <= Keys.D9 ? c - Keys.D0 : c >= Keys.NumPad0 && c <= Keys.NumPad9 ? c - Keys.NumPad0 : -1;
            if (n >= 0) { if (b.Substring(b.IndexOf('×') + 1).Length < 5) Set(b + n, false); return true; }
            if (c == Keys.X || c == Keys.Multiply || c == Keys.Oemcomma || c == Keys.Space) { if (Regex.IsMatch(b, @"^\d+$")) Set(b + "×", false); return true; }
            if (c == Keys.Back) { Set(fresh || typed == "" ? "" : typed.Substring(0, typed.Length - 1), false); return true; }
            return false;
        }
    }
}
