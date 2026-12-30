using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Snppr
{
    static class Theme
    {
        public static readonly Color Petrol = Color.FromArgb(0x0B, 0x7F, 0x86), PetrolDark = Color.FromArgb(0x07, 0x5E, 0x64),
            Cream = Color.FromArgb(0xFF, 0xF3, 0xDC), Amber = Color.FromArgb(0xFF, 0xB5, 0x2E), Back = Color.FromArgb(0xFB, 0xF9, 0xF4),
            Card = Color.White, Line = Color.FromArgb(0xE4, 0xDF, 0xD3), Text = Color.FromArgb(0x1D, 0x2B, 0x2D), Muted = Color.FromArgb(0x5F, 0x6E, 0x70),
            Hover = Color.FromArgb(0xE6, 0xF2, 0xF2), Red = Color.FromArgb(0xD6, 0x3B, 0x2F);

        public static Font Ui(float scale, float px, bool bold = false) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px * scale, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Icons(float scale, float px) { return new Font("Segoe MDL2 Assets", px * scale, FontStyle.Regular, GraphicsUnit.Pixel); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }
        static System.IO.Stream Res(string n) { return typeof(Theme).Assembly.GetManifestResourceStream(n); }
        public static Icon AppIcon(int size) { using (var s = Res("snppr.ico")) return new Icon(s, size, size); }
        public static Bitmap Logo() { using (var s = Res("icon-192.png")) return new Bitmap(s); }
        public static void Open(string target)
        {
            try { System.Diagnostics.Process.Start(target); }
            catch (Exception e) { MessageBox.Show("Ließ sich nicht öffnen:\n" + target + "\n\n" + e.Message, "snppr"); }
        }
        public const string Website = "https://snppr.de";
    }

    /// Knopf, Kachel oder Umschalter im snppr-Stil.
    class FlatButton : Control, IButtonControl
    {
        public enum Look { Normal, Primary, Tile, Tool, Dark, Link }
        public Look Style = Look.Normal;
        public string Glyph = "", Sub = "", Badge = "";
        public bool BadgeWarn, Toggled, FixedName;
        public Color? Swatch;
        public Action<Graphics, Rectangle, Color> Draw;     // eigenes Symbol
        public float Scale_ = 1;
        bool hover, down;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.PushButton;
        }
        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool v) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; if (TabStop) Focus(); Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { if (!FixedName) AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; PerformClick(); } base.OnKeyDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; float s = Scale_;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color fill = Color.Transparent, line = Color.Transparent, fg = Theme.Text;
            switch (Style)
            {
                case Look.Primary: fill = down ? Theme.PetrolDark : hover ? Color.FromArgb(0x09, 0x6F, 0x75) : Theme.Petrol; fg = Color.White; break;
                case Look.Normal: fill = hover ? Theme.Hover : Theme.Card; line = Theme.Line; break;
                case Look.Tile: fill = hover ? Theme.Hover : Theme.Card; line = hover ? Theme.Petrol : Theme.Line; break;
                case Look.Tool: fill = Toggled ? Theme.Petrol : hover ? Theme.Hover : Color.Transparent; fg = Toggled ? Color.White : Theme.Text; break;
                case Look.Dark: fill = hover ? Color.FromArgb(60, 255, 255, 255) : Toggled ? Color.FromArgb(36, 255, 255, 255) : Color.Transparent; fg = Color.White; break;
                case Look.Link: fg = hover ? Theme.PetrolDark : Theme.Petrol; break;
            }
            if (!Enabled) fg = Style == Look.Dark ? Color.FromArgb(0x62, 0x9A, 0x9E) : Color.FromArgb(110, fg);        // Text kennt keine Durchsicht
            using (var p = Theme.Round(r, (Style == Look.Tile ? 8 : 5) * s))
            {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (line.A > 0) using (var pen = new Pen(line)) g.DrawPath(pen, p);
                if (Focused && ShowFocusCues) using (var pen = new Pen(Style == Look.Primary ? Theme.Amber : Theme.Petrol, 2 * s)) g.DrawPath(pen, p);
            }
            if (Swatch != null)
            {
                float d = Math.Min(Width, Height) * (Toggled ? 0.62f : 0.42f);
                using (var b = new SolidBrush(Swatch.Value)) g.FillEllipse(b, (Width - d) / 2, (Height - d) / 2, d, d);
                if (Toggled) using (var pen = new Pen(Theme.Text, 1.5f * s)) g.DrawEllipse(pen, (Width - d) / 2 - 2 * s, (Height - d) / 2 - 2 * s, d + 4 * s, d + 4 * s);
                return;
            }
            const TextFormatFlags F = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (Style == Look.Tile)
            {
                int pad = (int)(14 * s), ic = (int)(30 * s);
                using (var f = Theme.Icons(s, 22)) TextRenderer.DrawText(g, Glyph, f, new Rectangle(pad, 0, ic, Height), Theme.Petrol, F & ~TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter);
                int x = pad + ic + (int)(12 * s), bw = 0;
                if (Badge != "") using (var f = Theme.Ui(s, 12))
                    {
                        bw = TextRenderer.MeasureText(Badge, f).Width + (int)(4 * s);
                        TextRenderer.DrawText(g, Badge, f, new Rectangle(Width - bw - pad, (int)(9 * s), bw, (int)(22 * s)), BadgeWarn ? Theme.Red : Theme.Muted, F | TextFormatFlags.Right);
                    }
                int tw = Width - x - bw - pad - (int)(6 * s);
                using (var f = Theme.Ui(s, 15, true)) TextRenderer.DrawText(g, Text, f, new Rectangle(x, (int)(9 * s), tw, (int)(22 * s)), Theme.Text, F);
                using (var f = Theme.Ui(s, 12)) TextRenderer.DrawText(g, Sub, f, new Rectangle(x, (int)(30 * s), Width - x - pad, (int)(20 * s)), Theme.Muted, F);
                return;
            }
            int gw = 0, tw2 = 0, gap = 0;
            using (var fi = Theme.Icons(s, 16)) using (var ft = Theme.Ui(s, 13, Style == Look.Primary))
            {
                bool icon = Glyph != "" || Draw != null;
                if (icon) gw = (int)(20 * s);
                if (Text != "" && Style != Look.Tool || Text != "" && !icon) tw2 = TextRenderer.MeasureText(g, Text, ft, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + 2;
                if (gw > 0 && tw2 > 0) gap = (int)(6 * s);
                int x = Math.Max(2, (Width - gw - gap - tw2) / 2);
                if (Draw != null) Draw(g, new Rectangle(x, (Height - gw) / 2, gw, gw), fg);
                else if (Glyph != "") TextRenderer.DrawText(g, Glyph, fi, new Rectangle(x, 0, gw, Height), fg, F & ~TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                if (tw2 > 0) TextRenderer.DrawText(g, Text, ft, new Rectangle(x + gw + gap, 0, Width - x - gw - gap, Height), fg, F | TextFormatFlags.NoPadding);
            }
        }
        public int Fit()
        {
            using (var ft = Theme.Ui(Scale_, 13, Style == Look.Primary))
                return TextRenderer.MeasureText(Text, ft, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + (int)((Glyph != "" || Draw != null ? 52 : 26) * Scale_);
        }
    }

    /// Formular, das seinen Inhalt bei jedem Wechsel der Bildschirmskalierung neu aufbaut.
    class ScaledForm : Form
    {
        protected float K = 1;
        /// Als Tag gesetzt: Dieses Element überlebt den Neuaufbau, etwa das offene Bild beim Wechsel des Bildschirms.
        protected static readonly object Keeps = new object();
        public ScaledForm()
        {
            AutoScaleMode = AutoScaleMode.None; BackColor = Theme.Back; ForeColor = Theme.Text; Text = "snppr"; Icon = Theme.AppIcon(32);
            StartPosition = FormStartPosition.Manual;
        }
        protected int S(double v) { return (int)Math.Round(v * K); }
        protected virtual void Build() { }
        void Rebuild()
        {
            K = Native.ScaleOf(this); SuspendLayout();
            foreach (Control c in new System.Collections.ArrayList(Controls)) { Controls.Remove(c); if (c.Tag != Keeps) c.Dispose(); }
            Font = Theme.Ui(K, 13); Build(); ResumeLayout(true); Invalidate();
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Rebuild(); }
        protected void Refill() { Rebuild(); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED)
            {
                var r = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Bounds = r.ToRect(); Rebuild(); return;
            }
            base.WndProc(ref m);
        }
        protected void Center()
        {
            var a = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(a.X + Math.Max(0, (a.Width - Width) / 2), a.Y + Math.Max(0, (a.Height - Height) / 2));
        }
        protected Label Lab(string t, int x, int y, int w, int h, float px = 13, bool bold = false, Color? c = null)
        {
            var l = new Label { Text = t, Left = x, Top = y, Width = w, Height = h, Font = Theme.Ui(K, px, bold), ForeColor = c ?? Theme.Text, BackColor = Color.Transparent, UseMnemonic = false };
            Controls.Add(l); return l;
        }
        protected FlatButton Btn(Control parent, string text, string glyph, FlatButton.Look look, int x, int y, int w, int h, Action click)
        {
            var b = new FlatButton { Text = text, Glyph = glyph, Style = look, Scale_ = K, Left = x, Top = y, Height = h };
            b.Width = w > 0 ? w : b.Fit();
            if (click != null) b.Click += (s, e) => click();
            parent.Controls.Add(b); return b;
        }
    }
}
