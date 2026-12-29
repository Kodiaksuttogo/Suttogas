using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>A Windows "rejtett ikonok" ablaka. Rejtett tálcánál is megnyitja: a tálca csak a nyitás pillanatára jön vissza.</summary>
    class HiddenIcons
    {
        [DllImport("user32")] static extern void keybd_event(byte vk, byte scan, uint f, IntPtr x);
        int state, since; bool again; IntPtr before; float cx; int above; // 1: várja a tálcát, 2: várja az ablakot, 3: nyitva
        static IntPtr Flyout { get { return N.FindWindowW("TopLevelWindowForOverflowXamlIsland", null); } }
        public int State { get { return state; } }
        static int Now { get { return Environment.TickCount; } }
        static void Tap(params byte[] keys) { foreach (var k in keys) keybd_event(k, 0, 0, IntPtr.Zero); for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, 2, IntPtr.Zero); }

        /// <summary>x: a gomb közepe, top: a dock teteje a képernyőn.</summary>
        public void Toggle(float x, int top)
        {
            if (state == 3) { Shut(); return; }
            if (state != 0) return;
            cx = x; above = top; before = N.GetForegroundWindow(); state = 1; since = Now; again = false; Taskbar.Ghost(true);
            Tap(0x5B, 0x42); // Win+B a tálca ikonjaira viszi a fókuszt
        }
        void Shut() { if (N.GetForegroundWindow() == Flyout) Tap(0x1B); state = 6; since = Now; }
        void End()
        {
            state = 0; Taskbar.Ghost(false);
            if (Taskbar.DockHides && (N.GetForegroundWindow() == Flyout || N.Class(N.GetForegroundWindow()) == "Shell_TrayWnd") && before != IntPtr.Zero) N.SetForegroundWindow(before); // a gépelés ott folytatódik, ahol volt
        }


        public void Tick()
        {
            if (state == 0) return;
            if (state == 6) { if (!N.IsWindowVisible(Flyout)) End(); else if (Now - since > 220) { N.ShowWindow(Flyout, 0); End(); } return; }
            if (state == 1)
            {
                // Az Enter csak akkor megy el, ha tényleg a tálca kapta meg a fókuszt.
                if (Now - since > 60 && N.Class(N.GetForegroundWindow()) == "Shell_TrayWnd") { state = 2; since = Now; Tap(0x0D); }
                else if (Now - since > 1000) End();
            }
            else if (state == 2)
            {
                IntPtr h = Flyout;
                if (h != IntPtr.Zero && N.IsWindowVisible(h) && N.GetForegroundWindow() == h)
                {
                    state = 3; since = Now;
                    if (Taskbar.DockHides)
                    {
                        Taskbar.Ghost(false); N.SetForegroundWindow(h);
                        N.RECT r; N.GetWindowRect(h, out r); int w = r.R - r.L;
                        N.SetWindowPos(h, IntPtr.Zero, (int)Math.Max(8, Math.Min(N.GetSystemMetrics(0) - w - 8, cx - w / 2f)), above - (r.B - r.T) - 6, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4);
                    }
                }
                else if (!again && Now - since > 450 && N.Class(N.GetForegroundWindow()) == "Shell_TrayWnd") { again = true; Tap(0x0D); } // a tálca még nyitottnak hitte
                else if (Now - since > 1100) End();
            }
            else if (!N.IsWindowVisible(Flyout)) End();
            else if (N.GetForegroundWindow() == Flyout) since = Now;
            else if (Now - since > 350) { if (Taskbar.DockHides) N.ShowWindow(Flyout, 0); End(); } // máshová kattintottál
        }
    }

    /// <summary>
    /// Mini dock a tálca helyett: üvegsáv az appokkal, mellette a rendszerikonok és az óra. Futó app fölött megjelennek az ablakai.
    /// A képernyő alsó széléről úszik fel, és amíg nem látszik, nem dolgozik.
    /// </summary>
    class Dock
    {
        class App
        {
            public string Key, Spec, Name; public bool Pinned, Tried; public Bitmap Icon;
            public readonly List<IntPtr> Wins = new List<IntPtr>(); public float Open, Hot, Run, Jump = 1;
        }
        struct Slot { public int Id; public float X, W; }

        [DllImport("user32")] static extern void keybd_event(byte vk, byte scan, uint f, IntPtr x);
        [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32")] static extern int GetKeyboardLayoutList(int n, IntPtr[] l);

        const int Start = 1000, Tray = 1010, Lang = 1011, Sound = 1012, Time = 1013;
        const float H = 46, Under = 14, HH = 126, IconPx = 27;
        static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
        readonly float dpi; float S; readonly Rhythm rh; Layer win; readonly Layer edge; readonly HiddenIcons hidden = new HiddenIcons();
        readonly List<App> apps = new List<App>(); readonly List<Slot> slots = new List<Slot>(); float total, mainW, statusX, statusW, fit = 1, mouse; bool over, peekOff; int peekAt, peekHot = -1; IntPtr raised; readonly Peek peek; Ink ink;

        public bool Enabled, HideTaskbar, Stay, StartButton, Status, Mono, Previews; public int Size, Look; // Look: 0 két külön sáv, 1 egyetlen sáv
        public Action OnSettings;
        bool open, shown, menu, dirty, anim, armed; Spring rise; int edgeAt, leaveAt, scanAt, noteUntil, hot = -1;
        readonly float[] sysHot = new float[5]; float label, labelX, volume; bool muted; string labelText = "", note = "", clock = "", lang = ""; IntPtr fg;

        static int Now { get { return Environment.TickCount; } }

        public Dock(float scale, Rhythm r)
        {
            dpi = scale; rh = r; peek = new Peek(scale, r) { Pick = h => { if (N.IsIconic(h)) N.ShowWindow(h, 9); N.SetForegroundWindow(h); } }; Previews = Cfg.On("dock_elonezet", true);
            Enabled = Cfg.On("dock", true); HideTaskbar = Cfg.On("dock_talca", true); Stay = Cfg.On("dock_marad", false); Mono = Cfg.On("dock_szurke", false);
            StartButton = Cfg.On("dock_start", true); Status = Cfg.On("dock_gyors", true);
            Size = Math.Max(0, Math.Min(2, Cfg.Int("dock_meret", 1))); Look = Cfg.Int("dock_stilus", 0) == 1 ? 1 : 0;
            LoadPins();
            // Két képpontnyi, láthatatlan érzékelő sáv az alsó szélen.
            edge = new Layer("Suttogás edge", N.EX_TOP | N.EX_NOACT, 0, N.GetSystemMetrics(1) - 2, N.GetSystemMetrics(0), 2, false);
            N.SetLayeredWindowAttributes(edge.Hwnd, 0, 1, 2);
            edge.Handler = (h, m, w, l) => { if (m == 0x21) return (IntPtr)3; if (m == 0x200 && edgeAt == 0) edgeAt = Now; return N.DefWindowProcW(h, m, w, l); };
            Resize(); Arm();
        }

        void Resize()
        {
            S = dpi * (Size == 0 ? 0.87f : Size == 2 ? 1.2f : 1f);
            int w = N.GetSystemMetrics(0), h = (int)(HH * S);
            if (win == null) { win = new Layer("Suttogás dock", N.EX_TOP | N.EX_NOACT, 0, N.GetSystemMetrics(1) - h, w, h, false, true); win.Handler = Message; }
            else { bool had = win.G != null; win.Free(); win.W = w; win.H = h; if (had) win.Alloc(); }
            Place();
        }
        public void SetSize(int s) { Size = s; Cfg.Set("dock_meret", s); Resize(); foreach (var a in apps) a.Tried = false; dirty = true; }

        /// <summary>Felbontásváltás után is a képernyő aljára kerül.</summary>
        public void Place()
        {
            int sw = N.GetSystemMetrics(0), bottom = HideTaskbar && Enabled ? N.GetSystemMetrics(1) : Desk.WorkArea().B;
            if (sw != win.W) { Resize(); return; }
            N.SetWindowPos(win.Hwnd, (IntPtr)(-1), 0, bottom - win.H, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT); win.Y = bottom - win.H;
            N.SetWindowPos(edge.Hwnd, (IntPtr)(-1), 0, N.GetSystemMetrics(1) - 2, sw, 2, N.SWP_NOACT);
        }

        public void Arm() { armed = Enabled && !Desk.Fullscreen; N.ShowWindow(edge.Hwnd, armed ? 4 : 0); }
        public void Apply() { Taskbar.DockHides = Enabled && HideTaskbar; Taskbar.Update(); Arm(); Place(); if (!Enabled) open = false; dirty = true; }
        /// <summary>Megmutatja magát, hogy látszódjon a beállítások hatása.</summary>
        public void Glance() { if (!Enabled) return; Show(); leaveAt = Now + 1800; }
        public void Touch() { dirty = true; }

        // ---------- appok ----------
        void LoadPins()
        {
            string saved = Cfg.Str("dock_appok", "?");
            if (saved != "?") { foreach (var s in saved.Split('|')) if (s != "") Pin(s); return; }
            // Első indulás: a Windows tálcájára kitűzött appokkal kezd.
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            Pin(Explorer);
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*.lnk"))
                {
                    string t = ShellInfo.Target(f);
                    if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(t)) Pin(t);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

        // Discord-féle appok minden frissítéskor új "app-1.2.3" mappába kerülnek: ezek ugyanannak az appnak számítanak.
        static string KeyOf(string spec) { return System.Text.RegularExpressions.Regex.Replace(spec.ToLowerInvariant(), @"\\app-[\d.]+\\", @"\app-*\"); }
        static string Current(string spec)
        {
            if (spec.StartsWith("app:") || File.Exists(spec)) return spec;
            try
            {
                string dir = Path.GetDirectoryName(spec), best = null; DateTime when = DateTime.MinValue;
                if (!Path.GetFileName(dir).StartsWith("app-")) return spec;
                foreach (var d in Directory.GetDirectories(Path.GetDirectoryName(dir), "app-*"))
                {
                    string f = Path.Combine(d, Path.GetFileName(spec)); if (File.Exists(f) && File.GetLastWriteTime(f) > when) { best = f; when = File.GetLastWriteTime(f); }
                }
                return best ?? spec;
            }
            catch (IOException) { return spec; }
        }

        void Pin(string spec) { spec = Current(spec); string k = KeyOf(spec); if (!apps.Exists(a => a.Key == k)) apps.Add(new App { Key = k, Spec = spec, Name = NameOf(spec), Pinned = true }); }
        void SavePins() { var l = new List<string>(); foreach (var a in apps) if (a.Pinned) l.Add(a.Spec); Cfg.Set("dock_appok", string.Join("|", l.ToArray())); }

        static string NameOf(string spec)
        {
            string n = null;
            if (spec.StartsWith("app:")) n = ShellInfo.Name("shell:AppsFolder\\" + spec.Substring(4));
            else if (string.Equals(spec, Explorer, StringComparison.OrdinalIgnoreCase)) n = "File Explorer";
            else try { n = FileVersionInfo.GetVersionInfo(spec).FileDescription; } catch (IOException) { }
            return string.IsNullOrEmpty(n) || n.Trim() == "" ? Path.GetFileNameWithoutExtension(spec) : n.Trim();
        }

        void Scan()
        {
            scanAt = Now; uint me = (uint)Process.GetCurrentProcess().Id; bool changed = false;
            var before = new int[apps.Count]; for (int i = 0; i < apps.Count; i++) { before[i] = apps[i].Wins.Count; apps[i].Wins.Clear(); }
            var found = new List<IntPtr>();
            N.EnumWindows((h, l) =>
            {
                uint pid; int cloak, ex = N.GetWindowLongW(h, -20);
                if (!N.IsWindowVisible(h) || (ex & 0x40000) == 0 && (N.GetWindow(h, 4) != IntPtr.Zero || (ex & N.EX_TOOL) != 0)) return true;
                if (N.DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0) return true;
                N.GetWindowThreadProcessId(h, out pid); if (pid == me || N.Text(h).Length == 0 || N.Class(h) == "Progman") return true;
                found.Add(h); return true;
            }, IntPtr.Zero);
            foreach (var h in found)
            {
                string spec = ShellInfo.Owner(h); if (spec == null) continue;
                string k = KeyOf(spec); var a = apps.Find(x => x.Key == k);
                if (a == null) { a = new App { Key = k, Spec = spec, Name = NameOf(spec) }; apps.Add(a); changed = true; }
                a.Wins.Add(h);
            }
            for (int i = 0; i < before.Length; i++) if (before[i] != apps[i].Wins.Count) changed = true;
            if (apps.RemoveAll(a => !a.Pinned && a.Wins.Count == 0) > 0) { changed = true; hot = -1; }
            if (changed) dirty = true;
        }

        void Load(App a)
        {
            a.Tried = true;
            try { a.Icon = ShellInfo.Icon(a.Spec.StartsWith("app:") ? "shell:AppsFolder\\" + a.Spec.Substring(4) : a.Spec, (int)(48 * S)); } catch (Exception) { }
        }

        void Launch(App a)
        {
            a.Jump = 0; dirty = true; a.Spec = Current(a.Spec);
            try
            {
                if (a.Spec.StartsWith("app:")) Process.Start("explorer.exe", "\"shell:AppsFolder\\" + a.Spec.Substring(4) + "\"");
                else Process.Start(new ProcessStartInfo(a.Spec) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(a.Spec) });
            }
            catch (Exception) { note = "Couldn't open " + a.Name; noteUntil = Now + 2500; }
        }

        void Press(App a)
        {
            if (a.Wins.Count == 0) { Launch(a); return; }
            bool active = a.Wins.Contains(Desk.Fg) && !N.IsIconic(Desk.Fg);
            if (active && a.Wins.Count == 1) { N.ShowWindow(Desk.Fg, 6); return; }
            IntPtr h = active ? a.Wins[a.Wins.Count - 1] : a.Wins[0]; // több ablaknál körbe lépked
            if (N.IsIconic(h)) N.ShowWindow(h, 9);
            N.SetForegroundWindow(h);
        }

        static void Combo(params byte[] keys) { foreach (var k in keys) keybd_event(k, 0, 0, IntPtr.Zero); for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, 2, IntPtr.Zero); }

        // ---------- élet ----------
        void Show() { if (!open) { Scan(); Place(); ReadStatus(true); } open = true; leaveAt = 0; dirty = true; }

        bool IsActive(App a) { return fg != IntPtr.Zero && a.Wins.Contains(fg) && !N.IsIconic(fg); }

        /// <summary>Óra, nyelv, hangerő: csak nyitott docknál, legfeljebb fél másodpercenként.</summary>
        void ReadStatus(bool force)
        {
            if (!Status) return;
            string c = DateTime.Now.ToString("HH:mm"), l = LangNow(); float v = Volume.Get(); bool mu = Volume.Muted;
            if (force || c != clock || l != lang || mu != muted || Math.Abs(v - volume) > 0.004f) { clock = c; lang = l; volume = v; muted = mu; dirty = true; }
        }
        static int LangId() { uint pid; return (int)((long)GetKeyboardLayout(N.GetWindowThreadProcessId(N.GetForegroundWindow(), out pid)) & 0xFFFF); }
        static CultureInfo Culture(int id) { try { return CultureInfo.GetCultureInfo(id); } catch (ArgumentException) { return En; } }
        static string LangNow() { return GetKeyboardLayoutList(0, null) < 2 ? "" : Culture(LangId()).TwoLetterISOLanguageName.ToUpperInvariant(); }
        static void NextLang()
        {
            var l = new IntPtr[32]; int n = GetKeyboardLayoutList(32, l); if (n < 2) return;
            IntPtr f = N.GetForegroundWindow(); uint pid; IntPtr cur = GetKeyboardLayout(N.GetWindowThreadProcessId(f, out pid));
            N.PostMessageW(f, 0x50, IntPtr.Zero, l[(Array.IndexOf(l, cur, 0, n) + 1) % n]);
        }

        public void Tick()
        {
            hidden.Tick();
            if (armed != (Enabled && !Desk.Fullscreen)) Arm();
            if (!Enabled || Desk.Fullscreen) { if (open) dirty = true; open = false; edgeAt = 0; peek.Hide(); return; }
            N.POINT p; N.GetCursorPos(out p);
            bool atEdge = p.Y >= N.GetSystemMetrics(1) - 2 && p.X >= 0 && p.X < win.W;
            if (!open && armed && (raised != Desk.Fg || atEdge && edgeAt == 0)) { raised = Desk.Fg; N.SetWindowPos(edge.Hwnd, (IntPtr)(-1), 0, 0, 0, 0, N.SWP_NOSIZE | N.SWP_NOMOVE | N.SWP_NOACT); if (atEdge && edgeAt == 0) edgeAt = Now; } // a Windows tálcája is mindig felül van, és eltakarhatja a sávot
            if (!atEdge || GetAsyncKeyState(1) < 0) edgeAt = 0; // húzás közben nem ugrik fel
            else if (!open && edgeAt != 0 && Now - edgeAt > 90) { edgeAt = 0; Show(); }
            if (Stay && Desk.OnDesktop && !open) Show();
            if (!open) { peek.Hide(); return; }
            // Csak másik app vagy az asztal számít: a rendszerpanelek alatt a sorrend és a szélesség marad, semmi nem csúszik el az egér alól.
            if (fg != Desk.Fg && (Desk.OnDesktop || apps.Exists(a => a.Wins.Contains(Desk.Fg)))) { fg = Desk.Fg; dirty = true; }
            if (Now - scanAt > 500) { Scan(); ReadStatus(false); }
            Layout();
            float x = LocalX(p.X), y = LocalY(p.Y);
            bool near = x > -18 && x < total + 18 && y > HH - Under - H - 14, films = peek.Over(p);
            if (atEdge || near || films || menu || hidden.State != 0 || (Stay && Desk.OnDesktop)) { if (leaveAt == 0 || Now - leaveAt > 0) leaveAt = 0; }
            else if (leaveAt == 0) leaveAt = Now + 380;
            else if (Now - leaveAt >= 0) { open = false; leaveAt = 0; dirty = true; }
            int n = near && !films ? At(x) : -1; bool on = near && !films && n >= 0; if (on != over || on && Math.Abs(mouse - x) > .5f) { over = on; mouse = x; dirty = true; }
            if (n != hot) { hot = n; dirty = true; }
            // Ablakképek: rövid várakozás után, utána már azonnal váltanak appról appra.
            if (n != peekHot) { peekHot = n; peekOff = false; if (!peek.Open) peekAt = Now + 420; else peekAt = Now + 160; }
            bool wants = Previews && !peekOff && !menu && hidden.State == 0 && GetAsyncKeyState(1) >= 0 && n >= 0 && n < apps.Count && apps[n].Wins.Count > 0;
            if (wants && Now - peekAt >= 0) peek.Show(apps[n].Wins, ScreenX(Center(n)), Top - (int)(2 * S)); else if (!wants && !films && peek.Open && Now - peekAt >= 0) peek.Hide();
        }
        public int Poll { get { return hidden.State != 0 && hidden.State != 3 ? 15 : open || hidden.State != 0 ? 40 : edgeAt != 0 ? 20 : 1000; } }
        public bool Busy { get { return peek.Busy || (open || shown) && (dirty || anim || !rise.Rest || Math.Abs((open ? 100 : 0) - rise.X) > 0.05f || (noteUntil != 0 && Now > noteUntil)); } }

        float Go(float v, float t, float k) { if (v == t) return t; v += (t - v) * k; if (Math.Abs(t - v) < 0.008f) return t; anim = true; return v; }

        public void Frame(float dt)
        {
            if (peek.Busy) peek.Frame(dt); if (!(open || shown)) return;
            dirty = anim = false; rise.T = open ? 100 : 0; rise.Step(dt, 260, 29); if (rise.Rest) rise.Set(rise.T);
            if (!open && rise.X <= 0.5f)
            {
                rise.Set(0); hot = -1; label = 0; foreach (var a in apps) { a.Hot = 0; a.Jump = 1; }
                if (shown) { N.ShowWindow(win.Hwnd, 0); win.Free(); if (ink != null) ink.Free(); shown = false; } return;
            }
            win.Alloc(); float k = 1 - (float)Math.Exp(-dt * 15); int loaded = 0; if (noteUntil != 0 && Now > noteUntil) noteUntil = 0; Layout();
            for (int i = 0; i < apps.Count; i++)
            {
                var a = apps[i]; float was = shown ? k : 1, d = (mouse - Center(i)) / 40; // az első képkockán már a helyén van minden
                a.Open = Go(a.Open, IsActive(a) ? 1 : 0, was); a.Run = Go(a.Run, a.Wins.Count > 0 ? 1 : 0, was); a.Hot = Go(a.Hot, over ? (float)Math.Exp(-d * d) : 0, k);
                if (a.Jump < 1) { a.Jump = Math.Min(1, a.Jump + dt * 1.7f); anim = true; }
                if (!a.Tried) { if (loaded++ < 2) Load(a); anim = true; }
            }
            for (int i = 0; i < 5; i++) sysHot[i] = Go(sysHot[i], hot == IdOf(i) ? 1 : 0, k);
            string s = noteUntil != 0 ? note : peek.Open ? "" : LabelFor(hot); float at = hot < 0 ? total / 2 : Center(hot);
            if (s != "") { if (label < 0.05f) labelX = at; labelText = s; labelX = Go(labelX, at, k * 1.3f > 1 ? 1 : k * 1.3f); }
            label = Go(label, s != "" && open ? 1 : 0, k); Draw();
            if (!shown) { N.ShowWindow(win.Hwnd, 4); shown = true; }
        }

        // ---------- elrendezés: Start | appok | rejtett ikonok, nyelv, hang, óra ----------
        static int IdOf(int i) { return i == 4 ? Start : Tray + i; }
        void Layout()
        {
            const float pad = 5, sep = 13; float x = pad; slots.Clear(); if (StartButton) { slots.Add(new Slot { Id = Start, X = x, W = H }); x += H + (apps.Count > 0 ? sep : 0); }
            for (int i = 0; i < apps.Count; i++) { slots.Add(new Slot { Id = i, X = x, W = H }); x += H; }
            mainW = x > pad ? x + pad : 0;
            if (Status)
            {
                statusX = mainW == 0 ? 0 : Look == 1 ? x + sep - pad : mainW + 10; x = statusX + pad;
                slots.Add(new Slot { Id = Tray, X = x, W = 28 }); x += 28; if (lang != "") { slots.Add(new Slot { Id = Lang, X = x, W = 34 }); x += 34; }
                slots.Add(new Slot { Id = Sound, X = x, W = 34 }); x += 34; slots.Add(new Slot { Id = Time, X = x, W = 56 }); x += 56; statusW = x + pad - statusX; total = x + pad;
            }
            else total = Math.Max(H, mainW);
            float max = win.W / S - 40; fit = total > max ? max / total : 1;
        }
        float LocalX(int px) { return (px - win.W / 2f) / (S * fit) + total / 2; }
        float LocalY(int py) { return HH + (py - win.Y - win.H) / (S * fit); }
        int ScreenX(float x) { return (int)((x - total / 2) * S * fit + win.W / 2f); }
        int Top { get { return win.Y + win.H - (int)((Under + H + 5) * S * fit); } }
        float Center(int id) { foreach (var s in slots) if (s.Id == id) return s.X + s.W / 2; return total / 2; }

        /// <summary>0..n-1 app, 1000 fölött a rendszergombok, -1 semmi.</summary>
        int At(float x) { foreach (var s in slots) if (x >= s.X && x < s.X + s.W) return s.Id; return -1; }

        string LabelFor(int id)
        {
            if (id < 0) return "";
            switch (id)
            {
                case Start: return L.T("Start");
                case Tray: return hidden.State != 0 ? "" : L.T("Hidden icons");
                case Lang: { var u = Culture(LangId()); string n = L.Now == 0 ? u.EnglishName : L.Cap(u.NativeName); int b = n.IndexOf(" ("); return b > 0 ? n.Substring(0, b) : n; }
                case Sound: return muted ? L.T("Muted") : L.F("Volume {0}%", Math.Round(volume * 100));
                case Time: return L.Day(DateTime.Now);
            }
            return id < apps.Count ? apps[id].Name : "";
        }

        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (m == 0x21) return (IntPtr)3;
            if (m == 0x20A) { if (hot == Sound) { Volume.Set(volume + ((short)(((long)w >> 16) & 0xFFFF) > 0 ? 0.02f : -0.02f)); if (muted) { Volume.Muted = false; muted = false; } volume = Volume.Get(); dirty = true; } return IntPtr.Zero; }
            if (m == 0x202 || m == 0x205 || m == 0x208)
            {
                Layout(); int i = At(LocalX(win.X + N.LoX(l))); dirty = true; if (LocalY(win.Y + N.HiY(l)) < HH - Under - H - 5) return IntPtr.Zero;
                peek.Hide(); peekOff = true; // kattintás után addig nem jön elő, amíg az egér másik gombra nem megy
                if (m == 0x205) { Menu(i); return IntPtr.Zero; }
                if (i >= 0 && i < apps.Count) { if (m == 0x208) Launch(apps[i]); else Press(apps[i]); return IntPtr.Zero; }
                switch (i)
                {
                    case Start: Combo(0x5B); break;
                    case Tray: hidden.Toggle(ScreenX(Center(Tray)), Top); break;
                    case Lang: NextLang(); scanAt = Now - 350; break;
                    case Sound: Combo(0x5B, 0x41); break; // Win+A: gyorsbeállítások
                    case Time: Combo(0x5B, 0x4E); break; // Win+N: naptár és értesítések
                }
                return IntPtr.Zero;
            }
            return N.DefWindowProcW(h, m, w, l);
        }

        void Menu(int i)
        {
            var a = i >= 0 && i < apps.Count ? apps[i] : null; IntPtr m = N.CreatePopupMenu();
            if (a != null)
            {
                N.AppendMenuW(m, 0, (IntPtr)1, L.T(a.Wins.Count > 0 ? "New window" : "Open"));
                N.AppendMenuW(m, 0, (IntPtr)2, L.T(a.Pinned ? "Unpin from dock" : "Pin to dock"));
                if (a.Wins.Count > 0) N.AppendMenuW(m, 0, (IntPtr)3, L.T(a.Wins.Count > 1 ? "Close all windows" : "Close window"));
                N.AppendMenuW(m, 0x800, IntPtr.Zero, null);
            }
            N.AppendMenuW(m, HideTaskbar ? 0 : 8u, (IntPtr)4, L.T("Show Windows taskbar"));
            N.AppendMenuW(m, 0, (IntPtr)5, L.T("Dock settings"));
            N.POINT p; N.GetCursorPos(out p); menu = true; N.SetForegroundWindow(win.Hwnd);
            int c = N.TrackPopupMenu(m, 0x100 | 0x20 | 0x4, p.X, Top - (int)(6 * S), 0, win.Hwnd, IntPtr.Zero);
            N.DestroyMenu(m); menu = false; dirty = true;
            if (c == 1) Launch(a);
            if (c == 2) { a.Pinned = !a.Pinned; Sort(); SavePins(); Scan(); }
            if (c == 3) foreach (var h in a.Wins.ToArray()) N.PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero);
            if (c == 4) { HideTaskbar = !HideTaskbar; Cfg.Set("dock_talca", HideTaskbar ? 1 : 0); Apply(); }
            if (c == 5 && OnSettings != null) OnSettings();
        }
        void Sort() { var l = new List<App>(); foreach (var a in apps) if (a.Pinned) l.Add(a); foreach (var a in apps) if (!a.Pinned) l.Add(a); apps.Clear(); apps.AddRange(l); }

        // ---------- rajz ----------
        void Draw()
        {
            float z = S * fit; if (ink == null || ink.S != z) { if (ink != null) ink.Free(); ink = new Ink(win, z); }
            ink.Begin(); var g = win.G; g.InterpolationMode = InterpolationMode.HighQualityBicubic; ink.Shift(win.W / 2f / z - total / 2, win.H / z - HH);
            float u = rise.X / 100, y0 = HH - Under - H, y1 = y0 + (1 - Math.Min(1.04f, u)) * (H + Under + 16), y2 = y0 + (1 - Math.Min(1.04f, u * 1.18f - .18f)) * (H + Under + 16); if (Look == 1) y2 = y1;
            if (Look == 1) ink.Glass(0, y1 - 5, total, H + 10, 21, 1); else { if (mainW > 0) ink.Glass(0, y1 - 5, mainW, H + 10, 21, 1); if (Status) ink.Glass(statusX, y2 - 5, statusW, H + 10, 21, 1); }
            if (StartButton && apps.Count > 0) { float lx = slots[1].X - 6.5f; ink.Line(lx, y1 + 14, lx, y1 + H - 14, .13f); }
            if (Status && Look == 1 && mainW > 0) ink.Line(statusX - 1.5f, y1 + 14, statusX - 1.5f, y1 + H - 14, .13f);
            foreach (var s in slots)
            {
                float cx = s.X + s.W / 2, y = s.Id >= Tray ? y2 : y1; if (s.Id < apps.Count) { Tile(apps[s.Id], s, y); continue; }
                float hv = sysHot[s.Id == Start ? 4 : s.Id - Tray], a = .8f + .2f * hv; ink.Fill(s.X + (s.Id == Start ? 2 : 0), y + (s.Id == Start ? 2 : 5), s.W - (s.Id == Start ? 4 : 0), H - (s.Id == Start ? 4 : 10), 13, .1f * hv);
                if (s.Id == Start) for (int i = 0; i < 4; i++) ink.Fill(cx - 8.25f + (i % 2) * 8.75f, y + H / 2 - 8.25f + (i / 2) * 8.75f, 7.75f, 7.75f, 2.2f, a);
                else if (s.Id == Tray) ink.Str("\uE70E", Ui.IconS, a, s.X, y, s.W, H, Al.Center);
                else if (s.Id == Lang) ink.Str(lang, Ui.Bold, a, s.X, y, s.W, H, Al.Center);
                else if (s.Id == Sound) ink.Str(muted || volume < 0.005f ? "\uE74F" : volume < 0.34f ? "\uE993" : volume < 0.67f ? "\uE994" : "\uE995", Ui.IconM, a, s.X, y, s.W, H, Al.Center);
                else { ink.Str(clock, Ui.Bold, .94f, s.X, y + 7, s.W, 17, Al.Center); ink.Str(L.Date(DateTime.Now), Ui.Small, .6f + .2f * hv, s.X, y + 23, s.W, 15, Al.Center); }
            }
            if (label > 0.02f && labelText != "")
            {
                float tw = Math.Min(280, ink.Width(labelText, Ui.Bold) + 26); ink.Glass(labelX - tw / 2, y0 - 50 + (1 - label) * 5, tw, 30, 15, label, .4f); ink.Str(labelText, Ui.Bold, label, labelX - tw / 2 + 8, y0 - 50 + (1 - label) * 5, tw - 16, 30, Al.Center);
            }
            ink.End(rise.X / 45);
        }

        /// <summary>Egy app: az egér alatt az ikon kiemelkedik. Pont jelzi, ha fut, színes vonal, ha éppen azt használod.</summary>
        void Tile(App a, Slot s, float y)
        {
            var g = win.G; ink.Fill(s.X, y, s.W, H, 13, .01f, Color.Black); ink.Fill(s.X + 2, y + 2, s.W - 4, H - 4, 13, .09f * a.Open);
            float hop = (float)Math.Abs(Math.Sin(a.Jump * Math.PI * 2)) * 9 * (1 - a.Jump), px = IconPx * (1 + .2f * a.Hot), ix = s.X + H / 2 - px / 2, iy = y + H / 2 - 2.5f * a.Run + IconPx / 2 - px - hop + 1;
            if (a.Icon == null) { ink.Fill(ix, iy, px, px, 8, .22f, Ui.Tone(rh.Accent)); ink.Str(a.Name.Substring(0, 1).ToUpperInvariant(), Ui.Bold, 1, Ui.Tone(rh.Accent), ix, iy, px, px, Al.Center); }
            else if (Mono) Gray(a.Icon, ix, iy, px, Math.Max(a.Hot, a.Open)); else g.DrawImage(a.Icon, ix, iy, px, px);
            if (a.Run < .02f) return; float w = 4 + (a.Wins.Count > 1 ? 5 : 0) * (1 - a.Open) + 10 * a.Open; ink.Fill(s.X + H / 2 - w / 2, y + H - 6, w, 3, 1.5f, a.Run * (.55f + .45f * a.Open), Ui.Mix(Ui.Fg, Ui.Tone(rh.Accent), a.Open));
        }
        /// <summary>Egyszínű ikon, amely rámutatáskor kapja vissza a színeit.</summary>
        void Gray(Bitmap b, float x, float y, float px, float color)
        {
            float k = color, r = 0.30f * (1 - k), n = 0.59f * (1 - k), u = 0.11f * (1 - k);
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix(new[] { new[] { r + k, r, r, 0, 0 }, new[] { n, n + k, n, 0, 0 }, new[] { u, u, u + k, 0, 0 }, new[] { 0, 0, 0, 1f, 0 }, new[] { 0, 0, 0, 0, 1f } }));
                win.G.DrawImage(b, new[] { new PointF(x, y), new PointF(x + px, y), new PointF(x, y + px) }, new RectangleF(0, 0, b.Width, b.Height), GraphicsUnit.Pixel, ia);
            }
        }
    }
}
