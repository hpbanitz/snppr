using System;
using System.Collections.Generic;

namespace Snppr
{
    /// Setzt nacheinander gescrollte Abzüge desselben Ausschnitts zu einem langen Bild zusammen.
    /// Rechnet nur mit Zahlenfeldern und kennt weder Fenster noch Bildschirm.
    sealed class Stitcher
    {
        public enum Result { Appended, NoMove, NoMatch }

        const int Blocks = 48;
        public readonly int W, H;
        readonly List<int[]> strips = new List<int[]>();
        int[] last; float[] lastSig;
        int footer = -1;
        public int Height { get; private set; }
        public int LastShift { get; private set; }
        public int Header { get; private set; }
        public int Footer { get { return Math.Max(0, footer); } }
        public int Usable { get { return H - Header - Footer; } }

        public Stitcher(int w, int h, int[] first)
        {
            W = w; H = h; last = first; lastSig = Signature(first); Height = h;
        }

        /// Mittlere Helligkeit von 48 Abschnitten je Zeile.
        float[] Signature(int[] px)
        {
            var s = new float[H * Blocks];
            for (int y = 0; y < H; y++)
                for (int b = 0; b < Blocks; b++)
                {
                    int x0 = b * W / Blocks, x1 = Math.Max(x0 + 1, (b + 1) * W / Blocks), sum = 0;
                    int o = y * W;
                    for (int x = x0; x < x1 && x < W; x++)
                    {
                        int c = px[o + x];
                        sum += ((c >> 16) & 255) * 3 + ((c >> 8) & 255) * 6 + (c & 255);
                    }
                    s[y * Blocks + b] = sum / (10f * (x1 - x0));
                }
            return s;
        }

        /// expected: aus den bisherigen Schritten erwartete Verschiebung, 0 wenn unbekannt.
        public Result Add(int[] px, int expected)
        {
            float[] a = lastSig, b = Signature(px);

            var changed = new List<int>();
            for (int c = 0; c < Blocks; c++)
            {
                int n = 0;
                for (int y = 0; y < H; y++) if (Math.Abs(a[y * Blocks + c] - b[y * Blocks + c]) > 2f) n++;
                if (n > 2) changed.Add(c);
            }
            if (changed.Count == 0) { Blank = IsBlank(b); return Result.NoMove; }

            // Der Rollbalken am rechten Rand bewegt sich auch neben festen Leisten, deshalb dort nicht mitvergleichen.
            int edge = Blocks - Math.Min(Blocks / 4, (int)Math.Ceiling(34.0 * Blocks / W));
            int[] ch = changed.FindAll(c => c < edge).ToArray();
            if (ch.Length == 0)
            {
                // Nur der Rollbalken hat sich bewegt: leere Fläche, um die erwartete Strecke weitergescrollt.
                Blank = IsBlank(b);
                int room = Usable - Math.Max(24, Usable / 8);
                if (!Blank || expected <= 0 || footer < 0 || room < 1) return Result.NoMove;
                Append(px, b, Math.Min(expected, room));
                return Result.Appended;
            }

            // Feste Kopf- und Fußleisten: Zeilen, die in beiden Abzügen gleich sind.
            // Reicht die Gleichheit sehr weit, ist es eher leere Fläche: dann nur bis zur letzten Zeile mit Inhalt.
            int cap = H * 2 / 5, head = 0, foot = 0, headText = 0, footText = 0;
            for (; head < cap && Same(a, b, head, ch); head++) if (Textured(b, head, ch)) headText = head + 1;
            for (; foot < cap && Same(a, b, H - 1 - foot, ch); foot++) if (Textured(b, H - 1 - foot, ch)) footText = foot + 1;
            if (head == cap) head = headText;
            if (foot == cap) foot = footText;
            if (footer >= 0) foot = Math.Max(foot, footer);
            if (H - head - foot < 40) { head = 0; foot = Math.Max(0, footer); }

            int top = head, bottom = H - foot, use = bottom - top;
            int minOverlap = Math.Max(24, use / 8);
            int maxShift = use - minOverlap;
            if (maxShift < 1) return Result.NoMatch;

            var trimmed = new float[maxShift + 1]; var full = new float[maxShift + 1];
            var per = new float[ch.Length];
            for (int d = 0; d <= maxShift; d++)
            {
                Array.Clear(per, 0, per.Length);
                int rows = use - d;
                for (int y = top; y < top + rows; y++)
                {
                    int ia = (y + d) * Blocks, ib = y * Blocks;
                    for (int k = 0; k < ch.Length; k++) per[k] += Math.Abs(a[ia + ch[k]] - b[ib + ch[k]]);
                }
                float sum = 0; foreach (float v in per) sum += v;
                full[d] = sum / rows / ch.Length;
                Array.Sort(per);
                int keep = Math.Max(1, ch.Length * 7 / 10); float t = 0;
                for (int k = 0; k < keep; k++) t += per[k];
                trimmed[d] = t / rows / keep;
            }

            // Passend ist eine Verschiebung nur, wenn sie klar besser ist als gar keine.
            float limit = Math.Max(1.2f, 0.35f * trimmed[0]);
            float best = float.MaxValue;
            for (int d = 0; d <= maxShift; d++) if (trimmed[d] <= limit && full[d] < best) best = full[d];
            if (best == float.MaxValue) return Result.NoMatch;
            // Auf leeren Flächen passen viele Verschiebungen gleich gut; dann entscheidet die erwartete.
            int shift = -1;
            for (int d = 0; d <= maxShift; d++)
                if (trimmed[d] <= limit && full[d] <= best + 0.1f && (shift < 0 || expected > 0 && Math.Abs(d - expected) < Math.Abs(shift - expected))) shift = d;
            // innerhalb derselben Mulde das genaue Minimum nehmen
            while (shift < maxShift && full[shift + 1] < full[shift]) shift++;
            while (shift > 0 && full[shift - 1] < full[shift]) shift--;
            if (shift == 0) return Result.NoMove;

            if (footer < 0)
            {
                footer = foot;
                strips.Add(Slice(last, 0, H - footer));
            }
            Header = head;
            Append(px, b, shift);
            return Result.Appended;
        }

