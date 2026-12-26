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
    /// Mini dock a tálca helyett: különálló, lebegő lapkák. Az éppen használt app lapkája kinyúlik és kiírja a nevét.
    /// A képernyő alsó széléről úszik fel, és amíg nem látszik, nem dolgozik.
    /// </summary>
    class Dock
    {
        class App
        {
            public string Key, Spec, Name; public bool Pinned, Tried; public Bitmap Icon;
            public readonly List<IntPtr> Wins = new List<IntPtr>(); public float Open, Hot, Run, TextW, Jump = 1;
        }
        struct Slot { public int Id; public float X, W; }

        [DllImport("user32")] static extern void keybd_event(byte vk, byte scan, uint f, IntPtr x);
        [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32")] static extern int GetKeyboardLayoutList(int n, IntPtr[] l);

        const int Start = 1000, Tray = 1010, Lang = 1011, Sound = 1012, Time = 1013;
        const float H = 46, Under = 10, HH = 106, IconPx = 26, R = 15, StatusPad = 5;
        static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
        static readonly Color Ground = Color.FromArgb(18, 18, 21);
        readonly float dpi; float S; readonly Rhythm rh; Layer win; readonly Layer edge; readonly HiddenIcons hidden = new HiddenIcons();
        readonly List<App> apps = new List<App>(); readonly List<Slot> slots = new List<Slot>(); float total, statusX, statusW, fit = 1;
        readonly GraphicsPath path = new GraphicsPath(); readonly SolidBrush br = new SolidBrush(Color.White); readonly Pen pen = new Pen(Color.White, 1);
        readonly Font fIcon = new Font("Segoe Fluent Icons", 16, GraphicsUnit.Pixel), fSmallIcon = new Font("Segoe Fluent Icons", 11, GraphicsUnit.Pixel);
        readonly Font fName = new Font("Segoe UI Variable Text Semibold", 13, GraphicsUnit.Pixel), fDate = new Font("Segoe UI Variable Small", 11, GraphicsUnit.Pixel);
        readonly StringFormat center = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        readonly StringFormat left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

        public bool Enabled, HideTaskbar, Stay, StartButton, Status, Mono; public int Size, Look; // Look: 0 lapkák, 1 egy sáv, 2 csak ikonok
        public Action OnSettings;
        bool open, shown, menu, dirty, anim, armed; Spring rise; int edgeAt, leaveAt, scanAt, noteUntil, hot = -1;
        readonly float[] sysHot = new float[5]; float label, labelX, volume; string labelText = "", note = "", clock = "", lang = ""; IntPtr fg;

        static int Now { get { return Environment.TickCount; } }

        public Dock(float scale, Rhythm r)
        {
            dpi = scale; rh = r;
            Enabled = Cfg.On("dock", true); HideTaskbar = Cfg.On("dock_talca", true); Stay = Cfg.On("dock_marad", false); Mono = Cfg.On("dock_szurke", false);
            StartButton = Cfg.On("dock_start", true); Status = Cfg.On("dock_gyors", true);
            Size = Math.Max(0, Math.Min(2, Cfg.Int("dock_meret", 1))); Look = Math.Max(0, Math.Min(2, Cfg.Int("dock_stilus", 0)));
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
            if (win == null) { win = new Layer("Suttogás dock", N.EX_TOP | N.EX_NOACT, 0, N.GetSystemMetrics(1) - h, w, h, false); win.Handler = Message; }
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
        public void Peek() { if (!Enabled) return; Show(); leaveAt = Now + 1800; }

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
            string c = DateTime.Now.ToString("HH:mm"), l = LangNow(); float v = Volume.Get();
            if (force || c != clock || l != lang || Math.Abs(v - volume) > 0.004f) { clock = c; lang = l; volume = v; dirty = true; }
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
            if (!Enabled || Desk.Fullscreen) { if (open) dirty = true; open = false; edgeAt = 0; return; }
            N.POINT p; N.GetCursorPos(out p);
            bool atEdge = p.Y >= N.GetSystemMetrics(1) - 2 && p.X >= 0 && p.X < win.W;
            if (!atEdge || GetAsyncKeyState(1) < 0) edgeAt = 0; // húzás közben nem ugrik fel
            else if (!open && edgeAt != 0 && Now - edgeAt > 90) { edgeAt = 0; Show(); }
            if (Stay && Desk.OnDesktop && !open) Show();
            if (!open) return;
            // Csak másik app vagy az asztal számít: a rendszerpanelek alatt a sorrend és a szélesség marad, semmi nem csúszik el az egér alól.
            if (fg != Desk.Fg && (Desk.OnDesktop || apps.Exists(a => a.Wins.Contains(Desk.Fg)))) { fg = Desk.Fg; dirty = true; }
            if (Now - scanAt > 500) { Scan(); ReadStatus(false); }
            Layout();
            float x = LocalX(p.X), y = LocalY(p.Y);
            bool near = x > -18 && x < total + 18 && y > HH - Under - H - 12;
            if (atEdge || near || menu || hidden.State != 0 || (Stay && Desk.OnDesktop)) { if (leaveAt == 0 || Now - leaveAt > 0) leaveAt = 0; }
            else if (leaveAt == 0) leaveAt = Now + 380;
            else if (Now - leaveAt >= 0) { open = false; leaveAt = 0; dirty = true; }
            int n = near ? At(x) : -1;
            if (n != hot) { hot = n; dirty = true; }
        }
        public int Poll { get { return hidden.State != 0 && hidden.State != 3 ? 15 : open || hidden.State != 0 ? 40 : edgeAt != 0 ? 20 : 1000; } }
        public bool Busy { get { return (open || shown) && (dirty || anim || !rise.Rest || Math.Abs((open ? 100 : 0) - rise.X) > 0.05f || (noteUntil != 0 && Now > noteUntil)); } }

        float Go(float v, float t, float k) { if (v == t) return t; v += (t - v) * k; if (Math.Abs(t - v) < 0.008f) return t; anim = true; return v; }

        public void Frame(float dt)
        {
            dirty = anim = false;
            rise.T = open ? 100 : 0; rise.Step(dt, 300, 31); if (rise.Rest) rise.Set(rise.T);
            if (!open && rise.X <= 0.5f)
            {
                rise.Set(0); hot = -1; label = 0; foreach (var a in apps) { a.Hot = 0; a.Jump = 1; }
                if (shown) { N.ShowWindow(win.Hwnd, 0); win.Free(); shown = false; } return;
            }
            win.Alloc(); float k = 1 - (float)Math.Exp(-dt * 15); int loaded = 0;
            if (noteUntil != 0 && Now > noteUntil) noteUntil = 0;
            foreach (var a in apps)
            {
                if (a.TextW == 0) a.TextW = Math.Min(130, win.G.MeasureString(a.Name, fName, 1000, left).Width + 2);
                float was = shown ? k : 1; // az első képkockán már a helyén van minden
                a.Open = Go(a.Open, IsActive(a) ? 1 : 0, was); a.Run = Go(a.Run, a.Wins.Count > 0 ? 1 : 0, was);
                a.Hot = Go(a.Hot, hot >= 0 && hot < apps.Count && apps[hot] == a ? 1 : 0, k);
                if (a.Jump < 1) { a.Jump = Math.Min(1, a.Jump + dt * 1.7f); anim = true; }
                if (!a.Tried) { if (loaded++ < 2) Load(a); anim = true; }
            }
            for (int i = 0; i < 5; i++) sysHot[i] = Go(sysHot[i], hot == IdOf(i) ? 1 : 0, k);
            Layout();
            string s = noteUntil != 0 ? note : LabelFor(hot); float at = hot < 0 ? total / 2 : Center(hot);
            if (s != "") { if (label < 0.05f) labelX = at; labelText = s; labelX = Go(labelX, at, k * 1.3f > 1 ? 1 : k * 1.3f); }
            label = Go(label, s != "" && open ? 1 : 0, k);
            Draw();
            if (!shown) { N.ShowWindow(win.Hwnd, 4); shown = true; }
        }

        // ---------- elrendezés: Start | appok | rejtett ikonok, nyelv, hang, óra ----------
        static int IdOf(int i) { return i == 4 ? Start : Tray + i; }
        void Layout()
        {
            float pad = Look == 1 ? 5 : 0, gap = Look == 0 ? 6 : 2, sep = Look == 1 ? 13 : 14, x = pad;
            slots.Clear();
            if (StartButton) { slots.Add(new Slot { Id = Start, X = x, W = H }); x += H + sep; }
            for (int i = 0; i < apps.Count; i++) { float w = H + apps[i].Open * (apps[i].TextW + 9); slots.Add(new Slot { Id = i, X = x, W = w }); x += w + gap; }
            if (apps.Count > 0) x -= gap;
            if (Status)
            {
                x += sep; statusX = x; x += Look == 1 ? 0 : StatusPad;
                slots.Add(new Slot { Id = Tray, X = x, W = 30 }); x += 30;
                if (lang != "") { slots.Add(new Slot { Id = Lang, X = x, W = 34 }); x += 34; }
                slots.Add(new Slot { Id = Sound, X = x, W = 34 }); x += 34;
                slots.Add(new Slot { Id = Time, X = x, W = 54 }); x += 54;
                x += Look == 1 ? 0 : StatusPad; statusW = x - statusX;
            }
            total = x + pad; float max = win.W / S - 40; fit = total > max ? max / total : 1;
        }
        float LocalX(int px) { return (px - win.W / 2f) / (S * fit) + total / 2; }
        float LocalY(int py) { return HH + (py - win.Y - win.H) / (S * fit); }
        int ScreenX(float x) { return (int)((x - total / 2) * S * fit + win.W / 2f); }
        int Top { get { return win.Y + win.H - (int)((Under + H) * S * fit); } }
        float Center(int id) { foreach (var s in slots) if (s.Id == id) return s.X + s.W / 2; return total / 2; }

        /// <summary>0..n-1 app, 1000 fölött a rendszergombok, -1 semmi.</summary>
        int At(float x) { foreach (var s in slots) if (x >= s.X && x < s.X + s.W) return s.Id; return -1; }

        string LabelFor(int id)
        {
            if (id < 0) return "";
            switch (id)
            {
                case Start: return "Start";
                case Tray: return hidden.State != 0 ? "" : "Hidden icons";
                case Lang: { string n = Culture(LangId()).EnglishName; int b = n.IndexOf(" ("); return b > 0 ? n.Substring(0, b) : n; }
                case Sound: return "Volume " + Math.Round(volume * 100) + "%";
                case Time: return DateTime.Now.ToString("dddd, MMMM d", En);
            }
            return id < apps.Count && !IsActive(apps[id]) ? apps[id].Name : "";
        }

        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (m == 0x21) return (IntPtr)3;
            if (m == 0x20A) { if (hot == Sound) { Volume.Set(volume + ((short)(((long)w >> 16) & 0xFFFF) > 0 ? 0.02f : -0.02f)); volume = Volume.Get(); dirty = true; } return IntPtr.Zero; }
            if (m == 0x202 || m == 0x205 || m == 0x208)
            {
                Layout(); int i = At(LocalX(win.X + N.LoX(l))); dirty = true;
                if (LocalY(win.Y + N.HiY(l)) < HH - Under - H) return IntPtr.Zero;
                if (m == 0x205) { Menu(i); return IntPtr.Zero; }
                if (i >= 0 && i < apps.Count) { if (m == 0x208) Launch(apps[i]); else Press(apps[i]); return IntPtr.Zero; }
                switch (i)
                {
                    case Start: Combo(0x5B); break;
                    case Tray: hidden.Toggle(ScreenX(Center(Tray)), Top); break;
                    case Lang: NextLang(); scanAt = Now - 350; break;
                    case Sound: Combo(0x5B, 0x41); break; // Win+A: gyorsbeállítások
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
                N.AppendMenuW(m, 0, (IntPtr)1, a.Wins.Count > 0 ? "New window" : "Open");
                N.AppendMenuW(m, 0, (IntPtr)2, a.Pinned ? "Unpin from dock" : "Pin to dock");
                if (a.Wins.Count > 0) N.AppendMenuW(m, 0, (IntPtr)3, a.Wins.Count > 1 ? "Close all windows" : "Close window");
                N.AppendMenuW(m, 0x800, IntPtr.Zero, null);
            }
            N.AppendMenuW(m, HideTaskbar ? 0 : 8u, (IntPtr)4, "Show Windows taskbar");
            N.AppendMenuW(m, 0, (IntPtr)5, "Dock settings");
            N.POINT p; N.GetCursorPos(out p); menu = true;
            N.SetForegroundWindow(win.Hwnd);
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
        static float Clamp(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        SolidBrush Ink(float a, Color c) { br.Color = Color.FromArgb((int)(255 * Clamp(a)), c); return br; }
        void Box(float x, float y, float w, float h, float r)
        {
            r = Math.Max(0.1f, Math.Min(r, Math.Min(w, h) / 2)); float d = r * 2; path.Reset();
            path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90); path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90); path.CloseFigure();
        }
        /// <summary>Egy lapka: puha árnyék, sötét felület, hajszálvékony perem.</summary>
        void Plate(float x, float y, float w, float h, float r, Color c, float a)
        {
            if (a < 0.02f) return; var g = win.G; pen.Width = 1.4f;
            for (int i = 5; i >= 0; i--) { Box(x - i, y - i + 0.3f * i, w + 2 * i, h + 2 * i, r + i); pen.Color = Color.FromArgb((int)(a * 7 * (6 - i)), 0, 0, 0); g.DrawPath(pen, path); }
            Box(x, y, w, h, r); g.FillPath(Ink(a * 0.95f, c), path);
            pen.Width = 1; pen.Color = Color.FromArgb((int)(a * 24), 255, 255, 255); Box(x + 0.5f, y + 0.5f, w - 1, h - 1, r - 0.5f); g.DrawPath(pen, path);
        }
        /// <summary>A lapkák középről kifelé, egymás után érkeznek.</summary>
        float Lift(float x) { float d = total < 1 ? 0 : Math.Abs(x / total - 0.5f) * 2, u = rise.X / 100; return (1 - Math.Min(1.05f, u * (1 + 0.45f * d) - 0.45f * d)) * (H + Under + 8); }

        void Draw()
        {
            var g = win.G; var white = Color.White; float z = S * fit;
            g.ResetTransform(); g.ResetClip(); g.Clear(Color.Transparent); g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TranslateTransform(win.W / 2f, win.H); g.ScaleTransform(z, z); g.TranslateTransform(-total / 2, -HH);
            float y0 = HH - Under - H;
            if (Look == 1)
            {
                float y = y0 + Lift(total / 2); Plate(0, y - 5, total, H + 10, 20, Ground, 1);
                pen.Color = Color.FromArgb(24, 255, 255, 255);
                if (StartButton && apps.Count > 0) { float lx = slots[1].X - 6.5f; g.DrawLine(pen, lx, y + 13, lx, y + H - 13); }
                if (Status) g.DrawLine(pen, statusX - 6.5f, y + 13, statusX - 6.5f, y + H - 13);
            }
            else if (Status) Plate(statusX, y0 + Lift(statusX + statusW / 2), statusW, H, R, Ground, 1);

            foreach (var s in slots)
            {
                float cx = s.X + s.W / 2, y = y0 + (Look == 1 ? Lift(total / 2) : s.Id >= Tray ? Lift(statusX + statusW / 2) : Lift(cx));
                if (s.Id < apps.Count) { Tile(apps[s.Id], s, y); continue; }
                float hv = sysHot[s.Id == Start ? 4 : s.Id - Tray], ink = 0.78f + 0.22f * hv;
                if (s.Id == Start)
                {
                    if (Look != 1) Plate(s.X, y, H, H, R, Mix(Ground, white, 0.1f * hv), 1); else Glow(s.X, y, H, H, hv, R);
                    for (int i = 0; i < 4; i++) { Box(cx - 8.25f + (i % 2) * 8.75f, y + H / 2 - 8.25f + (i / 2) * 8.75f, 7.75f, 7.75f, 1.8f); g.FillPath(Ink(ink, white), path); }
                    continue;
                }
                if (s.Id != Time) Glow(s.X, y + 6, s.W, H - 12, hv, 10); // az óra csak kijelző
                var box = new RectangleF(s.X, y, s.W, H);
                if (s.Id == Tray) g.DrawString("\uE70E", fSmallIcon, Ink(ink, white), box, center);
                else if (s.Id == Lang) g.DrawString(lang, fName, Ink(ink, white), box, center);
                else if (s.Id == Sound) g.DrawString(volume < 0.005f ? "\uE74F" : volume < 0.34f ? "\uE993" : volume < 0.67f ? "\uE994" : "\uE995", fIcon, Ink(ink, white), box, center);
                else
                {
                    g.DrawString(clock, fName, Ink(0.92f + 0.08f * hv, white), new RectangleF(s.X, y + 7, s.W, 17), center);
                    g.DrawString(DateTime.Now.ToString("MMM d", En), fDate, Ink(0.55f + 0.2f * hv, white), new RectangleF(s.X, y + 23, s.W, 15), center);
                }
            }

            if (label > 0.02f && labelText != "")
            {
                float tw = Math.Min(280, g.MeasureString(labelText, fName, 600, center).Width) + 22, ly = y0 - 38 - (Look == 1 ? 5 : 0) + (1 - label) * 5;
                Plate(labelX - tw / 2, ly, tw, 28, 10, Ground, label);
                g.DrawString(labelText, fName, Ink(label, white), new RectangleF(labelX - tw / 2 + 8, ly, tw - 16, 28), center);
            }
            win.Present((byte)(255 * Clamp(rise.X / 45)));
        }

        void Glow(float x, float y, float w, float h, float a, float r) { if (a < 0.02f) return; Box(x, y, w, h, r); win.G.FillPath(Ink(0.1f * a, Color.White), path); }

        void Tile(App a, Slot s, float y)
        {
            var g = win.G; var c = Mix(Mix(Ground, Color.White, 0.1f * a.Hot), rh.Accent, 0.2f * a.Open);
            y -= 2 * a.Hot; float shown = Look == 0 ? 1 : a.Open;
            Box(s.X, y, s.W, H, R); g.FillPath(Ink(0.01f, Ground), path); // a rés a rajz körül is kattintható
            if (Look == 1) { Glow(s.X, y, s.W, H, Math.Max(a.Hot, a.Open * 0.9f), R); }
            else { if (Look == 2) Plate(s.X, y, s.W, H, R, Ground, 0.9f * a.Hot * (1 - a.Open)); Plate(s.X, y, s.W, H, R, c, shown); }

            float hop = (float)Math.Abs(Math.Sin(a.Jump * Math.PI * 2)) * 9 * (1 - a.Jump), px = IconPx * (1 + 0.08f * a.Hot);
            float ix = s.X + H / 2 - px / 2, iy = y + H / 2 - 1.5f * a.Run * (1 - a.Open) - px / 2 - hop;
            if (a.Icon == null)
            {
                Box(ix, iy, px, px, 8); g.FillPath(Ink(0.22f, rh.Accent), path);
                g.DrawString(a.Name.Substring(0, 1).ToUpperInvariant(), fName, Ink(1, rh.Accent), new RectangleF(ix, iy, px, px), center);
            }
            else if (Mono) Gray(a.Icon, ix, iy, px, Math.Max(a.Hot, a.Open));
            else g.DrawImage(a.Icon, ix, iy, px, px);

            // Futó app: pont az ikon alatt, több ablaknál kettő.
            float dots = a.Run * (1 - a.Open);
            if (dots > 0.02f)
            {
                bool two = a.Wins.Count > 1; float mx = s.X + H / 2, my = y + H - 6.5f;
                if (Look == 2) for (int i = 0; i < (two ? 2 : 1); i++) g.FillEllipse(Ink(0.35f * dots, Color.Black), mx - 2.5f + (two ? (i == 0 ? -3 : 3) : 0), my - 1, 5, 5); // világos háttéren is látszik
                for (int i = 0; i < (two ? 2 : 1); i++) g.FillEllipse(Ink(0.7f * dots, Color.White), mx - 1.5f + (two ? (i == 0 ? -3 : 3) : 0), my, 3, 3);
            }
            if (a.Open > 0.05f)
            {
                var st = g.Save(); g.SetClip(new RectangleF(s.X, y, s.W - 6, H), CombineMode.Intersect);
                g.DrawString(a.Name, fName, Ink(a.Open * a.Open, Color.White), new RectangleF(s.X + H - 4, y, a.TextW + 1, H), left);
                g.Restore(st);
            }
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
