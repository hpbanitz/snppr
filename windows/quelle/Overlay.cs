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
                case PickMode.Region: hint = "Bereich aufziehen oder Fenster anklicken  ·  Enter: ganzer Bildschirm  ·  Esc: abbrechen"; break;
                case PickMode.Text: hint = "Text kopieren: Bereich mit dem Text aufziehen oder Fenster anklicken  ·  Esc: abbrechen"; break;
                case PickMode.Video: hint = "Video: Bereich aufziehen oder Fenster anklicken  ·  Enter: ganzer Bildschirm  ·  Esc: abbrechen"; break;
                case PickMode.Element: hint = "Element anklicken  ·  Pfeil hoch/runter: größer/kleiner  ·  links/rechts: Nachbar  ·  Esc: abbrechen"; break;
                case PickMode.Scroll: hint = "Inhalt anklicken, der gescrollt werden soll, oder Bereich aufziehen  ·  Umschalt+Klick: ab hier statt von oben  ·  Esc: abbrechen"; break;
            }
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

        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; return c; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = Area; k = Native.ScaleOf(this);
            Native.SetForegroundWindow(Handle); Activate(); Focus();
            Point p = PointToClient(Cursor.Position); mouse = p; Track(p);
        }
        protected override void WndProc(ref Message m) { if (m.Msg == Native.WM_DPICHANGED) return; base.WndProc(ref m); }

        void Track(Point c)
        {
            var p = new Point(c.X + Area.X, c.Y + Area.Y);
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
            var r = Local(sel); r.Inflate((int)(8 * k), (int)(34 * k)); r = Rectangle.Union(r, LabelRect());
            Invalidate(r); if (!painted.IsEmpty) Invalidate(painted);
            painted = r;
        }
        string SizeText() { return sel.Width + " × " + sel.Height; }
        Rectangle LabelRect()
        {
            var r = Local(sel); int w = (int)(110 * k), h = (int)(24 * k);
            int y = r.Y - h - (int)(4 * k); if (y < 0) y = r.Y + (int)(4 * k);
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
                using (var p = new Pen(Theme.Amber, Math.Max(2, 2 * k)) { Alignment = PenAlignment.Inset }) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                var lr = LabelRect();
                using (var b = new SolidBrush(Theme.PetrolDark)) g.FillRectangle(b, lr);
                using (var f = Theme.Ui(k, 13)) TextRenderer.DrawText(g, SizeText(), f, lr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            var hr = HintRect();
            if (!dragging && hr.IntersectsWith(c))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.Round(hr, 8 * k)) using (var b = new SolidBrush(Theme.PetrolDark)) g.FillPath(b, path);
                using (var f = Theme.Ui(k, 14)) TextRenderer.DrawText(g, hint, f, hr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }
        }
        Rectangle hintAt;
        Rectangle HintRect()
        {
            if (!hintAt.IsEmpty) return hintAt;
            var s = Local(Screen.FromPoint(new Point(mouse.X + Area.X, mouse.Y + Area.Y)).WorkingArea);
            Size t; using (var f = Theme.Ui(k, 14)) t = TextRenderer.MeasureText(hint, f, new Size((int)(s.Width * 0.85), 0), TextFormatFlags.WordBreak);
            int w = t.Width + (int)(32 * k), h = t.Height + (int)(18 * k);
            int y = mouse.Y > s.Y + s.Height / 2 ? s.Y + (int)(24 * k) : s.Bottom - h - (int)(24 * k);
            return hintAt = new Rectangle(s.X + (s.Width - w) / 2, y, w, h);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (e.Button == MouseButtons.Left) { pressed = true; start = e.Location; }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Location == mouse && !pressed) return;
            mouse = e.Location;
            if (pressed && mode != PickMode.Element)
            {
                if (!dragging && Math.Abs(e.X - start.X) + Math.Abs(e.Y - start.Y) > 5) { dragging = true; Invalidate(hintAt); }
                if (dragging)
                    SetSel(Rectangle.FromLTRB(Math.Min(start.X, e.X) + Area.X, Math.Min(start.Y, e.Y) + Area.Y, Math.Max(start.X, e.X) + Area.X + 1, Math.Max(start.Y, e.Y) + Area.Y + 1));
                return;
            }
            if (!pressed)
            {
                if (hintAt.Contains(mouse)) { var old = hintAt; hintAt = Rectangle.Empty; HintRect(); Invalidate(old); Invalidate(hintAt); }
                Track(e.Location);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !pressed) return;
            pressed = false;
            if (dragging && (sel.Width < 6 || sel.Height < 6)) { dragging = false; Track(e.Location); return; }
            Accept(!dragging);
        }
        void Accept(bool click)
        {
            if (sel.Width < 2 || sel.Height < 2) return;
            Result = new Picked
            {
                Rect = Rectangle.Intersect(sel, Area), Window = win == null ? IntPtr.Zero : win.Handle,
                WholeWindow = click && finder == null, Shift = (ModifierKeys & Keys.Shift) != 0, Pointer = new Point(mouse.X + Area.X, mouse.Y + Area.Y)
            };
            if (!click) { var m = new Point(start.X + Area.X, start.Y + Area.Y); var w = windows.Find(q => q.Bounds.Contains(m)); if (w != null) Result.Window = w.Handle; }
            Close();
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            switch (key & Keys.KeyCode)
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
                    if (node != null) { manual = true; down.Clear(); finder.Sibling(node, (key & Keys.KeyCode) == Keys.Left ? -1 : 1, ++ticket); } return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }
        protected override void Dispose(bool d)
        {
            if (d) { if (finder != null) finder.Dispose(); if (bright != null) bright.Dispose(); if (dim != null) dim.Dispose(); bright = dim = null; }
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
