using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Automation;

namespace Snppr
{
    /// Findet die Bestandteile eines Fensters über die Bedienungshilfen-Schnittstelle von Windows.
    /// Läuft in einem eigenen Faden, damit ein hängendes Programm die Auswahl nicht blockiert.
    sealed class ElementFinder : IDisposable
    {
        public sealed class Node
        {
            public Rectangle Rect; public Node Parent; public List<Node> Kids; public bool Scrolls;
            internal AutomationElement El;
        }

        readonly object l = new object();
        readonly Dictionary<IntPtr, Node> roots = new Dictionary<IntPtr, Node>();
        Action job; bool quit;
        public event Action<Node, int> Found;      // aus dem Suchfaden

        public ElementFinder()
        {
            var t = new Thread(Loop) { IsBackground = true, Name = "Elemente" };
            t.SetApartmentState(ApartmentState.MTA); t.Start();
        }
        public void Dispose() { lock (l) { quit = true; Monitor.Pulse(l); } }

        void Post(Action a) { lock (l) { job = a; Monitor.Pulse(l); } }
        void Loop()
        {
            while (true)
            {
                Action a;
                lock (l) { while (job == null && !quit) Monitor.Wait(l); if (quit) return; a = job; job = null; }
                try { a(); } catch (Exception) { /* Fenster inzwischen zu oder ohne Auskunft: Fensterrahmen bleibt gewählt */ }
            }
        }

        public void At(IntPtr window, Rectangle bounds, Point p, int ticket)
        {
            Post(() =>
            {
                Node n;
                if (!roots.TryGetValue(window, out n)) roots[window] = n = new Node { El = AutomationElement.FromHandle(window), Rect = bounds };
                while (true)
                {
                    lock (l) if (job != null || quit) return;       // der Zeiger ist schon weiter
                    Node best = null;
                    foreach (var k in Kids(n))
                        if (k.Rect.Contains(p) && (best == null || Area(k) < Area(best))) best = k;
                    if (best == null) break;
                    n = best;
                }
                // Browser tauschen Teile aus, sobald jemand nach ihrem Inhalt fragt: Sackgassen beim nächsten Mal neu abfragen.
                if (n.Kids == null) for (var q = n.Parent; q != null; q = q.Parent) if (Area(q) <= Area(n) * 3 / 2 || q.Parent == null) q.Kids = null;
                var f = Found; if (f != null) f(n, ticket);
            });
        }

        /// Erstes Kind bzw. Nachbar für die Pfeiltasten.
        public void Child(Node n, int ticket) { Post(() => { var k = Kids(n); if (k.Count > 0 && Found != null) Found(k[0], ticket); }); }
        public void Sibling(Node n, int step, int ticket)
        {
            Post(() =>
            {
                if (n.Parent == null) return;
                var k = Kids(n.Parent); int i = k.IndexOf(n);
                if (i >= 0 && k.Count > 1 && Found != null) Found(k[(i + step + k.Count) % k.Count], ticket);
            });
        }

        static long Area(Node n) { return (long)n.Rect.Width * n.Rect.Height; }

        List<Node> Kids(Node n)
        {
            if (n.Kids != null) return n.Kids;
            var list = new List<Node>();
            var cr = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.Full };
            cr.Add(AutomationElement.BoundingRectangleProperty); cr.Add(AutomationElement.IsOffscreenProperty); cr.Add(AutomationElement.IsScrollPatternAvailableProperty);
            cr.Add(ScrollPattern.VerticallyScrollableProperty);
            AutomationElementCollection c;
            using (cr.Activate()) c = n.El.FindAll(TreeScope.Children, Condition.TrueCondition);
            foreach (AutomationElement e in c)
            {
                object v = e.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty);
                if (!(v is System.Windows.Rect)) continue;
                var r = (System.Windows.Rect)v;
                if (r.IsEmpty || double.IsInfinity(r.Width) || e.Cached.IsOffscreen) continue;
                var q = Rectangle.Intersect(Rectangle.FromLTRB((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom), System.Windows.Forms.SystemInformation.VirtualScreen);
                if (q.Width < 3 || q.Height < 3) continue;
                var k = new Node { El = e, Parent = n, Rect = q };
                object sv = e.GetCachedPropertyValue(ScrollPattern.VerticallyScrollableProperty);
                k.Scrolls = sv is bool && (bool)sv;
                list.Add(k);
            }
            // Leere Antworten nicht merken: Browser bauen ihre Auskunft erst nach der ersten Frage auf.
            if (list.Count > 0) n.Kids = list;
            return list;
        }
    }
}
