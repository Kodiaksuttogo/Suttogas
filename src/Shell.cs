using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Beállítások egyetlen szövegfájlban, az exe mellett.</summary>
    static class Cfg
    {
        static readonly Dictionary<string, string> d = new Dictionary<string, string>();
        static string path; /// <summary>Még nincs mentett beállítás: friss telepítés.</summary>
        public static bool Fresh { get { return d.Count == 0; } }
        public static void Load(string dir)
        {
            path = Path.Combine(dir, "suttogas.ini");
            try
            {
                foreach (var line in File.ReadAllLines(path)) { int i = line.IndexOf('='); if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1); }
            }
            catch (IOException) { }
        }
        public static string Str(string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; }
        public static int Int(string k, int def) { int v; return int.TryParse(Str(k, ""), out v) ? v : def; }
        public static bool On(string k, bool def) { return Int(k, def ? 1 : 0) != 0; }
        public static void Set(string k, object v)
        {
            string s = Convert.ToString(v, CultureInfo.InvariantCulture), was;
            if (d.TryGetValue(k, out was) && was == s) return;
            d[k] = s;
            var l = new List<string>(); foreach (var p in d) l.Add(p.Key + "=" + p.Value);
            Write(path, l.ToArray());
        }
        /// <summary>Előbb külön fájlba ír, hogy egy áramszünet ne vihesse el a régi tartalmat.</summary>
        public static bool Write(string file, string[] lines)
        {
            try { File.WriteAllLines(file + ".uj", lines); if (File.Exists(file)) File.Replace(file + ".uj", file, null); else File.Move(file + ".uj", file); return true; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { File.WriteAllLines(file, lines); File.Delete(file + ".uj"); return true; } catch (IOException) { } catch (UnauthorizedAccessException) { } return false; // vírusirtó vagy szinkronprogram foghatja a fájlt
        }
    }

    /// <summary>Mi van most elöl: asztal, teljes méretű ablak vagy teljes képernyős játék.</summary>
    static class Desk
    {
        public static bool Fullscreen, Maximized, OnDesktop;
        public static IntPtr Fg;
        public static N.RECT FgRect;
        static readonly uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        public static void Refresh()
        {
            IntPtr h = N.GetForegroundWindow();
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            if (h == IntPtr.Zero || pid == me) return;
            Fg = h;
            string c = N.Class(h);
            OnDesktop = c == "Progman" || c == "WorkerW";
            bool shell = OnDesktop || c == "Shell_TrayWnd" || c == "Windows.UI.Core.CoreWindow" || c == "XamlExplorerHostIslandWindow" || c == "ForegroundStaging";
            N.GetWindowRect(h, out FgRect);
            int sw = N.GetSystemMetrics(0), sh = N.GetSystemMetrics(1);
            bool covers = FgRect.L <= 0 && FgRect.T <= 0 && FgRect.R >= sw && FgRect.B >= sh;
            bool caption = (N.GetWindowLongW(h, -16) & 0xC00000) == 0xC00000;
            Maximized = !shell && N.IsZoomed(h);
            Fullscreen = !shell && covers && !(Maximized && caption);
        }

        /// <summary>
        /// Az asztal gombja. Mindig a valódi állapotot nézi: ha van nyitott ablak, lerakja, ha nincs, visszahozza őket.
        /// (Egy saját kapcsoló elcsúszna, amikor közben Alt+Tabbal vagy a tálcáról jön elő egy ablak.)
        /// </summary>
        public static void ToggleDesktop() { N.PostMessageW(N.FindWindowW("Shell_TrayWnd", null), 0x111, (IntPtr)(AnyOpen() ? 419 : 416), IntPtr.Zero); }
        static bool AnyOpen()
        {
            bool any = false;
            N.EnumWindows((h, l) =>
            {
                int ex = N.GetWindowLongW(h, -20), cloak;
                if (!N.IsWindowVisible(h) || N.IsIconic(h) || (N.GetWindowLongW(h, -16) & 0x20000) == 0) return true; // csak ami lerakható
                if ((ex & 0x40000) == 0 && (N.GetWindow(h, 4) != IntPtr.Zero || (ex & N.EX_TOOL) != 0)) return true;
                if (N.DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0) return true; // másik virtuális asztalon van
                any = true; return false;
            }, IntPtr.Zero);
            return any;
        }

        /// <summary>Annak a képernyőnek a szabad területe, amelyiken a pont van.</summary>
        public static N.RECT Area(int x, int y)
        {
            var i = new N.MONINFO { size = Marshal.SizeOf(typeof(N.MONINFO)) };
            return N.GetMonitorInfoW(N.MonitorFromPoint(new N.POINT { X = x, Y = y }, 2), ref i) ? i.work : WorkArea();
        }

        public static N.RECT WorkArea()
        {
            var r = new N.RECT(); N.SystemParametersInfoW(0x30, 0, ref r, 0); return r;
        }
    }

    /// <summary>Csend: asztali ikonok el, tálca behúzva. Kilépéskor minden visszaáll.</summary>
    static class Quiet
    {
        public static bool On;

        static IntPtr Icons()
        {
            IntPtr found = IntPtr.Zero;
            IntPtr v = N.FindWindowExW(N.FindWindowW("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
            if (v == IntPtr.Zero)
                N.EnumWindows((h, l) =>
                {
                    if (N.Class(h) != "WorkerW") return true;
                    v = N.FindWindowExW(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                    return v == IntPtr.Zero;
                }, IntPtr.Zero);
            if (v != IntPtr.Zero) found = N.FindWindowExW(v, IntPtr.Zero, "SysListView32", null);
            return found;
        }

        public static void Toggle() { Cfg.Set("csend", On ? 0 : 1); if (On) Restore(); else Apply(); }
        public static void Apply() { On = true; Taskbar.Update(); N.ShowWindow(Icons(), 0); }
        public static void Restore() { if (!On) return; On = false; Taskbar.Update(); N.ShowWindow(Icons(), 5); }
    }

    /// <summary>
    /// A Windows tálcája egy helyen: a Csend behúzza, a dock elrejti. Az eredeti állapotot megjegyzi,
    /// és akkor is visszaállítja a következő indításkor, ha a program váratlanul állt le.
    /// </summary>
    static class Taskbar
    {
        public static bool DockHides, Hold; static bool active; // Hold: amíg a rejtett ikonok ablaka nyílik

        static IntPtr Tray { get { return N.FindWindowW("Shell_TrayWnd", null); } }
        static N.APPBAR Bar() { return new N.APPBAR { size = Marshal.SizeOf(typeof(N.APPBAR)), h = Tray }; }
        static int State() { var d = Bar(); return (int)N.SHAppBarMessage(4, ref d); }
        static void State(int s) { var d = Bar(); d.l = (IntPtr)s; N.SHAppBarMessage(10, ref d); }

        public static void Update()
        {
            bool need = Quiet.On || DockHides; string saved = Cfg.Str("talca_eredeti", "");
            if (need) { if (saved == "") Cfg.Set("talca_eredeti", State()); State(1); active = true; }
            if (!Hold) Clear(false); // ha egy korábbi futás átlátszón hagyta volna
            N.ShowWindow(Tray, DockHides ? 0 : 5);
            if (!need && (active || saved != "")) { State(Cfg.Int("talca_eredeti", 0)); Cfg.Set("talca_eredeti", ""); active = false; }
        }
        [DllImport("user32")] static extern int SetWindowLongW(IntPtr h, int i, int v);
        /// <summary>Láthatatlanul (teljesen átlátszón) hozza vissza a tálcát, mert a Windows csak így nyitja meg a paneljeit.</summary>
        public static void Ghost(bool on)
        {
            if (on) { Hold = true; if (DockHides) { Clear(true); N.ShowWindow(Tray, 8); } }
            else { Hold = false; if (DockHides) N.ShowWindow(Tray, 0); Clear(false); }
        }
        static void Clear(bool on)
        {
            IntPtr t = Tray; int ex = N.GetWindowLongW(t, -20);
            if (on) { SetWindowLongW(t, -20, ex | 0x80000); N.SetLayeredWindowAttributes(t, 0, 0, 2); }
            else if ((ex & 0x80000) != 0) { N.SetLayeredWindowAttributes(t, 0, 255, 2); SetWindowLongW(t, -20, ex & ~0x80000); }
        }

        /// <summary>A Windows néha magától előveszi a tálcát, ilyenkor újra elrejti.</summary>
        public static void Keep() { if (DockHides && !Hold && N.IsWindowVisible(Tray)) N.ShowWindow(Tray, 0); }
        public static void Release() { DockHides = Hold = false; Quiet.Restore(); Update(); }
    }
    /// <summary>Fókusz: finoman elsötétít mindent az éppen használt ablak mögött.</summary>
    class Dimmer
    {
        readonly Layer win;
        float a, target; bool shown;
        public bool On { get; private set; }

        public Dimmer()
        {
            win = new Layer("Suttogás fókusz", N.EX_TRANSP | N.EX_NOACT, N.GetSystemMetrics(76), N.GetSystemMetrics(77), N.GetSystemMetrics(78), N.GetSystemMetrics(79), false);
            N.SetLayeredWindowAttributes(win.Hwnd, 0, 0, 2);
        }
        public void Set(bool on) { On = on; Follow(); }
        public bool Busy { get { return Math.Abs(a - target) > 0.5f; } }

        public void Follow()
        {
            target = On && !Desk.OnDesktop && !Desk.Fullscreen && Desk.Fg != IntPtr.Zero ? Opt.Dim * 2.55f : 0;
            if (target > 0)
            {
                bool top = (N.GetWindowLongW(Desk.Fg, -20) & N.EX_TOP) != 0;
                N.SetWindowPos(win.Hwnd, top ? (IntPtr)(-2) : Desk.Fg, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACT | N.SWP_SHOW);
                shown = true;
            }
        }
        public void Step(float dt)
        {
            if (!Busy) { if (target == 0 && shown) { N.ShowWindow(win.Hwnd, 0); shown = false; } return; }
            a += (target - a) * (1 - (float)Math.Exp(-dt * 9));
            if (Math.Abs(a - target) <= 0.5f) a = target;
            N.SetLayeredWindowAttributes(win.Hwnd, 0, (byte)a, 2);
        }
    }

    static class Autostart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool On
        {
            get { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.GetValue("Suttogas") != null; }
            set
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key))
                    if (value) k.SetValue("Suttogas", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --halk");
                    else k.DeleteValue("Suttogas", false);
            }
        }
    }

    /// <summary>Processzor és memória, másodpercenként legfeljebb egyszer kérdezve.</summary>
    static class Stats
    {
        public static int Cpu; public static float RamUsed, RamTotal;
        static long i0, t0; static int at;
        public static bool Refresh()
        {
            if (Environment.TickCount - at < 1000) return false;
            at = Environment.TickCount;
            long i, k, u; N.GetSystemTimes(out i, out k, out u);
            long t = k + u;
            if (t0 != 0 && t > t0) Cpu = (int)Math.Round(100.0 * (1 - (double)(i - i0) / (t - t0)));
            i0 = i; t0 = t;
            var m = new N.MEMSTAT { len = 64 }; N.GlobalMemoryStatusEx(ref m);
            RamTotal = m.total / 1073741824f; RamUsed = (m.total - m.avail) / 1073741824f;
            return true;
        }
    }
}
