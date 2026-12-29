using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Suttogas
{
    /// <summary>
    /// Képernyőeszközök egy megállított képen: szín felvétele, szöveg kimásolása, kép kivágása. Húzással terület, kattintással egy egész ablak választható.
    /// A kép a memóriából egyenesen a vágólapra kerül, fájlba vagy hálózatra nem.
    /// </summary>
    class Lens
    {
        public const int Color_ = 0, Text = 1, Shot = 2;
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out N.RECT v, int s);
        [DllImport("gdi32")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, uint op);
        readonly float S; readonly Rhythm rh; Layer win; Ink ink; Bitmap shot, dim; int kind, waitUntil; bool open, waiting, down, dirty; Point a, b; Rectangle hover; float vis; IntPtr back;
        readonly List<Rectangle> wins = new List<Rectangle>(); public Action<string, string> Say; public Func<string, bool> Copy;
        public Lens(float s, Rhythm r) { S = s; rh = r; }

        public bool Busy { get { return waiting || open && (dirty || vis < 1); } }
        /// <summary>Vár egy pillanatot, hogy a saját panelünk eltűnjön a képről.</summary>
        public void Begin(int k) { if (open) return; kind = k; waiting = true; waitUntil = Environment.TickCount + 380; }

        void Start()
        {
            waiting = false; int x = N.GetSystemMetrics(76), y = N.GetSystemMetrics(77), w = N.GetSystemMetrics(78), h = N.GetSystemMetrics(79); back = N.GetForegroundWindow(); Around(x, y);
            shot = new Bitmap(w, h, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(shot)) { IntPtr to = g.GetHdc(), from = N.GetDC(IntPtr.Zero); BitBlt(to, 0, 0, w, h, from, x, y, 0x40CC0020); N.ReleaseDC(IntPtr.Zero, from); g.ReleaseHdc(to); }
            if (win == null) { win = new Layer("Suttogás Lens", N.EX_TOP, x, y, w, h, true); win.Handler = Message; } else { win.X = x; win.Y = y; win.Resize(w, h); N.SetWindowPos(win.Hwnd, IntPtr.Zero, x, y, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4); }
            ink = new Ink(win, S); if (kind != Color_) { dim = new Bitmap(w, h, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(dim)) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(shot, 0, 0); g.CompositingMode = CompositingMode.SourceOver; using (var br = new SolidBrush(Color.FromArgb(105, 8, 9, 14))) g.FillRectangle(br, 0, 0, w, h); } }
            open = true; down = false; vis = 0; Track(); Draw(); N.ShowWindow(win.Hwnd, 5); N.SetForegroundWindow(win.Hwnd); N.SetCursor(N.LoadCursorW(IntPtr.Zero, (IntPtr)32515));
        }
        void Around(int ox, int oy)
        {
            wins.Clear(); uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            N.EnumWindows((h, l) =>
            {
                uint pid; int cloak; N.RECT r; if (!N.IsWindowVisible(h) || N.IsIconic(h)) return true; N.GetWindowThreadProcessId(h, out pid); if (pid == me) return true;
                if (N.DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0 || (N.GetWindowLongW(h, -20) & N.EX_TRANSP) != 0) return true;
                if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) N.GetWindowRect(h, out r); if (r.R - r.L > 20 && r.B - r.T > 20) wins.Add(new Rectangle(r.L - ox, r.T - oy, r.R - r.L, r.B - r.T)); return true;
            }, IntPtr.Zero);
        }
        void Close()
        {
            if (!open) return; open = false; N.ShowWindow(win.Hwnd, 0); win.Free(); ink.Free(); shot.Dispose(); shot = null; if (dim != null) { dim.Dispose(); dim = null; } if (back != IntPtr.Zero) N.SetForegroundWindow(back); GC.Collect();
        }
        void Track()
        {
            N.POINT p; N.GetCursorPos(out p); b = new Point(p.X - win.X, p.Y - win.Y); if (!down) a = b; hover = Rectangle.Empty; foreach (var r in wins) if (r.Contains(b)) { hover = Rectangle.Intersect(r, new Rectangle(0, 0, win.W, win.H)); break; } dirty = true;
        }
        Rectangle Area { get { var r = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1); r = Rectangle.Intersect(r, new Rectangle(0, 0, win.W, win.H)); return down && r.Width > 5 && r.Height > 5 ? r : hover; } }

        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (!open) return N.DefWindowProcW(h, m, w, l);
            switch (m)
            {
                case 0x20: N.SetCursor(N.LoadCursorW(IntPtr.Zero, (IntPtr)32515)); return (IntPtr)1;
                case 0x6: if (((long)w & 0xFFFF) == 0) { back = IntPtr.Zero; Close(); } return IntPtr.Zero;
                case 0x100: if ((int)w == 27) Close(); return IntPtr.Zero;
                case 0x204: case 0x205: if (m == 0x205) Close(); return IntPtr.Zero;
                case 0x200: Track(); return IntPtr.Zero;
                case 0x201: Track(); a = b; down = true; N.SetCapture(h); return IntPtr.Zero;
                case 0x202: if (!down) return IntPtr.Zero; Track(); N.ReleaseCapture(); Done(); return IntPtr.Zero;
            }
            return N.DefWindowProcW(h, m, w, l);
        }

        void Done()
        {
            if (kind == Color_) { if (b.X < 0 || b.Y < 0 || b.X >= shot.Width || b.Y >= shot.Height) { Close(); return; } var c = shot.GetPixel(b.X, b.Y); Close(); string s = Hex(c); if (Copy(s)) Say("\uE790", L.F("{0} copied", s)); return; }
            var r = Area; if (r.Width < 6 || r.Height < 6) { Close(); return; } int k = kind; var cut = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(cut)) g.DrawImage(shot, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel); Close();
            if (k == Shot) { using (cut) using (var ms = new MemoryStream()) { cut.Save(ms, ImageFormat.Png); if (Clips.CopyImage(win.Hwnd, new Item { Png = ms.ToArray() })) Say("\uE722", L.T("Screenshot copied")); } }
            else { Say("\uE8E9", L.T("Reading…")); ThreadPool.QueueUserWorkItem(_ => { string s; using (cut) s = Read(cut); lock (gate) { text = s; N.PostMessageW(owner, Msg, IntPtr.Zero, IntPtr.Zero); } }); }
        }
        public const uint Msg = 0x8013; string text; readonly object gate = new object(); public IntPtr owner;
        /// <summary>A háttérben felismert szöveg átvétele a fő szálon.</summary>
        public void Land()
        {
            string s; lock (gate) { s = text; text = null; } if (s == null) { Say("\uE783", L.T("Windows has no text reader for your language")); return; } if (s == "") { Say("\uE8E9", L.T("No text found there")); return; }
            if (Copy(s)) { int n = s.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length; Say("\uE8C8", L.F(n == 1 ? "{0} word copied" : "{0} words copied", n)); }
        }
        /// <returns>null, ha nincs felismerő a gépen.</returns>
        static string Read(Bitmap b)
        {
            try
            {
                var e = OcrEngine.TryCreateFromUserProfileLanguages(); if (e == null) return null; int max = (int)OcrEngine.MaxImageDimension; float k = Math.Min(b.Height < 700 ? 2f : 1f, Math.Min(max / (float)b.Width, max / (float)b.Height));
                int w = Math.Max(48, (int)(b.Width * k)), h = Math.Max(48, (int)(b.Height * k)); byte[] px = new byte[w * h * 4];
                using (var o = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(o)) { g.Clear(b.GetPixel(0, 0)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(b, new RectangleF(0, 0, b.Width * k, b.Height * k)); }
                    var d = o.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); Marshal.Copy(d.Scan0, px, 0, px.Length); o.UnlockBits(d);
                }
                IBuffer buf; using (var dw = new DataWriter()) { dw.WriteBytes(px); buf = dw.DetachBuffer(); }
                using (var sb = SoftwareBitmap.CreateCopyFromBuffer(buf, BitmapPixelFormat.Bgra8, w, h))
                {
                    var op = e.RecognizeAsync(sb); int t = Environment.TickCount; while (op.Status == Windows.Foundation.AsyncStatus.Started) { if (Environment.TickCount - t > 15000) { op.Cancel(); return ""; } Thread.Sleep(5); }
                    var s = new StringBuilder(); foreach (var line in op.GetResults().Lines) { if (s.Length > 0) s.Append("\r\n"); s.Append(line.Text); } return s.ToString();
                }
            }
            catch (Exception) { return ""; }
        }
        static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public void Frame(float dt)
        {
            if (waiting) { if (Environment.TickCount - waitUntil >= 0) Start(); return; } if (!open) return; dirty = false; vis = Math.Min(1, vis + dt * 7); Draw();
        }

        void Draw()
        {
            ink.Begin(); var g = win.G; g.ResetTransform(); g.CompositingMode = CompositingMode.SourceCopy; if (kind == Color_) g.DrawImageUnscaled(shot, 0, 0); else g.DrawImageUnscaled(dim, 0, 0); var acc = Ui.Tone(rh.Accent); g.ScaleTransform(S, S); g.CompositingMode = CompositingMode.SourceOver;
            if (kind == Color_) Loupe(g, acc);
            else
            {
                var r = Area; if (r.Width > 0) { g.ResetTransform(); g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(shot, r, r, GraphicsUnit.Pixel); g.CompositingMode = CompositingMode.SourceOver; g.ScaleTransform(S, S); using (var p = new Pen(acc, 2)) g.DrawPath(p, ink.Box(r.X / S - 1, r.Y / S - 1, r.Width / S + 2, r.Height / S + 2, down ? 3 : 9)); }
                string s = down && r != hover ? r.Width + " × " + r.Height : L.T(kind == Text ? "Drag over text, or click a window" : "Drag an area, or click a window"); float w = ink.Width(s, Ui.Bold) + 32, x = down ? b.X / S + 18 : (b.X / S - w / 2), y = down ? b.Y / S + 18 : b.Y / S + 26;
                Chip(s, x, y, w);
            }
            ink.End(Ui.Out(vis));
        }
        void Chip(string s, float x, float y, float w) { x = Math.Max(8, Math.Min(win.W / S - w - 8, x)); y = Math.Max(8, Math.Min(win.H / S - 42, y)); ink.Glass(x, y, w, 34, 17, 1, .7f); ink.Str(s, Ui.Bold, 1, x, y, w, 34, Al.Center); }
        void Loupe(Graphics g, Color acc)
        {
            const int n = 13; const float px = 11, size = n * px; float cx = b.X / S, cy = b.Y / S, x = cx + 24, y = cy + 24; if (x + size > win.W / S - 8) x = cx - 24 - size; if (y + size + 46 > win.H / S - 8) y = cy - 70 - size;
            var st = g.Save(); using (var p = new GraphicsPath()) { p.AddEllipse(x, y, size, size); for (int i = 6; i > 0; i--) ink.Dot(x + size / 2, y + size / 2 + 2, size / 2 + i, .05f, Color.Black); g.SetClip(p); g.Clear(Color.FromArgb(24, 24, 28)); g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(shot, new RectangleF(x, y, size, size), new RectangleF(b.X - n / 2, b.Y - n / 2, n, n), GraphicsUnit.Pixel); }
            g.Restore(st); g.InterpolationMode = InterpolationMode.Default; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var c = b.X >= 0 && b.Y >= 0 && b.X < shot.Width && b.Y < shot.Height ? shot.GetPixel(b.X, b.Y) : Color.Black; using (var p = new Pen(c, 7)) g.DrawEllipse(p, x, y, size, size); using (var p = new Pen(Color.FromArgb(230, 255, 255, 255), 1.5f)) { g.DrawEllipse(p, x - 4, y - 4, size + 8, size + 8); float q = x + (n / 2) * px, r = y + (n / 2) * px; g.DrawRectangle(p, q, r, px, px); }
            ink.Glass(x + size / 2 - 58, y + size + 10, 116, 32, 16, 1, .7f); ink.Fill(x + size / 2 - 48, y + size + 19, 14, 14, 7, 1, c); ink.Str(Hex(c), Ui.Bold, 1, x + size / 2 - 28, y + size + 10, 84, 32);
        }
    }
}
