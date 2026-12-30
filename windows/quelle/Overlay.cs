using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Snppr
{
    enum PickMode { Region, Element, Scroll, Video, Text }

    sealed class Picked
    {
        public Rectangle Rect; public IntPtr Window; public bool WholeWindow, Shift; public Point Pointer;
    }

    /// Eingefrorenes Bild aller Bildschirme, auf dem ausgewählt wird. Durch das Einfrieren
    /// bleiben auch offene Menüs und Hinweisfenster im Bild.
    sealed class Overlay : Form
    {
        readonly PickMode mode;
        public readonly Rectangle Area = SystemInformation.VirtualScreen;
        public Bitmap Shot;
        Grabber bright, dim;
        readonly List<Native.Win> windows;
        ElementFinder finder; ElementFinder.Node node; readonly Stack<ElementFinder.Node> down = new Stack<ElementFinder.Node>();
        int ticket;
        Point start, mouse; bool dragging, pressed, manual;
        Rectangle sel; Native.Win win;
        Rectangle painted;
        public Picked Result;
        string hint;
        float k = 1;

        // Rahmen mit Zwischenschritt, festen Größen und Einrasten: nur bei Bereich und Video. Text und lange Aufnahme bleiben beim schnellen Aufziehen.
        readonly bool frames; SizeBar bar; FlatButton go;
        bool standing, moving, wasStanding; Rectangle frame;            // stehender Rahmen
        int gx, gy; Rectangle grabbed; Point grabAt;                    // angefasste Seite: -1, 0, 1; beide 0 = ganzer Rahmen
        Size offset;                                                    // Abstand des Zeigers von der angefassten Ecke
        Point nudge;
        bool alt, altReady;                                             // Alt aus dem Startkürzel zählt erst nach neuem Drücken
        Sizes.Fit fit; float rollAt; readonly Timer roller = new Timer { Interval = 15 };

        public Overlay(PickMode m)
        {
            mode = m;
            windows = Native.Windows();
            bright = new Grabber(Area.Width, Area.Height); bright.Grab(Area.X, Area.Y, Area.Width, Area.Height, false);
            Shot = bright.ToBitmap(); Shadow.Trim(windows, bright, Area);
            dim = new Grabber(Area.Width, Area.Height); Darken();
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            Bounds = Area; Cursor = Cursors.Cross; KeyPreview = true; Text = "snppr Auswahl";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer, true);
            switch (m)
            {
                case PickMode.Text: hint = "Text kopieren: Bereich mit dem Text aufziehen oder Fenster anklicken  ·  Esc: abbrechen"; break;
                case PickMode.Element: hint = "Element anklicken  ·  Pfeil hoch/runter: größer/kleiner  ·  links/rechts: Nachbar  ·  Esc: abbrechen"; break;
                case PickMode.Scroll: hint = "Inhalt anklicken, der gescrollt werden soll, oder Bereich aufziehen  ·  Umschalt+Klick: ab hier statt von oben  ·  Esc: abbrechen"; break;
            }
            frames = m == PickMode.Region || m == PickMode.Video; altReady = (ModifierKeys & Keys.Alt) == 0;
            if (frames) idle = hint = (m == PickMode.Video ? "Video: " : "") + "Bereich aufziehen oder Fenster anklicken  ·  Alt halten: Standardgröße  ·  Enter: ganzer Bildschirm  ·  Esc: abbrechen";
            roller.Tick += (s, e) => { if (fit == null) { roller.Stop(); return; } float d = fit.Index - rollAt; if (Math.Abs(d) < 0.02f) { rollAt = fit.Index; roller.Stop(); } else rollAt += d * 0.35f; Invalidate(RollRect()); };
            if (m == PickMode.Element || m == PickMode.Scroll)
            {
                finder = new ElementFinder();
                finder.Found += (n, t) => { try { BeginInvoke((Action)(() => { if (t == ticket && !dragging) UseNode(n); })); } catch (InvalidOperationException) { } };
            }
        }

        unsafe void Darken()
        {
            byte* s = (byte*)bright.Bits, d = (byte*)dim.Bits; long n = (long)Area.Width * Area.Height * 4;
            var lut = new byte[256]; for (int i = 0; i < 256; i++) lut[i] = (byte)(i * 0.55);
            for (long i = 0; i < n; i++) d[i] = lut[s[i]];
        }

        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; c.Style |= 0x02000000; return c; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = Area; k = Native.ScaleOf(this);
            Native.SetForegroundWindow(Handle); Activate(); Focus();
            Point p = PointToClient(Cursor.Position); mouse = p; if (frames) BuildBar(); Track(p);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED) return;
            if (m.Msg == 0x112 && ((long)m.WParam & 0xFFF0) == 0xF100) return;     // Alt soll nicht das Fenstermenü öffnen
            base.WndProc(ref m);
        }

        // ---------- Leiste und stehender Rahmen ----------

        string idle;
        void BuildBar()
        {
            bar = new SizeBar(k); Controls.Add(bar);
            go = new FlatButton { Text = mode == PickMode.Video ? "Übernehmen" : "Aufnehmen", Style = FlatButton.Look.Primary, Scale_ = k, Height = (int)(34 * k), Visible = false, TabStop = false, BackColor = Theme.PetrolDark };
            go.Width = go.Fit(); using (var p = Theme.Round(new RectangleF(1, 1, go.Width - 2, go.Height - 2), 5 * k)) go.Region = new Region(p); go.Click += (s, e) => Take(frame); Controls.Add(go);
            bar.Resized += PlaceBar;
            bar.Changed += () =>
            {
                nudge = Point.Empty;
                if (standing) { if (!bar.Target.IsEmpty) frame = Sizes.Clamp(new Rectangle(frame.Location, bar.Target), Area); Stand(frame); }
                else { Mood(); if (bar.Target.IsEmpty) Track(mouse); else SetSel(Fixed()); }
            };
            bar.Free += () => { standing = false; go.Visible = false; Mood(); Track(mouse); };
            bar.Repeat += () => Take(Sizes.LastPlaced());
            // Beim Darüberfahren zeigen, welcher Bereich aufgenommen würde.
            bar.Preview += on =>
            {
                if (on) { if (Sizes.Problem(Sizes.Last.Width, Sizes.Last.Height) == null) SetSel(Sizes.LastPlaced()); }
                else if (standing) SetSel(frame); else if (!bar.Target.IsEmpty) SetSel(Fixed()); else Track(mouse);
            };
            PlaceBar();
        }
        Rectangle ScreenAt(Point local) { return Local(Screen.FromPoint(new Point(local.X + Area.X, local.Y + Area.Y)).Bounds); }
        void PlaceBar()
        {
            if (bar == null) return;
            var s = ScreenAt(mouse); int gap = (int)(16 * k), x = s.X + (s.Width - bar.Width) / 2;
            var top = new Rectangle(x, s.Y + gap, bar.Width, bar.Height); var low = new Rectangle(x, s.Bottom - gap - (int)(44 * k) - bar.Height, bar.Width, bar.Height);
            // Dem stehenden Rahmen ausweichen, sonst sind seine Anfasser verdeckt.
            var f = Local(frame); f.Inflate((int)(12 * k), (int)(12 * k)); f.Height += (int)(40 * k);
            bar.Bounds = standing && f.IntersectsWith(top) && !f.IntersectsWith(low) ? low : top;
            var old = hintAt; hintAt = Rectangle.Empty; Renew(old); Renew(HintRect());
        }
        void Mood()
        {
            string take = mode == PickMode.Video ? "„Übernehmen“" : "„Aufnehmen“";
            hint = standing ? "Seiten und Ecken ziehen, innen verschieben  ·  Enter oder " + take + "  ·  Umschalt beim Aufziehen überspringt diesen Schritt  ·  Esc: abbrechen"
                : bar != null && !bar.Target.IsEmpty ? "Rahmen platzieren und klicken  ·  Pfeiltasten: 1 Bildpunkt, mit Umschalt 10  ·  Enter: " + (mode == PickMode.Video ? "übernehmen" : "aufnehmen") + "  ·  Esc: abbrechen" : idle;
            Cursor = !standing && bar != null && !bar.Target.IsEmpty ? Cursors.SizeAll : Cursors.Cross; PlaceBar();
        }
        void Stand(Rectangle r)
        {
            frame = sel = r; standing = true; Repaint(); Mood();
            var s = Local(Screen.FromPoint(new Point(r.Right - 1, r.Bottom - 1)).Bounds); var f = Local(r); int gap = (int)(10 * k);
            bool inside = f.Bottom + gap + go.Height > s.Bottom;
            go.Location = new Point(Math.Max(s.X + 2, Math.Min(f.Right - go.Width - (inside ? gap * 2 : 0), s.Right - go.Width - 2)), inside ? Math.Min(f.Bottom, s.Bottom) - go.Height - gap * 2 : f.Bottom + gap);
            go.Visible = bar.Visible = true;
        }
        /// Feste Größe: Rahmen mittig am Zeiger, ganz auf dem Bildschirm.
        Rectangle Fixed()
        {
            var t = bar.Target; var s = Screen.FromPoint(new Point(mouse.X + Area.X, mouse.Y + Area.Y)).Bounds;
            return Sizes.Clamp(new Rectangle(mouse.X + Area.X - t.Width / 2 + nudge.X, mouse.Y + Area.Y - t.Height / 2 + nudge.Y, t.Width, t.Height), t.Width <= s.Width && t.Height <= s.Height ? s : Area);
        }
        bool Hit(Point p, out int dx, out int dy)
        {
            var f = Local(frame); int near = (int)(9 * k); dx = dy = 0; if (!standing) return false;
            var o = f; o.Inflate(near, near); if (!o.Contains(p)) return false;
            dx = Side(p.X - f.X, f.Width, near); dy = Side(p.Y - f.Y, f.Height, near); return true;
        }
        static int Side(int v, int size, int near) { int a = Math.Abs(v), b = Math.Abs(v - size); return Math.Min(a, b) > near ? 0 : a < b ? -1 : 1; }
        static void Span(ref int from, ref int size, int d, int by, int lo, int hi)
        {
            if (d == 0) return;
            int still = d < 0 ? from + size : from, side = Math.Max(lo, Math.Min(hi, (d < 0 ? from : from + size) + by));
            if (Math.Abs(side - still) < 10) side = still + (side < still || side == still && d < 0 ? -10 : 10);
            if (side < lo) side = still + 10; if (side > hi) side = still - 10;
            from = Math.Min(still, side); size = Math.Abs(side - still);
        }
        void DragTo(Point p)
        {
            if (moving)
            {
                int bx = p.X - grabAt.X, by = p.Y - grabAt.Y; var r = grabbed;
                if (gx == 0 && gy == 0) { r.Offset(bx, by); r = Sizes.Clamp(r, Area); }
                else { int x = r.X, w = r.Width, y = r.Y, h = r.Height; Span(ref x, ref w, gx, bx, Area.X, Area.Right); Span(ref y, ref h, gy, by, Area.Y, Area.Bottom); r = new Rectangle(x, y, w, h); }
                frame = r; SetSel(r); return;
            }
            var a = new Point(start.X + Area.X, start.Y + Area.Y);
            var q = new Point(Math.Max(Area.X, Math.Min(Area.Right - 1, p.X + offset.Width + Area.X)), Math.Max(Area.Y, Math.Min(Area.Bottom - 1, p.Y + offset.Height + Area.Y)));
            int sw = Math.Abs(q.X - a.X) + 1, sh = Math.Abs(q.Y - a.Y) + 1; bool left = q.X < a.X, up = q.Y < a.Y; var was = fit;
            var on = Screen.FromPoint(a).Bounds; if (!on.Contains(q)) on = Area;
            fit = frames && alt && altReady ? Sizes.Snap(sw, sh, left ? a.X - on.X + 1 : on.Right - a.X, up ? a.Y - on.Y + 1 : on.Bottom - a.Y) : null;
            if (fit != null)
            {
                sw = fit.Best.W; sh = fit.Best.H;
                if (was == null) rollAt = fit.Index; else if (Math.Abs(rollAt - fit.Index) > 0.01f) roller.Start();      // beim ersten Zeigen gleich an der richtigen Stelle
            }
            var next = new Rectangle(left ? a.X - sw + 1 : a.X, up ? a.Y - sh + 1 : a.Y, sw, sh);
            if (next != sel || fit != null || was != null) { sel = next; Repaint(); }
        }
        void SetAlt(bool on)
        {
            if (!on) altReady = true;
            if (alt == on) return;
            alt = on; if (dragging && !moving) DragTo(mouse);
        }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Menu) { SetAlt(false); e.Handled = true; } base.OnKeyUp(e); }
        protected override void OnDeactivate(EventArgs e) { SetAlt(false); base.OnDeactivate(e); }

        /// Nimmt einen Rahmen auf und merkt ihn sich für „Letzten Bereich wiederholen“.
        void Take(Rectangle r) { sel = Rectangle.Intersect(r, Area); Sizes.Last = sel; Accept(false); }

        Rectangle RollRect()
        {
            int w = (int)(150 * k), h = (int)(22 * k) * 5, gap = (int)(20 * k); var s = ScreenAt(mouse);
            return new Rectangle(mouse.X + gap + w < s.Right ? mouse.X + gap : mouse.X - gap - w, Math.Max(s.Y + 4, Math.Min(mouse.Y - h / 2, s.Bottom - h - 4)), w, h);
        }
        void DrawRoll(Graphics g)
        {
            var r = RollRect(); int row = r.Height / 5; const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
            var st = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(r, 7 * k)) { using (var b = new SolidBrush(Color.FromArgb(24, 32, 34))) g.FillPath(b, path); g.SetClip(path, CombineMode.Intersect); }
            using (var f = Theme.Ui(k, 13)) using (var bold = Theme.Ui(k, 13, true))
                for (int i = 0; i < fit.List.Length; i++)
                {
                    int y = r.Y + (int)Math.Round((2 - rollAt + i) * row); if (y <= r.Y - row || y >= r.Bottom) continue;
                    var t = fit.List[i]; var line = new Rectangle(r.X, y, r.Width, row); bool on = i == fit.Index;
                    if (on) using (var b = new SolidBrush(Theme.Petrol)) g.FillRectangle(b, line);
                    line.Inflate(-(int)(9 * k), 0); var c = on ? Color.White : t.Fits ? Color.FromArgb(190, 196, 197) : Color.FromArgb(95, 104, 106);
                    TextRenderer.DrawText(g, t.W + " × " + t.H, on ? bold : f, line, c, F); TextRenderer.DrawText(g, t.Name, on ? bold : f, line, c, F | TextFormatFlags.Right);
                }
            g.Restore(st);
        }
        void DrawGrips(Graphics g, Rectangle r)
        {
            int z = (int)(5.5f * k); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Petrol)) using (var p = new Pen(Color.White, Math.Max(1.5f, 1.8f * k)))
                for (int i = 0; i < 9; i++)
                {
                    if (i == 4) continue; int x = r.X + (r.Width - 1) * (i % 3) / 2, y = r.Y + (r.Height - 1) * (i / 3) / 2;
                    using (var path = Theme.Round(new RectangleF(x - z, y - z, 2 * z, 2 * z), 2.5f * k)) { g.FillPath(b, path); g.DrawPath(p, path); }
                }
            g.SmoothingMode = SmoothingMode.Default;
        }

        void Track(Point c)
        {
            var p = new Point(c.X + Area.X, c.Y + Area.Y);
            if (bar != null) { if (standing) return; if (!bar.Target.IsEmpty) { SetSel(Fixed()); return; } }
            win = windows.Find(w => w.Bounds.Contains(p));
            if (finder == null) { SetSel(win == null ? Rectangle.Empty : win.Bounds); return; }
            manual = false; down.Clear();
            if (win == null) { node = null; SetSel(Rectangle.Empty); return; }
            if (node == null || !win.Bounds.Contains(node.Rect)) SetSel(mode == PickMode.Scroll ? Clip(Native.ClientBounds(win.Handle)) : win.Bounds);
            finder.At(win.Handle, win.Bounds, p, ++ticket);
        }
        Rectangle Clip(Rectangle r) { return Rectangle.Intersect(r, Area); }

        void UseNode(ElementFinder.Node n)
        {
            if (mode == PickMode.Scroll && !manual)
            {
                var s = n; while (s != null && !s.Scrolls) s = s.Parent;
                if (s == null) { node = n; if (win != null) SetSel(Clip(Native.ClientBounds(win.Handle))); return; }
                n = s;
            }
            node = n; SetSel(n.Rect);
        }

        void SetSel(Rectangle r)
        {
            if (r == sel) return;
            sel = r; Repaint();
        }
        Rectangle Local(Rectangle r) { return new Rectangle(r.X - Area.X, r.Y - Area.Y, r.Width, r.Height); }
        void Repaint()
        {
            var r = Local(sel); r.Inflate((int)(8 * k), (int)(34 * k)); r = Rectangle.Union(r, LabelRect()); if (fit != null) { var o = RollRect(); o.Inflate(2, 2); r = Rectangle.Union(r, o); }
            Invalidate(r); if (!painted.IsEmpty) Invalidate(painted);
            painted = r;
        }
        string SizeText() { return Sizes.Text(sel.Size) + (standing || dragging || bar == null || bar.Target.IsEmpty ? "" : mode == PickMode.Video ? "  ·  Klick übernimmt" : "  ·  Klick nimmt auf"); }
        Rectangle LabelRect()
        {
            var r = Local(sel); int w = (int)(110 * k), h = (int)(24 * k); string t = SizeText(); if (t.Length > 13) using (var f = Theme.Ui(k, 13)) w = TextRenderer.MeasureText(t, f).Width + (int)(12 * k);
            int y = r.Y - h - (int)(4 * k); if (standing) y -= (int)(5 * k); if (y < 0) y = r.Y + (int)((standing ? 10 : 4) * k);
            return new Rectangle(Math.Max(0, r.X), y, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var c = e.ClipRectangle;
            IntPtr dc = g.GetHdc();
            Native.BitBlt(dc, c.X, c.Y, c.Width, c.Height, dim.Dc, c.X, c.Y, Native.SRCCOPY);
            var r = Local(sel); var v = Rectangle.Intersect(r, c);
            if (!sel.IsEmpty) Native.BitBlt(dc, v.X, v.Y, v.Width, v.Height, bright.Dc, v.X, v.Y, Native.SRCCOPY);
            g.ReleaseHdc(dc);
            if (!sel.IsEmpty)
            {
                using (var p = new Pen(standing || fit != null || bar != null && !bar.Target.IsEmpty ? Color.FromArgb(0x24, 0xB4, 0xBB) : Theme.Amber, Math.Max(2, 2 * k)) { Alignment = PenAlignment.Inset }) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                if (standing) DrawGrips(g, Local(sel));
                if (fit == null)
                {
                    var lr = LabelRect();
                    using (var b = new SolidBrush(Theme.PetrolDark)) g.FillRectangle(b, lr);
                    using (var f = Theme.Ui(k, 13)) TextRenderer.DrawText(g, SizeText(), f, lr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            var hr = HintRect();
            if (fit != null) DrawRoll(g);
            if (!dragging && hr.IntersectsWith(c))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.Round(hr, 8 * k)) using (var b = new SolidBrush(Theme.PetrolDark)) g.FillPath(b, path);
                using (var f = Theme.Ui(k, 14)) TextRenderer.DrawText(g, hint, f, hr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }
        }
        /// Die geglätteten Kanten ragen einen Punkt über das Rechteck hinaus.
        void Renew(Rectangle r) { r.Inflate(2, 2); Invalidate(r); }
        Rectangle hintAt;
        Rectangle HintRect()
        {
            if (!hintAt.IsEmpty) return hintAt;
            var s = Local(Screen.FromPoint(new Point(mouse.X + Area.X, mouse.Y + Area.Y)).WorkingArea);
            Size t; using (var f = Theme.Ui(k, 14)) t = TextRenderer.MeasureText(hint, f, new Size((int)(s.Width * 0.85), 0), TextFormatFlags.WordBreak);
            int w = t.Width + (int)(32 * k), h = t.Height + (int)(18 * k);
            int y = mouse.Y > s.Y + s.Height / 2 ? s.Y + (int)(24 * k) : s.Bottom - h - (int)(24 * k);
            var at = new Rectangle(s.X + (s.Width - w) / 2, y, w, h);
            if (bar != null) { var o = bar.Bounds; o.Inflate((int)(8 * k), (int)(8 * k)); if (o.IntersectsWith(at)) at.Y = at.Y < s.Y + s.Height / 2 ? o.Bottom : o.Y - h; }
            return hintAt = at;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            pressed = true; start = mouse = e.Location; offset = Size.Empty; moving = false; wasStanding = standing;
            if (!frames || bar == null) return;
            bar.Open(false); if (!standing) return;
            if (Hit(e.Location, out gx, out gy))
            {
                bar.Forget(); var f = Local(frame);
                if (gx != 0 && gy != 0)
                {
                    // Ecke: wie beim Aufziehen von der gegenüberliegenden Ecke aus, also auch mit Alt.
                    start = new Point(gx < 0 ? f.Right - 1 : f.X, gy < 0 ? f.Bottom - 1 : f.Y);
                    offset = new Size((gx < 0 ? f.X : f.Right - 1) - e.X, (gy < 0 ? f.Y : f.Bottom - 1) - e.Y);
                }
                else { moving = true; grabbed = frame; grabAt = e.Location; }
                dragging = true; go.Visible = bar.Visible = false; if (!moving) standing = false; Renew(hintAt); Repaint();
            }
            else { standing = false; go.Visible = false; bar.Forget(); Mood(); Repaint(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Location == mouse && !pressed) return;
            bool other = bar != null && !pressed && ScreenAt(mouse) != ScreenAt(e.Location), still = e.Location == mouse; mouse = e.Location; if (other) PlaceBar();
            SetAlt((ModifierKeys & Keys.Alt) != 0);
            if (bar != null && !bar.Target.IsEmpty && !standing) { if (!still) nudge = Point.Empty; SetSel(Fixed()); return; }
            if (pressed && mode != PickMode.Element)
            {
                if (!dragging && Math.Abs(e.X - start.X) + Math.Abs(e.Y - start.Y) > 5) { dragging = true; if (bar != null) bar.Visible = false; Renew(hintAt); }
                if (dragging) DragTo(e.Location);
                return;
            }
            if (!pressed)
            {
                if (hintAt.Contains(mouse)) { var old = hintAt; hintAt = Rectangle.Empty; HintRect(); Renew(old); Renew(hintAt); }
                if (standing) { int dx, dy; Cursor = !Hit(e.Location, out dx, out dy) ? Cursors.Cross : dx == 0 && dy == 0 ? Cursors.SizeAll : dy == 0 ? Cursors.SizeWE : dx == 0 ? Cursors.SizeNS : dx == dy ? Cursors.SizeNWSE : Cursors.SizeNESW; }
                Track(e.Location);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !pressed) return;
            pressed = false;
            if (bar != null)
            {
                if (!dragging)
                {
                    if (!bar.Target.IsEmpty) Take(sel);
                    else if (wasStanding) Track(e.Location);        // Klick daneben verwirft nur den Rahmen
                    else Accept(true);
                    return;
                }
                dragging = false; fit = null; roller.Stop();
                if (!moving && (sel.Width < 6 || sel.Height < 6)) { bar.Visible = true; Mood(); Track(e.Location); }
                else if (!wasStanding && (ModifierKeys & Keys.Shift) != 0) Take(sel);
                else { moving = false; Repaint(); Stand(sel); }
                return;
            }
            if (dragging && (sel.Width < 6 || sel.Height < 6)) { dragging = false; Track(e.Location); return; }
            Accept(!dragging);
        }
        void Accept(bool click)
        {
            if (sel.Width < 2 || sel.Height < 2) return;
            Result = new Picked
            {
                Rect = Rectangle.Intersect(sel, Area), Window = win == null ? IntPtr.Zero : win.Handle,
                WholeWindow = click && finder == null && win != null, Shift = (ModifierKeys & Keys.Shift) != 0, Pointer = new Point(mouse.X + Area.X, mouse.Y + Area.Y)
            };
            if (!click) { var m = new Point(start.X + Area.X, start.Y + Area.Y); var w = windows.Find(q => q.Bounds.Contains(m)); if (w != null) Result.Window = w.Handle; }
            Close();
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            var c = key & Keys.KeyCode;
            if (c == Keys.Menu) { if (((long)msg.LParam >> 30 & 1) == 0) altReady = true; SetAlt(true); return true; }
            if (bar != null && c != Keys.Escape)
            {
                if (pressed) return true;
                if ((key & (Keys.Control | Keys.Alt)) != 0) return base.ProcessCmdKey(ref msg, key);
                var by = c == Keys.Left ? new Point(-1, 0) : c == Keys.Right ? new Point(1, 0) : c == Keys.Up ? new Point(0, -1) : c == Keys.Down ? new Point(0, 1) : Point.Empty;
                int step = (key & Keys.Shift) != 0 ? 10 : 1;
                if (c == Keys.W) { bar.TryRepeat(); return true; }
                if (by != Point.Empty)
                {
                    if (standing) { var f = frame; f.Offset(by.X * step, by.Y * step); Stand(Sizes.Clamp(f, Area)); }
                    else if (!bar.Target.IsEmpty)
                    {
                        // Am Rand nicht weiterzählen, sonst reagiert die Gegenrichtung erst nach vielen Tastendrücken.
                        var old = nudge; var was = sel; nudge.Offset(by.X * step, by.Y * step); var next = Fixed(); if (next == was) nudge = old; SetSel(next);
                    }
                    return true;
                }
                if (c == Keys.Enter && standing) { Take(frame); return true; }
                if (c == Keys.Enter && !bar.Target.IsEmpty) { Take(Fixed()); return true; }
                if (c != Keys.Enter && bar.Type(c)) return true;
            }
            switch (c)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Enter:
                    if (finder != null) { Accept(true); return true; }
                    sel = Screen.FromPoint(new Point(mouse.X + Area.X, mouse.Y + Area.Y)).Bounds; win = null; Accept(false); Result.Window = IntPtr.Zero; return true;
                case Keys.Up:
                    if (node != null && node.Parent != null) { ticket++; manual = true; down.Push(node); UseNode(node.Parent); } return true;
                case Keys.Down:
                    if (node != null) { manual = true; if (down.Count > 0) { ticket++; UseNode(down.Pop()); } else finder.Child(node, ++ticket); } return true;
                case Keys.Left:
                case Keys.Right:
                    if (node != null) { manual = true; down.Clear(); finder.Sibling(node, c == Keys.Left ? -1 : 1, ++ticket); } return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }
        protected override void Dispose(bool d)
        {
            if (d) { roller.Dispose(); if (finder != null) finder.Dispose(); if (bright != null) bright.Dispose(); if (dim != null) dim.Dispose(); bright = dim = null; }
            base.Dispose(d);
        }

        public static Picked Pick(PickMode m, out Bitmap cut)
        {
            cut = null;
            using (var o = new Overlay(m))
            {
                o.ShowDialog();
                if (o.Result != null && (m == PickMode.Region || m == PickMode.Element || m == PickMode.Text))
                    cut = ImageOut.Crop(o.Shot, o.Local(o.Result.Rect));
                o.Shot.Dispose();
                return o.Result;
            }
        }
    }
}
