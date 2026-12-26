using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Suttogas
{
    enum Kind { Toggle, Slide, Key, Seg, Tint, Button, Chips }

    class Row
    {
        public string Name, Sub; public Kind Kind;
        public Func<float> Get; public Action<float> Set; public Action Click;
        public float Min, Max, Step; public string Unit = "%"; public string[] Opts, Hints; public Keys.Bind Bind;
        public float Anim, Width = 92;
        public float Share { get { return Kind == Kind.Slide ? (Get() - Min) / (Max - Min) : Get == null ? 0 : Get(); } }
    }

    /// <summary>A beállító app: animált logóval nyit, abból nő ki az ablak.</summary>
    class Studio
    {
        const float WW = 780, HH = 540, M = 18, Side = 208, RowsY = 92, ChipW = 38, Settled = 3.5f;
        float RowH { get { return rows[page].Count > 7 ? 53 : 57; } } // a leghosszabb oldal is elfér
        static readonly string[] Pages = { "Shortcuts", "Appearance", "Pill", "Panel", "Dock", "Bars", "Tools", "Behavior" };
        static readonly string[] Icons = { "\uE765", "\uE790", "\uE7B3", "\uE80A", "\uE90E", "\uE9E9", "\uE90F", "\uE713" };
        const string Word = "Suttogás";

        readonly float S; readonly Rhythm rh; readonly Layer win;
        readonly List<Row>[] rows = new List<Row>[Pages.Length];
        readonly GraphicsPath path = new GraphicsPath(); readonly SolidBrush br = new SolidBrush(Color.White); readonly Pen pen = new Pen(Color.White, 1);
        readonly Font fWord = F("Display Semib", 44), fTitle = F("Display Semib", 24), fRow = F("Text", 14), fBold = F("Text Semibold", 13), fSmall = F("Small", 12), fIcon = new Font("Segoe Fluent Icons", 16, GraphicsUnit.Pixel);
        readonly StringFormat left, center, right;
        readonly float[] grow = new float[Logo.Count], show = new float[Logo.Count], letterX = new float[Word.Length + 1];

        bool open, dirty; float t, vis, pageT = 1; int page, hotRow = -1, hotNav = -1, hotPart = -1; bool hotClose;
        Spring nav; Row slide, capture; bool moving; N.POINT grab; int gx, gy; string note = ""; int noteUntil; bool noteBad;
        public Action Quit, Released;

        static Font F(string s, float px) { return new Font("Segoe UI Variable " + s, px, FontStyle.Regular, GraphicsUnit.Pixel); }

        public Studio(float scale, Rhythm r)
        {
            S = scale; rh = r;
            left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
            center = new StringFormat(left) { Alignment = StringAlignment.Center }; right = new StringFormat(left) { Alignment = StringAlignment.Far };
            win = new Layer("Suttogás Settings", 0x40000, 0, 0, (int)((WW + 2 * M) * S), (int)((HH + 2 * M) * S), false);
            win.Handler = Message;
            IntPtr ic = N.LoadIconW(N.GetModuleHandleW(null), (IntPtr)32512);
            N.PostMessageW(win.Hwnd, 0x80, (IntPtr)1, ic); N.PostMessageW(win.Hwnd, 0x80, IntPtr.Zero, ic);
            for (int i = 0; i < rows.Length; i++) rows[i] = new List<Row>();
        }

        // ---------- sorok felvétele ----------
        public void Toggle(int p, string name, string sub, Func<bool> get, Action<bool> set) { rows[p].Add(new Row { Kind = Kind.Toggle, Name = name, Sub = sub, Get = () => get() ? 1 : 0, Set = v => set(v > 0.5f) }); }
        public void Slide(int p, string name, float min, float max, float step, string unit, Func<float> get, Action<float> set) { rows[p].Add(new Row { Kind = Kind.Slide, Name = name, Min = min, Max = max, Step = step, Unit = unit, Get = get, Set = set }); }
        public void Seg(int p, string name, string[] opts, Func<int> get, Action<int> set) { rows[p].Add(new Row { Kind = Kind.Seg, Name = name, Opts = opts, Get = () => get(), Set = v => set((int)v) }); }
        public void Tint(int p, string name, string sub) { rows[p].Add(new Row { Kind = Kind.Tint, Name = name, Sub = sub }); }
        /// <summary>Egy sorban a panel gombjai: kattintásra ki-be kapcsolnak.</summary>
        public void Chips(int p, string name, string sub, string[] glyphs, string[] names) { rows[p].Add(new Row { Kind = Kind.Chips, Name = name, Sub = sub, Opts = glyphs, Hints = names }); }
        public void Part(int p, string name, string sub, int part) { Toggle(p, name, sub, () => Opt.Has(part), v => Opt.Show(part, v)); }
        public void Button(int p, string name, string label, Action click) { rows[p].Add(new Row { Kind = Kind.Button, Name = name, Opts = new[] { label }, Click = click }); }
        public void Key(int p, Keys.Bind b) { rows[p].Add(new Row { Kind = Kind.Key, Name = b.Name, Bind = b }); }

        // ---------- élet ----------
        public bool IsOpen { get { return open; } }
        public void OpenAt(int p) { if (open) GoTo(p); else page = p; Open(false); }
        public void Open(bool intro)
        {
            if (!open)
            {
                bool fading = vis > 0;
                open = true; t = intro ? 0 : 1.95f; if (!fading) vis = intro ? 1 : 0;
                var a = Desk.WorkArea(); gx = (a.L + a.R - win.W) / 2; gy = (a.T + a.B - win.H) / 2;
                N.SetWindowPos(win.Hwnd, IntPtr.Zero, gx, gy, 0, 0, N.SWP_NOSIZE | 4 | N.SWP_NOACT);
                win.Alloc(); Measure();
                nav.Set(page); pageT = 1; foreach (var l in rows) foreach (var r in l) r.Anim = r.Share;
                Draw(false); N.ShowWindow(win.Hwnd, 5);
            }
            if (N.IsIconic(win.Hwnd)) N.ShowWindow(win.Hwnd, 9);
            // Ha a Windows nem adja át a fókuszt, akkor is kerüljön a többi ablak elé.
            const uint f = N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACT;
            N.SetWindowPos(win.Hwnd, (IntPtr)(-1), 0, 0, 0, 0, f); N.SetWindowPos(win.Hwnd, (IntPtr)(-2), 0, 0, 0, 0, f);
            N.SetForegroundWindow(win.Hwnd); dirty = true;
        }
        public void Close() { if (!open) return; EndCapture(); open = false; dirty = true; }

        void Measure()
        {
            if (letterX[Word.Length] > 0) return;
            win.G.ResetTransform();
            for (int i = 1; i <= Word.Length; i++) letterX[i] = win.G.MeasureString(Word.Substring(0, i), fWord, 2000, left).Width;
        }

        bool Moving { get { if (!nav.Rest || pageT < 1) return true; foreach (var r in rows[page]) if (Math.Abs(r.Share - r.Anim) > 0.004f) return true; return false; } }
        bool Full { get { return dirty || (open ? vis < 1 || t < Settled : vis > 0) || (open && Moving) || (noteUntil != 0 && Environment.TickCount > noteUntil); } }
        /// <param name="music">Zenére a logó is lüktet, de ilyenkor csak azt a kis részt rajzolja újra.</param>
        public bool Busy(bool music) { return Full || (open && music); }

        public void Frame(float dt)
        {
            bool full = Full; dirty = false;
            if (noteUntil != 0 && Environment.TickCount > noteUntil) { noteUntil = 0; note = ""; }
            t += dt; vis = open ? Math.Min(1, vis + dt * 8) : Math.Max(0, vis - dt * 8);
            if (!open && vis <= 0) { N.ShowWindow(win.Hwnd, 0); win.Free(); return; }
            nav.T = page; nav.Step(dt, 380, 32); if (Math.Abs(nav.T - nav.X) < 0.002f && Math.Abs(nav.V) < 0.02f) nav.Set(page);
            pageT = Math.Min(1, pageT + dt * 5);
            float k = 1 - (float)Math.Exp(-dt * 18);
            foreach (var r in rows[page]) { r.Anim += (r.Share - r.Anim) * k; if (Math.Abs(r.Share - r.Anim) <= 0.004f) r.Anim = r.Share; }
            Draw(!full);
        }

        // ---------- egér és billentyűk ----------
        void Say(string s, bool bad) { note = s; noteBad = bad; noteUntil = Environment.TickCount + 5000; dirty = true; }

        void EndCapture() { if (capture == null) return; capture = null; Released(); dirty = true; }

        void Find(IntPtr l, out float mx, out float my)
        {
            mx = N.LoX(l) / S - M; my = N.HiY(l) / S - M;
            hotRow = hotNav = hotPart = -1; hotClose = mx > WW - 52 && mx < WW - 16 && my > 16 && my < 52;
            if (t < 2.85f) { hotClose = false; return; }
            if (mx >= 16 && mx <= Side - 16 && my >= 96) { int n = (int)((my - 96) / 44); if (n < Pages.Length) hotNav = n; return; }
            int r = (int)((my - RowsY) / RowH);
            if (my < RowsY || r >= rows[page].Count || mx < Side + 12 || mx > WW - 20) return;
            hotRow = r; var row = rows[page][r]; float rx = WW - 36;
            if (row.Kind == Kind.Seg) { float w = 78; int i = (int)Math.Floor((mx - (rx - w * row.Opts.Length)) / w); if (i >= 0 && i < row.Opts.Length) hotPart = i; }
            else if (row.Kind == Kind.Tint) { int i = (int)Math.Floor((mx - (rx - 34 * 7 + 3)) / 34); if (i >= 0 && i < 7) hotPart = i; }
            else if (row.Kind == Kind.Chips) { int i = (int)Math.Floor((mx - (rx - ChipW * row.Opts.Length)) / ChipW); if (i >= 0 && i < row.Opts.Length) hotPart = i; }
            else if (row.Kind == Kind.Slide) hotPart = mx > rx - 250 ? 0 : -1;
            else if (row.Kind == Kind.Key || row.Kind == Kind.Button) hotPart = mx > rx - row.Width ? 0 : row.Kind == Kind.Key && row.Bind.Vk != 0 && mx > rx - row.Width - 36 ? 1 : -1; // 1 = törlés
            else hotPart = 0;
        }

        void SlideTo(float mx)
        {
            float f = Math.Max(0, Math.Min(1, (mx - (WW - 36 - 236)) / 180));
            float v = (float)Math.Round((slide.Min + f * (slide.Max - slide.Min)) / slide.Step) * slide.Step;
            if (Math.Abs(v - slide.Get()) > 0.001f) { slide.Set(v); dirty = true; }
        }

        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            float mx, my;
            switch (m)
            {
                case 0x10: Close(); return IntPtr.Zero;
                case 0x6: if (((long)w & 0xFFFF) == 0) EndCapture(); dirty = true; break;
                case 0x200:
                    if (moving)
                    {
                        N.POINT p; N.GetCursorPos(out p);
                        N.SetWindowPos(h, IntPtr.Zero, gx + p.X - grab.X, gy + p.Y - grab.Y, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4);
                        return IntPtr.Zero;
                    }
                    int a = hotRow, b = hotNav, c = hotPart; bool d = hotClose;
                    if (slide != null) { SlideTo(N.LoX(l) / S - M); return IntPtr.Zero; }
                    Find(l, out mx, out my);
                    if (a != hotRow || b != hotNav || c != hotPart || d != hotClose) dirty = true;
                    var tr = new N.TRACK { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(N.TRACK)), flags = 2, h = h }; N.TrackMouseEvent(ref tr);
                    return IntPtr.Zero;
                case 0x2A3: hotRow = hotNav = hotPart = -1; hotClose = false; dirty = true; return IntPtr.Zero;
                case 0x201:
                    if (t < 1.95f) { t = 1.95f; return IntPtr.Zero; } // kattintás átugorja az intrót
                    Find(l, out mx, out my); EndCapture();
                    if (hotRow >= 0 && hotPart >= 0 && rows[page][hotRow].Kind == Kind.Slide) { slide = rows[page][hotRow]; N.SetCapture(h); SlideTo(mx); }
                    else if (hotNav < 0 && !hotClose && (hotRow < 0 || hotPart < 0)) { moving = true; N.GetCursorPos(out grab); N.SetCapture(h); }
                    return IntPtr.Zero;
                case 0x215: Release(h); return IntPtr.Zero;
                case 0x202:
                    if (moving || slide != null) { Release(h); N.ReleaseCapture(); return IntPtr.Zero; }
                    Find(l, out mx, out my); Click(); return IntPtr.Zero;
                case 0x100:
                case 0x104:
                    if (capture != null) { Grab((int)w); return IntPtr.Zero; }
                    if ((int)w == 27) { Close(); return IntPtr.Zero; }
                    if ((int)w == 40 || (int)w == 38) { GoTo((page + ((int)w == 40 ? 1 : Pages.Length - 1)) % Pages.Length); return IntPtr.Zero; }
                    break;
                case 0x207: if (capture != null) Grab(4); return IntPtr.Zero;
                case 0x20B: if (capture != null) Grab(4 + (int)(((long)w >> 16) & 0xFFFF)); return (IntPtr)1;
                case 0x101: case 0x105: if (capture != null) { if ((int)w == 0x2C) Grab(0x2C); // a Print Screen csak felengedéskor jelentkezik
                        dirty = true; return IntPtr.Zero; } break;
                case 0x102: case 0x106: if (capture != null) return IntPtr.Zero; break;
            }
            return N.DefWindowProcW(h, m, w, l);
        }

        void Release(IntPtr h)
        {
            if (moving) { N.RECT r; N.GetWindowRect(h, out r); gx = r.L; gy = r.T; }
            moving = false; slide = null; dirty = true;
        }
        void GoTo(int p) { if (p == page) return; EndCapture(); page = p; pageT = 0; hotRow = hotPart = -1; note = ""; foreach (var r in rows[p]) r.Anim = r.Share; dirty = true; }

        void Click()
        {
            dirty = true;
            if (hotClose) { Close(); return; }
            if (hotNav >= 0) { GoTo(hotNav); return; }
            if (hotRow < 0 || hotPart < 0) return;
            var r = rows[page][hotRow];
            if (r.Kind == Kind.Toggle) r.Set(r.Get() > 0.5f ? 0 : 1);
            else if (r.Kind == Kind.Seg) r.Set(hotPart);
            else if (r.Kind == Kind.Tint) { Opt.Tint = hotPart - 1; Cfg.Set("szin", Opt.Tint); }
            else if (r.Kind == Kind.Chips) Opt.Show(hotPart, !Opt.Has(hotPart));
            else if (r.Kind == Kind.Button) r.Click();
            else if (r.Kind == Kind.Key && hotPart == 1) { Keys.Unregister(); Keys.Assign(r.Bind, 0, 0); Released(); hotPart = -1; Say(r.Bind.Name + ": shortcut removed", false); }
            else if (r.Kind == Kind.Key) { Keys.Unregister(); capture = r; note = ""; }
        }

        void Grab(int vk)
        {
            dirty = true;
            if (Keys.IsMod(vk)) return;
            int mod = Keys.Mods();
            if (vk == 27 && mod == 0) { EndCapture(); return; }
            var b = capture.Bind; string err = Keys.Assign(b, mod, vk);
            if (err != "") { Say(err, true); return; } // marad figyelő módban, lehet másikat próbálni
            string key = Keys.Label(b.Mod, b.Vk);
            Say(Keys.Everyday(mod, vk) ? key + " is set. Other apps won't receive it while Suttogás is running." : b.Name + ": " + key, false);
            EndCapture();
        }

        // ---------- rajz ----------
        static float C01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static float Mix(float a, float b, float k) { return a + (b - a) * k; }
        static float InOut(float v) { v = C01(v); return v < 0.5f ? 8 * v * v * v * v : 1 - (float)Math.Pow(-2 * v + 2, 4) / 2; }
        static float Back(float v) { v = C01(v); float c = 1.4f; return 1 + (c + 1) * (float)Math.Pow(v - 1, 3) + c * (float)Math.Pow(v - 1, 2); }
        SolidBrush Ink(float a, Color c) { br.Color = Color.FromArgb((int)(255 * C01(a)), c); return br; }
        void Str(string s, Font f, float a, Color c, float x, float y, float w, float h, StringFormat fmt) { if (a > 0.01f) win.G.DrawString(s, f, Ink(a, c), new RectangleF(x, y, w, h), fmt); }
        void Box(float x, float y, float w, float h, float r)
        {
            r = Math.Max(0.1f, Math.Min(r, Math.Min(w, h) / 2)); float d = r * 2; path.Reset();
            path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90); path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90); path.CloseFigure();
        }

        static readonly Color Ground = Color.FromArgb(16, 16, 19);

        void Draw(bool logoOnly)
        {
            var g = win.G; g.ResetTransform(); g.ResetClip(); g.ScaleTransform(S, S); g.TranslateTransform(M, M);
            float a = InOut((t - 0.95f) / 0.6f), b = InOut((t - 2.1f) / 0.7f), word = letterX[Word.Length], mid = 46 + 72 + 26 + word + 46;
            if (logoOnly)
            {
                g.SetClip(new RectangleF(22, 22, 40, 40)); g.FillRectangle(Ink(1, Ground), 20, 20, 44, 44);
            }
            else
            {
                g.Clear(Color.Transparent);
                float pop = Back(t / 0.45f), w = Math.Max(4, Mix(Mix(140 * pop, mid, a), WW, b)), h = Math.Max(4, Mix(140 * pop, HH, b)), r = Mix(44, 28, b);
                float x = (WW - w) / 2, y = (HH - h) / 2;
                for (int i = 14; i >= 1; i--) { Box(x - i, y - i + 4, w + 2 * i, h + 2 * i, r + i); pen.Width = 1.3f; pen.Color = Color.FromArgb((int)(1.1f * (15 - i)), 0, 0, 0); g.DrawPath(pen, path); }
                Box(x, y, w, h, r); g.FillPath(Ink(1, Ground), path); g.SetClip(path);
                Box(x + 0.5f, y + 0.5f, w - 1, h - 1, r); pen.Width = 1; pen.Color = Color.FromArgb(30, 255, 255, 255); g.DrawPath(pen, path);
            }

            // Logó: pontból nőnek ki a csíkok, hullám fut végig rajtuk, aztán a sarokba úszik.
            for (int i = 0; i < Logo.Count; i++)
            {
                show[i] = C01((t - 0.2f - i * 0.075f) / 0.16f);
                float wave = (float)Math.Sin(t * 8 - i * 0.95f) * 0.2f * C01((t - 0.9f) / 0.3f) * C01((2.3f - t) / 0.4f);
                grow[i] = Back((t - 0.3f - i * 0.075f) / 0.55f) + wave + (t > 2.8f ? rh.At(i / 5f) * 0.22f - (rh.Resting ? 0 : 0.1f) : 0);
            }
            float ls = Mix(72, 30, b), lx = Mix(Mix((WW - 72) / 2, (WW - mid) / 2 + 46, a), 27, b), ly = Mix((HH - 72) / 2, 27, b);
            Logo.Draw(g, lx, ly, ls, rh.Accent, grow, show);
            if (logoOnly) { win.Present((byte)(255 * vis)); return; }

            float ws = Mix(1, 20f / 44f, b), wx = lx + ls + Mix(26, 12, b), wy = ly + ls / 2;
            var st = g.Save(); g.TranslateTransform(wx, wy); g.ScaleTransform(ws, ws);
            for (int i = 0; i < Word.Length; i++)
            {
                float k = C01((t - 1.2f - i * 0.05f) / 0.35f); k = 1 - (1 - k) * (1 - k);
                Str(Word.Substring(i, 1), fWord, k, Color.White, letterX[i] + (1 - k) * 16, -40, 80, 80, left);
            }
            g.Restore(st);
            float ca = C01((t - 2.64f) / 0.4f);
            if (ca > 0) Content(ca);
            win.Present((byte)(255 * vis));
        }

        float Step(int i) { float k = C01((t - 2.66f - i * 0.045f) / 0.4f); return 1 - (1 - k) * (1 - k); }

        void Content(float ca)
        {
            var g = win.G; var white = Color.White;
            pen.Width = 1; pen.Color = Color.FromArgb((int)(ca * 20), 255, 255, 255); g.DrawLine(pen, Side, 28, Side, HH - 28);
            Box(16, 96 + nav.X * 44, Side - 32, 40, 13); g.FillPath(Ink(ca * 0.1f, white), path);
            for (int i = 0; i < Pages.Length; i++)
            {
                float k = Step(i), on = C01(1 - Math.Abs(nav.X - i)), y = 96 + i * 44;
                Str(Icons[i], fIcon, k * Mix(0.6f, 1, on), on > 0.5f ? rh.Accent : white, 26 - (1 - k) * 10, y, 24, 40, center);
                Str(Pages[i], fRow, k * Mix(hotNav == i ? 0.9f : 0.65f, 1, on), white, 60 - (1 - k) * 10, y, 130, 40, left);
            }
            Str("2.0", fSmall, ca * 0.4f, white, 28, HH - 44, 60, 18, left);
            if (hotClose) { g.FillEllipse(Ink(0.12f, white), WW - 51, 17, 34, 34); }
            Str("\uE8BB", fIcon, ca * (hotClose ? 1 : 0.6f), white, WW - 52, 16, 36, 36, center);

            float p = 1 - (1 - pageT) * (1 - pageT), dx = (1 - p) * 14;
            Str(Pages[page], fTitle, ca * p, white, Side + 28 + dx, 28, 300, 40, left);
            for (int i = 0; i < rows[page].Count; i++) DrawRow(rows[page][i], i, Step(i + 1) * p, RowsY + i * RowH + (1 - Step(i + 1)) * 12, dx);

            string foot = capture != null && note == "" ? "Press any key, combination or mouse button. Esc to cancel." : note != "" ? note : hotRow >= 0 && hotPart >= 0 && rows[page][hotRow].Kind == Kind.Chips ? rows[page][hotRow].Hints[hotPart] + (Opt.Has(hotPart) ? ": click to hide" : ": click to show") : page == 0 ? hotRow >= 0 && hotPart == 1 ? "Remove this shortcut" : "Click a shortcut, then press any key or mouse button." : "";
            Str(foot, fSmall, ca * p * (note != "" ? 1 : 0.6f), note != "" && noteBad ? Color.FromArgb(255, 150, 138) : white, Side + 28, HH - 44, WW - Side - 60, 18, left);
        }

        void DrawRow(Row r, int i, float a, float y, float dx)
        {
            if (a < 0.01f) return;
            var g = win.G; var white = Color.White; float rx = WW - 36 + dx, cy = y + RowH / 2; bool hot = hotRow == i && hotPart >= 0; var dark = Ground;
            if (i > 0) { pen.Color = Color.FromArgb((int)(a * 14), 255, 255, 255); g.DrawLine(pen, Side + 28 + dx, y, rx, y); }
            float nw = r.Kind == Kind.Toggle ? 420 : 250;
            if (r.Sub == null) Str(r.Name, fRow, a, white, Side + 28 + dx, y, nw + 40, RowH, left);
            else { Str(r.Name, fRow, a, white, Side + 28 + dx, y + 9, nw + 40, 20, left); Str(r.Sub, fSmall, a * 0.55f, white, Side + 28 + dx, y + 30, nw, 17, left); }

            switch (r.Kind)
            {
                case Kind.Toggle:
                    Box(rx - 44, cy - 13, 44, 26, 13); g.FillPath(Ink(a * (hot ? 0.24f : 0.17f), white), path); g.FillPath(Ink(a * r.Anim, rh.Accent), path);
                    float kx = Mix(rx - 40, rx - 22, r.Anim); g.FillEllipse(Ink(a, r.Anim > 0.5f ? dark : white), kx, cy - 9, 18, 18);
                    break;
                case Kind.Slide:
                    float x0 = rx - 236, len = 180;
                    Box(x0, cy - 2.5f, len, 5, 2.5f); g.FillPath(Ink(a * 0.17f, white), path);
                    Box(x0, cy - 2.5f, Math.Max(5, len * r.Anim), 5, 2.5f); g.FillPath(Ink(a, rh.Accent), path);
                    float kr = slide == r ? 10 : hot ? 9 : 8; g.FillEllipse(Ink(a, white), x0 + len * r.Anim - kr, cy - kr, kr * 2, kr * 2);
                    Str(Math.Round(r.Get()) + r.Unit, fBold, a * 0.85f, white, rx - 60, y, 60, RowH, right);
                    break;
                case Kind.Seg:
                    float sw = 78, sx = rx - sw * r.Opts.Length;
                    Box(sx - 3, cy - 18, sw * r.Opts.Length + 6, 36, 13); g.FillPath(Ink(a * 0.08f, white), path);
                    Box(sx + r.Anim * sw, cy - 15, sw, 30, 10); g.FillPath(Ink(a, rh.Accent), path);
                    for (int k = 0; k < r.Opts.Length; k++) { bool on = Math.Abs(r.Anim - k) < 0.5f; Str(r.Opts[k], fBold, a * (on || (hot && hotPart == k) ? 1 : 0.7f), on ? dark : white, sx + k * sw, cy - 15, sw, 30, center); }
                    break;
                case Kind.Chips:
                    for (int k = 0; k < r.Opts.Length; k++)
                    {
                        float cx = rx - ChipW * r.Opts.Length + k * ChipW + 4; bool on = Opt.Has(k), over = hot && hotPart == k;
                        Box(cx, cy - 17, 34, 34, 11); g.FillPath(on ? Ink(a * (over ? 1 : 0.9f), rh.Accent) : Ink(a * (over ? 0.16f : 0.07f), white), path);
                        Str(r.Opts[k], fIcon, a * (on ? 1 : 0.45f), on ? dark : white, cx, cy - 17, 34, 34, center);
                    }
                    break;
                case Kind.Tint:
                    for (int k = 0; k < 7; k++)
                    {
                        float cx = rx - 34 * 7 + 3 + k * 34 + 17; bool on = Opt.Tint == k - 1; float rr = hot && hotPart == k ? 12 : 11;
                        if (k == 0) { Box(cx - rr, cy - rr, rr * 2, rr * 2, 6); g.FillPath(Ink(a * 0.2f, white), path); Str("\uE8D6", fSmallIcon, a, white, cx - rr, cy - rr, rr * 2, rr * 2, center); }
                        else g.FillEllipse(Ink(a, Opt.Colors[k - 1]), cx - rr, cy - rr, rr * 2, rr * 2);
                        if (on) { pen.Width = 1.8f; pen.Color = Color.FromArgb((int)(a * 255), 255, 255, 255); if (k == 0) { Box(cx - 14.5f, cy - 14.5f, 29, 29, 9); g.DrawPath(pen, path); } else g.DrawEllipse(pen, cx - 14.5f, cy - 14.5f, 29, 29); pen.Width = 1; }
                    }
                    break;
                case Kind.Button:
                case Kind.Key:
                    bool cap = capture == r; string s = r.Kind == Kind.Button ? r.Opts[0] : cap ? (Keys.Mods() != 0 ? Keys.Label(Keys.Mods(), 0) + "+…" : "Press keys…") : r.Bind.Vk == 0 ? "None" : Keys.Label(r.Bind.Mod, r.Bind.Vk);
                    float bw = Math.Max(92, g.MeasureString(s, fBold, 400, left).Width + 32); r.Width = bw; Box(rx - bw, cy - 17, bw, 34, 11);
                    g.FillPath(cap ? Ink(a, rh.Accent) : Ink(a * (hot && hotPart == 0 ? 0.19f : 0.1f), white), path);
                    bool taken = r.Kind == Kind.Key && r.Bind.Taken && !cap;
                    Str(s, fBold, a * (r.Kind == Kind.Key && r.Bind.Vk == 0 && !cap ? 0.55f : 1), cap ? dark : taken ? Color.FromArgb(255, 150, 138) : white, rx - bw, cy - 17, bw, 34, center);
                    if (r.Kind == Kind.Key && r.Bind.Vk != 0 && !cap && hotRow == i)
                    {
                        if (hotPart == 1) g.FillEllipse(Ink(a * 0.13f, white), rx - bw - 33, cy - 14, 28, 28);
                        Str("\uE8BB", fSmallIcon, a * (hotPart == 1 ? 1 : 0.55f), white, rx - bw - 33, cy - 14, 28, 28, center);
                    }
                    else if (taken) Str("In use", fSmall, a * 0.9f, Color.FromArgb(255, 150, 138), rx - bw - 80, cy - 17, 70, 34, right);
                    break;
            }
        }
        readonly Font fSmallIcon = new Font("Segoe Fluent Icons", 12, GraphicsUnit.Pixel);
    }
}