        void Append(int[] px, float[] sig, int shift)
        {
            strips.Add(Slice(px, H - footer - shift, shift));
            Height += shift; LastShift = shift;
            last = px; lastSig = sig;
        }

        /// Beim letzten Vergleich war außer festen Leisten nichts zu sehen, an dem sich Bewegung erkennen ließe.
        public bool Blank { get; private set; }

        bool IsBlank(float[] s)
        {
            for (int y = H * 2 / 5; y < H * 4 / 5; y++)
                for (int c = 1; c < Blocks - 2; c++) if (Math.Abs(s[y * Blocks + c] - s[(y - 1) * Blocks + 1]) > 2f) return false;
            return true;
        }

        static bool Same(float[] a, float[] b, int y, int[] ch)
        {
            foreach (int c in ch) if (Math.Abs(a[y * Blocks + c] - b[y * Blocks + c]) > 0.6f) return false;
            return true;
        }

        bool Textured(float[] s, int y, int[] ch)
        {
            float min = 999, max = -1;
            foreach (int c in ch) { float v = s[y * Blocks + c]; if (v < min) min = v; if (v > max) max = v; }
            if (max - min > 3f) return true;
            return y > 0 && Math.Abs(s[y * Blocks + ch[0]] - s[(y - 1) * Blocks + ch[0]]) > 3f;
        }

        int[] Slice(int[] px, int y, int rows)
        {
            var r = new int[rows * W];
            Array.Copy(px, y * W, r, 0, r.Length);
            return r;
        }

        /// Alle Streifen in Reihenfolge, am Ende die Fußleiste des letzten Abzugs.
        public IEnumerable<int[]> Parts()
        {
            if (footer < 0) { yield return last; yield break; }
            foreach (var s in strips) yield return s;
            if (footer > 0) yield return Slice(last, H - footer, footer);
        }
    }
}
