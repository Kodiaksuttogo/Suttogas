using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace Suttogas
{
    /// <summary>
    /// Teljes képernyős lejátszó, amely a zene hangulatához igazodó képet ad. Külön folyamatként fut (--stage),
    /// így a videokártya memóriája bezáráskor felszabadul, és egy meghajtóhiba nem viszi magával a tálcát kezelő programot.
    /// </summary>
    class Stage
    {
        public const string Cls = "SuttogasStage";
        const int Prev = 1, Play = 2, Next = 3, Exit = 4, Seek = 5, Chip = 10, Look = 30, Copy = 40, Text = 41, Line = 1000; // Chip: automatikus, utána a hangulatok; Line: a dalszöveg sorai

        [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
        static readonly N.WndProc proc = Dispatch; static Stage self; static bool registered;

        public readonly IntPtr Hwnd; public readonly Gl G; public readonly int W, H; readonly float k;
        readonly Gl.Prog main, final, quad; Gl.Target canvas; float detail = 1;
        readonly Media media; readonly Rhythm rh; readonly MoodSense mood; readonly Beat beat;

        Track track; string song = ""; int version = -1, choice = Math.Max(-1, Math.Min(6, Cfg.Int("szinpad_hangulat", -1))); bool first = true;
        public int A = 2, B = 2; float mix, fade, t, swap = 1, ui, slow; public bool Closing; bool shut;
        Spring cx, cy, cs; readonly float[] col = new float[12], hist = new float[64 * 32], bands = new float[32]; float roll; Gl.Tex table, blur, cover, old; RectangleF fit = new RectangleF(0, 0, 1, 1), fitOld;
        readonly Smooth smooth = new Smooth(1); readonly StringFormat plain; readonly Dictionary<string, Gl.Tex> texts = new Dictionary<string, Gl.Tex>();
        Gl.Tex title, artist; string shown = ""; float words; int wordsFor = 2;
        int hot, uiUntil = Now, menuUntil = Now + 5000, mx = -1, my = -1, slowN; bool cursor = true; float menu; // menu: a hangulatválasztó külön tűnik el és jön elő
        // Kinézet: 0 borító, 1 bakelit, 2 hanglenyomat. A drawn az, ami éppen látszik, amíg az egyik átúszik a másikba.
        static readonly string[] Looks = { "Cover", "Vinyl", "Sound print" }; int look = Math.Max(0, Math.Min(2, Cfg.Int("szinpad_kinezet", 0))), drawn, wordsLook; bool wordsOpen; float card = 1, flip = 1, spin, speed; Spring arm; readonly Gl.Tex pressed;
        public readonly Print Sound = new Print(); string note = "", tipFor = ""; float noteFor, tip, part = 1; int tipAt; volatile byte[] poster; float dragTo = -1; bool busy; public bool Idle;

        static int Now { get { return Environment.TickCount; } }
        static float C01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        public Stage(N.RECT r, Media m, Rhythm rhythm, Beat b, MoodSense sense)
        {
            media = m; rh = rhythm; mood = sense; beat = b; self = this; W = r.R - r.L; H = r.B - r.T; k = Math.Min(H / 1080f, W / 1500f);
            plain = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces, Trimming = StringTrimming.EllipsisCharacter };
            var inst = N.GetModuleHandleW(null); IntPtr ic = N.LoadIconW(inst, (IntPtr)32512);
            if (!registered) { var c = new N.WNDCLASS { style = 0x20, proc = proc, inst = inst, name = Cls, icon = ic, brush = N.CreateSolidBrush(0) }; N.RegisterClassW(ref c); registered = true; }
            // Egy képponttal magasabb a képernyőnél: így a meghajtó nem vált kizárólagos módba, és ablakváltáskor nem villan.
            Hwnd = N.CreateWindowExW(0x40000, Cls, "Suttogás Stage", 0x86000000u, r.L, r.T, W, H + 1, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            G = new Gl(Hwnd); main = G.Build(Scenes.Main); final = G.Build(Scenes.Final); quad = G.Build(Scenes.QuadF, Scenes.QuadV);
            table = G.Table(32, 64); canvas = G.Canvas(W, H, true); pressed = G.Table(Print.Count, 2); drawn = wordsLook = look; arm.Set(1.17f); Colors(null); A = B = mood.Kind; Place(true);
        }

        // ---------- borító és színek ----------
        static Bitmap Small(Image img, int size)
        {
            var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) using (var ia = new ImageAttributes())
            { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; ia.SetWrapMode(WrapMode.TileFlipXY); int s = Math.Min(img.Width, img.Height); g.DrawImage(img, new Rectangle(0, 0, size, size), (img.Width - s) / 2, (img.Height - s) / 2, s, s, GraphicsUnit.Pixel, ia); }
            return b;
        }

        /// <summary>Négy szín a borítóból: a legélénkebb, egy tőle eltérő, a legtöbb helyet foglaló és a legvilágosabb.</summary>
        void Colors(Bitmap img)
        {
            var c = new[] { new[] { .42f, .70f, .66f }, new[] { .36f, .44f, .78f }, new[] { .16f, .22f, .34f }, new[] { .80f, .90f, .88f } }; float light = .4f, vivid = .3f;
            using (var one = img == null ? new Bitmap(40, 40, PixelFormat.Format32bppPArgb) : Small(img, 40))
            {
                if (img == null) using (var g = Graphics.FromImage(one)) using (var l = new LinearGradientBrush(new Rectangle(0, 0, 40, 40), Color.FromArgb(70, 120, 125), Color.FromArgb(28, 34, 62), 60f)) g.FillRectangle(l, 0, 0, 40, 40);
                var px = new float[1600][]; for (int i = 0; i < 1600; i++) { var q = one.GetPixel(i % 40, i / 40); px[i] = new[] { q.R / 255f, q.G / 255f, q.B / 255f }; }
                if (img != null)
                {
                    const int n = 9; var m = new float[n][]; for (int i = 0; i < n; i++) m[i] = (float[])px[(i * 271 + 137) % 1600].Clone(); var many = new int[n];
                    for (int round = 0; round < 12; round++)
                    {
                        var sum = new float[n, 3]; Array.Clear(many, 0, n);
                        foreach (var p in px) { int best = 0; float bd = 9; for (int i = 0; i < n; i++) { float d = Dist(p, m[i]); if (d < bd) { bd = d; best = i; } } many[best]++; for (int j = 0; j < 3; j++) sum[best, j] += p[j]; }
                        for (int i = 0; i < n; i++) if (many[i] > 0) for (int j = 0; j < 3; j++) m[i][j] = sum[i, j] / many[i];
                    }
                    int v = 0, o = 0, w = 0, l = 0; Func<int, float> pop = i => many[i] / 1600f, sat = i => many[i] < 12 ? 0 : Max(m[i]) - Min(m[i]);
                    for (int i = 0; i < n; i++) { if (sat(i) * (.25f + (float)Math.Sqrt(pop(i))) > sat(v) * (.25f + (float)Math.Sqrt(pop(v)))) v = i; if (many[i] > many[w]) w = i; if (many[i] > 24 && Lum(m[i]) > Lum(m[l])) l = i; }
                    for (int i = 0; i < n; i++) if (many[i] > 0 && Dist(m[i], m[v]) * (.3f + (float)Math.Sqrt(pop(i))) * (.08f + sat(i)) > Dist(m[o], m[v]) * (.3f + (float)Math.Sqrt(pop(o))) * (.08f + sat(o))) o = i;
                    if (many[o] == 0) o = v; light = vivid = 0; for (int i = 0; i < n; i++) { light += Lum(m[i]) * pop(i); vivid += sat(i) * pop(i); }
                    c = new[] { Lift(Rich(m[v]), .62f), Lift(Rich(m[o]), .5f), Lift(m[w], .28f), Lift(m[l], .75f) };
                }
                // Szétmosott változat a hátterekhez.
                for (int pass = 0; pass < 3; pass++) for (int dir = 0; dir < 2; dir++)
                {
                    var s = px; px = new float[1600][];
                    for (int i = 0; i < 1600; i++) { var q = new float[3]; for (int d = -4; d <= 4; d++) { int x = i % 40 + (dir == 0 ? d : 0), y = i / 40 + (dir == 1 ? d : 0); var p = s[Math.Max(0, Math.Min(39, y)) * 40 + Math.Max(0, Math.Min(39, x))]; for (int j = 0; j < 3; j++) q[j] += p[j] / 9; } px[i] = q; }
                }
                for (int i = 0; i < 1600; i++) one.SetPixel(i % 40, i / 40, Color.FromArgb((int)(px[i][0] * 255), (int)(px[i][1] * 255), (int)(px[i][2] * 255)));
                G.Drop(blur); blur = G.Load(one, false, false);
            }
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++) goal[i * 3 + j] = c[i][j];
            if (first) Array.Copy(goal, col, 12);
            mood.Look(light, vivid);
        }
        readonly float[] goal = new float[12];
        static float Dist(float[] a, float[] b) { float x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2]; return x * x + y * y + z * z; }
        static float Max(float[] c) { return Math.Max(c[0], Math.Max(c[1], c[2])); } static float Min(float[] c) { return Math.Min(c[0], Math.Min(c[1], c[2])); }
        static float Lum(float[] c) { return .3f * c[0] + .59f * c[1] + .11f * c[2]; }
        static float[] Lift(float[] c, float least) { float m = Math.Max(.04f, Max(c)), f = m < least ? least / m : 1, n = C01(1 - m / .14f); return new[] { Math.Min(1, c[0] * f * (1 - n) + least * .80f * n), Math.Min(1, c[1] * f * (1 - n) + least * .88f * n), Math.Min(1, c[2] * f * (1 - n) + least * n) }; } // a szinte feketéből hűvös szürke lesz
        static float[] Rich(float[] c) { float l = Lum(c), s = 1.25f; return new[] { C01(l + (c[0] - l) * s), C01(l + (c[1] - l) * s), C01(l + (c[2] - l) * s) }; }

        void Take(Track n)
        {
            string name = n == null ? "" : n.Title + " - " + n.Artist; bool other = name != song || first; track = n;
            if (other) { song = name; if (first) Sound.Load(name); mood.Next(name); }
            if (other) { sharp = null; lastRaw = null; if (!first && drawn == 1) flip = 0; }
            // Éles borító: ha már megvan, a később érkező kicsi kép nem írhatja felül.
            if (n != null && online && sharp == null && (other || !Alike(n.Raw, lastRaw))) Covers.Want(name, n.Title, n.Artist, n.Raw);
            byte[] raw = sharp ?? (n == null ? null : n.Raw); if (!other && Alike(raw, lastRaw)) { first = false; return; } lastRaw = raw;
            Bitmap b = null;
            if (raw != null) try { using (var ms = new MemoryStream(raw)) using (var i = Image.FromStream(ms)) { float f = Math.Min(1, 1024f / Math.Max(i.Width, i.Height)); b = new Bitmap(Math.Max(1, (int)(i.Width * f)), Math.Max(1, (int)(i.Height * f)), PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(i, new Rectangle(0, 0, b.Width, b.Height)); } } } catch (ArgumentException) { b = null; }
            if (b == null && !other) { first = false; return; }
            if (cover != null) { G.Drop(old); old = cover; fitOld = fit; swap = first ? 1 : 0; }
            Colors(b); bool own = b != null; if (!own) b = Blank();
            cover = G.Load(b, true, true); if (old == null) { old = cover; fitOld = fit; swap = 1; }
            float a = (float)b.Width / b.Height; fit = a >= 1 ? new RectangleF(.5f - .5f / a, 0, 1 / a, 1) : new RectangleF(0, .5f - .5f * a, 1, a); if (first) fitOld = fit;
            b.Dispose(); first = false;
        }
        Covers.Tag heardTag; byte[] sharp, lastRaw; readonly bool online = Cfg.On("borito_net", true);
        static bool Alike(byte[] a, byte[] b) { if (a == b) return true; if (a == null || b == null || a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
        /// <summary>Borító nélküli számhoz: a színekből kevert lap a hangjeggyel.</summary>
        Bitmap Blank()
        {
            var b = new Bitmap(512, 512, PixelFormat.Format32bppPArgb); Func<int, float, Color> c = (i, f) => Color.FromArgb((int)(goal[i * 3] * 255 * f), (int)(goal[i * 3 + 1] * 255 * f), (int)(goal[i * 3 + 2] * 255 * f));
            using (var g = Graphics.FromImage(b)) using (var l = new LinearGradientBrush(new Rectangle(0, 0, 512, 512), c(0, .8f), c(1, .45f), 55f)) using (var f = new Font("Segoe Fluent Icons", 150, GraphicsUnit.Pixel)) using (var s = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.FillRectangle(l, 0, 0, 512, 512); g.DrawString("\uE8D6", f, Brushes.White, new RectangleF(0, 0, 512, 512), s); }
            return b;
        }

        // ---------- elrendezés: 0 sarokban, 1 oldalt, 2 középen, 3 a dalszöveg mellett ----------
        static int Shape(int feel, bool open) { return open ? 3 : feel <= 1 ? 0 : feel >= 5 ? 1 : 2; }
        void Place(bool now)
        {
            bool o = placed = Open; int s = Shape(B, o); float size = Size(B, look, o) * k, x = s == 3 ? W * .235f : s == 2 ? W / 2f : (s == 0 ? 96 : 132) * k + size / 2, y = s == 3 ? H * .405f : s == 0 ? H - 132 * k - size / 2 : s == 1 ? H * .48f : B == 2 ? H * .385f : H * .40f;
            cs.T = size; cx.T = x; cy.T = y; if (now) { cs.Set(size); cx.Set(x); cy.Set(y); }
        }

        bool placed;
        static float Size(int feel, int look, bool open) { int s = Shape(feel, open); return open ? look == 0 ? 400 : 440 : look == 0 ? s == 0 ? 208 : s == 1 ? 440 : feel == 2 ? 400 : 420 : s == 0 ? 300 : s == 1 ? 500 : feel == 2 ? 430 : 460; }
        /// <summary>Hol kezdődik a cím a kép mellett; a bakelitnél a hangkarnak is kell hely.</summary>
        static float Left(int feel, int look) { float z = Size(feel, look, false); return (Shape(feel, false) == 0 ? 96 + 48 : 132 + 72) + z * (look == 1 ? 1.12f : 1); }

        Font Face(string style, float px) { string n = style + px.ToString("0.0"); Font f; if (!faces.TryGetValue(n, out f)) faces[n] = f = style == "" ? new Font("Segoe Fluent Icons", px, GraphicsUnit.Pixel) : new Font("Segoe UI Variable " + style, px, FontStyle.Regular, GraphicsUnit.Pixel); return f; }
        readonly Dictionary<string, Font> faces = new Dictionary<string, Font>();
        Gl.Tex Write(string s, Font f, float most)
        {
            int w = (int)Math.Ceiling(Math.Min(most, smooth.Width(s, f, plain) + 6)), h = (int)Math.Ceiling(f.Size * 1.5f);
            using (var b = new Bitmap(Math.Max(1, w), h, PixelFormat.Format32bppPArgb)) { using (var g = Graphics.FromImage(b)) smooth.Draw(g, s, f, Color.White, new RectangleF(0, 0, b.Width, h), plain); smooth.Clear(); return G.Load(b, false, false); }
        }
        Gl.Tex Label(string s, string style, float px) { string n = style + px + s; Gl.Tex t; if (!texts.TryGetValue(n, out t)) { if (texts.Count > 90) { foreach (var o in texts.Values) G.Drop(o); texts.Clear(); } texts[n] = t = Write(s, Face(style, px * k), W); } return t; }

        void Words()
        {
            int s = Shape(wordsFor, wordsOpen); string a = track == null ? L.T("Nothing is playing") : track.Title, b = track == null ? L.T("Play a song and it shows up here.") : track.Artist;
            string style = wordsFor >= 5 ? "Display Semibold" : wordsFor == 4 ? "Display Semibold" : wordsFor <= 1 ? "Display Light" : "Display Semilight"; float px = s == 3 ? 42 : s == 1 ? 92 : s == 0 ? 82 : 60, least = s == 3 ? 32 : 44;
            if (s == 3) style = "Display Semib"; float most = s == 3 ? W * .37f : s == 2 ? W - 300 * k : W - (Left(wordsFor, wordsLook) + 115) * k;
            if (style == "Display Semibold") style = "Display Semib"; if (style == "Display Semilight") style = "Display Semil";
            while (px > least && smooth.Width(a, Face(style, px * k), plain) + 6 > most) px -= 6;
            G.Drop(title); G.Drop(artist); title = Write(a, Face(style, px * k), most); artist = b == "" ? null : Write(b, Face("Text", (s == 3 ? 23 : s == 2 ? 25 : 29) * k), most);
        }

        // ---------- dalszöveg ----------
        class Row { public Verse V; public List<string> Text; public Gl.Tex T; public float Y, H, Lit; }
        bool sing = Cfg.On("szinpad_szoveg", false); Sheet sheet; List<Row> rows; float lay, total; Spring sy; bool scrolled; int wheelUntil, singAt;
        /// <summary>A dalszöveg nézete nyitva van. Amíg a szöveg úton van, az elrendezés nem változik vissza, így számváltáskor semmi sem ugrál.</summary>
        bool Open { get { return sing && online && track != null && (sheet == null || sheet.Lines != null); } }
        float ColX { get { return W * .475f; } } float ColW { get { return W * .455f; } } float Mark { get { return H * .40f; } }
        public void Sing(bool on)
        {
            if (on && !online) { Say(L.T("Turn on \"Look up songs online\" in Settings")); return; }
            sing = on; singAt = Now; Lyric.Again(); if (on && sheet != null && sheet.Lines == null) { if (sheet.Failed) sheet = null; else Say(Missing); } Wake(); Tell(on ? 1 : 0, 2);
        }
        string Missing { get { return sheet.Missing; } }
        void Say(string s) { note = s; noteFor = 2.6f; }
        void Verses(float dt)
        {
            if (sing && online && track != null) Lyric.Want(song, track.Title, track.Artist, () => media.Duration);
            var g = Lyric.Got; if (sing && g != null && g != sheet && g.Song == song) { sheet = g; if (g.Lines == null) Say(Missing); }
            if (Open != placed) Place(false);
            bool mine = Open && rows != null && sheet != null && made == sheet; lay = mine && !Closing ? Math.Min(1, lay + dt * 2.4f) : Math.Max(0, lay - dt * 4);
            if (!mine && lay <= 0 && rows != null) Unload(); if (rows == null && Open && sheet != null) Set();
            if (rows == null) return; int cur = made.At(media.Position); double du = media.Duration;
            if (Now - wheelUntil >= 0) sy.T = made.Timed ? cur < 0 ? 0 : rows[cur].Y + rows[cur].H / 2 : du > 0 ? total * C01((float)(media.Position / du)) : 0;
            if (!scrolled) { scrolled = true; sy.Set(sy.T); } sy.Step(dt, 46, 13.2f);
            float ease = 1 - (float)Math.Exp(-dt * 7); for (int i = 0; i < rows.Count; i++) rows[i].Lit += ((made.Timed ? i == cur ? 1 : 0 : .72f) + (hot == Line + i ? .22f : 0) - rows[i].Lit) * ease;
        }
        Sheet made; Font verse;
        void Set()
        {
            made = sheet; rows = new List<Row>(); verse = Face("Display Semib", (made.Timed ? 42 : 32) * k); float y = 0, line = verse.Size * 1.3f;
            foreach (var v in made.Lines) { var r = new Row { V = v, Y = y }; if (v.Text != "") r.Text = Lyric.Wrap(v.Text, ColW, q => smooth.Width(q, verse, plain)); r.H = r.Text == null ? line * (made.Timed ? 1 : .5f) : line * r.Text.Count; y += r.H + (made.Timed ? 26 : 6) * k; rows.Add(r); }
            total = y; scrolled = false; wheelUntil = Now;
        }
        void Unload() { foreach (var r in rows) G.Drop(r.T); rows = null; made = null; }
        Gl.Tex Render(Row r)
        {
            float line = verse.Size * 1.3f; int w = 1; foreach (string s in r.Text) w = Math.Max(w, (int)Math.Ceiling(Math.Min(ColW * 1.1f, smooth.Width(s, verse, plain) + 6)));
            using (var b = new Bitmap(w, (int)Math.Ceiling(r.H), PixelFormat.Format32bppPArgb)) { using (var g = Graphics.FromImage(b)) for (int i = 0; i < r.Text.Count; i++) smooth.Draw(g, r.Text[i], verse, Color.White, new RectangleF(0, i * line, w, line), plain); smooth.Clear(); return G.Load(b, false, false); }
        }
        float RowY(Row r) { return Mark + r.Y - sy.X; }
        void Verse(float a)
        {
            if (Open && rows == null) // úton van a szöveg
            {
                float s = C01((Now - singAt - 500) / 400f) * a; for (int i = 0; i < 3; i++) Box(ColX + i * 24 * k, Mark, 11 * k, 11 * k, 5.5f * k, 1, 1, 1, s * (.25f + .45f * (.5f + .5f * (float)Math.Sin(t * 4 - i * .9f)))); return;
            }
            if (rows == null || lay <= 0) return; a *= lay * lay * (3 - 2 * lay); Shadow(ColX, H * .2f, ColW * .85f, H * .5f, 80 * k, 260 * k, .42f * lay); int drew = 0; double pos = media.Position;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; float y = RowY(r), edge = C01((y + r.H - H * .10f) / (H * .10f)) * C01((H * .86f - y) / (H * .12f)); if (edge <= 0) continue; float on = Math.Min(1, r.Lit), z = made.Timed ? .93f + .07f * on : 1, s = a * edge * (.38f + .62f * on);
                if (r.Text == null)
                {
                    if (!made.Timed || r.Lit < .02f) continue; double end = i + 1 < rows.Count ? rows[i + 1].V.At : r.V.At + 1; float p = C01((float)((pos - r.V.At) / Math.Max(.5, end - r.V.At))) * 3;
                    for (int j = 0; j < 3; j++) { float f = C01(p - j), q = (12 + 3 * f) * k; Box(ColX + (7 + j * 30) * k - q / 2, y + (r.H - q) / 2, q, q, q / 2, 1, 1, 1, a * edge * on * (.28f + .72f * f)); } continue;
                }
                if (r.T == null) { if (drew++ > 1) continue; r.T = Render(r); } // képkockánként legfeljebb kettő, hogy ne akadjon meg
                float h = r.T.H * z, ty = y + (r.H - h) / 2; bool still = Math.Abs(sy.T - sy.X) < .5f && on > .99f; quad.Int("uKind", 0); quad.Set("uBox", ColX, still ? (float)Math.Round(ty) : ty, r.T.W * z, h); quad.Set("uInk", 1, 1, 1, s); G.Bind(0, r.T); G.Quad();
            }
        }

        // ---------- egy képkocka ----------
        public int Feeling { get { return choice >= 0 ? choice : mood.Kind; } }
        public void Frame(float dt)
        {
            bool start = first; t += dt; if (media.Version != version) { version = media.Version; Take(media.Current); } else if (first) Take(media.Current);
            if (start && !first) { A = B = Feeling; Place(true); }
            if (songFor != song) { songFor = song; sheet = null; singAt = Now; } Verses(dt);
            var tag = Covers.Told; if (tag != null && tag.Song == song && tag != heardTag) { heardTag = tag; if (tag.Points != null) mood.Hint(tag.Points); }
            var got = Covers.Ready; if (got != null && got.Song == song && sharp == null && track != null && flip >= 1) { sharp = got.Data; Take(track); }
            fade = Closing ? Math.Max(0, fade - dt * 4.5f) : Math.Min(1, fade + dt * (Idle ? .8f : 2.6f)); if (Closing && fade <= 0) shut = true;
            swap = Math.Min(1, swap + dt * 1.6f); float c = 1 - (float)Math.Exp(-dt * 2.4f); for (int i = 0; i < 12; i++) col[i] += (goal[i] - col[i]) * c;
            if (A == B && Feeling != B) { B = Feeling; mix = 0; Place(false); }
            if (A != B) { mix += dt / 1.9f; if (mix >= 1) { A = B; mix = 0; } }
            cx.Step(dt, 60, 15.5f); cy.Step(dt, 60, 15.5f); cs.Step(dt, 60, 15.5f);
            string want = song + "|" + Shape(B, placed) + (B >= 4 ? "b" : "") + (track == null) + look; if (want != shown) { words = Math.Max(0, words - dt * 4); if (words <= 0) { wordsFor = B; wordsLook = look; wordsOpen = placed; Words(); shown = want; } } else words = Math.Min(1, words + dt * 2.2f);

            Sound.Step(song, media.Position, media.Duration, media.Playing, rh, dt); G.Fill(pressed, Sound.Data);
            if (drawn != look) { card -= dt * 4.5f; if (card <= 0) { card = 0; drawn = look; flip = 1; } } else card = Math.Min(1, card + dt * 3);
            flip = Math.Min(1, flip + dt / 1.15f); speed += ((media.Playing && flip >= 1 ? 1.9f : 0) - speed) * (1 - (float)Math.Exp(-dt * 2.2f)); spin = (spin + speed * dt) % 6.2831853f;
            { double du = media.Duration; arm.T = !media.Playing || flip < 1 || track == null ? 1.17f : du > 0 ? .955f - .505f * C01((float)(media.Position / du)) : .9f; arm.Step(dt, 34, 11.5f); }
            if (poster != null) { note = Clips.CopyImage(Hwnd, new Item { Png = poster }) ? L.T("Copied. Paste it anywhere.") : L.T("The clipboard is busy. Try again."); noteFor = 2.6f; poster = null; busy = false; } noteFor = Math.Max(0, noteFor - dt);
            bool live = Now - uiUntil < (hot != 0 ? 4000 : 0) || !media.Playing && track != null; ui += ((live && !Closing ? 1 : 0) - ui) * (1 - (float)Math.Exp(-dt * 11)); if (ui < .004f) ui = 0;
            menu += ((Now - menuUntil < 0 && track != null && !Closing && !Idle ? 1 : 0) - menu) * (1 - (float)Math.Exp(-dt * 9)); if (menu < .004f) menu = 0;
            { string s = ui > .5f ? TipOf(hot) : ""; if (s != "" && tipAt == hot || s != "" && tip < .05f) { tipFor = s; tipAt = hot; tip += (1 - tip) * (1 - (float)Math.Exp(-dt * 12)); } else tip = tip < .02f ? 0 : tip * (float)Math.Exp(-dt * 20); }
            Pointer(live);
            for (int i = 0; i < 32; i++) { float l = rh.Bar[Math.Max(0, i - 1)], r = rh.Bar[Math.Min(31, i + 1)]; bands[i] = rh.Bar[i] * .6f + (l + r) * .2f; }
            roll += dt / .05f; if (roll >= 1) { roll = Math.Min(.99f, roll - 1); Array.Copy(hist, 0, hist, 32, 63 * 32); Array.Copy(bands, 0, hist, 0, 32); G.Fill(table, hist); }

            // Gyengébb videokártyán a háttér kisebb felbontásban készül; a szöveg és a borító mindig éles.
            slow = slow == 0 ? dt : slow + (dt - slow) * .02f; if (++slowN > 150 && slow > .0205f && detail > .5f) { detail = detail > .75f ? .7f : .5f; slowN = 0; slow = 0; }
            part = detail * (mix == 0 ? Need[B] : Math.Max(Need[A], Need[B])); int w = (int)(W * part), h = (int)(H * part); float bass = Math.Max(rh.Bar[1], Math.Max(rh.Bar[3], rh.Bar[5])), all = 0; for (int i = 0; i < 32; i++) all += rh.Bar[i] / 32;
            G.Blend(false); G.Into(canvas, w, h); main.Use(); main.Set("uRes", w, h); main.Set("uT", t); main.Set("uKick", rh.Kick); main.Set("uBass", bass); main.Set("uLevel", all); main.Set("uMix", A == B ? 0 : mix); main.Set("uScroll", roll);
            main.Many("uBand", bands); main.Many("uRing", rh.Wave); main.Many3("uCol", col); main.Int("uA", A); main.Int("uB", B); main.Int("uRound", drawn); main.Set("uSpin", spin); main.Set("uCard", (cx.X - W / 2f) / H, (H / 2f - cy.X) / H, cs.X / 2 / H, cs.X / 2 / H);
            main.Int("uBlur", 0); main.Int("uCover", 1); main.Int("uHist", 2); G.Bind(0, blur); G.Bind(1, cover); G.Bind(2, table); G.Triangle();
            int sh = Shape(B, placed); G.Into(target, W, H); final.Use(); final.Int("uTex", 0); final.Set("uFade", fade); final.Set("uT", t); final.Set("uShade", sh == 0 ? .55f : B == 4 ? .2f : .38f, sh == 1 ? .42f : 0, .3f * menu, .56f * lay); G.Bind(0, canvas.Tex);
            final.Set("uRes", W, H); final.Set("uPart", part); G.Triangle();
            Overlay();
        }
        string songFor = ""; Gl.Target target; static readonly float[] Need = { 1, .5f, 1, .75f, .8f, 1, 1 }; // a lágy képekhez kevesebb pont is elég, így hűvösebb a videokártya

        void Overlay()
        {
            G.Blend(true); quad.Use(); quad.Set("uRes", W, H); quad.Int("uTex", 0); quad.Int("uOld", 1); quad.Set("uGrow", 0);
            float s = cs.X * (1 + .012f * rh.Kick), x = cx.X - s / 2, y = cy.X - s / 2, r = (s > 300 * k ? 22 : 16) * k; int shape = Shape(wordsFor, wordsOpen); Verse(fade);
            if (drawn > 0) Round(x, y, s); else {
            Shadow(x, y + 16 * k, s, s, r, 46 * k, .55f * card);
            quad.Int("uKind", 1); quad.Set("uBox", x, y, s, s); quad.Set("uR", r); quad.Set("uInk", 1, 1, 1, fade * card); quad.Set("uSwap", swap); quad.Set("uFit", fit.X, fit.Y, fit.Width, fit.Height); quad.Set("uFitOld", fitOld.X, fitOld.Y, fitOld.Width, fitOld.Height); G.Bind(1, old); G.Bind(0, cover); G.Quad(); }

            if (title != null && words > 0)
            {
                float a = words * words * (3 - 2 * words) * fade, up = (1 - words) * 14 * k, ty = title.H * .98f, th = ty + (artist == null ? 0 : artist.H);
                if (shape == 3) { float top = cy.X + cs.X / 2 + 40 * k; Shadow(cx.X - title.W / 2f, top + ty * .3f, title.W, th * .55f, 30 * k, 90 * k, .34f * a); Put(title, cx.X - title.W / 2f, top + up, a); if (artist != null) Put(artist, cx.X - artist.W / 2f, top + ty + up, a * .8f); }
                else if (shape == 2) { float top = wordsFor == 2 ? H * .725f : cy.X + cs.X / 2 + 46 * k; if (wordsFor != 3) Shadow((W - title.W) / 2f, top + ty * .3f, title.W, th * .55f, 30 * k, 90 * k, .26f * a); Put(title, (W - title.W) / 2f, top + up, a); if (artist != null) Put(artist, (W - artist.W) / 2f, top + ty + up, a * .86f); }
                else { float left = Left(wordsFor, wordsLook) * k, top = (shape == 0 ? H - (132 + Size(wordsFor, wordsLook, false) / 2) * k : H * .48f) - th / 2; if (shape == 1) Shadow(left + 20 * k, top + ty * .3f, title.W, th * .6f, 40 * k, 130 * k, .62f * a); Put(title, left + up, top, a); if (artist != null) Put(artist, left + 4 * k + up, top + ty, a * .86f); }
            }

            // Nyugalomban csak egy halvány vonal mutatja, hol tart a szám; egérmozgásra emelkedik fel az üvegsáv.
            double dur = media.Duration, pos = dragTo >= 0 ? dragTo * dur : media.Position; float done = dur > 0 ? C01((float)(pos / dur)) : 0, quiet = (1 - ui) * fade;
            if (dur > 0 && quiet > 0) { float bx = 96 * k, bw = W - 192 * k, by = H - 44 * k, bh = 3 * k; Box(bx, by, bw, bh, bh / 2, 1, 1, 1, .10f * quiet); if (done > 0) Box(bx, by, Math.Max(bh, bw * done), bh, bh / 2, 1, 1, 1, .40f * quiet); }
            if (noteFor > 0) { var n = Label(note, "Text Semibold", 19); float a = Math.Min(1, Math.Min(noteFor * 3, (2.6f - noteFor) * 5)) * fade, nw = n.W + 52 * k; var q = new RectangleF((W - nw) / 2, (menu > .1f ? 116 : 48) * k, nw, 52 * k); Glass(q, a); Mid(n, q, a, false); }
            if (menu > 0 && track != null) Moods(menu * fade);
            if (ui > 0) Bar(ui * fade, dur, pos, done);
        }

        // ---------- az alsó üvegsáv ----------
        RectangleF Dock { get { float w = Math.Min(W - 120 * k, 1160 * k), h = 76 * k; return new RectangleF((W - w) / 2, H - 36 * k - h, w, h); } }
        float LineL { get { return Dock.X + 262 * k; } } float LineR { get { return Dock.Right - (look == 2 ? 312 : 262) * k; } }
        void Glass(RectangleF q, float a) { Shadow(q.X, q.Y + 8 * k, q.Width, q.Height, q.Height / 2, 34 * k, .34f * a / Math.Max(.01f, fade)); quad.Int("uKind", 8); quad.Set("uBox", q.X, q.Y, q.Width, q.Height); quad.Set("uR", q.Height / 2); quad.Set("uPart", part); quad.Set("uInk", .60f, .035f, 1.25f, a); G.Bind(0, canvas.Tex); G.Quad(); }
        void Bar(float u, double dur, double pos, float done)
        {
            var d = Dock; float rise = (1 - ui) * 22 * k; d.Y += rise; float mid = d.Y + d.Height / 2; Glass(d, u);
            if (track != null)
            {
                Button(Prev, "\uE892", u, rise, 0); Button(Play, media.Playing ? "\uE769" : "\uE768", u, rise, 2); Button(Next, "\uE893", u, rise, 0);
                Button(Look, look == 0 ? "\uE8B9" : look == 1 ? "\uE93C" : "\uE9D9", u, rise, 0); Button(Text, "\uED1E", u, rise, sing ? 1 : 0); if (look == 2) Button(Copy, "\uE8C8", u, rise, 0);
                float lx = LineL, lw = LineR - lx, on = hot == Seek || dragTo >= 0 ? 1 : 0, lh = (5 + 3 * on) * k;
                if (dur > 0)
                {
                    var a = Label(Clock(pos), "Text Semibold", 16); var b = Label(Clock(dur), "Text Semibold", 16); Put(a, lx - 16 * k - a.W, mid - a.H / 2f, .9f * u); Put(b, lx + lw + 16 * k, mid - b.H / 2f, .6f * u);
                    Box(lx, mid - lh / 2, lw, lh, lh / 2, 1, 1, 1, .22f * u); if (done > 0) Box(lx, mid - lh / 2, Math.Max(lh, lw * done), lh, lh / 2, 1, 1, 1, .95f * u); if (on > 0) Box(lx + lw * done - 8 * k, mid - 8 * k, 16 * k, 16 * k, 8 * k, 1, 1, 1, u);
                }
            }
            Button(Exit, "\uE73F", u, rise, 0);
            if (tip > 0 && tipFor != "") { var q = Spot(tipAt); var n = Label(tipFor, "Text Semibold", 16); float w = n.W + 30 * k, h = 38 * k, x = Math.Min(W - w - 20 * k, q.X + q.Width / 2 - w / 2); var z = new RectangleF(x, d.Y - h - 12 * k, w, h); Glass(z, u * tip); Mid(n, z, u * tip, false); }
        }
        /// <param name="kind">0: sima, 1: bekapcsolt, 2: a fehér lejátszásgomb.</param>
        void Button(int id, string glyph, float u, float rise, int kind)
        {
            var q = Spot(id); q.Y += rise; bool h = hot == id; float r = q.Width / 2; var ac = rh.Accent;
            if (kind == 2) Box(q.X, q.Y, q.Width, q.Height, r, 1, 1, 1, u * (h ? 1 : .92f)); else if (kind == 1) Box(q.X, q.Y, q.Width, q.Height, r, ac.R / 255f, ac.G / 255f, ac.B / 255f, u); else if (h) Box(q.X, q.Y, q.Width, q.Height, r, 1, 1, 1, .16f * u);
            Mid(Label(glyph, "", kind == 2 ? 24 : 20), q, u * (h || kind > 0 ? 1 : .86f), kind == 2 || kind == 1 && .3f * ac.R + .59f * ac.G + .11f * ac.B > 135);
        }
        string TipOf(int i) { return i == Look ? L.T(Looks[look]) + "   V" : i == Text ? L.T(sing ? "Hide lyrics" : "Lyrics") + "   L" : i == Copy ? L.T("Copy as a picture") + "   C" : i == Exit ? L.T("Close") + "   Esc" : ""; }

        /// <summary>A felső választó: 5 másodperc után eltűnik, és csak akkor jön vissza, ha a kurzor odamegy.</summary>
        void Moods(float u)
        {
            float rise = (1 - menu) * -14 * k; var l = Spot(Chip); l.Y += rise; var e = Spot(Chip + 7); Glass(new RectangleF(l.X - 6 * k, l.Y - 6 * k, e.Right - l.X + 12 * k, l.Height + 12 * k), u);
            var ac = rh.Accent; bool ink = .3f * ac.R + .59f * ac.G + .11f * ac.B > 135;
            for (int i = 0; i < 8; i++)
            {
                var q = Spot(Chip + i); q.Y += rise; bool set = i == choice + 1, now = choice < 0 && i == mood.Kind + 1;
                if (set) Box(q.X, q.Y, q.Width, q.Height, q.Height / 2, ac.R / 255f, ac.G / 255f, ac.B / 255f, u); else if (hot == Chip + i || now) Box(q.X, q.Y, q.Width, q.Height, q.Height / 2, 1, 1, 1, u * (hot == Chip + i ? .2f : .12f));
                Mid(Label(L.T(i == 0 ? "Auto" : MoodSense.Names[i - 1]), "Text Semibold", 16), q, u * (set || now || hot == Chip + i ? 1 : .72f), set && ink);
            }
        }
        /// <summary>Bakelit hangkarral, vagy a borító körül a szám hanglenyomata.</summary>
        void Round(float x, float y, float s)
        {
            Func<int, float, float> tint = (i, v) => Math.Min(1, col[i] * .86f + .14f * v); float mc = Math.Max(col[0], Math.Max(col[1], col[2])), md = Math.Max(col[3], Math.Max(col[4], col[5])), fc = Math.Max(1, .82f / Math.Max(.05f, mc)), fd = Math.Max(1, .82f / Math.Max(.05f, md));
            float a = fade * card, dx = 0, seen = 1; double du = media.Duration; float at = du > 0 ? C01((float)(media.Position / du)) : 0; quad.Int("uPrint", 2); G.Bind(2, pressed); G.Bind(1, old); G.Bind(0, cover); quad.Set("uSpin", spin); quad.Set("uPos", at);
            quad.Set("uC0", tint(0, 1) * fc, tint(1, 1) * fc, tint(2, 1) * fc, 1); quad.Set("uC1", tint(3, 1) * fd, tint(4, 1) * fd, tint(5, 1) * fd, rh.Kick);
            quad.Set("uFit", fit.X, fit.Y, fit.Width, fit.Height); quad.Set("uFitOld", fitOld.X, fitOld.Y, fitOld.Width, fitOld.Height); quad.Set("uSwap", swap);
            if (drawn == 2) { float c = s * .6f; Shadow(x + s * .2f, y + s * .2f + 14 * k, c, c, c / 2, 40 * k, .5f * card); quad.Set("uGrow", 0); quad.Int("uKind", 6); quad.Set("uBox", x, y, s, s); quad.Set("uInk", 1, 1, 1, a); G.Quad(); return; }
            // Lemezcsere: a régi balra kicsúszik, az új jobbról érkezik, közben a kar félreáll.
            if (flip < 1) { bool o = flip < .5f; float q = o ? flip * 2 : 2 - flip * 2; q = o ? q * q * q : q * q * q; dx = (o ? -1 : 1) * q * s * .8f; seen = 1 - q; quad.Set("uSwap", o ? 0 : 1); if (o) quad.Set("uPos", 0); }
            Shadow(x + dx, y + 18 * k, s, s, s / 2, 50 * k, .6f * card * seen);
            quad.Int("uKind", 5); quad.Set("uBox", x + dx, y, s, s); quad.Set("uInk", 1, 1, 1, a * seen); G.Quad();
            // A tű a kar hossza és a barázda sugara alapján (két kör metszéspontja).
            const float px = 1.115f, py = -.80f, len = 1.30f; float d2 = px * px + py * py, d = (float)Math.Sqrt(d2), r = arm.X, m = (d2 + r * r - len * len) / (2 * d), h = (float)Math.Sqrt(Math.Max(0, r * r - m * m)), ux = px / d, uy = py / d;
            quad.Int("uKind", 7); quad.Set("uGrow", s * .2f); quad.Set("uBox", x, y, s, s); quad.Set("uInk", 1, 1, 1, a); quad.Set("uArm", px, py, ux * m - uy * h, uy * m + ux * h); G.Quad(); quad.Set("uGrow", 0);
        }
        void Show(int i) { look = i; Place(false); Wake(); Tell(i, 0); if (hot != Look) Say(Looks[i]); }
        void Share()
        {
            if (busy || track == null) return; busy = true; var d = (float[])Sound.Data.Clone(); var c = (float[])goal.Clone(); var raw = lastRaw; string n = track.Title, by = track.Artist;
            ThreadPool.QueueUserWorkItem(_ => { try { poster = Print.Poster(d, raw, n, by, c); } catch (Exception) { busy = false; } });
        }
        static string Clock(double s) { int v = (int)s; return v / 60 + ":" + (v % 60).ToString("00"); }

        RectangleF Spot(int i)
        {
            if (i >= Chip && i < Look) { float w = 104 * k, x0 = (W - 8 * w) / 2; return new RectangleF(x0 + (i - Chip) * w, 42 * k, w, 42 * k); }
            var d = Dock; float s = (i == Play ? 54 : 46) * k, x = i <= Next ? d.X + (46 + (i - Prev) * 60) * k : d.Right - (44 + (i == Exit ? 0 : i == Text ? 50 : i == Look ? 100 : 150)) * k; return new RectangleF(x - s / 2, d.Y + d.Height / 2 - s / 2, s, s);
        }
        int Hit(int x, int y)
        {
            if (track != null && menu >= .3f) for (int i = 0; i < 8; i++) if (Spot(Chip + i).Contains(x, y)) return Chip + i;
            if (ui < .3f) return 0; var d = Dock;
            if (d.Contains(x, y))
            {
                if (Spot(Exit).Contains(x, y)) return Exit; if (track == null) return 0; if (Spot(Look).Contains(x, y)) return Look; if (Spot(Text).Contains(x, y)) return Text; if (look == 2 && Spot(Copy).Contains(x, y)) return Copy;
                for (int i = Prev; i <= Next; i++) if (Spot(i).Contains(x, y)) return i; return media.Duration > 0 && x > LineL - 10 * k && x < LineR + 10 * k ? Seek : 0;
            }
            if (rows != null && lay > .6f && made.Timed && x > ColX - 20 * k && x < ColX + ColW && y > H * .12f && y < H * .84f) for (int i = 0; i < rows.Count; i++) { float ry = RowY(rows[i]); if (rows[i].Text != null && y >= ry - 10 * k && y < ry + rows[i].H + 10 * k) return Line + i; }
            return 0;
        }

        void Put(Gl.Tex x, float px, float py, float a) { quad.Int("uKind", 0); quad.Set("uBox", (float)Math.Round(px), (float)Math.Round(py), x.W, x.H); quad.Set("uInk", 1, 1, 1, a); G.Bind(0, x); G.Quad(); }
        void Mid(Gl.Tex x, RectangleF q, float a, bool dark)
        {
            quad.Int("uKind", dark ? 4 : 0); quad.Set("uBox", (float)Math.Round(q.X + (q.Width - x.W) / 2 + 2 * k), (float)Math.Round(q.Y + (q.Height - x.H) / 2), x.W, x.H); quad.Set("uInk", .055f, .055f, .067f, a); G.Bind(0, x); G.Quad();
        }
        void Box(float x, float y, float w, float h, float r, float cr, float cg, float cb, float a) { quad.Int("uKind", 2); quad.Set("uBox", x, y, w, h); quad.Set("uR", r); quad.Set("uInk", cr, cg, cb, a); G.Quad(); }
        void Shadow(float x, float y, float w, float h, float r, float grow, float a) { quad.Int("uKind", 3); quad.Set("uGrow", grow); quad.Set("uBox", x, y, w, h); quad.Set("uR", r); quad.Set("uInk", 0, 0, 0, a * fade); G.Quad(); quad.Set("uGrow", 0); }

        // ---------- egér és billentyűk ----------
        void Pointer(bool live) { if (live != cursor) { cursor = live; N.SetCursor(live ? N.LoadCursorW(IntPtr.Zero, (IntPtr)32512) : IntPtr.Zero); } }
        public void Wake() { uiUntil = Now + 2600; }
        bool Near(int x, int y) { var a = Spot(Chip); var z = Spot(Chip + 7); return y < 130 * k && x > a.X - 70 * k && x < z.Right + 70 * k; }
        /// <summary>A választott hangulat minden számnál marad, amíg a hallgató vissza nem állítja automatikusra.</summary>
        void Choose(int c) { if (track == null) return; choice = c; Wake(); menuUntil = Now + 5000; Tell(c + 1, 1); }
        // A beállításokat csak a főprogram írja, hogy a két folyamat ne írja felül egymást.
        static void Tell(int value, int what) { N.PostMessageW(N.FindWindowW("SuttogasLayer", "Suttogás"), N.RegisterWindowMessageW("SuttogasKinezet"), (IntPtr)value, (IntPtr)what); }
        void Volumes(int dir) { float v = C01((float)Math.Round((Volume.Get() + dir * .02f) * 50) / 50); Volume.Set(v); if (Volume.Muted) Volume.Muted = false; Say(L.F("Volume {0}%", Math.Round(v * 100))); }
        float Along(int x) { return C01((x - LineL) / Math.Max(1, LineR - LineL)); }
        void Do(int i, int x)
        {
            Wake(); if (i >= Line) { if (rows != null && i - Line < rows.Count) { media.Send(Media.Cmd.Seek, (long)(rows[i - Line].V.At * 1e7) + 500000); wheelUntil = Now; } return; }
            if (i == Prev) media.Send(Media.Cmd.Prev, 0); else if (i == Next) media.Send(Media.Cmd.Next, 0); else if (i == Play) media.Send(Media.Cmd.Toggle, 0); else if (i == Exit) Closing = true;
            else if (i == Seek) media.Send(Media.Cmd.Seek, (long)(Along(x) * media.Duration * 1e7)); else if (i == Copy) Share(); else if (i == Text) Sing(!sing); else if (i == Look) Show((look + 1) % 3); else if (i >= Chip) Choose(i - Chip - 1);
        }
        static IntPtr Dispatch(IntPtr h, uint m, IntPtr w, IntPtr l) { return self != null && self.Hwnd == h ? self.Message(h, m, w, l) : N.DefWindowProcW(h, m, w, l); }
        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (Idle && m >= 0x100 && m <= 0x20E) return IntPtr.Zero; // képernyővédőként bármelyik mozdulat csak bezárja
            switch (m)
            {
                case 0x10: Closing = true; return IntPtr.Zero;
                case 0x14: return (IntPtr)1;
                case 0x20: if (!cursor) { N.SetCursor(IntPtr.Zero); return (IntPtr)1; } N.SetCursor(N.LoadCursorW(IntPtr.Zero, (IntPtr)(hot != 0 ? 32649 : 32512))); return (IntPtr)1;
                case 0x200: { int x = N.LoX(l), y = N.HiY(l); if (x == mx && y == my) return IntPtr.Zero; if (mx >= 0) { Wake(); if (Near(x, y)) menuUntil = Now + 5000; } mx = x; my = y; if (dragTo >= 0) { dragTo = Along(x); return IntPtr.Zero; } hot = Hit(x, y); return IntPtr.Zero; }
                case 0x201: if (Hit(N.LoX(l), N.HiY(l)) == Seek) { dragTo = Along(N.LoX(l)); N.SetCapture(h); } return IntPtr.Zero;
                case 0x215: dragTo = -1; return IntPtr.Zero;
                case 0x20A:
                    {
                        int dir = (short)(((long)w >> 16) & 0xFFFF) > 0 ? 1 : -1; Wake();
                        if (rows != null && lay > .5f && mx > ColX - 40 * k) { if (Now - wheelUntil >= 0) sy.T = sy.X; sy.T = Math.Max(0, Math.Min(total, sy.T - dir * 130 * k)); wheelUntil = Now + (made.Timed ? 3500 : 20000); } else Volumes(dir); return IntPtr.Zero;
                    }
                case 0x202: if (dragTo >= 0) { Do(Seek, N.LoX(l)); dragTo = -1; N.ReleaseCapture(); return IntPtr.Zero; } { int i = Hit(N.LoX(l), N.HiY(l)); if (i != 0) Do(i, N.LoX(l)); else Wake(); return IntPtr.Zero; }
                case 0x6: if (((long)w & 0xFFFF) == 0) hot = 0; break;
                case 0x100:
                    int v = (int)w; if (v == 27 || v == 0x7A || v == 0x46) { Closing = true; return IntPtr.Zero; } // Esc, F11, F
                    if (v == 0x26 || v == 0x28) { Volumes(v == 0x26 ? 1 : -1); return IntPtr.Zero; } if (((long)l & 0x40000000) != 0) return IntPtr.Zero;
                    if (v == 0x20 || v == 0x4B) Do(Play, 0); else if (v == 0x25) Do(Prev, 0); else if (v == 0x27) Do(Next, 0); else if (v == 0x4C) Sing(!sing); else if (v == 0x56) Show((look + 1) % 3); else if (v == 0x43) { Wake(); Share(); } else if (v == 0x4D) Choose(choice >= 6 ? -1 : choice + 1);
                    return IntPtr.Zero;
                case 0x7E: Closing = true; break; // megváltozott a felbontás
            }
            return N.DefWindowProcW(h, m, w, l);
        }

        /// <summary>Próbához: egy kép az adott hangulattal, képernyő nélkül.</summary>
        public Bitmap Shot(int feel, float seconds, bool controls)
        {
            choice = feel; if (target == null) target = G.Canvas(W, H, false); A = B = feel; Place(true); fade = 1; words = 0; Frame(.001f); words = 1; choice = feel; A = B = feel; mix = 0; Place(true); t = seconds; if (controls) { Wake(); ui = menu = 1; menuUntil = Now + 5000; } else { ui = menu = 0; menuUntil = Now; }
            Frame(.016f); words = 1; Frame(.016f); if (!controls) { uiUntil = Now - 1; ui = 0; Frame(.001f); } G.Into(target, W, H); return G.Read(W, H);
        }
        public void Free() { G.Dispose(); DestroyWindow(Hwnd); }

        // ---------- önálló folyamat ----------
        [DllImport("user32")] static extern void keybd_event(byte vk, byte scan, uint f, IntPtr x);
        static void Front(IntPtr h)
        {
            N.SetForegroundWindow(h); if (N.GetForegroundWindow() == h) return;
            // A Windows csak annak adja át a fókuszt, akitől az utolsó bevitel jött: egy sehol nem használt billentyű ehhez elég.
            keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero); N.SetForegroundWindow(h);
            const uint f = N.SWP_NOMOVE | N.SWP_NOSIZE; N.SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, f); N.SetWindowPos(h, (IntPtr)(-2), 0, 0, 0, 0, f);
        }

        /// <param name="args">--stage [ablak]: melyik teljes képernyős böngésző fölött nyíljon meg.</param>
        /// <returns>0: rendben, 3: a videokártya nem tudja.</returns>
        public static int Run(string[] args)
        {
            bool alone; using (var one = new Mutex(true, "Suttogas.Stage", out alone))
            {
                if (!alone) { Front(N.FindWindowW(Cls, null)); return 0; }
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); long over = 0; int at = Array.IndexOf(args, "--stage"); if (at + 1 < args.Length) long.TryParse(args[at + 1], out over);
                Cfg.Load(dir); L.Load(false); Opt.Load(); MoodNotes.Load(dir); Covers.Load(dir); Media.KeepRaw = true;
                N.POINT p; N.GetCursorPos(out p); var under = (IntPtr)over; if (over != 0) { N.RECT r; if (N.GetWindowRect(under, out r)) p = new N.POINT { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 }; }
                var mi = new N.MONINFO { size = Marshal.SizeOf(typeof(N.MONINFO)) }; N.GetMonitorInfoW(N.MonitorFromPoint(p, 2), ref mi);
                var media = new Media(); var beat = new Beat { Mood = new MoodSense() }; var rh = new Rhythm(beat); Stage s;
                try { s = new Stage(mi.all, media, rh, beat, beat.Mood); } catch (NotSupportedException e) { try { File.WriteAllText(Path.Combine(dir, "hiba.txt"), "Stage: " + e.Message); } catch (IOException) { } return 3; } catch (EntryPointNotFoundException) { return 3; }
                for (int i = 0; i < 90 && media.Version == 0; i++) Thread.Sleep(10); // a szám adatai általában ennyi idő alatt megjönnek
                rh.Accent = media.Current != null ? media.Current.Accent : Media.DefaultAccent;
                s.Idle = Array.IndexOf(args, "--idle") >= 0; IntPtr before = N.GetForegroundWindow(); int touched = N.LastInput(), opened = Environment.TickCount, silent = opened;
                s.Frame(.001f); s.G.Swap(); N.ShowWindow(s.Hwnd, 5); Front(s.Hwnd);
                var clock = Stopwatch.StartNew(); double last = 0; N.MSG m; int look = 0;
                while (!s.shut)
                {
                    while (N.PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) { if (m.m == 0x12) s.shut = true; N.TranslateMessage(ref m); N.DispatchMessageW(ref m); }
                    if (s.Idle)
                    {
                        int tick = Environment.TickCount; if (tick - opened < 350) touched = N.LastInput(); else if (N.LastInput() != touched) s.Closing = true; // bármilyen mozdulatra eltűnik
                        if (media.Playing) silent = tick; else if (tick - silent > 45000) s.Closing = true;
                    }
                    beat.Wanted = media.Playing; if (Environment.TickCount - look > 300) { look = Environment.TickCount; Desk.Refresh(); }
                    double now = clock.Elapsed.TotalSeconds; float dt = (float)Math.Min(.05, Math.Max(.001, now - last)); last = now;
                    if (!s.Closing && N.GetForegroundWindow() != s.Hwnd && Desk.Fg != IntPtr.Zero && (Desk.Fullscreen || Desk.Maximized) && Same(Desk.Fg, s.Hwnd)) { Thread.Sleep(100); continue; } // más ablak takarja
                    rh.Step(dt, Opt.Tint >= 0 ? Opt.Colors[Opt.Tint] : media.Current != null ? media.Current.Accent : Media.DefaultAccent);
                    s.Frame(dt); s.G.Swap();
                        // A meghajtó várakozása kikapcsolható, ezért az asztal frissítése adja az ütemet, tartalékként pedig egy alsó korlát.
                        N.DwmFlush(); double spent = clock.Elapsed.TotalSeconds - now; if (spent < .006) Thread.Sleep((int)(12 - spent * 1000));
                }
                bool mine = N.GetForegroundWindow() == s.Hwnd; s.Sound.Save(); if (s.Idle && mine && before != IntPtr.Zero) N.SetForegroundWindow(before); if (under != IntPtr.Zero && mine) N.SetForegroundWindow(under);
                N.ShowWindow(s.Hwnd, 0); s.Free(); media.Quit(); beat.Quit();
                // Egyetlen Esc elég: a böngésző alatta kilép a saját teljes képernyőjéből.
                if (under != IntPtr.Zero && mine) { for (int i = 0; i < 40 && N.GetForegroundWindow() != under; i++) Thread.Sleep(10); Desk.Refresh(); if (N.GetForegroundWindow() == under && Desk.Fullscreen) { keybd_event(27, 0, 0, IntPtr.Zero); keybd_event(27, 0, 2, IntPtr.Zero); } }
                return 0;
            }
        }
        static bool Same(IntPtr a, IntPtr b) { N.RECT x, y; N.GetWindowRect(a, out x); N.GetWindowRect(b, out y); return Math.Min(x.R, y.R) - Math.Max(x.L, y.L) > (y.R - y.L) * .9 && Math.Min(x.B, y.B) - Math.Max(x.T, y.T) > (y.B - y.T) * .9; }
    }
}
