using System;
using System.Runtime.InteropServices;

namespace Snppr
{
    /// Die wenigen Teile von Media Foundation, die zum Schreiben einer MP4-Datei nötig sind.
    static class MF
    {
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFCreateMediaType(out IMFMediaType t);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFCreateAttributes(out IMFAttributes a, int n);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFCreateSample(out IMFSample s);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFCreateMemoryBuffer(int len, out IMFMediaBuffer b);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, PreserveSig = false)]
        public static extern void MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr stream, IMFAttributes a, out IMFSinkWriter w);

        public static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid AvgBitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");
        public static readonly Guid YuvMatrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327");
        public static readonly Guid Primaries = new Guid("dbfbe4d7-0740-4ee0-8192-850ab0e21935");
        public static readonly Guid Transfer = new Guid("5fb0fce9-be5c-4935-a811-ec838f8eed93");
        public static readonly Guid Range = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11");
        public static readonly Guid Samples = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        public static readonly Guid BlockAlign = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        public static readonly Guid BytesPerSec = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        public static readonly Guid DisableThrottling = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
        public static readonly Guid Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
        public static readonly Guid Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        public static readonly Guid H264 = new Guid("34363248-0000-0010-8000-00aa00389b71");
        public static readonly Guid Rgb32 = new Guid("00000016-0000-0010-8000-00aa00389b71");
        public static readonly Guid Aac = new Guid("00001610-0000-0010-8000-00aa00389b71");
        public static readonly Guid Pcm = new Guid("00000001-0000-0010-8000-00aa00389b71");

        public static void Set(IMFAttributes a, Guid k, int v) { a.SetUINT32(ref k, v); }
        public static void Set(IMFAttributes a, Guid k, Guid v) { a.SetGUID(ref k, ref v); }
        public static void Set(IMFAttributes a, Guid k, int hi, int lo) { a.SetUINT64(ref k, ((long)hi << 32) | (uint)lo); }

        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFAttributes
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            void SetUINT32(ref Guid k, int v); void SetUINT64(ref Guid k, long v); void SetDouble(ref Guid k, double v); void SetGUID(ref Guid k, ref Guid v);
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaType { }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFMediaBuffer
        {
            void Lock(out IntPtr p, out int max, out int cur); void Unlock(); void GetCurrentLength(out int n); void SetCurrentLength(int n); void GetMaxLength(out int n);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFSample
        {
            void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10();
            void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19(); void a20();
            void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30();
            void GetSampleFlags(out int f); void SetSampleFlags(int f); void GetSampleTime(out long t); void SetSampleTime(long t);
            void GetSampleDuration(out long d); void SetSampleDuration(long d); void GetBufferCount(out int n);
            void GetBufferByIndex(int i, out IMFMediaBuffer b); void ConvertToContiguousBuffer(out IMFMediaBuffer b); void AddBuffer(IMFMediaBuffer b);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Stats
        {
            public int cb; public long tsReceived, tsEncoded, tsProcessed, tsTick, tsRequest;
            public long received, encoded, processed, ticks;
            public int queued; public long bytesProcessed;
            public int outstanding, rateReceived, rateEncoded, rateProcessed;
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMFSinkWriter
        {
            void AddStream(IMFMediaType t, out int index);
            void SetInputMediaType(int i, IMFMediaType t, IMFAttributes p);
            void BeginWriting();
            void WriteSample(int i, IMFSample s);
            void SendStreamTick(int i, long t);
            void PlaceMarker(int i, IntPtr c);
            void NotifyEndOfSegment(int i);
            void Flush(int i);
            void DoFinalize();
            void GetServiceForStream(int i, ref Guid s, ref Guid r, out IntPtr o);
            void GetStatistics(int i, ref Stats s);
        }
    }

    static class Wasapi
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] public class Enumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice { void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioClient
        {
            void Initialize(int share, uint flags, long dur, long period, ref WAVEFORMATEX f, IntPtr session);
            void GetBufferSize(out int n); void GetStreamLatency(out long l); void GetCurrentPadding(out int p);
            [PreserveSig] int IsFormatSupported(int share, IntPtr f, out IntPtr c);
            void GetMixFormat(out IntPtr f); void GetDevicePeriod(out long d, out long m);
            void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr h);
            void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long pos, out long qpc);
            [PreserveSig] int ReleaseBuffer(int frames);
            [PreserveSig] int GetNextPacketSize(out int frames);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        public struct WAVEFORMATEX { public short tag, ch; public int rate, bytes; public short align, bits, cb; }

        public static WAVEFORMATEX Format = new WAVEFORMATEX { tag = 1, ch = 2, rate = 48000, bytes = 192000, align = 4, bits = 16 };
    }
}
