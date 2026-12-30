using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace Snppr
{
    /// Bildfläche mit Zoom, Rollbalken und bearbeitbaren Objekten.
    sealed class Canvas : ScrollableControl
    {
        sealed class State { public Bitmap Img; public Rectangle Crop; public List<Note> Notes; }
        public Bitmap Img; public List<Note> Notes = new List<Note>();
        public readonly Bitmap Original; public Rectangle CropRect;      // Ausschnitt im Original
        readonly Stack<State> undo = new Stack<State>(), redo = new Stack<State>();
        readonly List<Bitmap> owned = new List<Bitmap>();
        public Tool Tool { get; private set; }
        public float K = 1, Zoom = 1; bool fit;      // Start in Originalgröße: ein Bildpunkt der Aufnahme = ein Punkt des Bildschirms
        readonly Dictionary<Tool, Note> style = new Dictionary<Tool, Note>();
        Bitmap cache; Point cacheAt; float cacheZoom; Bitmap cacheImg;
        int sel = -1;
        // laufende Mausbewegung
        enum Grip { None, Draw, Move, A, B, Corner, Knob, Split }
        Grip grip; Note live, before; Point from, corner; bool moved, live2; int hitOnDown, at; string lastHandle = "", hint = "";
        TextBox box; Font boxFont; Note boxNote; int boxIndex;
        public event Action Changed;       // Auswahl, Werkzeug, Zoom oder Inhalt
        public event Action Edited;        // Inhalt
        public event Action<string> Hint;  // Erklärung zum Punkt unter der Maus

        public Canvas(Bitmap b, Rectangle crop, List<Note> notes)
        {
            Original = b; owned.Add(b); CropRect = new Rectangle(0, 0, b.Width, b.Height); Img = b;
            crop.Intersect(CropRect);
            if (crop.Width > 3 && crop.Height > 3 && crop != CropRect) {
                // Rückgängig führt zum ganzen Bild, die Objekte bleiben an ihrer Stelle.
                undo.Push(new State { Img = b, Crop = CropRect, Notes = (notes ?? Notes).Select(n => n.Moved(crop.X, crop.Y)).ToList() }); Img = ImageOut.Crop(b, crop); owned.Add(Img); CropRect = crop;
            }
            if (notes != null) Notes = notes;
            AutoScroll = true; BackColor = Color.FromArgb(0xEC, 0xE8, 0xDE);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true; AccessibleName = "Bild";
        }
        public Canvas(Bitmap b) : this(b, Rectangle.Empty, null) { }

        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public bool IsEdited { get { return Notes.Count > 0 || Img != Original; } }
        public Note Selected { get { return sel >= 0 && sel < Notes.Count ? Notes[sel] : null; } }
        /// Welche Art Objekt die Optionsleiste gerade betrifft.
        public Tool Context { get { return Selected == null ? Tool : Selected.Kind == Tool.Frame && Selected.Bare ? Tool.Area : Selected.Kind; } }
        public Note Style { get { return Selected ?? StyleOf(Tool == Tool.None || Tool == Tool.Crop ? Styles.Form : Tool); } }
        public Note StyleOf(Tool t) { Note n; if (!style.TryGetValue(t, out n)) style[t] = n = Styles.Current(t, K); return n; }

        State Snap() { return new State { Img = Img, Crop = CropRect, Notes = new List<Note>(Notes) }; }
        void Push() { undo.Push(Snap()); redo.Clear(); }
        void Fire(bool content) { Invalidate(); if (Changed != null) Changed(); if (content && Edited != null) Edited(); }
        void Load(State s) { Img = s.Img; CropRect = s.Crop; Notes = s.Notes; sel = -1; Relayout(); Fire(true); }
        public void Undo() { if (box != null) { EndText(false); return; } if (undo.Count == 0) return; redo.Push(Snap()); Load(undo.Pop()); }
        public void Redo() { if (box != null || redo.Count == 0) return; undo.Push(Snap()); Load(redo.Pop()); }

        public void SetTool(Tool t) { EndText(true); if (t == Tool.Arrow || t == Tool.Line || t == Tool.Pen || t == Tool.Frame) Styles.Form = t; if (t == Tool.Frame) style[t] = StyleOf(t).With(n => { n.Fill = Fill.None; n.Bare = false; }); if (t == Tool.Area) style[t] = StyleOf(t).With(n => n.Bare = true); Tool = t; sel = -1; Cursor = Base(); Fire(false); }
        Cursor Base() { return Tool == Tool.None ? Cursors.Default : Tool == Tool.Text ? Cursors.IBeam : Cursors.Cross; }
        public void Deselect() { sel = -1; Fire(false); }

        /// Ändert das Aussehen: am ausgewählten Objekt und als Vorgabe für die nächsten dieser Art.
        /// live: Zwischenstand beim Ziehen eines Reglers; der ganze Zug ist ein Schritt für Rückgängig.
        public void Restyle(Action<Note> change, bool live = false)
        {
            Tool t = Context; if (t == Tool.None || t == Tool.Crop) return;
            var next = Style.With(change);
            if (next.Kind == Tool.Frame) t = next.Fill == Fill.None ? Tool.Frame : Tool == Tool.Area || Tool == Tool.Frame ? Tool : next.Bare ? Tool.Area : Tool.Frame;
            Keep(t, StyleOf(t).Styled(next), live); if (Tool == Tool.Area && t == Tool.Frame) { Tool = t; Styles.Form = t; }
            if (box != null) { boxNote = boxNote.Styled(next); DressBox(); }
            if (Selected == null) { live2 = live; Fire(false); return; }
            if (!live2) Push(); live2 = live; Notes[sel] = next; Fire(!live);
        }
        void Keep(Tool t, Note n, bool live) { style[t] = n; if (!live) Styles.Remember(t, n); }
        public void LiveDone() { if (!live2) return; live2 = false; foreach (var s in style) Styles.Remember(s.Key, s.Value); Fire(Selected != null); }

        static readonly Tool[] Strokes = { Tool.Arrow, Tool.Line, Tool.Pen, Tool.Frame }, Others = { Tool.Text, Tool.Number, Tool.Symbol };
        /// Wahl in der Werkzeugleiste: gilt für das gewählte Objekt und für alle Werkzeuge, zu denen sie passt.
        public void Choose(Action<Note> change, bool strokes, bool live = false)
        {
            var c = Context; bool line = Style.HasStroke;
            if (c != Tool.Area) foreach (var t in strokes ? Strokes : Strokes.Concat(Others)) if (t != c || Selected != null) Keep(t, StyleOf(t).With(change), live);
            if (c != Tool.None && c != Tool.Crop && (line || !strokes)) Restyle(change, live); else { live2 = live; Fire(false); }
        }
        public void Resize(int step)
        {
            if (Context == Tool.None || Context == Tool.Crop || Context != Tool.Area && Style.HasStroke) Choose(n => Styles.SetSize(n, step, K), true); else Restyle(n => Styles.SetSize(n, step, K));
        }
        /// Fläche wählen: ändert das gewählte Vieleck, sonst beginnt das Werkzeug Fläche.
        public void PickFill(Fill f, Color c)
        {
            if (Style.Kind != Tool.Frame || Selected == null && Tool != Tool.Area) { if (f == Fill.None) return; SetTool(Tool.Area); }
            Restyle(n => { Styles.SetFill(n, f, c); });
        }
        public void Delete() { if (Selected == null) return; Push(); Notes.RemoveAt(sel); sel = -1; Fire(true); }
        public void Nudge(int dx, int dy) { if (Selected == null) return; Push(); Notes[sel] = Selected.Moved(dx, dy); Fire(true); }
        public void Duplicate() { if (Selected == null) return; Push(); int d = (int)(14 * K); Notes.Add(Selected.Moved(d, d)); sel = Notes.Count - 1; Fire(true); }

        // ---------- Anzeige ----------

        const int Pad = 16;
        public void Relayout()
        {
            if (fit)
            {
                int room = ClientSize.Width - 2 * Pad + (VScroll ? SystemInformation.VerticalScrollBarWidth : 0);
                float z = Math.Min(1f, (float)room / Img.Width);
                if (Img.Height * z > ClientSize.Height - 2 * Pad)
                {
                    float whole = (float)(ClientSize.Height - 2 * Pad) / Img.Height;
                    // Normale Bilder ganz zeigen, lange Aufnahmen auf Breite und zum Rollen.
                    z = Img.Height <= Img.Width * 1.6 ? Math.Min(z, whole) : Math.Min(1f, (float)(room - SystemInformation.VerticalScrollBarWidth) / Img.Width);
                }
                Zoom = Math.Max(0.02f, z);
            }
            AutoScrollMinSize = new Size((int)(Img.Width * Zoom) + 2 * Pad, (int)(Img.Height * Zoom) + 2 * Pad);
            Invalidate();
        }
        public const float MinZoom = 0.125f, MaxZoom = 8;
        /// Ändert die Ansicht; der Punkt unter at (sonst die Mitte) bleibt stehen.
        public void SetZoom(float z, bool fitMode, Point? at = null)
        {
            EndText(true); var c = at ?? new Point(ClientSize.Width / 2, ClientSize.Height / 2); var o = Origin;
            float ix = Math.Max(0, Math.Min(Img.Width, (c.X - o.X) / Zoom)), iy = Math.Max(0, Math.Min(Img.Height, (c.Y - o.Y) / Zoom));
            fit = fitMode; if (!fit) Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, z)); Relayout();
            o = Origin; AutoScrollPosition = new Point((int)Math.Round(o.X + ix * Zoom - c.X) - AutoScrollPosition.X, (int)Math.Round(o.Y + iy * Zoom - c.Y) - AutoScrollPosition.Y);
            Fire(false);
        }
        /// Eine Stufe größer oder kleiner; hält unterwegs bei 100 % an.
        public void StepZoom(bool larger, Point? at = null)
        {
            float z = larger ? Zoom * 1.25f : Zoom / 1.25f; if (Math.Abs(Zoom - 1) > 0.001f && (Zoom - 1) * (z - 1) < 0) z = 1;
            SetZoom(z, false, at);
        }
        public bool Fitted { get { return fit; } }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (Img != null) Relayout(); }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0) { StepZoom(e.Delta > 0, e.Location); return; }
            base.OnMouseWheel(e); Invalidate();
        }

        Point Origin
        {
            get
            {
                int w = (int)(Img.Width * Zoom), h = (int)(Img.Height * Zoom);
                return new Point(Math.Max(Pad, (ClientSize.Width - w) / 2) + AutoScrollPosition.X, Math.Max(Pad, (ClientSize.Height - h) / 2) + AutoScrollPosition.Y);
            }
        }
        Point ToImage(Point p)
        {
            var o = Origin;
            return new Point(Math.Max(0, Math.Min(Img.Width, (int)Math.Round((p.X - o.X) / Zoom))), Math.Max(0, Math.Min(Img.Height, (int)Math.Round((p.Y - o.Y) / Zoom))));
        }
        Point ToScreen(PointF p) { var o = Origin; return new Point(o.X + (int)Math.Round(p.X * Zoom), o.Y + (int)Math.Round(p.Y * Zoom)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var o = Origin; var g = e.Graphics;
            if (cache == null || cache.Size != ClientSize || cacheAt != o || cacheZoom != Zoom || cacheImg != Img)
            {
                if (cache != null) cache.Dispose();
                cache = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppPArgb);
                cacheAt = o; cacheZoom = Zoom; cacheImg = Img;
                using (var c = Graphics.FromImage(cache)) { c.Clear(BackColor); PaintImage(c, o); }
            }
            g.DrawImageUnscaled(cache, 0, 0);
            var st = g.Save();
            g.SetClip(new RectangleF(o.X, o.Y, Img.Width * Zoom, Img.Height * Zoom), CombineMode.Intersect);
            g.TranslateTransform(o.X, o.Y); g.ScaleTransform(Zoom, Zoom);
            for (int i = 0; i < Notes.Count; i++) if (box == null || i != boxIndex) Notes[i].Paint(g, Img);
            if (grip == Grip.Draw && live != null)
            {
                if (live.Kind == Tool.Crop)
                {
                    using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) using (var rg = new Region(new Rectangle(0, 0, Img.Width, Img.Height))) { rg.Exclude(live.Rect); g.FillRegion(b, rg); }
                    using (var p = new Pen(Theme.Amber, 2 / Zoom)) g.DrawRectangle(p, live.Rect);
                }
                else live.Paint(g, Img);
            }
            g.Restore(st);
            if (Selected != null && box == null) PaintSelection(g);
        }

        void PaintSelection(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; var n = Selected;
            if (!n.HasEnds && !(n.Kind == Tool.Frame && n.Shape != 2))
            {
                var b = n.Bounds; var p1 = ToScreen(b.Location); var p2 = ToScreen(new PointF(b.Right, b.Bottom)); int m = n.HasCorners ? 0 : (int)(4 * K);
                using (var p = new Pen(Theme.Petrol, Math.Max(1, K)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, p1.X - m, p1.Y - m, p2.X - p1.X + 2 * m, p2.Y - p1.Y + 2 * m);
            }
            float d = 9 * K;
            foreach (var m in Middles(n)) { var s = ToScreen(m.Value); float r = 7 * K; using (var b = new SolidBrush(Theme.Petrol)) using (var p = new Pen(Color.White, 1.4f * K)) { g.FillEllipse(b, s.X - r / 2, s.Y - r / 2, r, r); g.DrawEllipse(p, s.X - r / 2, s.Y - r / 2, r, r); } }
            foreach (var h in Handles(n)) { var s = ToScreen(h); using (var p = new Pen(Theme.Petrol, 1.6f * K)) { g.FillEllipse(Brushes.White, s.X - d / 2, s.Y - d / 2, d, d); g.DrawEllipse(p, s.X - d / 2, s.Y - d / 2, d, d); } }
        }
        static Point[] Handles(Note n)
        {
            if (n.HasEnds) return new[] { n.A, n.B };
            if (!n.HasCorners) return new Point[0];
            if (n.Kind == Tool.Frame) return n.Pts;
            var r = n.Rect; return new[] { new Point(r.Left, r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Bottom), new Point(r.Left, r.Bottom) };
        }

        /// Seitenmitten eines Vielecks: Dort entsteht eine neue Ecke. Zu kurze Seiten bekommen keine.
        Dictionary<int, Point> Middles(Note n)
        {
            var o = new Dictionary<int, Point>(); if (n.Kind != Tool.Frame || n.Shape == 2) return o;
            for (int i = 0; i < n.Pts.Length; i++)
            {
                Point a = n.Pts[i], b = n.Pts[(i + 1) % n.Pts.Length]; double dx = b.X - a.X, dy = b.Y - a.Y;
                if (Math.Sqrt(dx * dx + dy * dy) * Zoom >= 36 * K) o[i] = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            }
            return o;
        }

        void PaintImage(Graphics g, Point o)
        {
            // Nur den sichtbaren Teil zeichnen, als eigenes kleines Bild: hält auch 60.000 Zeilen aus.
            int y0 = Math.Max(0, (int)Math.Floor(-o.Y / Zoom) - 2), y1 = Math.Min(Img.Height, (int)Math.Ceiling((ClientSize.Height - o.Y) / Zoom) + 2);
            if (y1 <= y0) return;
            var dst = new RectangleF(o.X, o.Y + y0 * Zoom, Img.Width * Zoom, (y1 - y0) * Zoom);
            using (var part = ImageOut.Part(Img, y0, y1 - y0)) using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = Zoom == 1 || Zoom > 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                g.DrawImage(part, new[] { dst.Location, new PointF(dst.Right, dst.Y), new PointF(dst.X, dst.Bottom) }, new RectangleF(0, 0, part.Width, part.Height), GraphicsUnit.Pixel, ia);
            }
        }

        // ---------- Maus ----------

        int HitNote(Point p) { float slack = 7 * K / Zoom; for (int i = Notes.Count - 1; i >= 0; i--) if (Notes[i].Hit(p, slack)) return i;
            // Beim Auswählen genügt auch ein Klick in einen leeren Rahmen, wenn dort sonst nichts liegt.
            if (Tool == Tool.None) for (int i = Notes.Count - 1; i >= 0; i--) if (Notes[i].Inside(p)) return i;
            return -1; }
        int HitHandle(Point c)
        {
            if (Selected == null) return -1; var h = Handles(Selected);
            for (int i = 0; i < h.Length; i++) { var s = ToScreen(h[i]); if (Math.Abs(s.X - c.X) <= 8 * K && Math.Abs(s.Y - c.Y) <= 8 * K) return i; }
            foreach (var m in Middles(Selected)) { var s = ToScreen(m.Value); if (Math.Abs(s.X - c.X) <= 7 * K && Math.Abs(s.Y - c.Y) <= 7 * K) return Mid + m.Key; }
            return -1;
        }
        const int Mid = 10000;
        void Tell(string t) { if (t == hint) return; hint = t; if (Hint != null) Hint(t); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            Tell(""); if (box != null) { EndText(true); return; }
            if (e.Button != MouseButtons.Left) return;
            var p = ToImage(e.Location); from = p; moved = false; before = Selected;
            int h = HitHandle(e.Location); hitOnDown = HitNote(p);
            string handle = h < 0 ? "" : sel + " " + h, previous = lastHandle; lastHandle = handle;
            if (h >= 0 && Selected.Kind == Tool.Frame)
            {
                // Doppelklick auf dieselbe Ecke löscht sie; nach dem Anlegen einer Ecke zählt der zweite Klick nicht.
                if (e.Clicks == 2 && h < Mid && handle == previous && Selected.Shape != 2 && Selected.Pts.Length > 3) { Push(); Notes[sel] = Selected.Without(h); lastHandle = ""; Fire(true); return; }
                at = h % Mid; grip = h < Mid ? Grip.Knob : Grip.Split; return;
            }
            if (h >= 0)
            {
                if (Selected.HasEnds) grip = h == 0 ? Grip.A : Grip.B;
                else { var q = Handles(Selected); corner = q[(h + 2) % 4]; grip = Grip.Corner; }
                return;
            }
            // Das ausgewählte Objekt lässt sich immer greifen, andere ohne Werkzeug; Texte und Nummern auch mit ihrem eigenen Werkzeug.
            bool take = hitOnDown >= 0 && (Tool == Tool.None || hitOnDown == sel || Notes[hitOnDown].Kind == Tool && (Tool == Tool.Text || Tool == Tool.Number));
            if (take) { if (sel != hitOnDown) { sel = hitOnDown; before = Selected; Fire(false); } grip = Grip.Move; return; }
            if (sel >= 0) { sel = -1; Fire(false); }
            if (Tool == Tool.None) return;
            if (Tool == Tool.Text) { BeginText(StyleOf(Tool.Text).With(n => { n.A = n.B = p; n.Text = ""; }), -1); return; }
            if (Tool == Tool.Number)
            {
                Push(); Notes.Add(StyleOf(Tool.Number).With(n => { n.A = n.B = p; n.Text = Styles.Next(Notes, Styles.Count); })); Fire(true); return;
            }
            live = Tool == Tool.Crop ? new Note { Kind = Tool, A = p, B = p } : StyleOf(Tool).With(n => { n.A = n.B = p; if (Tool == Tool.Pen) n.Pts = new[] { p }; if (n.Kind == Tool.Frame) n.Pts = Note.Box(p, p); });
            if (Tool == Tool.Symbol) live = Square(live, p, true);
            grip = Grip.Draw;
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Tell(""); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = ToImage(e.Location);
            if (grip == Grip.None)
            {
                int i = box == null ? HitNote(p) : -1, h = box == null ? HitHandle(e.Location) : -1;
                Tell(h < 0 || Selected.Kind != Tool.Frame ? "" : h >= Mid ? "Neue Ecke\nAnklicken oder herausziehen" : Selected.Shape == 2 ? "" : "Ecke\n" + (Note.IsBox(Selected.Pts) ? "Ziehen verschiebt, mit Umschalt bleibt es ein Rechteck" : "Ziehen verschiebt") + (Selected.Pts.Length > 3 ? ", Doppelklick löscht" : ""));
                Cursor = h >= 0 ? Cursors.Hand : i >= 0 && (i == sel || Tool == Tool.None) ? Cursors.SizeAll : Base();
                return;
            }
            if (grip == Grip.Draw) 
            {
                if (live.Kind == Tool.Pen)
                {
                    var last = live.Pts[live.Pts.Length - 1]; if (Math.Max(Math.Abs(p.X - last.X), Math.Abs(p.Y - last.Y)) < Math.Max(1, 2 * K)) return;
                    live = live.With(n => { n.B = p; n.Pts = n.Pts.Concat(new[] { p }).ToArray(); });
                }
                else if (live.Kind == Tool.Symbol) live = Square(live.With(n => n.A = from), p, true);
                else live = live.With(n => { n.B = (ModifierKeys & Keys.Shift) != 0 ? Straight(n, p) : p; if (n.Kind == Tool.Frame) n.Pts = Note.Box(n.A, n.B); });
                Invalidate(); return;
            }
            if (!moved)
            {
                if ((Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y)) * Zoom < 4) return;
                moved = true; Push();
            }
            switch (grip)
            {
                case Grip.Move: Notes[sel] = before.Moved(p.X - from.X, p.Y - from.Y); break;
                case Grip.A: Notes[sel] = before.With(n => n.A = (ModifierKeys & Keys.Shift) != 0 ? Straight(n.With(q => q.A = n.B), p) : p); break;
                case Grip.B: Notes[sel] = before.With(n => n.B = (ModifierKeys & Keys.Shift) != 0 ? Straight(n, p) : p); break;
                case Grip.Corner: Notes[sel] = before.Kind == Tool.Symbol ? Square(before.With(n => n.A = corner), p, false) : before; break;
                case Grip.Knob: Notes[sel] = before.Corner(at, p, (ModifierKeys & Keys.Shift) != 0); break;
                case Grip.Split: Notes[sel] = before.Split(at, p); break;
            }
            Invalidate();
        }
        /// Symbole bleiben quadratisch. Beim Einsetzen gilt ein kaum bewegter Klick als Klick: übliche Größe um den Punkt.
        Note Square(Note n, Point p, bool fresh)
        {
            int dx = p.X - n.A.X, dy = p.Y - n.A.Y, side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (fresh && side < 16 * K) { int h = (int)Math.Round(n.Width / 2); return n.With(q => { q.A = new Point(from.X - h, from.Y - h); q.B = new Point(from.X + h, from.Y + h); }); }
            side = Math.Max((int)(12 * K), side); return n.With(q => q.B = new Point(q.A.X + (dx < 0 ? -side : side), q.A.Y + (dy < 0 ? -side : side)));
        }
        /// Umschalt: Pfeile und Linien waagerecht, senkrecht oder schräg, Rahmen quadratisch.
        static Point Straight(Note n, Point p)
        {
            int dx = p.X - n.A.X, dy = p.Y - n.A.Y;
            if (n.HasEnds) { if (Math.Abs(dx) > 2 * Math.Abs(dy)) dy = 0; else if (Math.Abs(dy) > 2 * Math.Abs(dx)) dx = 0; }
            if (dx != 0 && dy != 0) { int m = Math.Min(Math.Abs(dx), Math.Abs(dy)); dx = m * Math.Sign(dx); dy = m * Math.Sign(dy); }
            return new Point(n.A.X + dx, n.A.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var g = grip; grip = Grip.None;
            if (g == Grip.None) return;
            if (g == Grip.Split && !moved) { Point a = before.Pts[at], b = before.Pts[(at + 1) % before.Pts.Length]; Push(); Notes[sel] = before.Split(at, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2)); Fire(true); return; }
            if (g != Grip.Draw) { if (moved) Fire(true); return; }
            var n = live; live = null;
            if (n.Kind == Tool.Pen ? n.Pts.Length < 3 : (Math.Abs(n.A.X - n.B.X) + Math.Abs(n.A.Y - n.B.Y)) * Zoom < 6 || n.Bare && (n.A.X == n.B.X || n.A.Y == n.B.Y))
            {
                // Nur geklickt: das Objekt darunter auswählen.
                if (hitOnDown >= 0) sel = hitOnDown; Fire(false); return;
            }
            if (n.Kind == Tool.Crop)
            {
                var r = Rectangle.Intersect(n.Rect, new Rectangle(0, 0, Img.Width, Img.Height));
                if (r.Width < 4 || r.Height < 4) { Invalidate(); return; }
                Push(); Img = ImageOut.Crop(Img, r); owned.Add(Img); CropRect = new Rectangle(CropRect.X + r.X, CropRect.Y + r.Y, r.Width, r.Height);
                Notes = Notes.Select(q => q.Moved(-r.X, -r.Y)).ToList(); Tool = Tool.None; Cursor = Base(); Relayout();
            }
            else { Push(); Notes.Add(n); sel = Notes.Count - 1; }
            Fire(true);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int i = HitNote(ToImage(e.Location));
            if (HitHandle(e.Location) < 0 && i >= 0 && (Notes[i].Kind == Tool.Text || Notes[i].Kind == Tool.Number)) { grip = Grip.None; sel = i; EditText(); }
        }

        // ---------- Text ----------

        public void EditText() { if (Selected != null && (Selected.Kind == Tool.Text || Selected.Kind == Tool.Number)) BeginText(Selected, sel); }
        void BeginText(Note n, int index)
        {
            EndText(true); boxNote = n; boxIndex = index;
            box = new TextBox { Multiline = true, BorderStyle = BorderStyle.FixedSingle, WordWrap = false, AcceptsReturn = true, Text = n.Text.Replace("\n", "\r\n"), AccessibleName = "Text" };
            DressBox(); box.TextChanged += (q, a) => SizeBox();
            box.KeyDown += (q, a) =>
            {
                if (a.KeyCode == Keys.Escape) { a.SuppressKeyPress = true; EndText(false); }
                else if (a.KeyCode == Keys.Enter && (a.Control || boxNote.Kind == Tool.Number)) { a.SuppressKeyPress = true; EndText(true); }
                else if (a.KeyCode == Keys.A && a.Control) { a.SuppressKeyPress = true; box.SelectAll(); }
            };
            Controls.Add(box); box.Focus(); box.SelectAll(); Fire(false);
        }
        void DressBox()
        {
            var old = boxFont; box.Font = boxFont = boxNote.MakeFont(Zoom * Math.Max(1, 9 / Math.Max(1, boxNote.FontSize * Zoom))); if (old != null) old.Dispose();
            var c = boxNote.Color; bool bright = c.GetBrightness() > 0.72f; box.ForeColor = c; box.BackColor = bright ? Theme.Text : Color.White;
            var b = boxNote.Bounds; var p = ToScreen(b.Location); box.Location = new Point(p.X - 2, p.Y - 2); SizeBox();
        }
        void SizeBox() { var s = TextRenderer.MeasureText(box.Text + "MM", box.Font); box.Size = new Size(Math.Max((int)(60 * K), s.Width + 12), Math.Max(box.Font.Height, s.Height) + 10); }
        public bool Typing { get { return box != null; } }
        public void EndText(bool keep)
        {
            if (box == null) return;
            var b = box; var n = boxNote; int i = boxIndex; box = null; boxNote = null; boxIndex = -1;
            string t = b.Text.Replace("\r\n", "\n").TrimEnd(); Controls.Remove(b); b.Dispose(); boxFont.Dispose(); boxFont = null; if (!IsDisposed) Focus();
            bool change = false;
            if (keep && i < 0 && t != "") { Push(); Notes.Add(n.With(q => q.Text = t)); sel = Notes.Count - 1; change = true; }
            else if (keep && i >= 0 && i < Notes.Count && !(t == Notes[i].Text && n.SameStyle(Notes[i])))
            {
                Push(); change = true;
                if (t == "") { Notes.RemoveAt(i); sel = -1; } else { Notes[i] = n.With(q => q.Text = t); sel = i; }
            }
            Fire(change);
        }

        /// Bild für die Texterkennung: ohne Pfeile und Rahmen, aber Verdecktes bleibt verdeckt.
        public Bitmap Readable()
        {
            EndText(true); var b = ImageOut.Part(Img, 0, Img.Height);
            using (var g = Graphics.FromImage(b)) foreach (var n in Notes) if (n.Hides) n.With(q => q.Bare = true).Paint(g, Img);
            return b;
        }

        /// Fertiges Bild mit allen Objekten; der Aufrufer gibt es frei.
        public Bitmap Render()
        {
            EndText(true);
            var b = ImageOut.Part(Img, 0, Img.Height);
            using (var g = Graphics.FromImage(b)) foreach (var n in Notes) n.Paint(g, Img);
            return b;
        }
        protected override void Dispose(bool d)
        {
            if (d) { foreach (var b in owned) { Veil.Forget(b); b.Dispose(); } owned.Clear(); if (cache != null) cache.Dispose(); cache = null; }
            base.Dispose(d);
        }
    }
}
