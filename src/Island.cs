using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace Suttogas
{
    /// <summary>Egy eszköz: gomb a panelen, parancs a keresőben és gyorsbillentyű, mind ugyanabból a leírásból.</summary>
    class Tool
    {
        public string Id, Key, Glyph, Words = ""; public string Name { get { return L.T(Key); } } public Action Run; public Func<bool> On; public Func<string> Tip, Label; public Action<int> Wheel; public bool Keep; // Keep: a panel nyitva marad utána
    }
    static class Tools
    {
        public static readonly List<Tool> All = new List<Tool>();
        public static Tool Get(string id) { return All.Find(t => t.Id == id); }
        public static void Run(string id) { var t = Get(id); if (t != null) t.Run(); }
    }

    /// <summary>Rövid üzenet a fülben: hangerő, nyelvváltás, emlékeztető.</summary>
    class Notice { public string Glyph, Text = ""; public float Level = -1; public int Until; public bool Stay; public Action Click; }

    /// <summary>A fül és a belőle nyíló panel: egyetlen alakváltó üveglap. A fül alapból csak az órát mutatja, minden más akkor jelenik meg, amikor dolga van.</summary>
    class Island
    {
        const float WW = 432, WH = 520, OpenW = 372, Pad = 12, In = OpenW - 2 * Pad; const int Home = 0, More = 1, Sound = 2, Words = 3;
        const int IdGear = 1, IdEye = 2, IdBack = 3, IdCover = 10, IdPrev = 11, IdPlay = 12, IdNext = 13, IdSeek = 14, IdVol = 20, IdMix = 21, IdMore = 30, IdWords = 31, IdLine = 500, IdTool = 100, IdOut = 200, IdApp = 300, IdMute = 400;
        static readonly CultureInfo En = CultureInfo.InvariantCulture;

        public readonly Layer Win; public Action OnMenu, OnGear, OnCover, OnAway; public Func<string> Soon;
        public bool Bottom, Tuck; public int TuckAfter, Titles; // Bottom: a képernyő alsó felén van, ezért felfelé nyílik; Titles: 0 soha, 1 új számnál, 2 mindig látszik a cím, 3 a cím helyén a dalszöveg
        public int FocusMin, FocusLen, SleepMin; public DateTime FocusEnd, SleepEnd; // MinValue = nem fut

        float S; readonly Media media; readonly Rhythm rh; Ink ink;
        Spring w, h, y, e, px, py, title; int dock = 1; // px, py: a fül közepe a képernyőn; dock: 1 = felső szélen, 2 = alul, 0 = szabadon
        bool away; int awayAt, backAt, touched = Environment.TickCount, insideAt; float gone, note, swap = 1, turn = 1;
        bool pressed, dragging, rearm = true; int grabHit = -1; N.POINT grab; float offX, offY;
        Track track, prev; int version = -1; float titleW; string measured = "";
        bool open, hidden, dirty = true; int openAt, closeAt, peekUntil, titleUntil, hintUntil, holdUntil; string hint = "", lastClock = "";
        Notice notice, shown; readonly Queue<Notice> waiting = new Queue<Notice>();
        int page, from; float vol; bool muted; int volAt; List<Mixer.Output> outs = new List<Mixer.Output>(); List<Mixer.App> apps = new List<Mixer.App>(); int soundAt;
        List<Tool> quick = new List<Tool>(), rest = new List<Tool>();
        static int Now { get { return Environment.TickCount; } }

        public Island(float scale, Media m, Rhythm r)
        {
            S = scale; media = m; rh = r;
            Tuck = Cfg.On("visszahuzodik", true); TuckAfter = Math.Max(3, Cfg.Int("visszahuzodik_mp", 10)); Titles = Math.Max(0, Math.Min(3, Cfg.Int("ful_cim", 1)));
            FocusMin = Cfg.Int("idozito_perc", 25); SleepMin = Cfg.Int("altato_perc", 30);
            Win = new Layer("Suttogás", N.EX_TOP | N.EX_NOACT, 0, 0, (int)(WW * S), (int)(WH * S), true, true); ink = new Ink(Win, S);
            w.Set(40); h.Set(5); y.Set(0); e.Set(0); dock = Cfg.Int("hely_szel", 1);
            px.Set(Cfg.Int("hely_x", N.GetSystemMetrics(0) / 2)); py.Set(Cfg.Int("hely_y", 0));
            Place(); px.Set(px.T); py.Set(py.T); Bottom = Low(); Locate(); Target(); Draw();
            N.ShowWindow(Win.Hwnd, 4);
        }

        /// <summary>Az eszközök közül a kedvencek a főoldalra kerülnek, a többi a továbbiak közé.</summary>
        public void Sort()
        {
            quick.Clear(); rest.Clear(); var fav = new List<string>(Cfg.Str("gyors", "kereso|fokusz|jegyzet").Split('|'));
            foreach (var t in Tools.All) if (t.Glyph != null) { if (fav.Contains(t.Id) && quick.Count < 3) quick.Add(t); else rest.Add(t); }
            dirty = true;
        }
        public bool IsQuick(Tool t) { return quick.Contains(t); }
        public bool Pin(Tool t)
        {
            var l = new List<string>(); foreach (var q in quick) if (q != t) l.Add(q.Id); if (!quick.Contains(t)) { if (l.Count >= 3) return false; l.Add(t.Id); }
            Cfg.Set("gyors", l.Count == 0 ? "-" : string.Join("|", l.ToArray())); Sort(); return true;
        }

        // ---------- hely és húzás ----------
        N.RECT Area() { return Desk.Area((int)px.T, (int)py.T); }
        static float Within(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }

        /// <summary>A mentett helyet a mostani képernyőhöz igazítja (felbontás- vagy tálcaváltás után is).</summary>
        public void Place()
        {
            var a = Area(); px.T = Within(px.T, a.L + 48 * S, a.R - 48 * S);
            py.T = dock == 1 ? a.T + 26 * S : dock == 2 ? a.B - 26 * S : Within(py.T, a.T + 26 * S, a.B - 26 * S); dirty = true;
        }
        public void Center() { dock = 1; px.T = N.GetSystemMetrics(0) / 2; py.T = 0; Place(); Save(); }
        void Save() { Cfg.Set("hely_szel", dock); Cfg.Set("hely_x", (int)px.T); Cfg.Set("hely_y", (int)py.T); }
        bool Low() { var a = Area(); return py.X > (a.T + a.B) / 2f; }

        /// <summary>Az ablakot a fül alá viszi úgy, hogy kinyitva is a képernyőn maradjon.</summary>
        void Locate()
        {
            var a = Area(); int m = (int)(20 * S), x = (int)Math.Round(Within(px.X - Win.W / 2f, a.L - m, a.R - Win.W + m)), yy = (int)Math.Round(Bottom ? py.X + 26 * S - Win.H : py.X - 26 * S);
            if (x == Win.X && yy == Win.Y) return; Win.X = x; Win.Y = yy;
            N.SetWindowPos(Win.Hwnd, IntPtr.Zero, x, yy, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4);
        }
        /// <summary>A lap bal széle az ablakon belül. A képernyő szélénél nem középre nyílik, hanem befelé.</summary>
        float Left(float ww) { float lo = 28, hi = WW - 28 - ww; return hi < lo ? (WW - ww) / 2 : Within((px.X - Win.X) / S - ww / 2, lo, hi); }
        float Top() { return Bottom ? WH - y.X - h.X : y.X; }

        void StartDrag(N.POINT p)
        {
            offX = open ? 0 : px.X - p.X; offY = open ? 0 : py.X - p.Y; // kinyitva a kurzor alá csukódik össze
            dragging = true; dock = 0; open = false; openAt = 0; ink.Point(-1); peekUntil = Now; dirty = true;
        }
        void Drop()
        {
            dragging = false; rearm = false; // elengedés után ne nyíljon ki rögtön a kurzor alatt
            var a = Area(); float mid = (a.L + a.R) / 2f; if (Math.Abs(px.T - mid) < 28 * S) px.T = mid;
            dock = py.T < a.T + 46 * S ? 1 : py.T > a.B - 46 * S ? 2 : 0; Place(); Save();
        }
        public void SetScale(float s) { S = s; ink.Free(); ink = new Ink(Win, S); Win.Resize((int)(WW * S), (int)(WH * S)); Win.X = int.MinValue; measured = ""; version = -1; Place(); }

        // ---------- elrejtés és üzenetek ----------
        public void Hide()
        {
            if (away) return; string key = Keys.Label("sziget"); int seen = Cfg.Int("szem_tipp", 0); Close(); away = true; backAt = 0; awayAt = Now + 170; dirty = true;
            if (seen >= 3 && key != "") return;
            Cfg.Set("szem_tipp", seen + 1); awayAt = Now + 2200; // az első pár alkalommal elárulja, hogyan lehet visszahozni
            notice = new Notice { Text = key == "" ? L.T("Launch Suttogás again to bring it back") : L.F("{0} brings it back", key), Until = awayAt };
        }
        public void Reveal() { touched = Now; if (away) { away = false; rearm = false; notice = null; } backAt = 0; dirty = true; }
        public void ToggleAway() { if (away) Reveal(); else Hide(); }
        bool Leaving { get { return away && Now - awayAt >= 0; } }
        public bool IsOpen { get { return open; } }
        public bool Hidden { get { return hidden; } } public bool Away { get { return away; } }
        public void Touch() { dirty = true; }

        public void Flash(string s) { Tell(null, s); }
        public void Tell(string glyph, string s) { Post(new Notice { Glyph = glyph, Text = s, Until = Now + 2600 }); }
        public void Level(string glyph, float v) { if (open) { volAt = 0; dirty = true; return; } Post(new Notice { Glyph = glyph, Level = v, Until = Now + 1500 }); }
        /// <summary>Elrejtve is szól, aztán visszabújik. A maradó üzenet (emlékeztető) kattintásig vagy egy percig látszik.</summary>
        public void Post(Notice n)
        {
            if (notice != null && notice.Stay && Now - notice.Until < 0) { if (n.Stay) { waiting.Enqueue(n); return; } if (n.Level < 0) return; }
            if (Leaving) { Reveal(); backAt = n.Until; } else if (backAt != 0) backAt = n.Until;
            if (n.Stay && open) Close(); notice = n; dirty = true;
        }
        public void Hint(string s) { hint = s; hintUntil = Now + 1800; dirty = true; }
        public void Show(int ms) { Reveal(); Go(Home); open = true; holdUntil = Now + ms; dirty = true; }
        public void Close() { open = false; ink.Point(-1); holdUntil = 0; dirty = true; }
        public void Go(int p) { if (p == page) return; from = page; page = p; turn = open ? 0 : 1; soundAt = Now - 5000; ink.Point(-1); dirty = true; }

        bool Timing { get { return FocusEnd != DateTime.MinValue; } }
        bool Sleeping { get { return SleepEnd != DateTime.MinValue; } }
        bool Telling { get { return !open && notice != null && Now - notice.Until < 0; } }
        /// <summary>Csíkká húzódva: a szélen van, és egy ideje nem nyúltak hozzá. Az, hogy melyik ablak aktív, nem számít.</summary>
        bool Resting { get { return Tuck && dock != 0 && !dragging && !pressed && Now - touched > TuckAfter * 1000; } }

        // ---------- elrendezés ----------
        bool Card { get { return track != null && Opt.Has(Opt.Music); } }
        float CardY { get { return 70; } }
        float VolY { get { return Card ? CardY + 92 : CardY; } }
        float TileY { get { return VolY + (Opt.Has(Opt.Vol) ? 44 : 0); } }
        int Rows { get { return (rest.Count + 3) / 4; } }
        int OutN { get { return Math.Min(4, outs.Count); } } int AppN { get { return Math.Min(5, apps.Count); } }
        float High(int p) { return p == Home ? TileY + 64 + Pad : p == Words ? 420 : p == More ? 60 + Rows * 72 + Pad - 8 : 60 + OutN * 38 + (AppN > 0 ? 30 + AppN * 40 : 0) + Pad - 2; }
        const string ClockForm = "HH:mm"; float ClockW { get { return Opt.Clock ? 37 : 0; } }
        bool HasCover { get { return track != null && Opt.Has(Opt.PillCover); } } bool HasBars { get { return track != null && Opt.Has(Opt.PillBars) && !Singing; } }

        float PillW()
        {
            float x = HasCover ? 6 + 24 + 10 : 15, k = 0; if (HasBars) { x += 27; k++; } if (Timing) { x += 60; k++; } if (Opt.Clock) { x += ClockW; k++; }
            if (k == 0 && title.T == 0) return HasCover ? 36 : 30; return x + Math.Max(0, k - 1) * 11 + (title.T > 0 ? titleW + (k > 0 ? 12 : 0) : 0) + (k == 0 ? 6 : 15);
        }
        void Target()
        {
            title.T = track != null && titleW > 0 && (Titles >= 2 || Titles == 1 && Now - titleUntil < 0) ? 1 : 0;
            if (Leaving) { w.T = 40; h.T = 6; y.T = 14; e.T = 0; return; }
            if (open) { w.T = OpenW; h.T = High(page); y.T = 8; }
            else if (Telling) { w.T = notice.Level >= 0 ? 214 : Math.Min(OpenW, 32 + (notice.Glyph != null ? 26 : 0) + ink.Width(notice.Text, Ui.Bold)); h.T = 38; y.T = 8; }
            else if (Resting && Now > peekUntil) { w.T = 112; h.T = 5; y.T = 0; }
            else { w.T = PillW(); h.T = 36; y.T = 8; }
            e.T = open ? 1 : 0;
        }

        /// <summary>Időhöz és egérhez kötött állapotok. Igaz, ha rajzolni kell.</summary>
        public bool Tick()
        {
            if (backAt != 0 && Now - backAt > 0 && !open) { away = true; awayAt = Now; backAt = 0; }
            if (notice != null && Now - notice.Until >= 0) { notice = waiting.Count > 0 ? waiting.Dequeue() : null; if (notice != null) notice.Until = Now + 60000; dirty = true; }
            bool hide = Desk.Fullscreen || (away && gone >= 1);
            if (hide != hidden) { hidden = hide; N.ShowWindow(Win.Hwnd, hidden ? 0 : 4); if (hidden) Close(); else dirty = true; }
            if (hidden) return false;

            if (media.Version != version)
            {
                version = media.Version; var t = media.Current; bool other = t == null || track == null || t.Title != track.Title || t.Artist != track.Artist;
                if (other || (track.Cover == null && t.Cover != null)) { prev = track; swap = 0; }
                track = t; string k = t == null ? "" : t.Title + "|" + t.Artist;
                if (t != null && k != measured) { Head(t.Title); if (Titles == 1) { titleUntil = Now + 4200; if (!Desk.Fullscreen) peekUntil = titleUntil; } measured = k; }
                dirty = true;
            }

            Lyrics();
            N.POINT p; N.GetCursorPos(out p); bool inside = Inside(p);
            if (!inside) insideAt = 0; else if (insideAt == 0) insideAt = Now; // a csíkot nem elég súrolni, hogy előjöjjön: kicsit rajta kell időzni
            if (open || pressed || dragging || (inside && (!Resting || Now - insideAt > 200))) touched = Now;
            if (pressed) { openAt = 0; closeAt = 0; }
            else if (inside && (!rearm || away || (!open && (!Opt.Hover || Telling && notice.Stay)))) openAt = 0;
            else if (inside) { closeAt = 0; if (!open) { if (openAt == 0) openAt = Now + (h.X < 12 ? 240 : 160); else if (Now - openAt >= 0) Unfold(); } }
            else
            {
                openAt = 0; if (px.Rest && py.Rest) rearm = true; if (ink.Point(-1)) dirty = true;
                if (open && Now - holdUntil > 0) { if (closeAt == 0) closeAt = Now + 320; else if (Now - closeAt >= 0) { Close(); closeAt = 0; } }
            }
            if (hintUntil != 0 && Now - hintUntil > 0) { hintUntil = 0; dirty = true; }
            string clock = DateTime.Now.ToString(ClockForm) + (Timing || (Sleeping && open) ? DateTime.Now.Second.ToString() : ""); if (clock != lastClock) { lastClock = clock; dirty = true; }
            if (open)
            {
                if (Now - volAt > 250 && !(pressed && grabHit == IdVol)) { volAt = Now; float v = Volume.Get(); bool mu = Volume.Muted; if (Math.Abs(v - vol) > .004f || mu != muted) { vol = v; muted = mu; dirty = true; } }
                if (page == More && Stats.Refresh()) dirty = true;
                if (page == Sound && Now - soundAt > 1500 && !pressed) { soundAt = Now; outs = Mixer.Outputs(); apps = Mixer.Apps(); dirty = true; }
                if (page == Words && sheet != null && sheet.Timed && media.Playing && lines != null && Now - seekAt > 90) { int c = sheet.At(media.Position); if (c >= 0 && lines[c].Text == null) { seekAt = Now; dirty = true; } }
                if (page == Home && Card && media.Playing && Now - seekAt > 200) { seekAt = Now; dirty = true; }
            }
            float ow = w.T, oh = h.T, ot = title.T; Target(); if (ow != w.T || oh != h.T || ot != title.T) dirty = true;
            return dirty || Moving;
        }
        int seekAt;
        /// <summary>Mozgásban van valami, ezért a következő képkockában is rajzolni kell.</summary>
        bool Moving { get { return away || gone > 0 || !w.Rest || !h.Rest || !y.Rest || !px.Rest || !py.Rest || Math.Abs(e.T - e.X) > .002f || Math.Abs(title.T - title.X) > .002f || swap < 1 || turn < 1 || fresh < 1 || open && page == Words && (glow || !sy.Rest) || note != (Telling ? 1 : 0) || ink.Warm; } }
        /// <summary>A zene ütemére csak akkor kell rajzolni, ha a csíkok látszanak.</summary>
        public bool Beats { get { return !hidden && !open && HasBars && h.X > 12 || !hidden && h.X <= 12 && track != null; } }
        /// <summary>Várakozás közben ilyen sűrűn kell ránézni az egérre és az időre.</summary>
        public int Poll { get { return openAt != 0 || open ? 40 : Singing ? 80 : 250; } }

        void Unfold() { open = true; openAt = 0; volAt = 0; if (page != Home) { page = Home; turn = 1; } dirty = true; }

        bool Inside(N.POINT p)
        {
            float mx = (p.X - Win.X) / S, my = (p.Y - Win.Y) / S, slack = open ? 8 : 0, x0 = Left(w.X), y0 = Top();
            return mx >= x0 - slack && mx <= x0 + w.X + slack && my >= y0 - slack - (Bottom ? 0 : 8) && my <= y0 + h.X + slack + (Bottom ? 8 : 0);
        }

        public void Frame(float dt)
        {
            dirty = false; w.Step(dt, 380, 33); h.Step(dt, 380, 33); y.Step(dt, 420, 38); e.Step(dt, 300, 32); title.Step(dt, 260, 30); px.Step(dt, 900, 58); py.Step(dt, 900, 58);
            if (px.Rest) px.Set(px.T); if (py.Rest) py.Set(py.T); if (Math.Abs(title.T - title.X) < .002f) title.Set(title.T); if (Math.Abs(e.T - e.X) < .002f) e.Set(e.T);
            if (!open && e.X < .02f) Bottom = Low();
            Locate(); if (w.Rest && h.Rest) { w.Set(w.T); h.Set(h.T); y.Set(y.T); }
            gone = Leaving ? Math.Min(1, gone + dt * 4.2f) : Math.Max(0, gone - dt * 6); swap = Math.Min(1, swap + dt * 3.2f); if (swap >= 1) prev = null; turn = Math.Min(1, turn + dt * 5);
            if (Telling) shown = notice; note = Telling ? Math.Min(1, note + dt * 7) : Math.Max(0, note - dt * 7); fresh = Math.Min(1, fresh + dt * 5); if (page == Words) Flow(dt); ink.Step(dt);
            Draw();
        }

        // ---------- egér ----------
        bool Slides(int id) { return id == IdVol || id == IdSeek || id >= IdApp && id < IdMute; }
        void Slide(IntPtr l, bool end)
        {
            var r = ink.Where(grabHit); if (r.Width < 1) return; float f = Ui.C01((N.LoX(l) / S - r.X) / r.Width);
            if (grabHit == IdVol) { vol = f; muted = false; Volume.Set(f); Volume.Muted = false; }
            else if (grabHit == IdSeek) { if (end) { media.Send(Media.Cmd.Seek, (long)(f * media.Duration * 1e7)); seekTo = -1; } else seekTo = f; }
            else { int i = grabHit - IdApp; if (i < apps.Count) apps[i].Set(f); }
            dirty = true;
        }
        float seekTo = -1;

        public IntPtr Message(IntPtr hw, uint m, IntPtr wp, IntPtr lp)
        {
            switch (m)
            {
                case 0x21: return (IntPtr)3; // kattintás ne vegye el a fókuszt
                case 0x201: pressed = true; grabHit = open && e.X > .6f ? ink.At(lp) : -1; N.GetCursorPos(out grab); N.SetCapture(hw); if (Slides(grabHit)) Slide(lp, false); return IntPtr.Zero;
                case 0x215: pressed = false; seekTo = -1; if (dragging) Drop(); return IntPtr.Zero; // más ablak vette el az egeret
                case 0x200:
                    if (pressed && Slides(grabHit)) { Slide(lp, false); return IntPtr.Zero; }
                    if (pressed && (grabHit < 0 || grabHit == IdCover))
                    {
                        N.POINT c; N.GetCursorPos(out c); if (!dragging && Math.Abs(c.X - grab.X) + Math.Abs(c.Y - grab.Y) > 6 * S) StartDrag(c);
                        if (dragging) { px.T = c.X + offX; py.T = c.Y + offY; dirty = true; N.SetCursor(N.LoadCursorW(IntPtr.Zero, (IntPtr)32646)); return IntPtr.Zero; }
                    }
                    if (ink.Point(open && e.X > .6f ? ink.At(lp) : -1)) dirty = true; return IntPtr.Zero;
                case 0x202:
                    if (!pressed) return IntPtr.Zero; pressed = false;
                    if (dragging) Drop(); else if (Slides(grabHit)) Slide(lp, true); else if (!open || ink.At(lp) == grabHit) Click(grabHit);
                    N.ReleaseCapture(); return IntPtr.Zero;
                case 0x205: if (OnMenu != null) OnMenu(); return IntPtr.Zero;
                case 0x20A: Wheel((short)(((long)wp >> 16) & 0xFFFF) > 0 ? 1 : -1); return IntPtr.Zero;
            }
            return N.DefWindowProcW(hw, m, wp, lp);
        }

        Tool ToolAt(int id) { id -= IdTool; return id < 0 || id >= 100 ? null : id < 50 ? (id < quick.Count ? quick[id] : null) : id - 50 < rest.Count ? rest[id - 50] : null; }
        void Click(int n)
        {
            dirty = true;
            if (!open)
            {
                if (Telling && (notice.Click != null || notice.Stay)) { var c = notice.Click; notice.Until = Now; rearm = false; if (c != null) c(); return; }
                if (!away) Unfold(); return;
            }
            var t = ToolAt(n); if (t != null) { if (!t.Keep) Close(); t.Run(); return; }
            switch (n)
            {
                case IdEye: Hide(); return;
                case IdGear: Close(); if (OnGear != null) OnGear(); return;
                case IdBack: Go(Home); return;
                case IdMore: Go(More); return;
                case IdMix: Go(Sound); return;
                case IdWords: Lyric.Again(); Go(Words); return;
                case IdCover: Close(); if (OnCover != null) OnCover(); return;
                case IdPrev: media.Send(Media.Cmd.Prev, 0); return;
                case IdPlay: media.Send(Media.Cmd.Toggle, 0); return;
                case IdNext: media.Send(Media.Cmd.Next, 0); return;
            }
            if (n >= IdLine) { if (lines != null && n - IdLine < lines.Count) { media.Send(Media.Cmd.Seek, (long)(lines[n - IdLine].V.At * 1e7) + 500000); wheelUntil = Now; } return; }
            if (n >= IdMute && n - IdMute < apps.Count) apps[n - IdMute].Mute(!apps[n - IdMute].Muted);
            else if (n >= IdOut && n < IdApp && n - IdOut < outs.Count) { if (!Mixer.Use(outs[n - IdOut].Id)) Hint(L.T("Windows didn't allow the switch")); soundAt = Now - 5000; volAt = 0; }
        }
        void Wheel(int dir)
        {
            var t = ToolAt(ink.Hot); if (t != null && t.Wheel != null) { t.Wheel(dir); return; }
            if (ink.Hot >= IdApp && ink.Hot < IdMute && ink.Hot - IdApp < apps.Count) { var a = apps[ink.Hot - IdApp]; a.Set(Ui.C01(a.Level + dir * .04f)); dirty = true; return; }
            if (open && page == Words && lines != null) { if (Now - wheelUntil >= 0) sy.T = sy.X; sy.T = Math.Max(0, Math.Min(Math.Max(0, tall - 60), sy.T - dir * 64)); wheelUntil = Now + (sheet.Timed ? 3500 : 20000); dirty = true; return; }
            Nudge(dir * .02f);
        }

        // ---------- dalszöveg ----------
        class Row { public Verse V; public List<string> Text; public float Y, H, Lit; }
        Sheet sheet; List<Row> lines; string say = ""; float fresh = 1, tall; Spring sy; bool glow, rolled; int wheelUntil, wordsAt; string wordsFor = "";
        static bool Online { get { return Cfg.On("borito_net", true); } }
        /// <summary>A fülben most egy dalszövegsor látszik.</summary>
        bool Singing { get { return Titles == 3 && track != null && media.Playing && sheet != null && sheet.Timed; } }
        void Head(string s) { if (s == say) return; say = s; fresh = 0; titleW = Math.Min(Titles == 3 ? 262 : 190, ink.Width(s, Ui.Bold) + 1); dirty = true; }
        void Lyrics()
        {
            string song = track == null ? "" : track.Title + " - " + track.Artist; if (song != wordsFor) { wordsFor = song; wordsAt = Now; sheet = null; lines = null; dirty = true; }
            bool page3 = open && page == Words; if (track == null) { if (page3) Go(Home); return; } if (!page3 && Titles != 3 || !Online) { if (say != track.Title) Head(track.Title); return; }
            Lyric.Want(song, track.Title, track.Artist, () => media.Duration); var g = Lyric.Got; if (g != null && g != sheet && g.Song == song) { sheet = g; lines = null; rolled = false; dirty = true; }
            int cur = sheet == null ? -1 : sheet.At(media.Position); Head(Singing && cur >= 0 && sheet.Lines[cur].Text != "" ? sheet.Lines[cur].Text : track.Title);
            if (!page3) return; if (sheet == null) { dirty = true; return; } if (sheet.Lines == null) return;
            if (lines == null)
            {
                lines = new List<Row>(); tall = 0; foreach (var v in sheet.Lines) { var r = new Row { V = v, Y = tall }; if (v.Text != "") r.Text = Lyric.Wrap(v.Text, In - 24, q => ink.Width(q, Ui.Verse)); r.H = r.Text == null ? (sheet.Timed ? 22 : 12) : r.Text.Count * 21; tall += r.H + (sheet.Timed ? 11 : 3); lines.Add(r); }
            }
            if (Now - wheelUntil >= 0) { double du = media.Duration; sy.T = sheet.Timed ? cur < 0 ? 0 : lines[cur].Y : du > 0 ? Math.Max(0, tall - 240) * Ui.C01((float)(media.Position / du)) : 0; }
            if (!rolled) { rolled = true; sy.Set(sy.T); }
        }
        void Flow(float dt)
        {
            sy.Step(dt, 90, 18.5f); if (sy.Rest) sy.Set(sy.T); glow = false; if (lines == null) return; int cur = sheet.At(media.Position); float k = 1 - (float)Math.Exp(-dt * 9);
            for (int i = 0; i < lines.Count; i++) { float t = sheet.Timed ? i == cur ? 1 : 0 : .6f, v = lines[i].Lit + (t - lines[i].Lit) * k; if (Math.Abs(t - v) < .01f) v = t; if (v != lines[i].Lit) glow = true; lines[i].Lit = v; }
        }
        void DrawWords(float a)
        {
            if (track == null) return; Header(a, track.Title, hintUntil != 0 ? hint : track.Artist); float top = 60, low = High(Words) - Pad, anchor = sheet != null && sheet.Timed ? 176 : 74;
            string none = !Online ? L.T("Turn on \"Look up songs online\" in Settings") : sheet != null && sheet.Lines == null ? sheet.Missing : null;
            if (none != null) { ink.Str("\uE8D6", Ui.IconL, a * .4f, 0, top + 110, OpenW, 30, Al.Center); ink.Str(none, Ui.Body, a * .65f, Pad, top + 146, In, 20, Al.Center); return; }
            if (lines == null) { float s = Ui.C01((Now - wordsAt - 400) / 300f); for (int i = 0; i < 3; i++) ink.Dot(OpenW / 2 + (i - 1) * 14, top + 140, 3.5f, a * s * (.3f + .4f * (.5f + .5f * (float)Math.Sin(Now * .005 - i * .9))), Ui.Fg); return; }
            var st = ink.G.Save(); ink.G.SetClip(new RectangleF(Pad, top, In, low - top), System.Drawing.Drawing2D.CombineMode.Intersect); double pos = media.Position; var tone = Ui.Tone(rh.Accent);
            for (int i = 0; i < lines.Count; i++)
            {
                var r = lines[i]; float yy = anchor + r.Y - sy.X, edge = Ui.C01((yy + r.H - top) / 44) * Ui.C01((low - yy) / 60); if (edge <= .01f || yy > low) continue; float hv = ink.Heat(IdLine + i), v = Math.Min(1, .40f + .60f * r.Lit + .25f * hv);
                if (r.Text == null)
                {
                    if (!sheet.Timed || r.Lit < .02f) continue; double end = i + 1 < lines.Count ? lines[i + 1].V.At : r.V.At + 1; float p = Ui.C01((float)((pos - r.V.At) / Math.Max(.5, end - r.V.At))) * 3;
                    for (int j = 0; j < 3; j++) ink.Dot(Pad + 16 + j * 15, yy + 11, 3.5f, a * edge * r.Lit * (.3f + .7f * Ui.C01(p - j)), tone); continue;
                }
                for (int j = 0; j < r.Text.Count; j++) ink.Str(r.Text[j], Ui.Verse, a * edge * v, Pad + 12, yy + j * 21, In - 20, 21);
                if (sheet.Timed && yy > top - 8 && yy + r.H < low + 8) ink.Mark(IdLine + i, Pad, yy - 5, In, r.H + 10);
            }
            ink.G.Restore(st);
        }
        /// <summary>Hangerő fel vagy le: görgővel, és a billentyűzet hangerőgombjaival is.</summary>
        public void Nudge(float by) { float v = Ui.C01((float)Math.Round((Volume.Get() + by) * 50) / 50); Volume.Set(v); if (Volume.Muted) Volume.Muted = false; vol = v; muted = false; Level(Loud(v, false), v); }
        public void ToggleMute() { bool on = !Volume.Muted; Volume.Muted = on; muted = on; Level(Loud(Volume.Get(), on), on ? 0 : Volume.Get()); }
        static string Loud(float v, bool mute) { return mute || v <= 0 ? "\uE74F" : v < .34f ? "\uE993" : v < .67f ? "\uE994" : "\uE995"; }

        // ---------- rajz ----------
        void Draw()
        {
            float ww = Math.Max(8, w.X), hh = Math.Max(4, h.X), x0 = Left(ww), y0 = Top(), ex = Ui.C01(e.X), solid = Ui.C01((hh - 8) / 14), seen = 1 - gone, r = Math.Min(hh / 2, 24); ink.Begin();
            var line = track != null ? Ui.Tone(rh.Accent) : Ui.Dark ? Color.FromArgb(190, 192, 198) : Color.FromArgb(90, 92, 98);
            if (solid < 1) ink.Fill(x0, y0, ww, hh, r, (1 - solid) * (.75f + .25f * rh.Kick), line); // visszahúzódva vékony, színes vonal
            if (solid < .05f) { ink.End(seen); return; }
            ink.Glass(x0, y0, ww, hh, r, solid, .25f * ex);
            ink.Clip(x0 + 1, y0, ww - 2, hh); ink.Shift(x0, y0);
            float ca = Ui.C01(1 - ex * 2.8f) * Ui.C01((hh - 22) / 10), oa = Ui.C01((ex - .3f) / .6f);
            if (ca > .01f) { if (note < 1) Pill(ca * Ui.C01(1 - note * 2), ww, hh); if (note > 0 && shown != null) Message(ca * Ui.C01(note * 2 - 1), ww, hh); }
            if (oa > .01f)
            {
                float t = Ui.Out(turn); int dir = page > from ? 1 : -1; ink.Shift(0, (1 - oa) * 6);
                if (turn < 1) { ink.Dead = true; ink.Shift(-dir * 26 * t, 0); Page(from, oa * Ui.C01(1 - t * 1.8f)); ink.Shift(dir * 26 * t, 0); ink.Dead = false; }
                ink.Shift(dir * 26 * (1 - t), 0); Page(page, oa * (turn < 1 ? Ui.C01(t * 1.8f - .8f) : 1)); ink.Shift(-dir * 26 * (1 - t), 0);
            }
            ink.End(seen);
        }
        void Page(int p, float a) { if (a < .01f) return; if (p == Home) DrawHome(a); else if (p == More) DrawMore(a); else if (p == Words) DrawWords(a); else DrawSound(a); }

        void Cover(Track t, float x, float yy, float s, float r, float a)
        {
            if (t.Cover != null) { ink.Image(s * S <= 60 ? t.CoverSmall : t.Cover, x, yy, s, r, a); return; }
            ink.Fill(x, yy, s, s, r, a * .28f, Ui.Tone(rh.Accent)); ink.Str("\uE8D6", s > 30 ? Ui.IconL : Ui.IconS, a, Ui.Tone(rh.Accent), x, yy, s, s, Al.Center);
        }
        void Covers(float x, float yy, float s, float r, float a) { if (prev != null && swap < 1) Cover(prev, x, yy, s, r, a * (1 - swap)); if (track != null) Cover(track, x, yy, s, r, prev != null ? a * swap : a); }

        void Pill(float a, float ww, float hh)
        {
            if (a < .01f) return; float x = 15, end = ww - 15;
            if (HasCover) { float g = 1.2f * rh.Kick; Covers(6 - g / 2, (hh - 24 - g) / 2, 24 + g, 12, a); x = 40; }
            if (Opt.Clock) { ink.Str(DateTime.Now.ToString(ClockForm), Ui.Bold, a, end - 60, 0, 60, hh, Al.Right); end -= ClockW + 11; }
            if (Timing)
            {
                double left = Math.Max(0, (FocusEnd - DateTime.Now).TotalSeconds); float f = Ui.C01((float)(left / Math.Max(1, Math.Max(left, FocusLen * 60)))), cx = end - 53; ink.Arc(cx, hh / 2, 6, 2.2f, 0, 360, a * .2f, Ui.Fg); if (f > .004f) ink.Arc(cx, hh / 2, 6, 2.2f, -90, 360 * f, a, Ui.Tone(rh.Accent));
                ink.Str(Clock(left), Ui.Body, a, end - 42, 0, 44, hh); end -= 71;
            }
            if (HasBars)
            {
                for (int i = 0; i < 5; i++)
                {
                    int c = i == 2 ? 0 : i == 1 ? 5 : i == 3 ? 10 : i == 0 ? 17 : 24; float v = Math.Max(rh.Bar[c], Math.Max(rh.Bar[c + 1], rh.Bar[c + 2])), bh = 3 + Math.Min(1, v * (.85f + .35f * rh.Kick)) * 16; // középen a mély hang
                    ink.Fill(end - 27 + i * 6, (hh - bh) / 2, 3, bh, 1.5f, a, Ui.Tone(rh.Accent));
                }
                end -= 38;
            }
            if (track != null && title.X > .01f) ink.Str(say, Ui.Bold, a * Ui.C01(title.X * 2 - .6f) * fresh, x, 0, Math.Min(titleW + 2, end - x + 12), hh);
        }
        void Message(float a, float ww, float hh)
        {
            if (a < .01f) return; float x = 16; if (shown.Glyph != null) { ink.Str(shown.Glyph, Ui.IconM, a, Ui.Tone(rh.Accent), 13, 0, 20, hh, Al.Center); x = 42; }
            if (shown.Level < 0) { ink.Str(shown.Text, Ui.Bold, a, x, 0, ww - x - 10, hh); return; }
            float bw = ww - x - 56; ink.Fill(x, hh / 2 - 3, bw, 6, 3, a * .16f); ink.Fill(x, hh / 2 - 3, Math.Max(6, bw * shown.Level), 6, 3, a, Ui.Tone(rh.Accent)); ink.Str(Math.Round(shown.Level * 100).ToString(), Ui.Bold, a, ww - 56, 0, 38, hh, Al.Right);
        }
        public static string Clock(double s) { int t = (int)s; return t >= 3600 ? (t / 3600) + ":" + ((t / 60) % 60).ToString("00") + ":" + (t % 60).ToString("00") : (t / 60) + ":" + (t % 60).ToString("00"); }

        string Tip()
        {
            if (hintUntil != 0) return hint; var t = ToolAt(ink.Hot); if (t != null) return t.Tip != null ? t.Tip() : t.Name;
            switch (ink.Hot)
            {
                case IdEye: { string k = Keys.Label("sziget"); return k == "" ? L.T("Hide the pill") : L.F("Hide, {0} brings it back", k); }
                case IdGear: return L.T("Settings"); case IdCover: return L.T("Full screen player"); case IdWords: return L.T("Lyrics"); case IdMix: return L.T("Outputs and apps"); case IdMore: return L.T("More tools");
            }
            return "";
        }

        void Header(float a, string name, string sub)
        {
            ink.Round(IdBack, "\uE72B", Ui.IconS, Pad + 17, 31, 32, a, 0, rh.Accent, .07f); ink.Str(name, Ui.Title, a, 54, 11, 200, 24); ink.Str(sub, Ui.Small, a * .6f, 54, 34, OpenW - 74, 16);
        }

        void DrawHome(float a)
        {
            var now = DateTime.Now; string tip = Tip(), soon = Soon == null ? null : Soon();
            ink.Str(now.ToString(ClockForm), Ui.Clock, a, 18, 11, 120, 34); ink.Str(tip != "" ? tip : soon ?? L.Day(now), Ui.Body, a * (tip != "" ? .9f : .62f), 19, 43, OpenW - 40, 18);
            ink.Round(IdGear, "\uE713", Ui.IconM, OpenW - 29, 28, 32, a, 0, rh.Accent); ink.Round(IdEye, "\uED1A", Ui.IconM, OpenW - 63, 28, 32, a, 0, rh.Accent);
            if (Card)
            {
                float cy = CardY, hv = ink.Heat(IdCover); ink.Fill(Pad, cy, In, 82, 18, a * .065f); Covers(Pad + 10, cy + 10, 50, 11, a); ink.Mark(IdCover, Pad + 10, cy + 10, 50, 50);
                if (hv > 0) { ink.Fill(Pad + 10, cy + 10, 50, 50, 11, a * hv * .5f, Color.Black); ink.Str("\uE740", Ui.Icon, a * hv, Color.White, Pad + 10, cy + 10, 50, 50, Al.Center); }
                float tw = In - 72 - 116, hw = ink.Heat(IdWords); ink.Fill(Pad + 66, cy + 11, tw + 10, 46, 10, a * .07f * hw); ink.Str(track.Title, Ui.Bold, a, Pad + 72, cy + 15, tw, 20); ink.Str(track.Artist, Ui.Small, a * (.62f + .2f * hw), Pad + 72, cy + 35, tw, 17); ink.Mark(IdWords, Pad + 66, cy + 11, tw + 10, 46);
                float bx = Pad + In - 98; ink.Round(IdPrev, "\uE892", Ui.IconS, bx, cy + 35, 32, a, 0, rh.Accent); ink.Round(IdPlay, media.Playing ? "\uE769" : "\uE768", Ui.IconM, bx + 37, cy + 35, 36, a, 0, rh.Accent, .1f); ink.Round(IdNext, "\uE893", Ui.IconS, bx + 74, cy + 35, 32, a, 0, rh.Accent);
                double dur = media.Duration; float done = seekTo >= 0 ? seekTo : dur > 0 ? (float)(media.Position / dur) : 0, sh = ink.Heat(IdSeek), lh = 3 + 2 * sh, ly = cy + 71 - lh / 2;
                if (dur > 0) { ink.Fill(Pad + 12, ly, In - 24, lh, lh / 2, a * .16f); ink.Fill(Pad + 12, ly, Math.Max(lh, (In - 24) * done), lh, lh / 2, a, Ui.Tone(rh.Accent)); ink.Mark(IdSeek, Pad + 12, cy + 64, In - 24, 14); }
            }
            if (Opt.Has(Opt.Vol)) { ink.Slider(IdVol, Loud(vol, muted), Pad, VolY, In - 44, 34, muted ? 0 : vol, a, rh.Accent, muted); ink.Round(IdMix, "\uE9E9", Ui.IconM, Pad + In - 17, VolY + 17, 34, a, 0, rh.Accent, .09f); }
            int n = quick.Count + 1; float gap = 8, w1 = (In - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++) Tile(i < quick.Count ? quick[i] : null, i < quick.Count ? IdTool + i : IdMore, Pad + i * (w1 + gap), TileY, w1, a);
        }
        void Tile(Tool t, int id, float x, float yy, float tw, float a)
        {
            bool on = t != null && t.On != null && t.On(); float v = ink.Heat(id); if (on) ink.Fill(x, yy, tw, 64, 18, a * (.88f + .12f * v), Ui.Tone(rh.Accent)); else ink.Fill(x, yy, tw, 64, 18, a * (.065f + .07f * v));
            var c = on ? Ui.OnTone(rh.Accent) : Ui.Fg; ink.Str(t == null ? "\uE712" : t.Glyph, Ui.Icon, a, c, x, yy + 11, tw, 22, Al.Center); string tn = t == null ? L.T("More") : t.Label != null ? t.Label() : t.Name; ink.Str(tn, ink.Snug(tn, tw - 6), a * (on ? 1 : .72f), c, x + 3, yy + 37, tw - 6, 16, Al.Center); ink.Mark(id, x, yy, tw, 64);
        }
        void DrawMore(float a)
        {
            string tip = Tip(); Header(a, L.T("Tools"), tip != "" ? tip : Opt.Has(Opt.System) ? L.F("Processor {0}%     Memory {1} of {2} GB", Stats.Cpu, Stats.RamUsed.ToString("0.0", L.Culture), Math.Round(Stats.RamTotal)) : "");
            float gap = 8, tw = (In - 3 * gap) / 4; for (int i = 0; i < rest.Count; i++) Tile(rest[i], IdTool + 50 + i, Pad + i % 4 * (tw + gap), 60 + i / 4 * 72, tw, a);
        }
        void DrawSound(float a)
        {
            Header(a, L.T("Sound"), hintUntil != 0 ? hint : L.T("Where it plays and how loud each app is")); float yy = 60; var c = Ui.Tone(rh.Accent);
            for (int i = 0; i < OutN; i++, yy += 38)
            {
                float v = ink.Heat(IdOut + i); ink.Fill(Pad, yy, In, 34, 14, a * ((outs[i].On ? .1f : 0) + .07f * v)); ink.Str(outs[i].On ? "\uE73E" : "\uE767", Ui.IconS, a * (outs[i].On ? 1 : .55f), outs[i].On ? c : Ui.Fg, Pad + 8, yy, 22, 34, Al.Center);
                ink.Str(outs[i].Name, outs[i].On ? Ui.Bold : Ui.Body, a * (outs[i].On ? 1 : .8f), Pad + 38, yy, In - 50, 34); ink.Mark(IdOut + i, Pad, yy, In, 34);
            }
            if (AppN > 0) { ink.Str(L.T("Apps"), Ui.Small, a * .6f, Pad + 6, yy + 6, 100, 18); yy += 30; }
            for (int i = 0; i < AppN; i++, yy += 40)
            {
                var p = apps[i]; ink.Round(IdMute + i, Loud(p.Level, p.Muted), Ui.IconM, Pad + 17, yy + 17, 32, a * (p.Muted ? .6f : 1), 0, rh.Accent); ink.Str(p.Name, Ui.Body, a * (p.Muted ? .5f : .9f), Pad + 42, yy, 116, 34);
                ink.Slider(IdApp + i, null, Pad + 166, yy + 8, In - 170, 18, p.Muted ? 0 : p.Level, a, rh.Accent, true);
            }
        }
    }
}
