using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace Suttogas
{
    /// <summary>
    /// Hanglenyomat: egy szám 180 szeletben, mindegyikben a hangerő és a hangzás világossága.
    /// A főprogram és a Stage felváltva írja, és a print.bin fájlban adja át a másiknak. Csak a mostani számé van meg.
    /// </summary>
    class Print
    {
        public const int Count = 180;
        /// <summary>Előbb a 180 hangerő (0: még nem hallotta), aztán a 180 világosság.</summary>
        public readonly float[] Data = new float[Count * 2];
        public string Song = ""; int cell = -1; float level, light, time, settle;

        public void Step(string song, double pos, double dur, bool playing, Rhythm rh, float dt)
        {
            if (song != Song) { Song = song; Array.Clear(Data, 0, Data.Length); cell = -1; settle = 1.2f; }
            if (settle > 0) { settle -= dt; return; } // számváltás után a hely még az előző számé lehet
            if (!playing || dur < 20 || song == "") return;
            int c = Math.Min(Count - 1, (int)(pos / dur * Count)); if (c != cell) { cell = c; level = light = time = 0; fresh[c] = Data[c] == 0; }
            float sum = 0, at = 0; for (int i = 0; i < rh.Bar.Length; i++) { sum += rh.Bar[i]; at += rh.Bar[i] * i; }
            level += sum / rh.Bar.Length * dt; light += (sum > .01f ? at / sum / (rh.Bar.Length - 1) : .3f) * dt; time += dt;
            // A már egyszer hallott szeletet csak akkor írja felül, ha elég sokat hallott belőle újra.
            if (Data[c] > 0 && time < dur / Count * .6 && !fresh[c]) return; fresh[c] = true;
            Data[c] = Math.Max(.02f, Math.Min(1, level / time * 1.75f)); Data[Count + c] = Math.Max(0, Math.Min(1, (light / time - .2f) * 2.6f));
        }
        readonly bool[] fresh = new bool[Count];

        static string Where { get { return Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "print.bin"); } }
        public void Save()
        {
            try { using (var w = new BinaryWriter(File.Create(Where))) { w.Write(Covers.Name(Song)); foreach (float f in Data) w.Write((byte)(f * 255)); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        /// <summary>Átveszi, amit a másik folyamat ebből a számból hallott.</summary>
        public void Load(string song)
        {
            if (song == "") return;
            try
            {
                using (var r = new BinaryReader(File.OpenRead(Where)))
                {
                    if (r.ReadString() != Covers.Name(song)) return; var b = r.ReadBytes(Data.Length); if (b.Length != Data.Length) return;
                    if (Song != song) { Song = song; Array.Clear(Data, 0, Data.Length); }
                    for (int i = 0; i < Count; i++) if (Data[i] == 0) { Data[i] = b[i] / 255f; Data[Count + i] = b[Count + i] / 255f; }
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // ---------- kép belőle ----------
        /// <summary>Álló kép a gyűrűvel, a borítóval és a címmel. c: a borító négy színe.</summary>
        public static byte[] Poster(float[] data, byte[] cover, string title, string artist, float[] c)
        {
            const int W = 1200, H = 1500; const float X = 600, Y = 610, R = 292;
            Func<float, Color> tone = v => { float l = .16f; Func<int, int> m = j => (int)(255 * Math.Min(1, (c[j] * (1 - v) + c[3 + j] * v) * (1 - l) + l)); return Color.FromArgb(m(0), m(1), m(2)); };
            using (var b = new Bitmap(W, H, PixelFormat.Format32bppRgb)) using (var g = Graphics.FromImage(b)) using (var ms = cover == null ? null : new MemoryStream(cover)) using (var img = ms == null ? null : Image.FromStream(ms))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAlias;
                using (var l = new LinearGradientBrush(new Rectangle(0, 0, W, H), Shade(c, 0, .30f), Shade(c, 6, .10f), 65f)) g.FillRectangle(l, 0, 0, W, H);
                using (var p = new GraphicsPath()) { p.AddEllipse(X - 760, Y - 760, 1520, 1520); using (var l = new PathGradientBrush(p) { CenterColor = Color.FromArgb(120, tone(0)), SurroundColors = new[] { Color.FromArgb(0, tone(0)) } }) g.FillPath(l, p); }
                g.FillRectangle(new SolidBrush(Color.FromArgb(90, 8, 8, 11)), 0, 0, W, H);

                using (var pen = new Pen(Color.White, 6.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    for (int i = 0; i < Count; i++)
                    {
                        double a = (i + .5) / Count * Math.PI * 2; float len = 2 + data[i] * 190, r0 = R + 40, sx = (float)Math.Sin(a), sy = -(float)Math.Cos(a);
                        pen.Color = data[i] > 0 ? tone(data[Count + i]) : Color.FromArgb(46, 255, 255, 255); g.DrawLine(pen, X + sx * r0, Y + sy * r0, X + sx * (r0 + len), Y + sy * (r0 + len));
                    }
                if (img != null)
                {
                    int s = Math.Min(img.Width, img.Height);
                    using (var sq = new Bitmap((int)R * 2, (int)R * 2, PixelFormat.Format32bppPArgb))
                    {
                        using (var q = Graphics.FromImage(sq)) using (var ia = new ImageAttributes()) { q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.PixelOffsetMode = PixelOffsetMode.HighQuality; ia.SetWrapMode(WrapMode.TileFlipXY); q.DrawImage(img, new Rectangle(0, 0, sq.Width, sq.Height), (img.Width - s) / 2, (img.Height - s) / 2, s, s, GraphicsUnit.Pixel, ia); }
                        using (var t = new TextureBrush(sq)) { t.TranslateTransform(X - R, Y - R); g.FillEllipse(t, X - R, Y - R, R * 2, R * 2); }
                    }
                }
                using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    float px = 76; Font big = new Font("Segoe UI Variable Display Semib", px, GraphicsUnit.Pixel);
                    while (px > 44 && g.MeasureString(title, big).Width > W - 160) { big.Dispose(); big = new Font("Segoe UI Variable Display Semib", px -= 4, GraphicsUnit.Pixel); }
                    using (big) using (var small = new Font("Segoe UI Variable Text", 38, GraphicsUnit.Pixel)) using (var dim = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                    { g.DrawString(title, big, Brushes.White, new RectangleF(70, 1230, W - 140, 110), f); g.DrawString(artist, small, dim, new RectangleF(70, 1330, W - 140, 60), f); }
                }
                using (var o = new MemoryStream()) { b.Save(o, ImageFormat.Png); return o.ToArray(); }
            }
        }
        static Color Shade(float[] c, int at, float k) { return Color.FromArgb((int)(c[at] * 255 * k), (int)(c[at + 1] * 255 * k), (int)(c[at + 2] * 255 * k)); }
    }
}
