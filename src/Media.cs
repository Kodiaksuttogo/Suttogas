using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Suttogas
{
    /// <summary>Egy szám adatai. A felület csak olvassa.</summary>
    class Track
    {
        public string Title = "", Artist = "", Source = "";
        public Bitmap Cover, CoverSmall;
        public Color Accent = Media.DefaultAccent;
    }

    /// <summary>A Windows saját médiavezérlőjét kérdezi: YouTube Music böngészőben vagy appként, Spotify, bármi.</summary>
    class Media
    {
        public static readonly Color DefaultAccent = Color.FromArgb(154, 217, 198);
        public enum Cmd { Toggle, Next, Prev, Pause, Seek }

        public volatile Track Current;
        public volatile bool Playing;
        public volatile int Version;
        long posTicks, endTicks, stamp;
        readonly object gate = new object();
        readonly Queue<KeyValuePair<Cmd, long>> queue = new Queue<KeyValuePair<Cmd, long>>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool quit;
        string ytApp;

        public Media()
        {
            var t = new Thread(Run, 512 * 1024) { IsBackground = true, Name = "zene" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        public void Send(Cmd c, long arg) { lock (gate) queue.Enqueue(new KeyValuePair<Cmd, long>(c, arg)); wake.Set(); }
        public void Quit() { quit = true; wake.Set(); }

        public double Duration { get { return Interlocked.Read(ref endTicks) / 1e7; } }
        public double Position
        {
            get
            {
                double p = Interlocked.Read(ref posTicks) / 1e7;
                if (Playing) p += (DateTime.UtcNow.Ticks - Interlocked.Read(ref stamp)) / 1e7;
                double d = Duration;
                return p < 0 ? 0 : d > 0 && p > d ? d : p;
            }
        }

        static T Wait<T>(IAsyncOperation<T> op)
        {
            int t = Environment.TickCount;
            while (op.Status == AsyncStatus.Started)
            {
                if (Environment.TickCount - t > 4000) { op.Cancel(); throw new TimeoutException(); }
                Thread.Sleep(3);
            }
            return op.GetResults();
        }

        void Run()
        {
            GlobalSystemMediaTransportControlsSessionManager mgr = null;
            string key = null; int retryCover = 0;
            while (!quit)
            {
                try
                {
                    if (mgr == null) mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                    var s = Pick(mgr);
                    if (s == null)
                    {
                        if (Current != null) { Current = null; key = null; Version++; }
                        Playing = false;
                        lock (gate) queue.Clear();
                    }
                    else
                    {
                        Drain(s);
                        Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        var tl = s.GetTimelineProperties();
                        Interlocked.Exchange(ref endTicks, tl.EndTime.Ticks);
                        Interlocked.Exchange(ref posTicks, tl.Position.Ticks);
                        Interlocked.Exchange(ref stamp, tl.LastUpdatedTime.UtcTicks);

                        var p = Wait(s.TryGetMediaPropertiesAsync());
                        string k = s.SourceAppUserModelId + "|" + p.Title + "|" + p.Artist;
                        bool fresh = k != key;
                        if (!string.IsNullOrEmpty(p.Title) && (fresh || retryCover > 0))
                        {
                            // A borító gyakran később érkezik meg, mint a cím, ezért párszor újra megnézi.
                            retryCover = fresh ? 4 : retryCover - 1;
                            var t = new Track { Title = p.Title, Artist = Clean(p.Artist), Source = SourceName(s.SourceAppUserModelId) };
                            if (p.Thumbnail != null) try { LoadCover(t, p.Thumbnail); } catch (Exception) { }
                            if (fresh || t.Cover != null) { Current = t; Version++; }
                            key = k;
                        }
                    }
                }
                catch (Exception) { mgr = null; }
                wake.WaitOne(Current == null ? 1200 : 600);
            }
        }

        GlobalSystemMediaTransportControlsSession Pick(GlobalSystemMediaTransportControlsSessionManager m)
        {
            GlobalSystemMediaTransportControlsSession best = null; int score = -1;
            foreach (var s in m.GetSessions())
            {
                int v = 0;
                if (s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) v += 4;
                if (s.SourceAppUserModelId == ytApp) v += 2;
                if (v > score) { score = v; best = s; }
            }
            return best;
        }

        void Drain(GlobalSystemMediaTransportControlsSession s)
        {
            while (true)
            {
                KeyValuePair<Cmd, long> c;
                lock (gate) { if (queue.Count == 0) return; c = queue.Dequeue(); }
                switch (c.Key)
                {
                    case Cmd.Toggle: Wait(s.TryTogglePlayPauseAsync()); break;
                    case Cmd.Next: Wait(s.TrySkipNextAsync()); break;
                    case Cmd.Prev: Wait(s.TrySkipPreviousAsync()); break;
                    case Cmd.Pause: Wait(s.TryPauseAsync()); break;
                    case Cmd.Seek: Wait(s.TryChangePlaybackPositionAsync(c.Value)); break;
                }
                Thread.Sleep(120);
            }
        }

        static string Clean(string a)
        {
            if (string.IsNullOrEmpty(a)) return "";
            return a.EndsWith(" - Topic") ? a.Substring(0, a.Length - 8) : a;
        }

        static string ProcessName(IntPtr h)
        {
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.ProcessName.ToLowerInvariant(); }
            catch (ArgumentException) { return "?"; }
        }

        string SourceName(string app)
        {
            string l = (app ?? "").ToLowerInvariant();
            if (l.Contains("spotify")) return "Spotify";
            if (l.Contains("youtube") || l.Contains("cinhimbnkkaeohfgghhklpknlkffjgod")) { ytApp = app; return "YouTube Music"; }
            bool music = false, video = false;
            N.EnumWindows((h, p) =>
            {
                // Csak a böngészők ablakcíme számít, és csak ha a zene nem egy másik .exe-ből szól.
                if (!N.IsWindowVisible(h)) return true;
                string cls = N.Class(h);
                if (cls != "Chrome_WidgetWin_1" && cls != "MozillaWindowClass") return true;
                if (l.EndsWith(".exe") && !l.Contains(ProcessName(h))) return true;
                string t = N.Text(h);
                if (t.Contains("YouTube Music")) music = true; else if (t.Contains("- YouTube")) video = true;
                return true;
            }, IntPtr.Zero);
            if (music) { ytApp = app; return "YouTube Music"; }
            if (app == ytApp && !video) return "YouTube Music";
            if (video) return "YouTube";
            int bang = l.IndexOf('!'); if (bang > 0) l = l.Substring(0, bang);
            l = Path.GetFileName(l.Replace(".exe", ""));
            int us = l.IndexOf('_'); if (us > 0) l = l.Substring(0, us);
            int dot = l.LastIndexOf('.'); if (dot >= 0 && dot < l.Length - 1) l = l.Substring(dot + 1);
            return l.Length > 0 && l.Length < 24 ? char.ToUpper(l[0]) + l.Substring(1) : "Music";
        }

        static void LoadCover(Track t, IRandomAccessStreamReference r)
        {
            using (var st = Wait(r.OpenReadAsync()))
            {
                if (st.Size == 0 || st.Size > 12000000) return;
                var bytes = new byte[st.Size];
                using (var dr = new DataReader(st.GetInputStreamAt(0)))
                {
                    Wait(dr.LoadAsync((uint)st.Size));
                    dr.ReadBytes(bytes);
                }
                SetCover(t, bytes);
            }
        }

        public static void SetCover(Track t, byte[] bytes)
        {
            using (var ms = new MemoryStream(bytes))
            using (var img = Image.FromStream(ms))
            {
                t.Cover = Square(img, 168);
                t.CoverSmall = Square(t.Cover, 52);
                t.Accent = Pick(t.Cover);
            }
        }

        static Bitmap Square(Image img, int size)
        {
            var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                int s = Math.Min(img.Width, img.Height);
                g.DrawImage(img, new Rectangle(0, 0, size, size), (img.Width - s) / 2, (img.Height - s) / 2, s, s, GraphicsUnit.Pixel);
            }
            return b;
        }

        /// <summary>A borító legélénkebb színe, annyira kivilágosítva, hogy feketén is jól látsszon.</summary>
        static Color Pick(Bitmap cover)
        {
            var w = new float[12]; var r = new float[12]; var g = new float[12]; var b = new float[12];
            for (int y = 4; y < cover.Height; y += 7)
                for (int x = 4; x < cover.Width; x += 7)
                {
                    var c = cover.GetPixel(x, y);
                    float sat = c.GetSaturation(), br = c.GetBrightness();
                    float k = sat * sat * (1 - Math.Abs(br - 0.55f) * 1.6f);
                    if (k <= 0.02f) continue;
                    int h = (int)(c.GetHue() / 30f) % 12;
                    w[h] += k; r[h] += c.R * k; g[h] += c.G * k; b[h] += c.B * k;
                }
            int m = 0; for (int i = 1; i < 12; i++) if (w[i] > w[m]) m = i;
            if (w[m] < 1.5f) return Color.FromArgb(226, 228, 232); // fekete-fehér borító
            float R = r[m] / w[m], G = g[m] / w[m], B = b[m] / w[m];
            float max = Math.Max(R, Math.Max(G, B)); float up = 240f / Math.Max(1, max);
            R *= up; G *= up; B *= up;
            float lum = 0.3f * R + 0.59f * G + 0.11f * B;
            float mix = lum < 135 ? (135 - lum) / (255 - lum) : 0;
            return Color.FromArgb((int)Math.Min(255, R + (255 - R) * mix), (int)Math.Min(255, G + (255 - G) * mix), (int)Math.Min(255, B + (255 - B) * mix));
        }
    }
}
