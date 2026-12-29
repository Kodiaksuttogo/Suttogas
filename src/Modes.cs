using System;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Meleg fény: a Windows nagyítójának színszűrőjével, ezért a fekete fekete marad, és ha a program leáll, magától megszűnik.</summary>
    static class Warm
    {
        [DllImport("Magnification")] static extern bool MagInitialize();
        [DllImport("Magnification")] static extern bool MagUninitialize();
        [DllImport("Magnification")] static extern bool MagSetFullscreenColorEffect(float[] m);
        public static bool On; public static int Strength; static float now, shown; static bool ready;
        static float Goal { get { return On && !Desk.Fullscreen ? Strength / 100f : 0; } } // játék és film közben szünetel
        public static bool Busy { get { return now != Goal; } }
        public static void Load() { Strength = Math.Max(20, Math.Min(100, Cfg.Int("meleg_ero", 55))); }
        public static void Step(float dt)
        {
            float g = Goal; if (now == g) return; now = now < g ? Math.Min(g, now + dt * 1.3f) : Math.Max(g, now - dt * 1.3f); if (Math.Abs(now - shown) < .008f && now != g) return;
            if (!ready && !(ready = MagInitialize())) { On = false; now = 0; return; } shown = now;
            MagSetFullscreenColorEffect(new[] { 1, 0, 0, 0, 0, 0, 1 - .3f * now, 0, 0, 0, 0, 0, 1 - .62f * now, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1f });
            if (now == 0) { MagUninitialize(); ready = false; }
        }
        public static void Release() { if (ready) { MagUninitialize(); ready = false; } On = false; now = 0; }
    }

    /// <summary>Ébren tartás: se a képernyő, se a gép nem alszik el, amíg be van kapcsolva.</summary>
    static class Awake
    {
        [DllImport("kernel32")] static extern uint SetThreadExecutionState(uint f); static bool on;
        public static bool On { get { return on; } set { on = value; SetThreadExecutionState(value ? 0x80000003 : 0x80000000); } }
    }

    /// <summary>Az utoljára használt ablak felül tartása.</summary>
    static class Pinned
    {
        [DllImport("user32")] static extern bool IsWindow(IntPtr h); static readonly System.Collections.Generic.List<IntPtr> ours = new System.Collections.Generic.List<IntPtr>();
        static bool Fits { get { return Desk.Fg != IntPtr.Zero && !Desk.OnDesktop && IsWindow(Desk.Fg) && N.Class(Desk.Fg) != "Shell_TrayWnd"; } }
        public static bool On { get { return Fits && ours.Contains(Desk.Fg); } }
        public static string Title { get { string t = Fits ? N.Text(Desk.Fg) : ""; return t.Length > 34 ? t.Substring(0, 33).Trim() + "…" : t; } }
        static void Put(IntPtr h, bool top) { N.SetWindowPos(h, (IntPtr)(top ? -1 : -2), 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACT); }
        public static bool Toggle()
        {
            if (!Fits) return false; IntPtr h = Desk.Fg; if (ours.Remove(h)) { Put(h, false); return true; }
            Put(h, true); if ((N.GetWindowLongW(h, -20) & N.EX_TOP) == 0) return false; ours.Add(h); return true; // rendszergazdai ablakhoz nincs jogunk
        }
        public static void Release() { foreach (var h in ours) if (IsWindow(h)) Put(h, false); ours.Clear(); }
    }
}
