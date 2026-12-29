using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Vec = System.Numerics.Vector2;
using Vec3 = System.Numerics.Vector3;

namespace Suttogas
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeskInterop { [PreserveSig] int CreateDesktopWindowTarget(IntPtr h, bool top, out IntPtr target); [PreserveSig] int EnsureOnThread(int t); }

    /// <summary>
    /// Élő üveg: egy külön, kattintásra érzéketlen ablak a tartalom alatt, amelyben a Windows mossa el azt, ami mögötte van.
    /// A lapok sima szélűek és tetszőlegesen lekerekíthetők. Ha a gép vagy a beállítás nem engedi, a felület egyszerűen kevésbé áttetsző.
    /// </summary>
    class Backdrop
    {
        [StructLayout(LayoutKind.Sequential)] struct QUEUE { public int size, type, apartment; }
        [DllImport("CoreMessaging")] static extern int CreateDispatcherQueueController(QUEUE o, out IntPtr c);
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        class Pane { public SpriteVisual V; public CompositionRoundedRectangleGeometry G; public float X = -1, Y, W, H, R; public bool On; }

        static Compositor comp; static bool tried; static CompositionBrush brush; static readonly N.WndProc proc = N.DefWindowProcW; static bool registered;
        public readonly IntPtr Hwnd; readonly DesktopWindowTarget target; readonly ContainerVisual root; readonly List<Pane> panes = new List<Pane>(); float opacity = 1;

        /// <summary>Az áttetszőség a Windows beállításaiban is be van kapcsolva.</summary>
        public static bool Allowed = true;
        public static bool Works { get { return Allowed && comp != null; } }
        public static void Check()
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) Allowed = k == null || Convert.ToInt32(k.GetValue("EnableTransparency", 1)) != 0; } catch (Exception) { }
        }
        static bool Start()
        {
            if (tried) return comp != null; tried = true;
            try { IntPtr c; if (CreateDispatcherQueueController(new QUEUE { size = 12, type = 2, apartment = 2 }, out c) == 0) { comp = new Compositor(); brush = comp.CreateHostBackdropBrush(); } } catch (Exception) { comp = null; }
            return comp != null;
        }

        /// <returns>null, ha ez a Windows nem tudja.</returns>
        public static Backdrop Make(int ex, int x, int y, int w, int h) { if (!Start()) return null; try { return new Backdrop(ex, x, y, w, h); } catch (Exception) { comp = null; return null; } }

        Backdrop(int ex, int x, int y, int w, int h)
        {
            var inst = N.GetModuleHandleW(null);
            if (!registered) { var c = new N.WNDCLASS { proc = proc, inst = inst, name = "SuttogasUveg" }; N.RegisterClassW(ref c); registered = true; }
            Hwnd = N.CreateWindowExW(0x200000 | N.EX_LAYERED | N.EX_TRANSP | N.EX_TOOL | N.EX_NOACT | (ex & N.EX_TOP), "SuttogasUveg", "", 0x80000000u, x, y, w, h, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            N.SetLayeredWindowAttributes(Hwnd, 0, 255, 2); int on = 1; DwmSetWindowAttribute(Hwnd, 17, ref on, 4); // 17: DWMWA_USE_HOSTBACKDROPBRUSH
            IntPtr t; int hr = ((IDeskInterop)(object)comp).CreateDesktopWindowTarget(Hwnd, false, out t); if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(t); Marshal.Release(t); root = comp.CreateContainerVisual(); target.Root = root;
        }

        /// <summary>Egy üveglap helye képpontban. Csak azt küldi el a Windowsnak, ami változott.</summary>
        public void Set(int i, float x, float y, float w, float h, float r)
        {
            while (panes.Count <= i)
            {
                var n = new Pane { V = comp.CreateSpriteVisual(), G = comp.CreateRoundedRectangleGeometry() }; n.V.Brush = brush; n.V.Clip = comp.CreateGeometricClip(n.G); root.Children.InsertAtTop(n.V); panes.Add(n); n.On = true;
            }
            var p = panes[i]; if (!p.On) { p.On = true; p.V.IsVisible = true; } r = Math.Min(r, Math.Min(w, h) / 2);
            if (p.X != x || p.Y != y) p.V.Offset = new Vec3(x, y, 0);
            if (p.W != w || p.H != h) { p.V.Size = new Vec(w, h); p.G.Size = new Vec(w, h); }
            if (p.R != r) p.G.CornerRadius = new Vec(r, r);
            p.X = x; p.Y = y; p.W = w; p.H = h; p.R = r;
        }
        /// <summary>A használaton kívüli lapok eltüntetése.</summary>
        public void Trim(int used) { for (int i = used; i < panes.Count; i++) if (panes[i].On) { panes[i].On = false; panes[i].V.IsVisible = false; } }
        public void Fade(float a) { if (a != opacity) { opacity = a; root.Opacity = a; } }

        /// <summary>A tartalom ablakát követi: hely, méret, láthatóság, sorrend.</summary>
        public void Follow(IntPtr content, uint flags)
        {
            N.RECT r; N.GetWindowRect(content, out r); uint f = N.SWP_NOACT | 0x200 | ((flags & 0x40) != 0 ? 0x40u : 0) | ((flags & 0x80) != 0 ? 0x80u : 0); // 0x200: a gazdája maradjon a helyén
            N.SetWindowPos(Hwnd, content, r.L, r.T, r.R - r.L, r.B - r.T, f);
        }
        public void Close() { N.DestroyWindow(Hwnd); }
    }

    /// <summary>A közös stílus: téma, színek és betűk minden felülethez.</summary>
    static class Ui
    {
        public static bool Dark = true; public static int Theme, Clear; // Theme: 0 a Windows szerint, 1 sötét, 2 világos; Clear: 0 áttetsző, 1 közepes, 2 tömör
        public static Color Fg = Color.White, On = Color.FromArgb(14, 14, 17);
        public static readonly Font Body = F("Text", 13), Bold = F("Text Semibold", 13), Small = F("Small", 11.5f), Tiny = F("Small", 10.5f), Row = F("Text", 14), Title = F("Display Semib", 17), Verse = F("Text Semibold", 15), Head = F("Display Semib", 22), Clock = F("Display Semib", 28), Input = F("Display", 20);
        public static readonly Font Icon = I(17), IconS = I(12), IconM = I(15), IconL = I(21);
        public static Font F(string s, float px) { return new Font("Segoe UI Variable " + s, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        static Font I(float px) { return new Font("Segoe Fluent Icons", px, GraphicsUnit.Pixel); }

        public static void Load() { Theme = Math.Max(0, Math.Min(2, Cfg.Int("tema", 0))); Clear = Math.Max(0, Math.Min(2, Cfg.Int("uveg", 1))); Refresh(); }
        /// <returns>Igaz, ha változott valami, és újra kell rajzolni.</returns>
        public static bool Refresh()
        {
            bool dark = Theme == 1, was = Dark, glass = Backdrop.Works; Backdrop.Check();
            if (Theme == 0) { dark = true; try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) dark = k == null || Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 0; } catch (Exception) { } }
            Dark = dark; Fg = dark ? Color.White : Color.FromArgb(24, 25, 30); return was != dark || glass != Backdrop.Works;
        }
        /// <summary>A kiemelő szín világos témán sötétebb, hogy olvasható maradjon.</summary>
        public static Color Tone(Color c) { if (Dark) return c; float l = .3f * c.R + .59f * c.G + .11f * c.B, k = l > 120 ? 120 / l : 1; l *= k; Func<int, int> f = v => Math.Max(0, Math.Min(255, (int)(l + (v * k - l) * 1.3f))); return Color.FromArgb(f(c.R), f(c.G), f(c.B)); }
        /// <summary>Szöveg a kiemelő színen.</summary>
        public static Color OnTone(Color c) { c = Tone(c); return .3f * c.R + .59f * c.G + .11f * c.B > 135 ? On : Color.White; }
        public static float C01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        public static float Mix(float a, float b, float t) { return a + (b - a) * t; }
        public static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)Mix(a.R, b.R, t), (int)Mix(a.G, b.G, t), (int)Mix(a.B, b.B, t)); }
        public static float Out(float v) { v = 1 - C01(v); return 1 - v * v * v; }
    }

    enum Al { Left, Center, Right }

    /// <summary>
    /// Rajzoló és egérfigyelő egy ablakhoz. Amit gombként rajzol, azt egyben kattinthatóvá is teszi, így a kép és a kattintható terület nem csúszhat el egymástól.
    /// </summary>
    class Ink
    {
        struct Zone { public int Id; public RectangleF R; }
        public readonly Layer Win; public float S; readonly Smooth text; float ox, oy; int pane; int hot = -1;
        readonly GraphicsPath path = new GraphicsPath(); readonly SolidBrush br = new SolidBrush(Color.White); readonly Pen pen = new Pen(Color.White, 1);
        /// <summary>Átúszáskor a távozó tartalomra már ne lehessen kattintani.</summary>
        public bool Dead;
        readonly List<Zone> zones = new List<Zone>(); readonly Dictionary<int, float> heat = new Dictionary<int, float>(); readonly List<int> ids = new List<int>();
        static readonly StringFormat[] fmt = { Sf(StringAlignment.Near), Sf(StringAlignment.Center), Sf(StringAlignment.Far) };
        static StringFormat Sf(StringAlignment a) { return new StringFormat(StringFormat.GenericTypographic) { Alignment = a, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces }; }

        public Ink(Layer w, float scale) { Win = w; S = scale; text = new Smooth(scale); }
        public Graphics G { get { return Win.G; } }
        public int Hot { get { return hot; } }

        // ---------- képkocka ----------
        public void Begin() { var g = Win.G; g.ResetTransform(); g.ResetClip(); g.Clear(Color.Transparent); g.ScaleTransform(S, S); ox = oy = 0; pane = 0; Dead = false; zones.Clear(); }
        public void End(float alpha) { if (Win.Back != null) Win.Back.Trim(Backdrop.Works ? pane : 0); Win.Present((byte)(255 * Ui.C01(alpha))); }
        public void Shift(float x, float y) { ox += x; oy += y; Win.G.TranslateTransform(x, y); }
        public void Free() { text.Free(); zones.Clear(); heat.Clear(); hot = -1; }
        public void Clip(float x, float y, float w, float h) { Win.G.SetClip(new RectangleF(x, y, w, h)); }
        public void Unclip() { Win.G.ResetClip(); }

        // ---------- egér ----------
        public void Mark(int id, float x, float y, float w, float h) { if (!Dead) zones.Add(new Zone { Id = id, R = new RectangleF(x + ox, y + oy, w, h) }); }
        public int At(IntPtr l) { return At(N.LoX(l) / S, N.HiY(l) / S); }
        public int At(float x, float y) { for (int i = zones.Count - 1; i >= 0; i--) if (zones[i].R.Contains(x, y)) return zones[i].Id; return -1; }
        public RectangleF Where(int id) { foreach (var z in zones) if (z.Id == id) return z.R; return RectangleF.Empty; }
        /// <returns>Igaz, ha megváltozott, mi fölött áll az egér.</returns>
        public bool Point(int id) { if (id == hot) return false; hot = id; if (id >= 0 && !heat.ContainsKey(id)) heat[id] = 0; return true; }
        public float Heat(int id) { float v; return heat.TryGetValue(id, out v) ? v : 0; }
        public bool Warm { get { foreach (var p in heat) if (p.Value != (p.Key == hot ? 1 : 0)) return true; return false; } }
        public void Step(float dt)
        {
            if (heat.Count == 0) return; float k = 1 - (float)Math.Exp(-dt * 16); ids.Clear(); ids.AddRange(heat.Keys);
            foreach (int id in ids) { float t = id == hot ? 1 : 0, v = heat[id] + (t - heat[id]) * k; if (Math.Abs(t - v) < .01f) v = t; if (v == 0 && t == 0) heat.Remove(id); else heat[id] = v; }
        }

        // ---------- alapformák ----------
        public SolidBrush Of(float a, Color c) { br.Color = Color.FromArgb((int)(255 * Ui.C01(a)), c); return br; }
        public GraphicsPath Box(float x, float y, float w, float h, float r)
        {
            r = Math.Max(.1f, Math.Min(r, Math.Min(w, h) / 2)); float d = r * 2; path.Reset();
            path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90); path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90); path.CloseFigure(); return path;
        }
        public void Fill(float x, float y, float w, float h, float r, float a, Color c) { if (a > .004f && w > 0 && h > 0) Win.G.FillPath(Of(a, c), Box(x, y, w, h, r)); }
        public void Fill(float x, float y, float w, float h, float r, float a) { Fill(x, y, w, h, r, a, Ui.Fg); }
        public void Edge(float x, float y, float w, float h, float r, float a, float thick) { if (a < .004f) return; pen.Width = thick; pen.Color = Color.FromArgb((int)(255 * Ui.C01(a)), Ui.Fg); Win.G.DrawPath(pen, Box(x, y, w, h, r)); }
        public void Line(float x, float y, float x2, float y2, float a) { pen.Width = 1; pen.Color = Color.FromArgb((int)(255 * Ui.C01(a)), Ui.Fg); Win.G.DrawLine(pen, x, y, x2, y2); }
        public void Dot(float cx, float cy, float r, float a, Color c) { if (a > .004f) Win.G.FillEllipse(Of(a, c), cx - r, cy - r, r * 2, r * 2); }
        public void Arc(float cx, float cy, float r, float thick, float from, float sweep, float a, Color c) { using (var p = new Pen(Color.FromArgb((int)(255 * Ui.C01(a)), c), thick) { StartCap = LineCap.Round, EndCap = LineCap.Round }) Win.G.DrawArc(p, cx - r, cy - r, r * 2, r * 2, from, sweep); }

        public float Width(string s, Font f) { return text.Width(s, f, fmt[0]); }
        /// <summary>Szűk helyre: ha az apró betű nem fér ki, még egy fokkal kisebb.</summary>
        public Font Snug(string s, float w) { return Width(s, Ui.Small) > w ? Ui.Tiny : Ui.Small; }
        public void Str(string s, Font f, float a, Color c, float x, float y, float w, float h, Al al = Al.Left) { if (a > .01f && w > 1 && !string.IsNullOrEmpty(s)) text.Draw(Win.G, s, f, Color.FromArgb((int)(255 * Ui.C01(a)), c), new RectangleF(x, y, w, h), fmt[(int)al]); }
        public void Str(string s, Font f, float a, float x, float y, float w, float h, Al al = Al.Left) { Str(s, f, a, Ui.Fg, x, y, w, h, al); }

        /// <summary>Üveglap: élő elmosás alul, rajta színezés, felül fény, körben hajszálvékony perem és puha árnyék.</summary>
        /// <param name="solid">0 és 1 között: mennyire takarjon jobban a szokásosnál.</param>
        public void Glass(float x, float y, float w, float h, float r, float a, float solid = 0, float shadow = 1)
        {
            if (a < .01f || w < 1 || h < 1) return; var g = Win.G; bool live = Win.Back != null && Backdrop.Works; r = Math.Min(r, Math.Min(w, h) / 2);
            if (live) Win.Back.Set(pane++, (x + ox) * S, (y + oy) * S, w * S, h * S, r * S);
            int n = (int)Math.Min(12, 5 + h * .06f); float dark = (Ui.Dark ? 1.15f : .62f) * shadow * a;
            for (int i = n; i >= 1; i--) { pen.Width = 1.5f; pen.Color = Color.FromArgb((int)(dark * (n + 1 - i) * (n > 8 ? 1.5f : 2.4f)), 0, 0, 0); g.DrawPath(pen, Box(x - i, y - i + i * .35f, w + 2 * i, h + 2 * i, r + i)); }
            float cover = !live ? .97f : Ui.Clear == 0 ? (Ui.Dark ? .34f : .42f) : Ui.Clear == 1 ? (Ui.Dark ? .58f : .64f) : .88f; cover += (.96f - cover) * solid;
            Color top = Ui.Dark ? Color.FromArgb(34, 36, 43) : Color.FromArgb(252, 253, 255), low = Ui.Dark ? Color.FromArgb(17, 18, 22) : Color.FromArgb(236, 239, 244);
            using (var l = new LinearGradientBrush(new RectangleF(x, y - 1, w, h + 2), Color.FromArgb((int)(255 * a * cover), top), Color.FromArgb((int)(255 * a * Math.Min(1, cover + .06f)), low), 90f)) g.FillPath(l, Box(x, y, w, h, r));
            using (var l = new LinearGradientBrush(new RectangleF(x, y - 1, w, h + 2), Color.FromArgb((int)(a * (Ui.Dark ? 62 : 230)), 255, 255, 255), Color.FromArgb((int)(a * (Ui.Dark ? 16 : 90)), 255, 255, 255), 90f)) using (var p = new Pen(l, 1)) g.DrawPath(p, Box(x + .5f, y + .5f, w - 1, h - 1, r - .5f));
        }

        // ---------- kezelőszervek ----------
        /// <summary>Kerek gomb jellel. A bekapcsolt gomb a kiemelő színt kapja.</summary>
        public void Round(int id, string glyph, Font f, float cx, float cy, float size, float a, float on, Color accent, float rest = 0)
        {
            float v = Heat(id), r = size / 2 * (1 + .04f * v); var t = Ui.Tone(accent);
            Fill(cx - r, cy - r, r * 2, r * 2, r, a * (1 - on) * (rest + .11f * v)); Fill(cx - r, cy - r, r * 2, r * 2, r, a * on * (.9f + .1f * v), t);
            Str(glyph, f, a * (on > .5f ? 1 : .8f + .2f * v), on > .5f ? Ui.OnTone(accent) : Ui.Fg, cx - size / 2, cy - size / 2, size, size, Al.Center); Mark(id, cx - size / 2, cy - size / 2, size, size);
        }
        /// <summary>Vastag csúszka, a jel a belsejében.</summary>
        public void Slider(int id, string glyph, float x, float y, float w, float h, float v, float a, Color accent, bool quiet = false)
        {
            float heat = Heat(id), fill = Math.Max(h, w * Ui.C01(v)); var t = quiet ? Ui.Fg : Ui.Tone(accent);
            Fill(x, y, w, h, h / 2, a * (.09f + .03f * heat)); Fill(x, y, fill, h, h / 2, a * (quiet ? .34f + .08f * heat : .92f), t);
            if (glyph != null) Str(glyph, Ui.IconM, a, quiet ? Ui.Fg : Ui.OnTone(accent), x + 3, y, h, h, Al.Center); Mark(id, x, y, w, h);
        }
        public void Image(Bitmap b, float x, float y, float s, float r, float a)
        {
            if (a < .01f || b == null) return;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = Ui.C01(a) }); ia.SetWrapMode(WrapMode.TileFlipXY);
                using (var tb = new TextureBrush(b, new Rectangle(0, 0, b.Width, b.Height), ia)) { tb.TranslateTransform(x, y); tb.ScaleTransform(s / b.Width, s / b.Height); Win.G.FillPath(tb, Box(x, y, s, s, r)); }
            }
        }
    }
}
