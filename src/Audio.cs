using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Suttogas
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devs);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int mode, int flags, long buf, long period, IntPtr fmt, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint n);
        [PreserveSig] int GetStreamLatency(out long n);
        [PreserveSig] int GetCurrentPadding(out uint n);
        [PreserveSig] int IsFormatSupported(int mode, IntPtr fmt, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr fmt);
        [PreserveSig] int GetDevicePeriod(out long def, out long min);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong pos, out ulong qpc);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr p);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr p);
        [PreserveSig] int GetChannelCount(out uint n);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float v);
        [PreserveSig] int SetMute(int on, ref Guid ctx);
        [PreserveSig] int GetMute(out int on);
    }

    static class Volume
    {
        static IAudioEndpointVolume Open()
        {
            IMMDevice d;
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            if (en.GetDefaultAudioEndpoint(0, 1, out d) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID; object o;
            return d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 ? (IAudioEndpointVolume)o : null;
        }
        public static float Get()
        {
            float v = 0; var e = Open();
            if (e != null) { e.GetMasterVolumeLevelScalar(out v); Marshal.ReleaseComObject(e); }
            return v;
        }
        public static bool Muted
        {
            get { int on = 0; var e = Open(); if (e != null) { e.GetMute(out on); Marshal.ReleaseComObject(e); } return on != 0; }
            set { var e = Open(); var g = Guid.Empty; if (e != null) { e.SetMute(value ? 1 : 0, ref g); Marshal.ReleaseComObject(e); } }
        }
        public static void Set(float v)
        {
            var e = Open(); var g = Guid.Empty;
            if (e != null) { e.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, v)), ref g); Marshal.ReleaseComObject(e); }
        }
    }

    /// <summary>
    /// A hangszóróra menő hangot figyeli (nem a mikrofont), és csíkokra meg ütemre bontja.
    /// Semmit nem ment el. Ha nem szól zene, a szál alszik.
    /// </summary>
    class Beat
    {
        public const int Bands = 32;
        const int Size = 2048;
        public readonly float[] Level = new float[Bands];
        public volatile int BeatNo;
        public volatile bool Capturing;
        public MoodSense Mood; // csak a Stage kéri
        float[] mono = new float[0];
        volatile bool wanted, quit;
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        readonly float[] ring = new float[Size], re = new float[Size], im = new float[Size], win = new float[Size];
        readonly float[] cos = new float[Size / 2], sin = new float[Size / 2];
        readonly float[] bassHist = new float[48];
        readonly int[] lo = new int[Bands], hi = new int[Bands];
        int head, bassAt; float peakDb = -30, prevBass; long lastBeat, samples; int hz = 48000;
        float[] tmpF = new float[8192]; short[] tmpS = new short[8192];

        public Beat()
        {
            for (int i = 0; i < Size; i++) win[i] = 0.5f - 0.5f * (float)Math.Cos(2 * Math.PI * i / (Size - 1));
            for (int i = 0; i < Size / 2; i++) { cos[i] = (float)Math.Cos(2 * Math.PI * i / Size); sin[i] = -(float)Math.Sin(2 * Math.PI * i / Size); }
            new Thread(Run, 256 * 1024) { IsBackground = true, Name = "hang" }.Start();
        }

        public bool Wanted { set { if (wanted != value) { wanted = value; wake.Set(); } } }
        public void Quit() { quit = true; wake.Set(); }

        void Run()
        {
            while (!quit)
            {
                if (!wanted) { Array.Clear(Level, 0, Bands); wake.WaitOne(); continue; }
                try { Capture(); } catch (Exception) { }
                Capturing = false;
                if (wanted && !quit) wake.WaitOne(1000); // eszközváltás után újrapróbálja
            }
        }

        void Capture()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice dev; string id;
            if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0) return;
            dev.GetId(out id);
            var iid = typeof(IAudioClient).GUID; object o;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return;
            var client = (IAudioClient)o;
            IntPtr fmt;
            if (client.GetMixFormat(out fmt) != 0) return;
            int ch = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), bits = Marshal.ReadInt16(fmt, 14);
            int hr = client.Initialize(0, 0x20000, 1000000, 0, fmt, IntPtr.Zero);
            Marshal.FreeCoTaskMem(fmt);
            if (hr != 0 || (bits != 32 && bits != 16)) return;
            iid = typeof(IAudioCaptureClient).GUID;
            if (client.GetService(ref iid, out o) != 0) return;
            var cap = (IAudioCaptureClient)o;
            Map(rate);
            client.Start();
            Capturing = true;
            int check = Environment.TickCount;
            try
            {
                while (wanted && !quit)
                {
                    Thread.Sleep(14);
                    uint n; bool got = false;
                    while (true)
                    {
                        if (cap.GetNextPacketSize(out n) != 0) return;
                        if (n == 0) break;
                        IntPtr data; uint frames, flags; ulong a, b;
                        if (cap.GetBuffer(out data, out frames, out flags, out a, out b) != 0) return;
                        Push(data, (int)frames, ch, bits, (flags & 2) != 0);
                        cap.ReleaseBuffer(frames);
                        got = true;
                    }
                    if (got) Analyze(); else for (int i = 0; i < Bands; i++) Level[i] *= 0.8f;

                    if (Environment.TickCount - check > 2000)
                    {
                        check = Environment.TickCount;
                        IMMDevice d2; string id2;
                        if (en.GetDefaultAudioEndpoint(0, 1, out d2) != 0) return;
                        d2.GetId(out id2); Marshal.ReleaseComObject(d2);
                        if (id2 != id) return;
                    }
                }
            }
            finally
            {
                client.Stop();
                Marshal.ReleaseComObject(cap); Marshal.ReleaseComObject(client); Marshal.ReleaseComObject(dev);
            }
        }

        void Map(int rate)
        {
            hz = rate;
            double f0 = 45, f1 = 13000, bin = (double)rate / Size;
            for (int i = 0; i < Bands; i++)
            {
                lo[i] = Math.Max(1, (int)Math.Round(f0 * Math.Pow(f1 / f0, i / (double)Bands) / bin));
                hi[i] = Math.Max(lo[i], (int)Math.Round(f0 * Math.Pow(f1 / f0, (i + 1) / (double)Bands) / bin) - 1);
                if (i > 0 && lo[i] <= lo[i - 1]) lo[i] = lo[i - 1] + 1;
                if (hi[i] < lo[i]) hi[i] = lo[i];
            }
        }

        void Push(IntPtr data, int frames, int ch, int bits, bool silent)
        {
            int count = frames * ch; samples += frames;
            if (tmpF.Length < count) { tmpF = new float[count]; tmpS = new short[count]; }
            if (!silent) { if (bits == 32) Marshal.Copy(data, tmpF, 0, count); else Marshal.Copy(data, tmpS, 0, count); }
            if (Mood != null && mono.Length < frames) mono = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float s = 0;
                if (!silent)
                {
                    int c2 = Math.Min(2, ch);
                    for (int c = 0; c < c2; c++) s += bits == 32 ? tmpF[f * ch + c] : tmpS[f * ch + c] / 32768f;
                    s /= c2;
                }
                ring[head] = s; head = (head + 1) & (Size - 1); if (Mood != null) mono[f] = s;
            }
            if (Mood != null) Mood.Feed(mono, frames, hz);
        }

        void Analyze()
        {
            for (int i = 0; i < Size; i++) { re[i] = ring[(head + i) & (Size - 1)] * win[i]; im[i] = 0; }
            Fft();

            float top = -90, raw = -90;
            for (int b = 0; b < Bands; b++)
            {
                float m = 0;
                for (int k = lo[b]; k <= hi[b]; k++) { float p = re[k] * re[k] + im[k] * im[k]; if (p > m) m = p; }
                // A magasabb hangok természetesen halkabbak: enyhe emeléssel az egész sor él.
                float db = 10f * (float)Math.Log10(m / (Size * Size / 16f) + 1e-9f);
                if (db > raw) raw = db;
                db += b * 0.75f;
                if (db > top) top = db;
                float v = (db - (peakDb - 40f)) / 40f;
                Level[b] = v < 0 ? 0 : v > 1 ? 1 : (float)Math.Pow(v, 1.4);
            }
            // Automatikus erősítés: halk és hangos zenére is kitölti a helyet.
            peakDb += (Math.Max(top, -62f) - peakDb) * (top > peakDb ? 0.25f : 0.004f);

            // Csendben a csíkok tényleg elülnek.
            float gate = Math.Max(0, Math.Min(1, (raw + 82) / 10)), low = 0;
            for (int b = 0; b < Bands; b++) { Level[b] *= gate; if (b < 5 && Level[b] > low) low = Level[b]; }

            float bass = 0;
            for (int k = 2; k <= 6; k++) bass += (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
            float avg = 0; for (int i = 0; i < bassHist.Length; i++) avg += bassHist[i]; avg /= bassHist.Length;
            // Az időt a hangmintákból számolja, így akadozó gépen sem csúszik el.
            if (bass > avg * 1.32f && bass > prevBass * 1.04f && low > 0.5f && samples - lastBeat > hz * 0.23) { lastBeat = samples; BeatNo++; }
            prevBass = bass;
            bassHist[bassAt] = bass; bassAt = (bassAt + 1) % bassHist.Length;
        }

        void Fft()
        {
            for (int i = 1, j = 0; i < Size; i++)
            {
                int bit = Size >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { float t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= Size; len <<= 1)
            {
                int half = len >> 1, step = Size / len;
                for (int i = 0; i < Size; i += len)
                    for (int k = 0, t = 0; k < half; k++, t += step)
                    {
                        int a = i + k, b = a + half;
                        float xr = re[b] * cos[t] - im[b] * sin[t], xi = re[b] * sin[t] + im[b] * cos[t];
                        re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                    }
            }
        }
    }
}
