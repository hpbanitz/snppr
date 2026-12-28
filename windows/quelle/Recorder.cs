using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Snppr
{
    /// Aufnahmeuhr ohne Pausen, in Einheiten von 100 ns. Null ist der Moment des ersten Bildes.
    sealed class RecClock
    {
        readonly object l = new object();
        readonly List<KeyValuePair<long, long>> pauses = new List<KeyValuePair<long, long>>();
        long start = -1, pausedAt = -1, sum;

        public static long Now() { return (long)(Stopwatch.GetTimestamp() * (10000000.0 / Stopwatch.Frequency)); }
        public void Start(long t) { lock (l) start = t; }
        public bool Paused { get { lock (l) return pausedAt >= 0; } }
        public void Pause() { lock (l) if (pausedAt < 0) pausedAt = Now(); }
        public void Resume()
        {
            lock (l) if (pausedAt >= 0) { long n = Now(); pauses.Add(new KeyValuePair<long, long>(pausedAt, n)); sum += n - pausedAt; pausedAt = -1; }
        }
        /// Aufnahmezeit zu einem Uhrstand; -1, wenn davor oder in einer Pause.
        public long Map(long t)
        {
            lock (l)
            {
                if (start < 0 || t < start || (pausedAt >= 0 && t >= pausedAt)) return -1;
                long off = 0;
                foreach (var p in pauses) { if (t >= p.Value) off += p.Value - p.Key; else if (t >= p.Key) return -1; }
                return t - start - off;
            }
        }
        public long Elapsed { get { lock (l) { if (start < 0) return 0; return (pausedAt >= 0 ? pausedAt : Now()) - start - sum; } } }
    }

    sealed class RecordOptions
    {
        public bool SystemAudio, Microphone, Cursor = true;
        public double Quality = 0.2;       // Bit je Bildpunkt, wie in der Erweiterung
        public string File;
    }

    /// Nimmt einen Bildschirmausschnitt als MP4 auf. Prepare() baut alles auf, erst Start() nimmt auf:
    /// so geht am Anfang nichts verloren, während der Kodierer anläuft.
    sealed class Recorder
    {
        const int Fps = 30;
        const int Rate = 48000;
        const int MaxQueuedBytes = 400 * 1000 * 1000;

        readonly Func<Rectangle> source;
        readonly RecordOptions opt;
        readonly object writeLock = new object();
        public readonly RecClock Clock = new RecClock();
        MF.IMFSinkWriter writer;
        int vStream, aStream = -1;
        int w, h, srcW, srcH;
        Grabber grab;
        Thread video, audio;
        volatile bool go, stop, aborted;
        readonly ManualResetEvent ready = new ManualResetEvent(false), begin = new ManualResetEvent(false), finished = new ManualResetEvent(false);
        Exception error;

        public event Action Started;             // das erste Bild ist geschrieben
        public event Action<string> Finished;    // null oder Fehlertext
        public string AudioNotice;               // z. B. kein Mikrofon gefunden
        public int Frames, Dropped;
        public string File { get { return opt.File; } }

        public Recorder(Func<Rectangle> source, RecordOptions opt) { this.source = source; this.opt = opt; }

        /// Baut Datei, Kodierer und Tonquellen auf. Wirft bei Fehlern.
        public void Prepare()
        {
            video = new Thread(VideoLoop) { IsBackground = true, Name = "Video", Priority = ThreadPriority.AboveNormal };
            video.SetApartmentState(ApartmentState.MTA);
            video.Start();
            ready.WaitOne();
            if (error != null) throw error;
        }

        public void Start() { go = true; begin.Set(); }
        public void Stop() { stop = true; begin.Set(); }
        public void Abort() { aborted = true; Stop(); finished.WaitOne(5000); }
        public bool WaitFinished(int ms) { return finished.WaitOne(ms); }

        public static Size OutputSize(int sw, int sh)
        {
            double k = Math.Min(1.0, Math.Min(4096.0 / Math.Max(sw, sh), 2304.0 / Math.Min(sw, sh)));
            return new Size(Math.Max(48, (int)(sw * k)) & ~1, Math.Max(48, (int)(sh * k)) & ~1);
        }

        void Setup()
        {
            Rectangle r = source();
            var s = OutputSize(r.Width, r.Height); w = s.Width; h = s.Height;
            // Ohne Verkleinerung nur auf gerade Kanten beschneiden, damit Schrift scharf bleibt.
            if (r.Width - w <= 1 && r.Height - h <= 1 && r.Width >= w && r.Height >= h) { srcW = w; srcH = h; }
            else { srcW = r.Width; srcH = r.Height; }
            grab = new Grabber(w, h);
            Directory.CreateDirectory(Path.GetDirectoryName(opt.File));

            MF.MFStartup(0x20070, 0);
            MF.IMFAttributes a; MF.MFCreateAttributes(out a, 2);
            MF.Set(a, MF.DisableThrottling, 1);
            MF.MFCreateSinkWriterFromURL(opt.File, IntPtr.Zero, a, out writer);

            MF.IMFMediaType t; MF.MFCreateMediaType(out t);
            var ta = (MF.IMFAttributes)t;
            MF.Set(ta, MF.MajorType, MF.Video); MF.Set(ta, MF.Subtype, MF.H264);
            MF.Set(ta, MF.AvgBitrate, (int)Math.Max(4e6, Math.Min(60e6, (double)w * h * Fps * opt.Quality)));
            MF.Set(ta, MF.Profile, 77);
            Common(ta); Colors(ta);
            writer.AddStream(t, out vStream);

            MF.MFCreateMediaType(out t); ta = (MF.IMFAttributes)t;
            MF.Set(ta, MF.MajorType, MF.Video); MF.Set(ta, MF.Subtype, MF.Nv12); MF.Set(ta, MF.Stride, w);
            Common(ta); Colors(ta);
            writer.SetInputMediaType(vStream, t, null);

            if (opt.SystemAudio || opt.Microphone) SetupAudio();
            writer.BeginWriting();
        }

        void Common(MF.IMFAttributes t)
        {
            MF.Set(t, MF.Interlace, 2);
            MF.Set(t, MF.FrameSize, w, h); MF.Set(t, MF.FrameRate, Fps, 1); MF.Set(t, MF.PixelAspect, 1, 1);
        }

        void Colors(MF.IMFAttributes t)
        {
            MF.Set(t, MF.YuvMatrix, h >= 720 ? 1 : 2); MF.Set(t, MF.Primaries, 2); MF.Set(t, MF.Transfer, 5); MF.Set(t, MF.Range, 2);
        }

        // ---------- Bild ----------

        void VideoLoop()
        {
            Native.timeBeginPeriod(1);
            try
            {
                try { Setup(); if (audioSources.Count > 0) StartAudio(); }
                catch (Exception e) { error = e; ready.Set(); Cleanup(); return; }
                ready.Set();
                begin.WaitOne();
                if (go && !aborted)
                {
                    Clock.Start(RecClock.Now());
                    long lastSlot = -1;
                    while (true)
                    {
                        bool ending = stop;
                        long t = Clock.Map(RecClock.Now());
                        long slot = t < 0 ? -1 : t * Fps / 10000000;
                        if (t >= 0 && slot > lastSlot && !aborted)
                        {
                            if (Frames > 0 && !ending && Queued() > MaxQueuedBytes) { Dropped++; lastSlot = slot; }
                            else
                            {
                                Rectangle r = source();
                                grab.Grab(r.X, r.Y, srcW, srcH, opt.Cursor);
                                WriteVideo(slot * 10000000 / Fps);
                                lastSlot = slot; Frames++;
                                if (Frames == 1 && Started != null) Started();
                            }
                        }
                        if (ending) break;
                        if (error != null) break;
                        Thread.Sleep(t < 0 ? 15 : 2);
                    }
                    if (Clock.Paused == false) Clock.Pause();
                }
                stop = true;
                if (audio != null) audio.Join(3000);
                Silence();
                if (go && !aborted) lock (writeLock) writer.DoFinalize();
            }
            catch (Exception e) { if (error == null) error = e; }
            finally
            {
                Native.timeEndPeriod(1);
                stop = true;
                Cleanup();
            }
        }

        long Queued()
        {
            var s = new MF.Stats(); s.cb = Marshal.SizeOf(typeof(MF.Stats));
            try { writer.GetStatistics(vStream, ref s); return (s.received - s.encoded) * w * h * 3L / 2; }
            catch (COMException) { return 0; }
            catch (ArgumentException) { return 0; }
        }

        void WriteVideo(long time)
        {
            MF.IMFMediaBuffer b; IntPtr p; int a, c; int n = w * h * 3 / 2;
            MF.MFCreateMemoryBuffer(n, out b);
            b.Lock(out p, out a, out c); ToNv12(grab.Bits, p); b.Unlock(); b.SetCurrentLength(n);
            Write(vStream, b, time, 10000000 / Fps);
        }

        /// Eigene Umrechnung von RGB nach YUV: Der Wandler von Windows rechnet mal nach BT.601, schreibt aber BT.709
        /// in die Datei, dann stimmen die Farben nicht. Kleine Bilder nach 601, ab 720 Zeilen nach 709, wie es Abspieler erwarten.
        unsafe void ToNv12(IntPtr src, IntPtr dst)
        {
            int[] k = h >= 720 ? new[] { 11966, 40254, 4064, -6596, -22189, 28784, 28784, -26145, -2639 }
                               : new[] { 16829, 33039, 6416, -9714, -19070, 28784, 28784, -24103, -4681 };
            int yr = k[0], yg = k[1], yb = k[2], ur = k[3], ug = k[4], ub = k[5], vr = k[6], vg = k[7], vb = k[8];
            int bands = Math.Min(8, Math.Max(1, Environment.ProcessorCount - 1)), rows = h / 2;
            byte* s0 = (byte*)src, d0 = (byte*)dst;
            System.Threading.Tasks.Parallel.For(0, bands, i =>
            {
                for (int r = rows * i / bands; r < rows * (i + 1) / bands; r++)
                {
                    byte* a = s0 + (long)r * 2 * w * 4, b = a + w * 4, y1 = d0 + (long)r * 2 * w, y2 = y1 + w, uv = d0 + (long)w * h + (long)r * w;
                    for (int x = 0; x < w; x += 2, a += 8, b += 8, y1 += 2, y2 += 2, uv += 2)
                    {
                        y1[0] = (byte)((yr * a[2] + yg * a[1] + yb * a[0] + 1081344) >> 16); y1[1] = (byte)((yr * a[6] + yg * a[5] + yb * a[4] + 1081344) >> 16);
                        y2[0] = (byte)((yr * b[2] + yg * b[1] + yb * b[0] + 1081344) >> 16); y2[1] = (byte)((yr * b[6] + yg * b[5] + yb * b[4] + 1081344) >> 16);
                        int R = a[2] + a[6] + b[2] + b[6], G = a[1] + a[5] + b[1] + b[5], B = a[0] + a[4] + b[0] + b[4];
                        uv[0] = (byte)((ur * R + ug * G + ub * B + 33685504) >> 18); uv[1] = (byte)((vr * R + vg * G + vb * B + 33685504) >> 18);
                    }
                }
            });
        }

        void Write(int stream, MF.IMFMediaBuffer b, long time, long dur)
        {
            MF.IMFSample s; MF.MFCreateSample(out s);
            s.AddBuffer(b); s.SetSampleTime(time); s.SetSampleDuration(dur);
            lock (writeLock) writer.WriteSample(stream, s);
            Marshal.ReleaseComObject(s); Marshal.ReleaseComObject(b);
        }

        void Cleanup()
        {
            foreach (var s in audioSources) s.Close();
            if (writer != null) { Marshal.ReleaseComObject(writer); writer = null; }
            if (grab != null) { grab.Dispose(); grab = null; }
            if ((aborted || error != null && Frames == 0) && System.IO.File.Exists(opt.File))
                try { System.IO.File.Delete(opt.File); } catch (IOException) { }
            finished.Set();
            if (Finished != null) Finished(error == null ? null : error.Message);
        }

        // ---------- Ton ----------

        sealed class Source
        {
            public Wasapi.IAudioClient Client; public Wasapi.IAudioCaptureClient Capture;
            public long Next = -1; public bool Dead, Heard; public string Name;
            public void Close() { if (Client != null) try { Client.Stop(); } catch (COMException) { } catch (InvalidComObjectException) { } }
        }

        readonly List<Source> audioSources = new List<Source>();
        readonly int[] ring = new int[Rate * 4 * 2];
        long flushed;

        /// Nur für Tests: künstliche Tonquelle anstelle eines Geräts (0 = Systemton, 1 = Mikrofon).
        internal Func<int, Wasapi.IAudioCaptureClient> TestSource;

        static readonly string[] Names = { "Systemton", "Mikrofon" };

        /// Hinweis für das Fenster nach der Aufnahme: Der Nutzer soll ein stummes Video nicht erst beim Abspielen bemerken.
        void Silence()
        {
            if (AudioNotice != null) return;
            if (!opt.SystemAudio && !opt.Microphone) AudioNotice = "Ohne Ton aufgenommen: Systemton und Mikrofon waren ausgeschaltet.";
            else
            {
                var quiet = audioSources.FindAll(s => !s.Heard).ConvertAll(s => s.Name);
                if (quiet.Count > 0) AudioNotice = "Während der Aufnahme kam kein Signal von: " + string.Join(" und ", quiet.ToArray()) + ".";
            }
        }

        void SetupAudio()
        {
            var en = TestSource != null ? null : (Wasapi.IMMDeviceEnumerator)new Wasapi.Enumerator();
            var missing = new List<string>();
            if (opt.SystemAudio && !Open(en, 0, 0x00020000)) missing.Add("Systemton");
            if (opt.Microphone && !Open(en, 1, 0)) missing.Add("Mikrofon");
            if (missing.Count > 0) AudioNotice = "Nicht verfügbar: " + string.Join(" und ", missing.ToArray()) + ".";
            if (audioSources.Count == 0) return;

            MF.IMFMediaType t; MF.MFCreateMediaType(out t); var ta = (MF.IMFAttributes)t;
            MF.Set(ta, MF.MajorType, MF.Audio); MF.Set(ta, MF.Subtype, MF.Aac);
            MF.Set(ta, MF.Samples, Rate); MF.Set(ta, MF.Channels, 2); MF.Set(ta, MF.Bits, 16); MF.Set(ta, MF.BytesPerSec, 24000);
            writer.AddStream(t, out aStream);
            MF.MFCreateMediaType(out t); ta = (MF.IMFAttributes)t;
            MF.Set(ta, MF.MajorType, MF.Audio); MF.Set(ta, MF.Subtype, MF.Pcm);
            MF.Set(ta, MF.Samples, Rate); MF.Set(ta, MF.Channels, 2); MF.Set(ta, MF.Bits, 16); MF.Set(ta, MF.BlockAlign, 4); MF.Set(ta, MF.BytesPerSec, Rate * 4);
            writer.SetInputMediaType(aStream, t, null);
        }

        bool Open(Wasapi.IMMDeviceEnumerator en, int flow, uint flags)
        {
            if (TestSource != null) { audioSources.Add(new Source { Capture = TestSource(flow), Name = Names[flow] }); return true; }
            try
            {
                Wasapi.IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(flow, 0, out dev) != 0) return false;
                Guid iid = typeof(Wasapi.IAudioClient).GUID; object o; dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                var c = (Wasapi.IAudioClient)o;
                // Windows rechnet selbst auf 48 kHz Stereo um.
                c.Initialize(0, flags | 0x80000000 | 0x08000000, 5000000, 0, ref Wasapi.Format, IntPtr.Zero);
                iid = typeof(Wasapi.IAudioCaptureClient).GUID; c.GetService(ref iid, out o);
                audioSources.Add(new Source { Client = c, Capture = (Wasapi.IAudioCaptureClient)o, Name = Names[flow] });
                return true;
            }
            catch (COMException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void StartAudio()
        {
            foreach (var s in audioSources) if (s.Client != null) s.Client.Start();
            audio = new Thread(AudioLoop) { IsBackground = true, Name = "Ton", Priority = ThreadPriority.Highest };
            audio.SetApartmentState(ApartmentState.MTA);
            audio.Start();
        }

        void AudioLoop()
        {
            try
            {
                while (!stop)
                {
                    foreach (var s in audioSources) Pump(s);
                    Flush(Clock.Elapsed * Rate / 10000000 - Rate / 4);   // eine Viertelsekunde Vorrat für späte Pakete
                    Thread.Sleep(8);
                }
                if (!go || aborted) return;
                Thread.Sleep(60);
                foreach (var s in audioSources) Pump(s);
                Flush(Clock.Elapsed * Rate / 10000000);
            }
            catch (Exception e) { if (error == null) error = e; }
        }

        void Pump(Source s)
        {
            int n;
            while (!s.Dead)
            {
                int hr = s.Capture.GetNextPacketSize(out n);
                if (hr < 0) { s.Dead = true; AudioNotice = "Ein Tongerät wurde während der Aufnahme getrennt."; return; }
                if (n == 0) return;
                IntPtr data; int flags; long pos, qpc;
                if (s.Capture.GetBuffer(out data, out n, out flags, out pos, out qpc) < 0) { s.Dead = true; return; }
                if (n > 0) Mix(s, data, n, (flags & 2) != 0, (flags & 4) != 0 ? RecClock.Now() : qpc);
                s.Capture.ReleaseBuffer(n);
            }
        }

        unsafe void Mix(Source s, IntPtr data, int frames, bool silent, long qpc)
        {
            // Der Anfang des Pakets kann vor dem ersten Bild liegen; dann nur den Rest nehmen.
            long t = Clock.Map(qpc), skip = 0;
            if (t < 0)
            {
                long end = Clock.Map(qpc + frames * 10000000L / Rate);
                if (end <= 0) { s.Next = -1; return; }
                skip = Math.Max(0, frames - end * Rate / 10000000);
                t = Math.Max(0, end - (frames - skip) * 10000000 / Rate);
            }
            long at = t * Rate / 10000000;
            if (s.Next >= 0 && skip == 0 && Math.Abs(at - s.Next) < Rate / 25) at = s.Next;   // kleine Zeitstempelsprünge glätten
            s.Next = at + frames - skip;
            if (silent) return;
            short* d = (short*)data;
            for (long i = skip; i < frames; i++)
            {
                long q = at + i - skip;
                if (q < flushed || q >= flushed + Rate * 4) continue;
                int o = (int)(q % (Rate * 4)) * 2;
                int a = d[i * 2], b = d[i * 2 + 1]; ring[o] += a; ring[o + 1] += b; if (a > 16 || a < -16 || b > 16 || b < -16) s.Heard = true;
            }
        }

        unsafe void Flush(long until)
        {
            while (flushed < until)
            {
                int n = (int)Math.Min(1024, until - flushed);
                MF.IMFMediaBuffer b; IntPtr p; int x, y;
                MF.MFCreateMemoryBuffer(n * 4, out b); b.Lock(out p, out x, out y);
                short* d = (short*)p;
                for (int i = 0; i < n; i++)
                {
                    int o = (int)((flushed + i) % (Rate * 4)) * 2;
                    for (int c = 0; c < 2; c++) { int v = ring[o + c]; d[i * 2 + c] = (short)(v > 32767 ? 32767 : v < -32768 ? -32768 : v); ring[o + c] = 0; }
                }
                b.Unlock(); b.SetCurrentLength(n * 4);
                Write(aStream, b, flushed * 10000000 / Rate, n * 10000000L / Rate);
                flushed += n;
            }
        }
    }
}
