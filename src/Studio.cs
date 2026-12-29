using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Suttogas
{
    enum Kind { Toggle, Slide, Key, Seg, Tint, Button, Chips }

    class Row
    {
        public string Name, Sub, Head; public Kind Kind; // Head: innen új kártya kezdődik, ezzel a címmel
        public Func<string> Value; public Func<float> Get; public Action<float> Set; public Action Click;
        public float Min, Max, Step; public string Unit = "%"; public string[] Opts; public Keys.Bind Bind; public List<Tool> Tools;
        public float Anim, Y; public float High { get { return Kind == Kind.Chips ? 58 + (Tools.Count + 6) / 7 * 62 : Sub != null ? 58 : 50; } }
        public float Share { get { return Kind == Kind.Slide ? (Get() - Min) / (Max - Min) : Get == null ? 0 : Get(); } }
    }

    /// <summary>A beállító app: animált logóval nyit, abból nő ki az üvegablak. A sorok kártyákba rendezve, görgethetők.</summary>
    class Studio
    {
        const float WW = 820, HH = 580, M = 24, Side = 204, Top = 84, Left = Side + 14, Right = WW - 22, Bottom = HH - 42, Settled = 3.5f; const int IdClose = 1, IdBug = 2, IdNav = 10, IdPart = 1000;
        static readonly string[] Pages = { "General", "Pill", "Panel", "Dock", "Music", "Tools", "Shortcuts" };
        static readonly string[] Icons = { "\uE713", "\uE7B3", "\uE80A", "\uE90E", "\uE8D6", "\uE90F", "\uE765" };
        const string Word = "Suttogás"; public const int General = 0, Pill = 1, Panel = 2, DockPage = 3, Music = 4, ToolPage = 5, Shortcuts = 6;

        readonly float S; readonly Rhythm rh; readonly Layer win; readonly Ink ink; readonly List<Row>[] rows = new List<Row>[Pages.Length]; string head;
        readonly Font fWord = Ui.F("Display Semib", 44); static readonly StringFormat plain = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
        readonly float[] grow = new float[Logo.Count], show = new float[Logo.Count], letterX = new float[Word.Length + 1];
        bool open, dirty; float t, vis, pageT = 1, tall; int page; Spring nav, scroll; Row slide, capture; int slideId; bool moving, pressed; int pressId; N.POINT grab; int gx, gy; string note = ""; int noteUntil; bool noteBad; Bitmap corner;
        public Action Quit, Released; public Func<string, bool> Copy; public Func<Tool, bool> IsPinned, Pin;

        public Studio(float scale, Rhythm r)
        {
            S = scale; rh = r; win = new Layer("Suttogás Settings", 0x40000, 0, 0, (int)((WW + 2 * M) * S), (int)((HH + 2 * M) * S), false, true); win.Handler = Message; ink = new Ink(win, S);
            IntPtr ic = N.LoadIconW(N.GetModuleHandleW(null), (IntPtr)32512); N.PostMessageW(win.Hwnd, 0x80, (IntPtr)1, ic); N.PostMessageW(win.Hwnd, 0x80, IntPtr.Zero, ic);
            for (int i = 0; i < rows.Length; i++) rows[i] = new List<Row>();
        }

        // ---------- sorok felvétele ----------
        void Add(int p, Row r) { r.Head = head; head = null; rows[p].Add(r); }
        /// <summary>A következő sor új kártyát kezd.</summary>
        public void Group(string title) { head = title; }
        public void Toggle(int p, string name, string sub, Func<bool> get, Action<bool> set) { Add(p, new Row { Kind = Kind.Toggle, Name = name, Sub = sub, Get = () => get() ? 1 : 0, Set = v => set(v > 0.5f) }); }
        public void Slide(int p, string name, float min, float max, float step, string unit, Func<float> get, Action<float> set) { Add(p, new Row { Kind = Kind.Slide, Name = name, Min = min, Max = max, Step = step, Unit = unit, Get = get, Set = set }); }
        public void Seg(int p, string name, string sub, string[] opts, Func<int> get, Action<int> set) { Add(p, new Row { Kind = Kind.Seg, Name = name, Sub = sub, Opts = opts, Get = () => get(), Set = v => set((int)v) }); }
        public void Tint(int p, string name, string sub) { Add(p, new Row { Kind = Kind.Tint, Name = name, Sub = sub }); }
        /// <summary>Az eszközök rácsa: kattintásra a panel főoldalára kerülnek, vagy lekerülnek onnan.</summary>
        public void Chips(int p, string name, string sub, List<Tool> tools) { Add(p, new Row { Kind = Kind.Chips, Name = name, Sub = sub, Tools = tools }); }
        public void Part(int p, string name, string sub, int part) { Toggle(p, name, sub, () => Opt.Has(part), v => Opt.Show(part, v)); }
        public void Button(int p, string name, string sub, string label, Action click) { Add(p, new Row { Kind = Kind.Button, Name = name, Sub = sub, Opts = new[] { label }, Click = click }); }
        /// <summary>Gomb, ami a mostani értékét mutatja, és listát nyit.</summary>
        public void Choice(int p, string name, string sub, Func<string> value, Action click) { Add(p, new Row { Kind = Kind.Button, Name = name, Sub = sub, Value = value, Click = click }); }
        /// <summary>A nyelvek listája, mindegyik a saját nevén. Váltás után minden azonnal az új nyelven jelenik meg.</summary>
        public void Languages()
        {
            IntPtr m = N.CreatePopupMenu(); for (int i = 0; i < L.Names.Length; i++) N.AppendMenuW(m, i == L.Now ? 8u : 0, (IntPtr)(i + 1), L.Names[i]);
            var z = Zone(Languages); N.RECT w; N.GetWindowRect(win.Hwnd, out w); int c = N.TrackPopupMenu(m, 0x100 | 0x8, w.L + (int)(z.Right * S), w.T + (int)((z.Bottom + 6) * S), 0, win.Hwnd, IntPtr.Zero);
            N.DestroyMenu(m); if (c > 0) { L.Set(c - 1); Program.Repaint(); }
        }
        /// <summary>Hibajelentés: levelezőben vagy Gmailben nyit egy kitöltött levelet, vagy csak a címet másolja ki.</summary>
        void Bug()
        {
            IntPtr m = N.CreatePopupMenu(); N.AppendMenuW(m, 0, (IntPtr)1, L.T("Write in your email app")); N.AppendMenuW(m, 0, (IntPtr)2, L.T("Write in Gmail")); N.AppendMenuW(m, 0, (IntPtr)3, L.T("Copy the email address"));
            N.RECT w; N.GetWindowRect(win.Hwnd, out w); int c = N.TrackPopupMenu(m, 0x100 | 0x20, w.L + (int)((M + 14) * S), w.T + (int)((M + HH - 86) * S), 0, win.Hwnd, IntPtr.Zero); N.DestroyMenu(m); // 0x20: a menü alja kerül ide
            if (c == 3 ? Copy(Report.To) : c > 0 && !(c == 1 ? Report.Mail() : Report.Gmail())) Say(L.F(c == 3 ? "Copied: {0}" : "It couldn't be opened. Write to {0}", Report.To), c != 3);
        }
        RectangleF Zone(Action click) { for (int i = 0; i < rows[page].Count; i++) if (rows[page][i].Click == click) return ink.Where(IdPart + i * 40); return RectangleF.Empty; }
        public void Key(int p, Keys.Bind b) { Add(p, new Row { Kind = Kind.Key, Name = b.Key, Bind = b }); }

        // ---------- élet ----------
        public bool IsOpen { get { return open; } } public bool Listening { get { return capture != null; } } // éppen új gyorsbillentyűre vár
        public void OpenAt(int p) { if (open) GoTo(p); else page = p; Open(false); }
        public void Open(bool intro)
        {
            if (!open)
            {
                bool fading = vis > 0; open = true; t = intro ? 0 : Settled; if (!fading) vis = intro ? 1 : 0;
                var a = Desk.WorkArea(); gx = (a.L + a.R - win.W) / 2; gy = (a.T + a.B - win.H) / 2; N.SetWindowPos(win.Hwnd, IntPtr.Zero, gx, gy, 0, 0, N.SWP_NOSIZE | 4 | N.SWP_NOACT);
                win.Alloc(); Measure(); nav.Set(page); scroll.Set(0); pageT = 1; foreach (var l in rows) foreach (var r in l) r.Anim = r.Share; Layout();
                Draw(false); N.ShowWindow(win.Hwnd, 5);
            }
            if (N.IsIconic(win.Hwnd)) N.ShowWindow(win.Hwnd, 9);
            const uint f = N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACT; // ha a Windows nem adja át a fókuszt, akkor is kerüljön a többi ablak elé
            N.SetWindowPos(win.Hwnd, (IntPtr)(-1), 0, 0, 0, 0, f); N.SetWindowPos(win.Hwnd, (IntPtr)(-2), 0, 0, 0, 0, f); N.SetForegroundWindow(win.Hwnd); dirty = true;
        }
        public void Close() { if (!open) return; EndCapture(); open = false; dirty = true; }
        public void Touch() { dirty = true; }

        void Measure() { if (letterX[Word.Length] > 0) return; win.G.ResetTransform(); for (int i = 1; i <= Word.Length; i++) letterX[i] = win.G.MeasureString(Word.Substring(0, i), fWord, 2000, plain).Width; }
        void Layout() { float y = 0; for (int i = 0; i < rows[page].Count; i++) { var r = rows[page][i]; if (r.Head != null || i == 0) y += (i == 0 ? 0 : 14) + (string.IsNullOrEmpty(r.Head) ? 0 : 28); r.Y = y; y += r.High; } tall = y + 10; }
        float Down { get { return Math.Max(0, tall - (Bottom - Top)); } }

        bool Moving { get { if (!nav.Rest || !scroll.Rest || pageT < 1 || ink.Warm) return true; foreach (var r in rows[page]) if (Math.Abs(r.Share - r.Anim) > 0.004f) return true; return false; } }
        bool Full { get { return dirty || (open ? vis < 1 || t < Settled : vis > 0) || (open && Moving) || (noteUntil != 0 && Environment.TickCount > noteUntil); } }
        /// <param name="music">Zenére a logó is lüktet, de ilyenkor csak azt a kis részt rajzolja újra.</param>
        public bool Busy(bool music) { return Full || (open && music); }

        public void Frame(float dt)
        {
            bool full = Full; dirty = false; if (noteUntil != 0 && Environment.TickCount > noteUntil) { noteUntil = 0; note = ""; }
            t += dt; vis = open ? Math.Min(1, vis + dt * 6) : Math.Max(0, vis - dt * 8);
            if (!open && vis <= 0) { N.ShowWindow(win.Hwnd, 0); win.Free(); ink.Free(); if (corner != null) { corner.Dispose(); corner = null; } return; }
            nav.T = page; nav.Step(dt, 380, 32); if (Math.Abs(nav.T - nav.X) < 0.002f && Math.Abs(nav.V) < 0.02f) nav.Set(page); scroll.T = Math.Max(0, Math.Min(Down, scroll.T)); scroll.Step(dt, 260, 32); if (scroll.Rest) scroll.Set(scroll.T);
            pageT = Math.Min(1, pageT + dt * 5); ink.Step(dt); float k = 1 - (float)Math.Exp(-dt * 18);
            foreach (var r in rows[page]) { r.Anim += (r.Share - r.Anim) * k; if (Math.Abs(r.Share - r.Anim) <= 0.004f) r.Anim = r.Share; }
            Draw(!full);
        }

        // ---------- egér és billentyűk ----------
        void Say(string s, bool bad) { note = s; noteBad = bad; noteUntil = Environment.TickCount + 5000; dirty = true; }
        void EndCapture() { if (capture == null) return; capture = null; Released(); dirty = true; }
        Row RowOf(int id, out int part) { id -= IdPart; part = id % 40; int i = id / 40; return id < 0 || i >= rows[page].Count ? null : rows[page][i]; }

        void SlideTo(IntPtr l)
        {
            var r = ink.Where(slideId); if (r.Width < 1) return; float f = Ui.C01((N.LoX(l) / S - r.X) / r.Width), v = (float)Math.Round((slide.Min + f * (slide.Max - slide.Min)) / slide.Step) * slide.Step;
            if (Math.Abs(v - slide.Get()) > 0.001f) { slide.Set(v); dirty = true; }
        }

        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            int part;
            switch (m)
            {
                case 0x10: Close(); return IntPtr.Zero;
                case 0x6: if (((long)w & 0xFFFF) == 0) EndCapture(); dirty = true; break;
                case 0x200:
                    if (moving) { N.POINT p; N.GetCursorPos(out p); N.SetWindowPos(h, IntPtr.Zero, gx + p.X - grab.X, gy + p.Y - grab.Y, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4); return IntPtr.Zero; }
                    if (slide != null) { SlideTo(l); return IntPtr.Zero; }
                    if (ink.Point(t < 2.85f ? -1 : ink.At(l))) dirty = true;
                    var tr = new N.TRACK { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(N.TRACK)), flags = 2, h = h }; N.TrackMouseEvent(ref tr); return IntPtr.Zero;
                case 0x2A3: if (ink.Point(-1)) dirty = true; return IntPtr.Zero;
                case 0x20A: scroll.T = Math.Max(0, Math.Min(Down, scroll.T - (short)(((long)w >> 16) & 0xFFFF) * .7f)); dirty = true; return IntPtr.Zero;
                case 0x201:
                {
                    if (t < 1.95f) { t = 1.95f; return IntPtr.Zero; } // kattintás átugorja az intrót
                    int id = t < 2.85f ? -1 : ink.At(l); EndCapture(); pressed = true; pressId = id; var r = RowOf(id, out part);
                    if (r != null && r.Kind == Kind.Slide) { slide = r; slideId = id; N.SetCapture(h); SlideTo(l); } else if (id < 0) { moving = true; N.GetCursorPos(out grab); N.SetCapture(h); } return IntPtr.Zero;
                }
                case 0x215: Release(h); return IntPtr.Zero;
                case 0x202:
                    if (moving || slide != null) { Release(h); N.ReleaseCapture(); return IntPtr.Zero; }
                    if (pressed && t >= 2.85f && ink.At(l) == pressId) Click(pressId); pressed = false; return IntPtr.Zero;
                case 0x100: case 0x104:
                    if (capture != null) { Grab((int)w); return IntPtr.Zero; }
                    if ((int)w == 27) { Close(); return IntPtr.Zero; }
                    if ((int)w == 40 || (int)w == 38) { GoTo((page + ((int)w == 40 ? 1 : Pages.Length - 1)) % Pages.Length); return IntPtr.Zero; }
                    break;
                case 0x207: if (capture != null) Grab(4); return IntPtr.Zero;
                case 0x20B: if (capture != null) Grab(4 + (int)(((long)w >> 16) & 0xFFFF)); return (IntPtr)1;
                case 0x101: case 0x105: if (capture != null) { if ((int)w == 0x2C) Grab(0x2C); dirty = true; return IntPtr.Zero; } break; // a Print Screen csak felengedéskor jelentkezik
                case 0x102: case 0x106: if (capture != null) return IntPtr.Zero; break;
            }
            return N.DefWindowProcW(h, m, w, l);
        }
        void Release(IntPtr h) { if (moving) { N.RECT r; N.GetWindowRect(h, out r); gx = r.L; gy = r.T; } moving = pressed = false; slide = null; dirty = true; }
        void GoTo(int p) { if (p == page) return; EndCapture(); page = p; pageT = 0; scroll.Set(0); note = ""; foreach (var r in rows[p]) r.Anim = r.Share; Layout(); dirty = true; }

        void Click(int id)
        {
            dirty = true; if (id == IdClose) { Close(); return; } if (id == IdBug) { Bug(); return; } if (id >= IdNav && id < IdNav + Pages.Length) { GoTo(id - IdNav); return; }
            int part; var r = RowOf(id, out part); if (r == null) return;
            if (r.Kind == Kind.Toggle) r.Set(r.Get() > 0.5f ? 0 : 1);
            else if (r.Kind == Kind.Seg) r.Set(part);
            else if (r.Kind == Kind.Tint) { Opt.Tint = part - 1; Cfg.Set("szin", Opt.Tint); }
            else if (r.Kind == Kind.Chips) { if (!Pin(r.Tools[part])) Say(L.T("Three fit on the first page. Take one off first."), true); }
            else if (r.Kind == Kind.Button) r.Click();
            else if (part == 2) return;
            else if (part == 1) { Keys.Unregister(); Keys.Assign(r.Bind, 0, 0); Released(); Say(L.F("{0}: shortcut removed", r.Bind.Name), false); }
            else { Keys.Unregister(); capture = r; note = ""; }
        }

        void Grab(int vk)
        {
            dirty = true; if (Keys.IsMod(vk)) return; int mod = Keys.Mods(); if (vk == 27 && mod == 0) { EndCapture(); return; }
            var b = capture.Bind; string err = Keys.Assign(b, mod, vk); if (err != "") { Say(err, true); return; } // marad figyelő módban, lehet másikat próbálni
            string key = Keys.Label(b.Mod, b.Vk); Say(Keys.Everyday(mod, vk) ? L.F("{0} is set. Other apps won't receive it while Suttogás is running.", key) : b.Name + ": " + key, false); EndCapture();
        }

        // ---------- rajz ----------
        static float InOut(float v) { v = Ui.C01(v); return v < 0.5f ? 8 * v * v * v * v : 1 - (float)Math.Pow(-2 * v + 2, 4) / 2; }
        static float Back(float v) { v = Ui.C01(v); float c = 1.4f; return 1 + (c + 1) * (float)Math.Pow(v - 1, 3) + c * (float)Math.Pow(v - 1, 2); }

        void Draw(bool logoOnly)
        {
            var g = win.G; float a = InOut((t - 0.95f) / 0.6f), b = InOut((t - 2.1f) / 0.7f), word = letterX[Word.Length], mid = 46 + 72 + 26 + word + 46; int cx0 = (int)((M + 20) * S), cw = (int)(46 * S);
            if (logoOnly && corner != null)
            {
                // Csak a logó mozog: alóla visszakerül az eltett háttér, a többi kép érintetlen marad.
                g.ResetTransform(); g.ResetClip(); g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(corner, cx0, cx0); g.CompositingMode = CompositingMode.SourceOver; g.ScaleTransform(S, S); g.TranslateTransform(M, M);
            }
            else
            {
                logoOnly = false; ink.Begin(); ink.Shift(M, M); float pop = Back(t / 0.45f), w = Math.Max(4, Ui.Mix(Ui.Mix(140 * pop, mid, a), WW, b)), h = Math.Max(4, Ui.Mix(140 * pop, HH, b)), r = Ui.Mix(44, 28, b);
                ink.Glass((WW - w) / 2, (HH - h) / 2, w, h, r, 1, .35f, 1.5f);
                if (b >= 1) { if (corner == null) corner = new Bitmap(cw, cw, PixelFormat.Format32bppPArgb); g.Flush(); using (var c = Graphics.FromImage(corner)) { c.CompositingMode = CompositingMode.SourceCopy; win.Copy(c, cx0, cx0, cw, cw); } }
            }
            // Logó: pontból nőnek ki a csíkok, hullám fut végig rajtuk, aztán a sarokba úszik.
            for (int i = 0; i < Logo.Count; i++)
            {
                show[i] = Ui.C01((t - 0.2f - i * 0.075f) / 0.16f); float wave = (float)Math.Sin(t * 8 - i * 0.95f) * 0.2f * Ui.C01((t - 0.9f) / 0.3f) * Ui.C01((2.3f - t) / 0.4f);
                grow[i] = Back((t - 0.3f - i * 0.075f) / 0.55f) + wave + (t > 2.8f ? rh.At(i / 5f) * 0.22f - (rh.Resting ? 0 : 0.1f) : 0);
            }
            float ls = Ui.Mix(72, 28, b), lx = Ui.Mix(Ui.Mix((WW - 72) / 2, (WW - mid) / 2 + 46, a), 28, b), ly = Ui.Mix((HH - 72) / 2, 28, b); Logo.Draw(g, lx, ly, ls, Ui.Tone(rh.Accent), grow, show);
            if (logoOnly) { win.Present((byte)(255 * vis)); return; }

            float ws = Ui.Mix(1, 18f / 44f, b), wx = lx + ls + Ui.Mix(26, 12, b), wy = ly + ls / 2;
            if (b >= 1) ink.Str(Word, Ui.Title, 1, wx, wy - 14, 140, 28);
            else
            {
                var st = g.Save(); g.TranslateTransform(wx, wy); g.ScaleTransform(ws, ws);
                for (int i = 0; i < Word.Length; i++) { float k = Ui.Out((t - 1.2f - i * 0.05f) / 0.35f); if (k > 0) g.DrawString(Word.Substring(i, 1), fWord, ink.Of(k, Ui.Fg), new RectangleF(letterX[i] + (1 - k) * 16, -40, 80, 80), plain); }
                g.Restore(st);
            }
            float ca = Ui.C01((t - 2.64f) / 0.4f); if (ca > 0) Content(ca); ink.End(Ui.Out(vis));
        }
        float Step(int i) { return Ui.Out((t - 2.66f - i * 0.04f) / 0.4f); }

        void Content(float ca)
        {
            var acc = Ui.Tone(rh.Accent); ink.Fill(14, 86 + nav.X * 44, Side - 24, 40, 14, ca * .1f);
            for (int i = 0; i < Pages.Length; i++)
            {
                float k = Step(i), on = Ui.C01(1 - Math.Abs(nav.X - i)), y = 86 + i * 44, hv = ink.Heat(IdNav + i); ink.Fill(14, y, Side - 24, 40, 14, k * .05f * hv * (1 - on));
                ink.Str(Icons[i], Ui.IconM, k * Ui.Mix(.65f, 1, on), Ui.Mix(Ui.Fg, acc, on), 26 - (1 - k) * 10, y, 24, 40, Al.Center); ink.Str(L.T(Pages[i]), Ui.Row, k * Ui.Mix(.68f + .2f * hv, 1, on), 60 - (1 - k) * 10, y, 120, 40); ink.Mark(IdNav + i, 14, y, Side - 24, 40);
            }
            float bug = ink.Heat(IdBug); ink.Fill(14, HH - 80, Side - 24, 34, 12, ca * .05f * bug); ink.Str("\uEBE8", Ui.IconS, ca * (.5f + .3f * bug), 26, HH - 80, 24, 34, Al.Center); ink.Str(L.T("Report a bug"), Ui.Small, ca * (.6f + .3f * bug), 60, HH - 80, 122, 34); ink.Mark(IdBug, 14, HH - 80, Side - 24, 34);
            ink.Str(L.F("Version {0}", Report.Version), Ui.Small, ca * .45f, 28, HH - 42, 120, 18); ink.Round(IdClose, "\uE8BB", Ui.IconS, WW - 34, 38, 34, ca, 0, rh.Accent);
            float p = Ui.Out(pageT), dx = (1 - p) * 14; ink.Str(L.T(Pages[page]), Ui.Head, ca * p, Left + 6 + dx, 28, 300, 36);

            ink.Clip(Side, Top - 2, WW - Side, Bottom - Top + 4); var l = rows[page]; float off = Top - scroll.X;
            for (int i = 0; i < l.Count; i++)
            {
                var r = l[i]; if (r.Head == null && i > 0) continue; int n = i; float h = r.High; while (n + 1 < l.Count && l[n + 1].Head == null) h += l[++n].High; float y = off + r.Y, k = Step(i + 1) * p * ca; if (y > Bottom || y + h < Top - 30) continue;
                if (!string.IsNullOrEmpty(r.Head)) ink.Str(L.T(r.Head), Ui.Bold, k * .6f, Left + 6 + dx, y - 26, 300, 20); ink.Fill(Left + dx, y, Right - Left, h, 18, k * .055f);
            }
            for (int i = 0; i < l.Count; i++) { float y = off + l[i].Y; if (y > Bottom || y + l[i].High < Top) continue; ink.Dead = y + 25 > Bottom || y + 25 < Top; DrawRow(l[i], i, Step(i + 1) * p * ca, y, dx); } ink.Dead = false; ink.Unclip();
            if (Down > 1) { float len = (Bottom - Top) * (Bottom - Top) / tall; ink.Fill(WW - 14, Top + (Bottom - Top - len) * (scroll.X / Down), 3, len, 1.5f, ca * p * .22f); }

            int part; var hot = RowOf(ink.Hot, out part); string foot = capture != null && note == "" ? L.T("Press any key, combination or mouse button. Esc to cancel.") : note != "" ? note : page == Shortcuts ? hot != null && part == 1 ? L.T("Remove this shortcut") : L.T("Click a shortcut, then press any key or mouse button.") : "";
            ink.Str(foot, Ui.Small, ca * p * (note != "" ? 1 : .6f), note != "" && noteBad ? Warn : Ui.Fg, Left + 6, HH - 34, WW - Side - 60, 18);
        }
        static Color Warn { get { return Ui.Dark ? Color.FromArgb(255, 150, 138) : Color.FromArgb(190, 40, 30); } }

        void DrawRow(Row r, int i, float a, float y, float dx)
        {
            if (a < .01f) return; string name = L.T(r.Name), sub = L.T(r.Sub); var g = win.G; var acc = Ui.Tone(rh.Accent); float x = Left + 18 + dx, rx = Right - 18 + dx, h = r.High, cy = y + h / 2; int id = IdPart + i * 40; if (r.Head == null && i > 0) ink.Line(x, y, rx, y, a * .07f);
            if (r.Kind == Kind.Chips) { ink.Str(name, Ui.Row, a, x, y + 10, 400, 20); ink.Str(sub, Ui.Small, a * .58f, x, y + 30, 460, 17); cy = y; } else if (r.Sub == null) ink.Str(name, Ui.Row, a, x, y, 290, h); else { ink.Str(name, Ui.Row, a, x, y + 10, 290, 20); ink.Str(sub, Ui.Small, a * .58f, x, y + 31, r.Kind == Kind.Toggle ? 480 : r.Kind == Kind.Seg ? 230 : 300, 17); }
            switch (r.Kind)
            {
                case Kind.Toggle:
                {
                    float hv = ink.Heat(id), on = r.Anim; ink.Fill(rx - 44, cy - 13, 44, 26, 13, a * (.15f + .06f * hv) * (1 - on)); ink.Fill(rx - 44, cy - 13, 44, 26, 13, a * on, acc);
                    ink.Dot(Ui.Mix(rx - 31, rx - 13, on), cy, 9 + .6f * hv, a, on > .5f ? Ui.OnTone(rh.Accent) : Ui.Dark ? Color.White : Color.FromArgb(120, 122, 130)); ink.Mark(id, x - 10, y, rx - x + 20, h); break;
                }
                case Kind.Slide: ink.Slider(id, null, rx - 252, cy - 9, 190, 18, r.Anim, a, rh.Accent); ink.Str(Math.Round(r.Get()) + L.T(r.Unit), Ui.Bold, a * .9f, rx - 60, y, 60, h, Al.Right); break;
                case Kind.Seg:
                {
                    float sw = 80; foreach (string o in r.Opts) sw = Math.Max(sw, ink.Width(L.T(o), Ui.Bold) + 18); float sx = rx - sw * r.Opts.Length - 3; ink.Fill(sx - 3, cy - 17, sw * r.Opts.Length + 6, 34, 17, a * .08f); ink.Fill(sx + r.Anim * sw, cy - 14, sw, 28, 14, a, acc);
                    for (int k = 0; k < r.Opts.Length; k++) { float on = Ui.C01(1 - Math.Abs(r.Anim - k) * 1.4f); ink.Str(L.T(r.Opts[k]), Ui.Bold, a * (.7f + .3f * Math.Max(on, ink.Heat(id + k))), Ui.Mix(Ui.Fg, Ui.OnTone(rh.Accent), on), sx + k * sw, cy - 14, sw, 28, Al.Center); ink.Mark(id + k, sx + k * sw, cy - 17, sw, 34); }
                    break;
                }
                case Kind.Chips:
                    float gap = 6, tw = (rx - x - 6 * gap) / 7;
                    for (int k = 0; k < r.Tools.Count; k++)
                    {
                        float bx = x + k % 7 * (tw + gap), by = y + 56 + k / 7 * 62; bool on = IsPinned(r.Tools[k]); float hv = ink.Heat(id + k); var c = on ? Ui.OnTone(rh.Accent) : Ui.Fg; if (on) ink.Fill(bx, by, tw, 56, 14, a * (.9f + .1f * hv), acc); else ink.Fill(bx, by, tw, 56, 14, a * (.06f + .07f * hv));
                        ink.Str(r.Tools[k].Glyph, Ui.IconM, a, c, bx, by + 9, tw, 20, Al.Center); string tn = r.Tools[k].Name; ink.Str(tn, ink.Snug(tn, tw - 4), a * (on ? 1 : .7f), c, bx + 1, by + 32, tw - 2, 16, Al.Center); ink.Mark(id + k, bx, by, tw, 56);
                    }
                    break;
                case Kind.Tint:
                    for (int k = 0; k < 7; k++)
                    {
                        float cx = rx - 34 * 7 + k * 34 + 20, rr = 11 + ink.Heat(id + k); if (k == 0) { ink.Fill(cx - rr, cy - rr, rr * 2, rr * 2, 7, a * .16f); ink.Str("\uE8D6", Ui.IconS, a, cx - rr, cy - rr, rr * 2, rr * 2, Al.Center); } else ink.Dot(cx, cy, rr, a, Ui.Tone(Opt.Colors[k - 1]));
                        if (Opt.Tint == k - 1) ink.Edge(cx - 14.5f, cy - 14.5f, 29, 29, k == 0 ? 9 : 14.5f, a, 1.8f); ink.Mark(id + k, cx - 17, cy - 17, 34, 34);
                    }
                    break;
                case Kind.Button: case Kind.Key:
                {
                    bool cap = capture == r, taken = r.Kind == Kind.Key && r.Bind.Taken && !cap; string s = r.Value != null ? r.Value() : r.Kind == Kind.Button ? L.T(r.Opts[0]) : cap ? (Keys.Mods() != 0 ? Keys.Label(Keys.Mods(), 0) + "+…" : L.T("Press keys…")) : r.Bind.Vk == 0 ? L.T("None") : Keys.Label(r.Bind.Mod, r.Bind.Vk);
                    float list = r.Value != null ? 18 : 0, bw = Math.Max(92, ink.Width(s, Ui.Bold) + 32 + list), hv = ink.Heat(id); ink.Fill(rx - bw, cy - 16, bw, 32, 16, cap ? a : a * (.09f + .08f * hv), cap ? acc : Ui.Fg); ink.Str(s, Ui.Bold, a * (r.Kind == Kind.Key && r.Bind.Vk == 0 && !cap ? .55f : 1), cap ? Ui.OnTone(rh.Accent) : taken ? Warn : Ui.Fg, rx - bw, cy - 16, bw - list, 32, Al.Center); if (list > 0) ink.Str("\uE70D", Ui.IconS, a * .6f, rx - 28, cy - 16, 16, 32, Al.Center); ink.Mark(id, rx - bw, cy - 16, bw, 32);
                    if (r.Kind == Kind.Key && r.Bind.Vk != 0 && !cap) { float show = Math.Max(Math.Max(hv, ink.Heat(id + 1)), ink.Heat(id + 2)); ink.Mark(id + 2, x, y, rx - bw - x - 6, h); ink.Round(id + 1, "\uE8BB", Ui.IconS, rx - bw - 20, cy, 28, a * show, 0, rh.Accent); }
                    if (taken) ink.Str(L.T("In use"), Ui.Small, a * .9f, Warn, rx - bw - 100, y, 60, h, Al.Right); break;
                }
            }
        }
    }
}
