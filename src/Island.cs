using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace Suttogas
{
    /// <summary>A sziget: óra, zene, csíkok és a hat gomb egyetlen alakváltó felületen.</summary>
    class Island
    {
        const float WW = 480, WH = 290, OpenW = 424;
        static readonly CultureInfo En = CultureInfo.InvariantCulture;
        static readonly string[] Names = { "Quiet", "Focus", "Timer", "Sleep", "Search", "Desktop", "Clipboard" };
        public static readonly string[] Glyphs = { "\uE7F4", "\uE890", "\uE916", "\uE708", "\uE721", "\uE921", "\uE77F" };

        public readonly Layer Win;
        public Action<int> OnTile; public Action OnMenu;
        public bool Bottom, Tuck, NewSongs, DimOn; public int TuckAfter; int touched = Environment.TickCount, insideAt; // Bottom: a képernyő alsó felén van, ezért felfelé nyílik
        public int FocusMin, SleepMin;
        public DateTime FocusEnd, SleepEnd; // MinValue = nem fut

        float S; readonly Media media;
        bool away, tipped; int awayAt, backAt; float gone, lid; public Action OnGear; readonly Rhythm rh;
        Spring w, h, y, e, px, py;        // px, py: a kis fül közepe a képernyőn
        int dock = 1;                     // 1 = felső szélen, 2 = alsó szélen, 0 = szabadon
        bool pressed, dragging, rearm = true; int grabHit; N.POINT grab; float offX, offY;
        Track track, prev; float swap = 1; int version = -1;
        float titleW, artistW; string measured;
        bool open, hidden, dirty = true; int openAt, closeAt, peekUntil, flashUntil, hintUntil, holdUntil; string flash = "", hint = "";
        int hot = -1; string lastClock = "";
        readonly GraphicsPath body = new GraphicsPath(), tmp = new GraphicsPath(), bars = new GraphicsPath();
        readonly SolidBrush br = new SolidBrush(Color.White); readonly Pen pen = new Pen(Color.White, 1);
        readonly Font fBody = F("Text", 13), fBold = F("Text Semibold", 13), fTitle = F("Display Semib", 17), fSmall = F("Small", 11.5f), fClock = F("Display Light", 46), fIcon = new Font("Segoe Fluent Icons", 17, GraphicsUnit.Pixel), fGear = new Font("Segoe Fluent Icons", 15, GraphicsUnit.Pixel);
        readonly StringFormat left, center, right;

        static Font F(string style, float px) { return new Font("Segoe UI Variable " + style, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        static int Now { get { return Environment.TickCount; } }

        public Island(float scale, Media m, Rhythm r)
        {
            S = scale; media = m; rh = r;
            left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            left.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            center = new StringFormat(left) { Alignment = StringAlignment.Center };
            right = new StringFormat(left) { Alignment = StringAlignment.Far };
            Tuck = Cfg.On("visszahuzodik", true); TuckAfter = Math.Max(3, Cfg.Int("visszahuzodik_mp", 10)); NewSongs = Cfg.On("uj_szam", false);
            FocusMin = Cfg.Int("idozito_perc", 25); SleepMin = Cfg.Int("altato_perc", 30);
            Win = new Layer("Suttogás", N.EX_TOP | N.EX_NOACT, 0, 0, (int)(WW * S), (int)(WH * S), true);
            w.Set(40); h.Set(5); y.Set(0); e.Set(0);
            dock = Cfg.Int("hely_szel", 1);
            px.Set(Cfg.Int("hely_x", N.GetSystemMetrics(0) / 2)); py.Set(Cfg.Int("hely_y", 0));
            Place(); px.Set(px.T); py.Set(py.T); Bottom = Low(); Locate(); Target(); Draw();
            N.ShowWindow(Win.Hwnd, 4);
        }

        // ---------- hely és húzás ----------
        N.RECT Area() { return Desk.Area((int)px.T, (int)py.T); }
        static float Within(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }

        /// <summary>A mentett helyet a mostani képernyőhöz igazítja (felbontás- vagy tálcaváltás után is).</summary>
        public void Place()
        {
            var a = Area();
            px.T = Within(px.T, a.L + 48 * S, a.R - 48 * S);
            py.T = dock == 1 ? a.T + 26 * S : dock == 2 ? a.B - 26 * S : Within(py.T, a.T + 26 * S, a.B - 26 * S);
            dirty = true;
        }

        public void Home() { dock = 1; px.T = N.GetSystemMetrics(0) / 2; py.T = 0; Place(); Save(); }

        void Save() { Cfg.Set("hely_szel", dock); Cfg.Set("hely_x", (int)px.T); Cfg.Set("hely_y", (int)py.T); }

        bool Low() { var a = Area(); return py.X > (a.T + a.B) / 2f; }

        /// <summary>Az ablakot a fül alá viszi úgy, hogy kinyitva is a képernyőn maradjon.</summary>
        void Locate()
        {
            var a = Area(); int m = (int)(20 * S);
            int x = (int)Math.Round(Within(px.X - Win.W / 2f, a.L - m, a.R - Win.W + m));
            int yy = (int)Math.Round(Bottom ? py.X + 26 * S - Win.H : py.X - 26 * S);
            if (x == Win.X && yy == Win.Y) return;
            Win.X = x; Win.Y = yy;
            N.SetWindowPos(Win.Hwnd, IntPtr.Zero, x, yy, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4);
        }

        /// <summary>A fül bal széle az ablakon belül. A képernyő szélénél nem középre nyílik, hanem befelé.</summary>
        float Left(float ww)
        {
            float lo = 28, hi = WW - 28 - ww;
            return hi < lo ? (WW - ww) / 2 : Within((px.X - Win.X) / S - ww / 2, lo, hi);
        }

        void StartDrag(N.POINT p)
        {
            offX = open ? 0 : px.X - p.X; offY = open ? 0 : py.X - p.Y; // kinyitva a kurzor alá csukódik össze
            dragging = true; dock = 0; open = false; openAt = 0; hot = -1; peekUntil = Now; dirty = true;
        }
        void DragTo(N.POINT p) { px.T = p.X + offX; py.T = p.Y + offY; dirty = true; }
        void Drop()
        {
            dragging = false; rearm = false; // elengedés után ne nyíljon ki rögtön a kurzor alatt
            var a = Area(); float mid = (a.L + a.R) / 2f;
            if (Math.Abs(px.T - mid) < 28 * S) px.T = mid;
            dock = py.T < a.T + 46 * S ? 1 : py.T > a.B - 46 * S ? 2 : 0;
            Place(); Save();
        }
        // ---------- szem: elrejtés és előhívás ----------
        public void SetScale(float s) { S = s; Win.Resize((int)(WW * S), (int)(WH * S)); Win.X = int.MinValue; Place(); }

        public void Hide()
        {
            if (away) return;
            string key = Keys.Label("sziget"); int seen = Cfg.Int("szem_tipp", 0);
            Close(); away = true; backAt = 0; awayAt = Now + 170; dirty = true;
            if (seen < 3 || key == "")
            {
                // Az első pár alkalommal elárulja, hogyan lehet visszahozni.
                Cfg.Set("szem_tipp", seen + 1);
                flash = key == "" ? "Launch Suttogás again to bring it back" : key + " brings it back"; flashUntil = awayAt = Now + 2200; tipped = true;
            }
        }
        public void Reveal() { touched = Now; if (away) { away = false; rearm = false; flashUntil = 0; } backAt = 0; dirty = true; }
        public void ToggleAway() { if (away) Reveal(); else Hide(); }
        bool Leaving { get { return away && Now - awayAt >= 0; } }

        public bool IsOpen { get { return open; } }
        public bool Hidden { get { return hidden; } } public bool Away { get { return away; } }
        public void Touch() { dirty = true; }
        public void Flash(string s)
        {
            if (Leaving) { Reveal(); backAt = Now + 2600; } // elrejtve is szól, aztán visszabújik
            flash = s; flashUntil = Now + 2600; dirty = true; }
        public void Hint(string s) { hint = s; hintUntil = Now + 1600; dirty = true; }
        public void Show(int ms) { Reveal(); open = true; holdUntil = Now + ms; dirty = true; }
        public void Close() { open = false; hot = -1; holdUntil = 0; dirty = true; }

        bool Focusing { get { return FocusEnd != DateTime.MinValue; } }
        bool Sleeping { get { return SleepEnd != DateTime.MinValue; } }
        /// <summary>Csíkká húzódva: a szélen van, és egy ideje nem nyúltak hozzá. Az, hogy melyik ablak aktív, nem számít.</summary>
        bool Resting { get { return Tuck && dock != 0 && !dragging && !pressed && Now - touched > TuckAfter * 1000; } }
        // ---------- elrendezés: ami el van rejtve, annak a helye is eltűnik ----------
        float Art { get { return Opt.Has(Opt.PillArtist) ? artistW : 0; } }
        float EyeW { get { return Opt.Has(Opt.PillEye) ? 40 : 16; } }
        float TextX { get { return Opt.Has(Opt.Cover) ? 110 : 20; } }
        float HeadH { get { return Opt.Has(Opt.Cover) || Opt.Has(Opt.Controls) || Opt.Has(Opt.Source) ? 104 : 66; } }
        float TilesY { get { return track == null ? 116 : HeadH + (Opt.Has(Opt.Wave) ? 82 : 22); } }
        int Tiles { get { int n = 0; for (int i = 0; i < Names.Length; i++) if (Opt.Has(i)) n++; return n; } }
        float TileW { get { return Math.Min(96, (OpenW - 24) / Math.Max(1, Tiles)); } }
        float OpenH { get { return TilesY + (Tiles > 0 ? 70 : 8); } }

        void Target()
        {
            bool has = track != null;
            if (Leaving) { w.T = 44; h.T = 6; y.T = 14; e.T = 0; return; }
            if (open) { w.T = OpenW; h.T = OpenH; y.T = 8; }
            else if (Now < flashUntil) { w.T = 36 + Width(flash, fBold); h.T = 36; y.T = 8; }
            else if (Resting && Now > peekUntil) { w.T = 120; h.T = 5; y.T = 0; }
            else if (has)
            {
                w.T = (Opt.Has(Opt.PillCover) ? 40 : 16) + titleW + (Art > 0 ? 7 + Art : 0) + 14 + (Focusing ? 62 : 0) + (Opt.Clock ? 34 : 0)
                    + (Opt.Has(Opt.PillBars) ? (Opt.Clock || Focusing ? 12 : 0) + 27 : 2) + EyeW;
                h.T = 36; y.T = 8;
            }
            else { bool any = Focusing || Opt.Clock; w.T = 14 + (Focusing ? 62 : 0) + (Opt.Clock ? 42 : 0) + (!any ? 16 : Opt.Has(Opt.PillEye) ? 34 : 6); h.T = 32; y.T = 8; }
            e.T = open ? 1 : 0;
        }

        float Width(string s, Font f) { return Win.G.MeasureString(s, f, 1000, left).Width; }

        /// <summary>Időhöz és egérhez kötött állapotok. Igaz, ha rajzolni kell.</summary>
        public bool Tick()
        {
            if (backAt != 0 && Now - backAt > 0 && !open) { away = true; awayAt = Now; backAt = 0; }
            bool hide = Desk.Fullscreen || (away && gone >= 1);
            if (hide != hidden)
            {
                hidden = hide;
                N.ShowWindow(Win.Hwnd, hidden ? 0 : 4);
                if (hidden) Close(); else dirty = true;
            }
            if (hidden) return false;

            if (media.Version != version)
            {
                version = media.Version;
                var t = media.Current;
                bool other = t == null || track == null || t.Title != track.Title || t.Artist != track.Artist;
                if (other || (track.Cover == null && t.Cover != null)) { prev = track; swap = 0; }
                track = t;
                if (other && t != null && NewSongs) peekUntil = Now + 3500;
                string k = t == null ? "" : t.Title + "|" + t.Artist;
                if (t != null && k != measured)
                {
                    titleW = Math.Min(170, Width(t.Title, fBold) + 1);
                    artistW = t.Artist == "" ? 0 : Math.Min(220 - titleW, Width(t.Artist, fBody) + 1);
                    if (artistW < 24) artistW = 0;
                    measured = k;
                }
                dirty = true;
            }

            N.POINT p; N.GetCursorPos(out p);
            bool inside = Inside(p);
            // A csíkot nem elég súrolni, hogy előjöjjön: kicsit rajta kell időzni.
            if (!inside) insideAt = 0; else if (insideAt == 0) insideAt = Now;
            if (open || pressed || dragging || (inside && (!Resting || Now - insideAt > 200))) touched = Now;
            if (pressed) { openAt = 0; closeAt = 0; }
            else if (inside && (!rearm || away || (!open && OnEye(p)))) openAt = 0;
            else if (inside && !open && !Opt.Hover) openAt = 0;
            else if (inside)
            {
                closeAt = 0;
                if (!open) { if (openAt == 0) openAt = Now + (h.X < 12 ? 240 : 140); else if (Now - openAt >= 0) { open = true; openAt = 0; dirty = true; } }
            }
            else
            {
                openAt = 0; rearm = true;
                if (hot != -1) { hot = -1; dirty = true; }
                if (open && Now - holdUntil > 0) { if (closeAt == 0) closeAt = Now + 300; else if (Now - closeAt >= 0) { Close(); closeAt = 0; } }
            }
            if (hintUntil != 0 && Now > hintUntil) { hintUntil = 0; dirty = true; }
            string clock = DateTime.Now.ToString("HH:mm") + (Focusing || (Sleeping && open) ? DateTime.Now.Second.ToString() : "");
            if (clock != lastClock) { lastClock = clock; dirty = true; }
            if (open && Stats.Refresh()) dirty = true;
            if (open && track != null && media.Playing) dirty = true;

            float ow = w.T, oh = h.T; Target(); if (ow != w.T || oh != h.T) dirty = true;
            return dirty || away || gone > 0 || lid > 0 || !w.Rest || !h.Rest || !y.Rest || !px.Rest || !py.Rest || Math.Abs(e.T - e.X) > 0.002f || swap < 1;
        }

        /// <summary>Várakozás közben ilyen sűrűn kell ránézni az egérre és az időre.</summary>
        public int Poll { get { return openAt != 0 || open ? 40 : 250; } }

        bool Inside(N.POINT p)
        {
            float mx = (p.X - Win.X) / S, my = (p.Y - Win.Y) / S, slack = open ? 8 : 0;
            float x0 = Left(w.X), y0 = Top();
            return mx >= x0 - slack && mx <= x0 + w.X + slack && my >= y0 - slack - (Bottom ? 0 : 8) && my <= y0 + h.X + slack + (Bottom ? 8 : 0);
        }
        bool PillEye { get { return Opt.Has(Opt.PillEye) || (track == null && !Opt.Clock && !Focusing); } } // üres fül nem maradhat
        bool OnEye(N.POINT p) { return PillEye && h.X > 24 && (p.X - Win.X) / S - Left(w.X) > w.X - 36; }
        float Top() { return Bottom ? WH - y.X - h.X : y.X; }

        public void Frame(float dt)
        {
            dirty = false;
            w.Step(dt, 420, 34); h.Step(dt, 420, 34); y.Step(dt, 420, 36); e.Step(dt, 300, 32);
            px.Step(dt, 900, 58); py.Step(dt, 900, 58);
            if (px.Rest) px.Set(px.T); if (py.Rest) py.Set(py.T);
            if (!open && e.X < 0.02f) Bottom = Low();
            Locate();
            if (w.Rest && h.Rest) { w.Set(w.T); h.Set(h.T); y.Set(y.T); }
            float lt = away && !(tipped && !Leaving) ? 1 : 0; lid = lt > lid ? Math.Min(1, lid + dt * 7) : Math.Max(0, lid - dt * 5);
            gone = Leaving ? Math.Min(1, gone + dt * 4.2f) : Math.Max(0, gone - dt * 6); if (gone >= 1) tipped = false;
            swap = Math.Min(1, swap + dt * 3.2f); if (swap >= 1) prev = null;
            Draw();
        }

        // ---------- egér ----------
        int Hit(IntPtr l)
        {
            if (!open) { bool fl = Now < flashUntil; return PillEye && !fl && !away && h.X > 24 && N.LoX(l) / S - Left(w.X) > w.X - 36 ? 30 : -1; }
            if (e.X < 0.6f) return -1;
            float mx = N.LoX(l) / S - Left(w.X), my = N.HiY(l) / S - Top();
            if (my >= 10 && my <= 44) { if (mx >= OpenW - 48 && mx < OpenW - 10) return 30; if (mx >= OpenW - 82 && mx < OpenW - 48) return 31; }
            float ty = TilesY;
            if (my >= ty && my < ty + 62)
            {
                int i = (int)Math.Floor((mx - (OpenW - TileW * Tiles) / 2) / TileW);
                for (int k = 0; k < Names.Length; k++) if (Opt.Has(k) && i-- == 0) return k;
            }
            if (track != null)
            {
                float cxx = mx - TextX + 110;
                if (Opt.Has(Opt.Controls) && my >= 64 && my <= 98) { if (cxx >= 104 && cxx < 138) return 10; if (cxx >= 138 && cxx < 178) return 11; if (cxx >= 178 && cxx < 212) return 12; }
                if (Opt.Has(Opt.Wave) && my >= HeadH + 2 && my <= HeadH + 56 && mx >= 16 && mx <= OpenW - 16 && media.Duration > 0) return 20;
            }
            return -1;
        }

        public IntPtr Message(IntPtr hw, uint m, IntPtr wp, IntPtr lp)
        {
            switch (m)
            {
                case 0x21: return (IntPtr)3; // kattintás ne vegye el a fókuszt
                case 0x201: pressed = true; grabHit = Hit(lp); N.GetCursorPos(out grab); N.SetCapture(hw); return IntPtr.Zero;
                case 0x215: pressed = false; if (dragging) Drop(); return IntPtr.Zero; // más ablak vette el az egeret
                case 0x200:
                    if (pressed && grabHit < 0)
                    {
                        N.POINT c; N.GetCursorPos(out c);
                        if (!dragging && Math.Abs(c.X - grab.X) + Math.Abs(c.Y - grab.Y) > 6 * S) StartDrag(c);
                        if (dragging) { DragTo(c); N.SetCursor(N.LoadCursorW(IntPtr.Zero, (IntPtr)32646)); return IntPtr.Zero; }
                    }
                    { int n = Hit(lp); if (n != hot) { hot = n; dirty = true; } return IntPtr.Zero; }
                case 0x202:
                    pressed = false;
                    if (dragging) Drop(); else Click(lp);
                    N.ReleaseCapture(); return IntPtr.Zero;
                case 0x205: if (OnMenu != null) OnMenu(); return IntPtr.Zero;
                case 0x20A: Wheel((short)(((long)wp >> 16) & 0xFFFF) > 0 ? 1 : -1); return IntPtr.Zero;
            }
            return N.DefWindowProcW(hw, m, wp, lp);
        }

        void Click(IntPtr lp)
        {
            int n = Hit(lp);
            if (n == 30) { Hide(); return; }
            if (!open) { if (!away) open = true; dirty = true; return; }
            if (n == 31) { Close(); if (OnGear != null) OnGear(); return; }
            if (n >= 0 && n < Names.Length && OnTile != null) OnTile(n);
            else if (n == 10) media.Send(Media.Cmd.Prev, 0);
            else if (n == 11) media.Send(Media.Cmd.Toggle, 0);
            else if (n == 12) media.Send(Media.Cmd.Next, 0);
            else if (n == 20)
            {
                float f = (N.LoX(lp) / S - Left(w.X) - 18) / (OpenW - 36);
                media.Send(Media.Cmd.Seek, (long)(Math.Max(0, Math.Min(1, f)) * media.Duration * 1e7));
            }
            dirty = true;
        }

        void Wheel(int dir)
        {
            if (hot == 2)
            {
                FocusMin = Math.Max(5, Math.Min(120, FocusMin + dir * 5)); Cfg.Set("idozito_perc", FocusMin);
                if (Focusing) FocusEnd = FocusEnd.AddMinutes(dir * 5); Hint("Timer: " + FocusMin + " min");
            }
            else if (hot == 3)
            {
                SleepMin = Math.Max(5, Math.Min(120, SleepMin + dir * 5)); Cfg.Set("altato_perc", SleepMin);
                if (Sleeping) SleepEnd = SleepEnd.AddMinutes(dir * 5); Hint("Sleep timer: " + SleepMin + " min");
            }
            else { float v = Math.Max(0, Math.Min(1, Volume.Get() + dir * 0.02f)); Volume.Set(v); Hint("Volume " + Math.Round(v * 100) + "%"); }
        }

        // ---------- rajz ----------
        static float Clamp(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static float Mix(float a, float b, float t) { return a + (b - a) * t; }
        SolidBrush Ink(float a, Color c) { br.Color = Color.FromArgb((int)(255 * Clamp(a)), c); return br; }
        void Str(string s, Font f, float a, Color c, float x, float yy, float ww, float hh, StringFormat fmt)
        {
            if (a > 0.01f && ww > 1) Win.G.DrawString(s, f, Ink(a, c), new RectangleF(x, yy, ww, hh), fmt);
        }

        static void Round(GraphicsPath p, float x, float y, float w, float h, float r)
        {
            r = Math.Min(r, Math.Min(w, h) / 2); float d = Math.Max(0.1f, r * 2);
            p.Reset();
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
        }

        void Draw()
        {
            var g = Win.G; g.ResetTransform(); g.ResetClip(); g.Clear(Color.Transparent); g.ScaleTransform(S, S);
            float ww = Math.Max(8, w.X), hh = Math.Max(4, h.X), x0 = Left(ww), y0 = Top();
            float ex = Clamp(e.X), solid = Clamp((hh - 10) / 14);

            for (int i = 5; i >= 1 && solid > 0.05f; i--)
            {
                Round(tmp, x0 - i, y0 - i + 1.5f, ww + 2 * i, hh + 2 * i, Math.Min(hh / 2, 26) + i);
                g.FillPath(Ink(0.045f * solid, Color.Black), tmp);
            }
            Round(body, x0, y0, ww, hh, Math.Min(hh / 2, 26));
            var line = track != null ? rh.Accent : Color.FromArgb(150, 152, 158);
            // Visszahúzódva vékony, színes vonal; kinyílva sötét felület.
            g.FillPath(Ink(1, Lerp(Dim(line, 0.55f + 0.45f * rh.Kick), Color.FromArgb(14, 14, 17), solid)), body);
            byte seen = (byte)(255 * (1 - gone));
            if (solid < 0.05f) { Win.Present(seen); return; }
            pen.Color = Color.FromArgb((int)(solid * (26 + 120 * rh.Kick * (track != null ? 1 : 0))), track != null && rh.Kick > 0.02f ? rh.Accent : Color.White);
            Round(tmp, x0 + 0.5f, y0 + 0.5f, ww - 1, hh - 1, Math.Min(hh / 2, 26)); g.DrawPath(pen, tmp);

            var st = g.Save(); g.SetClip(body); g.TranslateTransform(x0, y0);
            bool fl = !open && Now < flashUntil;
            float ca = Clamp(1 - ex * 2.6f) * Clamp((hh - 24) / 8), oa = Clamp((ex - 0.35f) / 0.6f);
            if (fl) Str(flash, fBold, ca, Color.White, 0, 0, ww, hh, center);
            else if (ca > 0.01f) Collapsed(ca, ww, hh);
            if (oa > 0.01f) Expanded(oa, (1 - oa) * 8);
            if (track != null && !fl) DrawCover(ex, ca, oa, hh);
            g.Restore(st);
            Win.Present(seen);
        }

        static Color Lerp(Color a, Color b, float t) { return Color.FromArgb((int)Mix(a.R, b.R, t), (int)Mix(a.G, b.G, t), (int)Mix(a.B, b.B, t)); }
        static Color Dim(Color c, float k) { return Color.FromArgb((int)(c.R * k), (int)(c.G * k), (int)(c.B * k)); }

        void DrawCover(float ex, float ca, float oa, float hh)
        {
            bool pill = Opt.Has(Opt.PillCover), panel = Opt.Has(Opt.Cover);
            if (!pill && !panel) return;
            // Mindkét helyen látszik: átúszik egyikből a másikba. Csak az egyiken: ott halványul.
            float a = pill && panel ? Math.Max(ca, Math.Max(oa, ex > 0.02f && ex < 0.98f ? 1 : 0)) : pill ? ca : oa;
            if (pill != panel) ex = panel ? 1 : 0;
            float s = Mix(24, 78, ex), x = Mix(6, 18, ex), yy = Mix((hh - 24) / 2, 18, ex), r = Mix(7, 14, ex);
            float grow = s * 0.045f * rh.Kick; x -= grow / 2; yy -= grow / 2; s += grow;
            if (prev != null && swap < 1) CoverImage(prev, x, yy, s, r, a * (1 - swap));
            CoverImage(track, x, yy, s, r, prev != null ? a * swap : a);
        }

        void CoverImage(Track t, float x, float yy, float s, float r, float a)
        {
            if (a < 0.01f) return;
            Round(tmp, x, yy, s, s, r);
            if (t.Cover == null) { Win.G.FillPath(Ink(a * 0.28f, rh.Accent), tmp); Str("\uE8D6", fIcon, a, rh.Accent, x, yy, s, s, center); return; }
            var img = s * S <= 60 ? t.CoverSmall : t.Cover;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = a }); ia.SetWrapMode(WrapMode.TileFlipXY);
                using (var tb = new TextureBrush(img, new Rectangle(0, 0, img.Width, img.Height), ia))
                {
                    tb.TranslateTransform(x, yy); tb.ScaleTransform(s / img.Width, s / img.Height);
                    Win.G.FillPath(tb, tmp);
                }
            }
        }

        void Collapsed(float a, float ww, float hh)
        {
            string clock = DateTime.Now.ToString("HH:mm");
            if (track == null)
            {
                if (Focusing) Ring(a, 14, hh);
                if (Opt.Clock) Str(clock, fBold, a, Color.White, Focusing ? 76 : 14, 0, 44, hh, left);
                if (PillEye) Eye(ww - (Focusing || Opt.Clock ? 20 : ww / 2), hh / 2, 7.5f, a * (hot == 30 ? 1 : 0.6f));
                return;
            }
            float x = Opt.Has(Opt.PillCover) ? 40 : 16;
            Str(track.Title, fBold, a, Color.White, x, 0, titleW + 2, hh, left); x += titleW + 7;
            if (Art > 0) Str(track.Artist, fBody, a * 0.6f, Color.White, x, 0, Art + 2, hh, left);
            bool hasBars = Opt.Has(Opt.PillBars); float end = ww - EyeW, rx = end - 27, clockEnd = hasBars ? rx - 12 : end - 2;
            if (PillEye) Eye(ww - 21, hh / 2, 7.5f, a * (hot == 30 ? 1 : 0.6f));
            bars.Reset();
            for (int i = 0; i < 5; i++)
            {
                int c = i == 2 ? 0 : i == 1 ? 5 : i == 3 ? 10 : i == 0 ? 17 : 24; // középen a mély hang
                float v = Math.Max(rh.Bar[c], Math.Max(rh.Bar[c + 1], rh.Bar[c + 2]));
                float bh = 3 + Math.Min(1, v * (0.85f + 0.35f * rh.Kick)) * 19;
                Strip.Pill(bars, rx + i * 6, (hh - bh) / 2, 3, bh);
            }
            if (hasBars) Win.G.FillPath(Ink(a, rh.Accent), bars);
            if (Opt.Clock) Str(clock, fBody, a * 0.6f, Color.White, clockEnd - 40, 0, 40, hh, right);
            if (Focusing) Ring(a, clockEnd - (Opt.Clock ? 96 : 50), hh);
        }

        /// <summary>Szem, amely elrejtéskor lecsukódik.</summary>
        void Eye(float cx, float cy, float r, float a)
        {
            if (a < 0.01f) return;
            float k = r * 1.05f, up = Mix(-k, k * 0.8f, lid), dn = Mix(k, k * 0.8f, lid); var g = Win.G;
            tmp.Reset();
            tmp.AddBezier(cx - r, cy, cx - r * 0.45f, cy + up, cx + r * 0.45f, cy + up, cx + r, cy);
            tmp.AddBezier(cx + r, cy, cx + r * 0.45f, cy + dn, cx - r * 0.45f, cy + dn, cx - r, cy); tmp.CloseFigure();
            using (var p = new Pen(Color.FromArgb((int)(255 * Clamp(a)), 255, 255, 255), 1.4f) { LineJoin = LineJoin.Round }) g.DrawPath(p, tmp);
            float pr = r * 0.32f * (1 - lid); if (pr > 0.3f) g.FillEllipse(Ink(a, Color.White), cx - pr, cy - pr, pr * 2, pr * 2);
        }

        void Ring(float a, float x, float hh)
        {
            double leftSec = Math.Max(0, (FocusEnd - DateTime.Now).TotalSeconds);
            float f = Clamp((float)(leftSec / (FocusMin * 60)));
            using (var p = new Pen(Color.FromArgb((int)(a * 50), 255, 255, 255), 2.4f))
            {
                Win.G.DrawEllipse(p, x, hh / 2 - 6, 12, 12);
                p.Color = Color.FromArgb((int)(a * 255), rh.Accent); p.StartCap = p.EndCap = LineCap.Round;
                if (f > 0.004f) Win.G.DrawArc(p, x, hh / 2 - 6, 12, 12, -90, 360 * f);
            }
            Str(Clock(leftSec), fBody, a, Color.White, x + 18, 0, 40, hh, left);
        }

        static string Clock(double s) { int t = (int)s; return t >= 3600 ? (t / 3600) + ":" + ((t / 60) % 60).ToString("00") + ":" + (t % 60).ToString("00") : (t / 60) + ":" + (t % 60).ToString("00"); }

        string HintText()
        {
            if (hintUntil != 0) return hint;
            switch (hot)
            {
                case 30: { string k = Keys.Label("sziget"); return k == "" ? "Hide" : "Hide, " + k + " brings it back"; }
                case 31: return "Settings";
                case 0: return Quiet.On ? "Bring back icons and taskbar" : "Hide desktop icons and taskbar";
                case 1: return DimOn ? "Turn off dimming" : "Dim everything behind your window";
                case 2: return Focusing ? "Stop the timer" : FocusMin + " min, scroll to change";
                case 3: return Sleeping ? "Music stops in " + Clock(Math.Max(0, (SleepEnd - DateTime.Now).TotalSeconds)) : "Fade out and stop music in " + SleepMin + " min";
                case 4: return "Windows and apps" + (Keys.Label("kereso") == "" ? "" : " (" + Keys.Label("kereso") + ")");
                case 5: return "Minimize all windows, click again to restore";
                case 6: return "Things you copied earlier";
            }
            return "";
        }

        void Expanded(float a, float dy)
        {
            var g = Win.G; var white = Color.White; string tip = HintText();
            foreach (int b in new[] { 30, 31 }) if (hot == b) g.FillEllipse(Ink(a * 0.12f, white), (b == 30 ? OpenW - 30 : OpenW - 64) - 16, 11 + dy, 32, 32);
            Eye(OpenW - 30, 27 + dy, 8, a * (hot == 30 ? 1 : 0.7f));
            Str("\uE713", fGear, a * (hot == 31 ? 1 : 0.7f), white, OpenW - 80, 11 + dy, 32, 32, center);
            if (track != null)
            {
                float tx = TextX, cs = tx - 110;
                Str(track.Title, fTitle, a, white, tx, 16 + dy, OpenW - tx - 90, 24, left);
                Str(track.Artist, fBody, a * 0.65f, white, tx, 40 + dy, OpenW - tx - 90, 18, left);
                if (Opt.Has(Opt.Source)) Str(track.Source, fSmall, a * 0.55f, white, OpenW - 178, 72 + dy, 160, 18, right);
                if (Opt.Has(Opt.Controls))
                {
                    for (int i = 10; i <= 12; i++) if (hot == i) { float cx = cs + (i == 10 ? 121 : i == 11 ? 158 : 195); g.FillEllipse(Ink(a * 0.12f, white), cx - 17, 64 + dy, 34, 34); }
                    Skip(cs + 121, 81 + dy, -1, a); Skip(cs + 195, 81 + dy, 1, a);
                    if (media.Playing) { Bar(cs + 152, 73 + dy, a); Bar(cs + 160, 73 + dy, a); }
                    else { tmp.Reset(); tmp.AddPolygon(new[] { new PointF(cs + 152, 72 + dy), new PointF(cs + 167, 81 + dy), new PointF(cs + 152, 90 + dy) }); g.FillPath(Ink(a, white), tmp); }
                }
                // A csíksor egyben a lejátszási sáv: ami már lement, színes. Kattintással tekerhető.
                double dur = media.Duration, pos = media.Position; float done = dur > 0 ? (float)(pos / dur) : 0;
                bool wave = Opt.Has(Opt.Wave); float hy = HeadH; const int n = 49; float step = (OpenW - 36 - 4) / (n - 1);
                for (int pass = 0; pass < 2 && wave; pass++)
                {
                    bars.Reset(); bool any = false;
                    for (int i = 0; i < n; i++)
                    {
                        if ((i / (float)(n - 1) <= done && done > 0) != (pass == 0)) continue;
                        float d = Math.Abs(i - n / 2) / (float)(n / 2);
                        float bh = 4 + Math.Min(1, rh.At(d) * (1 + 0.15f * rh.Kick)) * 42;
                        Strip.Pill(bars, 18 + i * step, hy + 29 + dy - bh / 2, 4, bh); any = true;
                    }
                    if (any) g.FillPath(pass == 0 ? Ink(a, rh.Accent) : Ink(a * (hot == 20 ? 0.36f : 0.24f), white), bars);
                }
                if (dur > 0 && wave)
                {
                    Str(Clock(pos), fSmall, a * 0.6f, white, 18, hy + 58 + dy, 60, 16, left);
                    Str(Clock(dur), fSmall, a * 0.6f, white, OpenW - 78, hy + 58 + dy, 60, 16, right);
                }
                Str(tip == "" ? DateTime.Now.ToString("HH:mm") : tip, fSmall, a * (tip == "" ? 0.6f : 0.85f), white, 80, hy + (wave ? 58 : 0) + dy, OpenW - 160, 16, center);
            }
            else
            {
                var now = DateTime.Now;
                Str(now.ToString("HH:mm"), fClock, a, white, 18, 12 + dy, 200, 54, left);
                Str(now.ToString("dddd, MMMM d", En), fBody, a * 0.65f, white, 20, 68 + dy, 220, 18, left);
                if (Opt.Has(Opt.System))
                {
                Str("Processor", fSmall, a * 0.55f, white, OpenW - 198, 48 + dy, 110, 18, right);
                Str(Stats.Cpu + "%", fBold, a, white, OpenW - 84, 48 + dy, 66, 18, right);
                Str("Memory", fSmall, a * 0.55f, white, OpenW - 198, 68 + dy, 110, 18, right);
                Str(Stats.RamUsed.ToString("0.0", En) + " GB", fBold, a, white, OpenW - 84, 68 + dy, 66, 18, right);
                }
                Str(tip == "" ? "Play a song and it shows up here." : tip, fSmall, a * (tip == "" ? 0.5f : 0.85f), white, 20, 91 + dy, OpenW - 40, 16, left);
            }
            float ty = TilesY + dy, tw = TileW, x0 = (OpenW - tw * Tiles) / 2;
            for (int i = 0, slot = 0; i < Names.Length; i++)
            {
                if (!Opt.Has(i)) continue;
                bool on = i == 0 ? Quiet.On : i == 1 ? DimOn : i == 2 ? Focusing : i == 3 && Sleeping;
                float x = x0 + slot++ * tw;
                Round(tmp, x + 3, ty, tw - 6, 58, 14);
                if (on) g.FillPath(Ink(a * (hot == i ? 1 : 0.9f), rh.Accent), tmp);
                else if (hot == i) g.FillPath(Ink(a * 0.11f, white), tmp);
                var c = on ? Color.FromArgb(14, 14, 17) : white;
                Str(Glyphs[i], fIcon, a, c, x, ty + 8, tw, 22, center);
                Str(i == 2 && Focusing ? Clock(Math.Max(0, (FocusEnd - DateTime.Now).TotalSeconds)) : Names[i], fSmall, a * (on ? 1 : 0.7f), c, x, ty + 34, tw, 16, center);
            }
        }

        void Bar(float x, float yy, float a) { Round(tmp, x, yy, 4.5f, 16, 1.6f); Win.G.FillPath(Ink(a, Color.White), tmp); }

        void Skip(float cx, float cy, int dir, float a)
        {
            tmp.Reset();
            tmp.AddPolygon(new[] { new PointF(cx - 6 * dir, cy - 6.5f), new PointF(cx + 4 * dir, cy), new PointF(cx - 6 * dir, cy + 6.5f) });
            tmp.AddRectangle(new RectangleF(dir > 0 ? cx + 4.5f : cx - 6.5f, cy - 6.5f, 2, 13));
            Win.G.FillPath(Ink(a, Color.White), tmp);
        }
    }
}
