using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Sima szöveg: négyszeres méretben rajzolja meg, és onnan átlagolja le, mert a GDI+ élsimítása kis betűknél durva. A kész szövegeket megjegyzi.</summary>
    class Smooth
    {
        const int K = 4;
        static readonly byte[] lift = Lift();
        readonly Dictionary<string, Bitmap> done = new Dictionary<string, Bitmap>(); readonly Dictionary<string, Font> big = new Dictionary<string, Font>();
        readonly float S; Bitmap pad; Graphics g; byte[] src;

        public Smooth(float s) { S = s; }

        // Sötét háttéren a vékony vonalak elhalványulnak, ezért a félig fedett képpontok kicsit erősebbek.
        static byte[] Lift() { var t = new byte[256]; for (int i = 0; i < 256; i++) t[i] = (byte)Math.Round(255 * Math.Pow(i / 255.0, 0.82)); return t; }

        Font Big(Font f) { Font b; string k = f.Name + f.Size; if (!big.TryGetValue(k, out b)) big[k] = b = new Font(f.FontFamily, f.Size * S * K, f.Style, GraphicsUnit.Pixel); return b; }
        void Pad(int w, int h)
        {
            if (pad != null && pad.Width >= w && pad.Height >= h) return;
            if (pad != null) { w = Math.Max(w, pad.Width); h = Math.Max(h, pad.Height); g.Dispose(); pad.Dispose(); }
            pad = new Bitmap(w, h, PixelFormat.Format32bppPArgb); g = Graphics.FromImage(pad); g.TextRenderingHint = TextRenderingHint.AntiAlias; src = new byte[w * h * 4];
        }

        /// <summary>A szöveg szélessége ugyanazzal a mérettel, amivel a rajz készül.</summary>
        public float Width(string t, Font f, StringFormat sf) { if (t.Length == 0) return 0; Pad(K, K); return g.MeasureString(t, Big(f), 100000, sf).Width / (S * K); }

        public void Draw(Graphics to, string t, Font f, Color c, RectangleF box, StringFormat sf)
        {
            if (sf.Alignment == StringAlignment.Near) box.Width = Math.Min(box.Width, Width(t, f, sf) + 3);
            int w = (int)Math.Ceiling(box.Width * S), h = (int)Math.Ceiling(box.Height * S); if (w < 1 || h < 1 || t.Length == 0) return;
            int alpha = c.A; if (alpha < 250) c = Color.FromArgb(255, c); bool dark = c.R * 3 + c.G * 6 + c.B < 1100;
            string key = c.ToArgb() + "|" + f.Name + f.Size + "|" + w + "|" + h + "|" + (int)sf.Alignment + "|" + t; Bitmap b;
            if (!done.TryGetValue(key, out b)) { if (done.Count > 160) Clear(); done[key] = b = Make(t, f, c, w, h, sf, dark); }
            var m = to.Transform; var e = m.Elements; to.ResetTransform();
            int px = (int)Math.Round(box.X * e[0] + e[4]), py = (int)Math.Round(box.Y * e[3] + e[5]);
            if (alpha >= 250) to.DrawImageUnscaled(b, px, py); else { fade.Matrix33 = alpha / 255f; ia.SetColorMatrix(fade); to.DrawImage(b, new Rectangle(px, py, w, h), 0, 0, w, h, GraphicsUnit.Pixel, ia); }
            to.Transform = m; m.Dispose();
        }

        readonly ImageAttributes ia = new ImageAttributes(); readonly ColorMatrix fade = new ColorMatrix();
        Bitmap Make(string t, Font f, Color c, int w, int h, StringFormat sf, bool dark)
        {
            Pad(w * K, h * K); g.Clear(Color.Transparent); g.DrawString(t, Big(f), Brushes.White, new RectangleF(0, 0, w * K, h * K), sf); g.Flush();
            var d = pad.LockBits(new Rectangle(0, 0, w * K, h * K), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); int stride = d.Stride; Marshal.Copy(d.Scan0, src, 0, stride * h * K); pad.UnlockBits(d);
            var o = new byte[w * h * 4];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int sum = 0; for (int j = 0; j < K; j++) for (int i = 0, p = (y * K + j) * stride + x * K * 4 + 3; i < K; i++, p += 4) sum += src[p];
                if (sum == 0) continue; int a = (dark ? sum / (K * K) : lift[sum / (K * K)]) * c.A / 255, q = (y * w + x) * 4;
                o[q] = (byte)(c.B * a / 255); o[q + 1] = (byte)(c.G * a / 255); o[q + 2] = (byte)(c.R * a / 255); o[q + 3] = (byte)a;
            }
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb); b.SetResolution(96, 96); d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(o, y * w * 4, d.Scan0 + y * d.Stride, w * 4); b.UnlockBits(d); return b;
        }

        public void Clear() { foreach (var b in done.Values) b.Dispose(); done.Clear(); }
        public void Free() { Clear(); foreach (var f in big.Values) f.Dispose(); big.Clear(); if (pad != null) { g.Dispose(); pad.Dispose(); pad = null; src = null; } }
    }
}