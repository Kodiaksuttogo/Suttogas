using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Suttogas
{
    /// <summary>
    /// Az utolsó 30 kimásolt szöveg és kép. Csak a memóriában él: fájlba nem kerül, kilépéskor eltűnik.
    /// Amit egy jelszókezelő bizalmasnak jelöl, azt nem jegyzi meg.
    /// </summary>
    static class Clips
    {
        [DllImport("user32")] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32")] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32")] static extern bool EmptyClipboard();
        [DllImport("user32")] static extern IntPtr SetClipboardData(uint f, IntPtr h);
        [DllImport("user32")] static extern bool CloseClipboard();
        [DllImport("user32")] static extern IntPtr GetClipboardData(uint f);
        [DllImport("user32")] static extern bool IsClipboardFormatAvailable(uint f);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string s);
        [DllImport("kernel32")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32")] static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("kernel32")] static extern IntPtr GlobalAlloc(uint f, UIntPtr n);
        [DllImport("kernel32")] static extern IntPtr GlobalFree(IntPtr h);

        public const uint Msg = 0x8012;                  // elkészült egy kép a háttérben
        public const int ThumbW = 64, ThumbH = 38;
        const int Keep = 30, MaxChars = 20000, MaxRaw = 160 << 20, MaxImages = 24 << 20; // a képek tömörítve együtt legfeljebb 24 MB
        public static readonly List<Item> All = new List<Item>();
        public static bool On; public static float Scale = 1; public static Action Changed;
        static readonly uint secret = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
        static readonly uint history = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
        static readonly uint png = RegisterClipboardFormatW("PNG");
        static readonly Queue<Item> ready = new Queue<Item>(); static readonly object one = new object(); static long stamp;

        public static void Set(IntPtr h, bool on)
        {
            if (on == On) return;
            On = on;
            if (on) AddClipboardFormatListener(h);
            else { RemoveClipboardFormatListener(h); All.Clear(); lock (ready) ready.Clear(); }
        }

        static bool Open(IntPtr h) { for (int i = 0; !OpenClipboard(h); i++) { if (i == 4) return false; Thread.Sleep(8); } return true; }
        static byte[] Bytes(uint format, int head)
        {
            if (!IsClipboardFormatAvailable(format)) return null;
            IntPtr m = GetClipboardData(format), p = m == IntPtr.Zero ? m : GlobalLock(m); if (p == IntPtr.Zero) return null;
            byte[] b = null; ulong n = (ulong)GlobalSize(m); if (n >= 40 && n <= MaxRaw) { b = new byte[head + (int)n]; Marshal.Copy(p, b, head, (int)n); }
            GlobalUnlock(m); return b;
        }

        /// <summary>A vágólap felfelé kerekíti a méretet; a PNG valódi vége kell, különben ugyanaz a kép kétszer kerülne a listába.</summary>
        static byte[] Trim(byte[] b)
        {
            if (b == null || BitConverter.ToUInt32(b, 0) != 0x474E5089) return null;
            for (long p = 8; p + 12 <= b.Length; )
            {
                long n = (long)b[p] << 24 | (long)b[p + 1] << 16 | (long)b[p + 2] << 8 | b[p + 3]; bool end = b[p + 4] == 'I' && b[p + 5] == 'E' && b[p + 6] == 'N' && b[p + 7] == 'D';
                p += 12 + n; if (end && p <= b.Length) { Array.Resize(ref b, (int)p); return b; }
            }
            return null;
        }

        /// <summary>A Windows szól, ha új dolog került a vágólapra. Ha szöveg és kép is van benne (például egy táblázatból), a szöveg számít.</summary>
        public static bool Read(IntPtr h)
        {
            bool isText = IsClipboardFormatAvailable(13), isImage = IsClipboardFormatAvailable(png) || IsClipboardFormatAvailable(8);
            if (!isText && !isImage || IsClipboardFormatAvailable(secret)) return false;
            if (!Open(h)) return false;
            string s = null; byte[] file = null, dib = null;
            try
            {
                if (IsClipboardFormatAvailable(history))
                {
                    IntPtr d = GetClipboardData(history), q = d == IntPtr.Zero ? d : GlobalLock(d);
                    if (q != IntPtr.Zero) { bool allowed = (ulong)GlobalSize(d) < 4 || Marshal.ReadInt32(q) != 0; GlobalUnlock(d); if (!allowed) return false; }
                }
                if (isText)
                {
                    IntPtr m = GetClipboardData(13), p = m == IntPtr.Zero ? m : GlobalLock(m);
                    if (p != IntPtr.Zero) { if ((ulong)GlobalSize(m) <= MaxChars * 2) s = Marshal.PtrToStringUni(p); GlobalUnlock(m); }
                }
                if (isImage && string.IsNullOrWhiteSpace(s) && (file = Trim(Bytes(png, 0))) == null) dib = Bytes(8, 14);
            }
            finally { CloseClipboard(); }
            if (file == null && dib == null) return Add(s);
            long at = ++stamp; string time = DateTime.Now.ToString("HH:mm");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Item it = null; lock (one) { try { it = Image(file, dib); } catch (Exception) { } file = dib = null; GC.Collect(); } // hibás vagy ismeretlen kép: kimarad
                if (it == null) return;
                it.Stamp = at; it.Kind = time; lock (ready) ready.Enqueue(it); N.PostMessageW(h, Msg, IntPtr.Zero, IntPtr.Zero);
            });
            return true;
        }

        public static bool Add(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            var b = new StringBuilder();
            foreach (char c in s)
            {
                if (b.Length >= 160) break;
                if (!char.IsWhiteSpace(c) && !char.IsControl(c)) b.Append(c); else if (b.Length > 0 && b[b.Length - 1] != ' ') b.Append(' ');
            }
            string line = b.ToString().Trim();
            if (line.Length == 0) return false;
            Put(new Item { Name = line, Key = Search.Fold(s.Length > 2000 ? s.Substring(0, 2000) : s), Id = s, Kind = DateTime.Now.ToString("HH:mm"), Clip = true, IconTried = true, Stamp = ++stamp });
            return true;
        }

        /// <summary>A háttérben elkészült képek felvétele a listába.</summary>
        public static void Land() { lock (ready) while (ready.Count > 0) { var it = ready.Dequeue(); if (On) Put(it); } }

        static void Put(Item it)
        {
            All.RemoveAll(i => i.Id == it.Id && (i.Png != null) == (it.Png != null));
            int n = 0; while (n < All.Count && All[n].Stamp > it.Stamp) n++; All.Insert(n, it);
            if (All.Count > Keep) All.RemoveRange(Keep, All.Count - Keep);
            long sum = 0; for (int i = 0; i < All.Count; i++) if (All[i].Png != null && (sum += All[i].Png.Length) > MaxImages && i > 0) All.RemoveAt(i--);
            if (Changed != null) Changed();
        }

        // ---------- képek ----------
        static Item Image(byte[] file, byte[] dib)
        {
            if (file == null) // a DIB elé bmp-fejléc kerül, így a GDI+ bármelyik fajtáját megnyitja
            {
                int size = BitConverter.ToInt32(dib, 14), bpp = BitConverter.ToInt16(dib, 28), comp = BitConverter.ToInt32(dib, 30), used = BitConverter.ToInt32(dib, 46);
                int start = 14 + size + (comp == 3 && size == 40 ? 12 : 0) + 4 * (used > 0 ? used : bpp <= 8 ? 1 << bpp : 0);
                dib[0] = 0x42; dib[1] = 0x4D; BitConverter.GetBytes(dib.Length).CopyTo(dib, 2); BitConverter.GetBytes(start).CopyTo(dib, 10);
            }
            using (var ms = new MemoryStream(file ?? dib)) using (var b = new Bitmap(ms))
            {
                if (file == null) using (var o = new MemoryStream()) { b.Save(o, ImageFormat.Png); file = o.ToArray(); }
                if (file.Length > MaxImages) return null;
                string id; using (var md = MD5.Create()) id = Convert.ToBase64String(md.ComputeHash(file));
                return new Item { Name = "Image  " + b.Width + " × " + b.Height, Key = "image " + b.Width + "x" + b.Height, Id = id, Png = file, Icon = Thumb(b), Clip = true, IconTried = true };
            }
        }

        static Bitmap Thumb(Bitmap b)
        {
            int w = (int)Math.Round(ThumbW * Scale), h = (int)Math.Round(ThumbH * Scale); float k = Math.Max(w / (float)b.Width, h / (float)b.Height), r = 12 * Scale;
            var t = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var full = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(full))
                {
                    g.Clear(Color.FromArgb(44, 44, 50)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(b, new RectangleF((w - b.Width * k) / 2, (h - b.Height * k) / 2, b.Width * k, b.Height * k), new RectangleF(0, 0, b.Width, b.Height), GraphicsUnit.Pixel);
                }
                using (var g = Graphics.FromImage(t)) using (var br = new TextureBrush(full)) using (var p = new GraphicsPath())
                {
                    p.AddArc(0, 0, r, r, 180, 90); p.AddArc(w - r, 0, r, r, 270, 90); p.AddArc(w - r, h - r, r, r, 0, 90); p.AddArc(0, h - r, r, r, 90, 90); p.CloseFigure();
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.FillPath(br, p);
                }
            }
            return t;
        }

        static bool Give(uint format, byte[] b)
        {
            IntPtr m = GlobalAlloc(2, (UIntPtr)(uint)b.Length); if (m == IntPtr.Zero) return false;
            Marshal.Copy(b, 0, GlobalLock(m), b.Length); GlobalUnlock(m);
            if (SetClipboardData(format, m) != IntPtr.Zero) return true; GlobalFree(m); return false;
        }

        /// <summary>Kép vissza a vágólapra: PNG-ként az átlátszósággal együtt, és DIB-ként a régebbi programoknak, fehér háttérrel.</summary>
        public static bool CopyImage(IntPtr h, Item it)
        {
            byte[] dib;
            try
            {
                using (var ms = new MemoryStream(it.Png)) using (var b = new Bitmap(ms)) using (var o = new Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(o)) { g.Clear(Color.White); g.DrawImage(b, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel); }
                    var d = o.LockBits(new Rectangle(0, 0, o.Width, o.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb); int row = d.Stride;
                    dib = new byte[40 + row * o.Height]; dib[0] = 40; BitConverter.GetBytes(o.Width).CopyTo(dib, 4); BitConverter.GetBytes(o.Height).CopyTo(dib, 8); dib[12] = 1; dib[14] = 24; BitConverter.GetBytes(row * o.Height).CopyTo(dib, 20);
                    for (int y = 0; y < o.Height; y++) Marshal.Copy(d.Scan0 + (o.Height - 1 - y) * row, dib, 40 + y * row, row);
                    o.UnlockBits(d);
                }
            }
            catch (Exception) { return false; }
            if (!Open(h)) return false;
            try { EmptyClipboard(); bool a = Give(png, it.Png), c = Give(8, dib); return a || c; } finally { CloseClipboard(); }
        }
    }
}