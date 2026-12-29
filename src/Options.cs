using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;

namespace Suttogas
{
    /// <summary>A beállító appban állítható értékek. Változáskor azonnal élnek és mentődnek.</summary>
    static class Opt
    {
        public static readonly Color[] Colors =
        {
            Color.FromArgb(154, 217, 198), Color.FromArgb(124, 184, 255), Color.FromArgb(255, 122, 112),
            Color.FromArgb(255, 198, 112), Color.FromArgb(203, 166, 255), Color.FromArgb(236, 236, 240)
        };
        public static int Tint, Dim, Size;            // Tint: -1 = a borító színe; Size: 0 kicsi, 1 normál, 2 nagy
        public static bool Clock, Hover, Intro;
        public static float Pulse, StripHeight, StripAlpha;

        // Elrejthető elemek.
        public const int PillCover = 0, PillBars = 1, Music = 2, Vol = 3, System = 4;
        static int off;
        public static bool Has(int part) { return (off & (1 << part)) == 0; }
        public static void Show(int part, bool on) { off = on ? off & ~(1 << part) : off | (1 << part); Cfg.Set("elrejtve", off); }

        public static void Load()
        {
            Tint = Math.Max(-1, Math.Min(Colors.Length - 1, Cfg.Int("szin", -1)));
            Size = Math.Max(0, Math.Min(2, Cfg.Int("meret", 1)));
            Clock = Cfg.On("ora", true); Hover = Cfg.On("ramutatas", true); Intro = Cfg.On("intro", true);
            off = Cfg.Int("elrejtve", 0);
            Dim = Pct("sotetites", 50, 20, 85);
            Pulse = Pct("utem", 100, 0, 100) / 100f; StripHeight = Pct("csik_magassag", 100, 20, 100) / 100f; StripAlpha = Pct("csik_latszik", 100, 20, 100) / 100f;
        }
        static int Pct(string k, int def, int lo, int hi) { return Math.Max(lo, Math.Min(hi, Cfg.Int(k, def))); }
        public static float Scale { get { return Size == 0 ? 0.88f : Size == 2 ? 1.2f : 1f; } }
    }

    /// <summary>Gyorsbillentyűk. Bármelyik átállítható, törölhető, és kiderül, ha más program már lefoglalta.</summary>
    static class Keys
    {
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetKeyNameTextW(int l, StringBuilder s, int n);
        [DllImport("user32")] static extern uint MapVirtualKeyW(uint c, uint t);
        [DllImport("user32")] public static extern short GetKeyState(int vk);

        public class Bind { public string Id, Key; public string Name { get { return L.T(Key); } } public int Mod, Vk; public bool Taken; public Action Run; }
        public static readonly List<Bind> All = new List<Bind>();
        static IntPtr hwnd;

        public static void Add(string id, string name, int mod, int vk, Action run)
        {
            var p = Cfg.Str("gomb_" + id, mod + "+" + vk).Split('+'); int m, v;
            if (p.Length != 2 || !int.TryParse(p[0], out m) || !int.TryParse(p[1], out v)) { m = mod; v = vk; }
            All.Add(new Bind { Id = id, Key = name, Mod = m, Vk = v, Run = run });
        }
        public static void Register(IntPtr h)
        {
            hwnd = h;
            var mouse = new List<int>();
            for (int i = 0; i < All.Count; i++)
            {
                var b = All[i]; b.Taken = false;
                if (IsMouse(b.Vk)) { mouse.Add(b.Vk); mouse.Add(b.Mod); mouse.Add(100 + i); }
                else if (b.Vk != 0) b.Taken = !N.RegisterHotKey(h, 100 + i, (uint)b.Mod | 0x4000, (uint)b.Vk);
            }
            MouseKeys.Start(h, mouse.ToArray());
        }
        public static bool IsMouse(int vk) { return vk >= 4 && vk <= 6; }
        /// <summary>Olyan gomb, amit gépeléshez vagy kattintáshoz is használ az ember.</summary>
        public static bool Everyday(int mod, int vk)
        {
            if ((mod & 11) != 0) return false;
            return vk == 4 || vk == 8 || vk == 9 || vk == 13 || vk == 0x20 || vk >= 0x21 && vk <= 0x28 || vk == 0x2E || vk >= 0x30 && vk <= 0x5A || vk >= 0x60 && vk <= 0x6F || vk >= 0xBA && vk <= 0xE2;
        }
        // ---------- hangerőgombok: a fül mutatja a szintet a Windows ablaka helyett ----------
        public const int VolUp = 90, VolDown = 91, VolMute = 92; static bool vol;
        public static void Volume(bool on)
        {
            if (on == vol || hwnd == IntPtr.Zero) return; vol = on;
            if (!on) { for (int i = VolUp; i <= VolMute; i++) N.UnregisterHotKey(hwnd, i); return; }
            N.RegisterHotKey(hwnd, VolUp, 0, 0xAF); N.RegisterHotKey(hwnd, VolDown, 0, 0xAE); N.RegisterHotKey(hwnd, VolMute, 0x4000, 0xAD);
        }
        public static void Unregister() { Volume(false); MouseKeys.Stop(); for (int i = 0; i < All.Count; i++) N.UnregisterHotKey(hwnd, 100 + i); }
        public static void Fire(int id) { id -= 100; if (id >= 0 && id < All.Count) All[id].Run(); }

        /// <summary>Üres szöveg, ha sikerült, különben az ok.</summary>
        public static string Assign(Bind b, int mod, int vk)
        {
            if (vk != 0)
            {
                foreach (var o in All) if (o != b && o.Vk == vk && o.Mod == mod) return L.F("Already used for: {0}", o.Name);
                if (!IsMouse(vk))
                {
                    if (!N.RegisterHotKey(hwnd, 99, (uint)mod | 0x4000, (uint)vk)) return L.T("Windows or another app already uses this shortcut.");
                    N.UnregisterHotKey(hwnd, 99);
                }
            }
            b.Mod = mod; b.Vk = vk; b.Taken = false;
            Cfg.Set("gomb_" + b.Id, mod + "+" + vk);
            return "";
        }

        public static int Mods()
        {
            return (GetKeyState(0x12) < 0 ? 1 : 0) | (GetKeyState(0x11) < 0 ? 2 : 0) | (GetKeyState(0x10) < 0 ? 4 : 0) | (GetKeyState(0x5B) < 0 || GetKeyState(0x5C) < 0 ? 8 : 0);
        }
        public static bool IsMod(int vk) { return vk >= 0x10 && vk <= 0x12 || vk == 0x5B || vk == 0x5C || vk >= 0xA0 && vk <= 0xA5; }

        public static string Label(string id) { foreach (var b in All) if (b.Id == id) return b.Taken ? "" : Label(b.Mod, b.Vk); return ""; }
        static string Special(int vk)
        {
            switch (vk)
            {
                case 4: return "Middle mouse"; case 5: return "Mouse 4"; case 6: return "Mouse 5";
                case 0x13: return "Pause"; case 0x2C: return "Print Screen";
                case 0xA6: return "Browser Back"; case 0xA7: return "Browser Forward"; case 0xAC: return "Browser Home";
                case 0xAD: return "Mute"; case 0xAE: return "Volume Down"; case 0xAF: return "Volume Up";
                case 0xB0: return "Next Track"; case 0xB1: return "Previous Track"; case 0xB2: return "Stop"; case 0xB3: return "Play/Pause";
                case 0xB4: return "Mail"; case 0xB5: return "Media"; case 0xB6: return "App 1"; case 0xB7: return "Calculator";
            }
            return null;
        }
        public static string Label(int mod, int vk)
        {
            var s = new StringBuilder();
            if ((mod & 2) != 0) s.Append("Ctrl+"); if ((mod & 8) != 0) s.Append("Win+"); if ((mod & 1) != 0) s.Append("Alt+"); if ((mod & 4) != 0) s.Append("Shift+");
            if (vk == 0) return s.ToString().TrimEnd('+');
            if (vk == 0x20) return s.Append(L.T("Space")).ToString();
            if (vk >= 0x70 && vk <= 0x87) return s.Append("F" + (vk - 0x6F)).ToString();
            string fixedName = Special(vk); if (fixedName != null) return s.Append(L.T(fixedName)).ToString();
            int scan = (int)MapVirtualKeyW((uint)vk, 0) << 16;
            if (vk >= 0x21 && vk <= 0x2E || vk == 0x6F || vk == 0x5D || vk == 0x90) scan |= 1 << 24; // nyilak, Home, End…
            var n = new StringBuilder(40);
            if (GetKeyNameTextW(scan, n, 40) == 0) n.Append("#" + vk);
            return s.Append(n).ToString();
        }
    }

    /// <summary>A Suttogás jele: egy hang, ami csíkról csíkra elhalkul, és egyetlen pont marad belőle.</summary>
    static class Logo
    {
        public const int Count = 6;
        static readonly float[] height = { 0.46f, 0.96f, 0.70f, 0.46f, 0.25f, 0f };
        static readonly GraphicsPath path = new GraphicsPath(); static readonly SolidBrush br = new SolidBrush(Color.White);

        /// <param name="grow">Csíkonként 0 = pont, 1 = teljes magasság.</param>
        public static void Draw(Graphics g, float x, float y, float size, Color c, float[] grow, float[] alpha)
        {
            float w = size * 0.112f, step = (size - w) / (Count - 1);
            for (int i = 0; i < Count; i++)
            {
                float a = alpha[i] * (1 - i * 0.09f); if (a <= 0.01f) continue;
                float h = w + Math.Max(0, Math.Min(size * 1.15f, (height[i] * size - w) * grow[i]));
                if (height[i] == 0) h = w;
                path.Reset(); Strip.Pill(path, x + i * step, y + (size - h) / 2, w, h);
                br.Color = Color.FromArgb((int)(255 * Math.Min(1, a)), c); g.FillPath(br, path);
            }
        }
    }
}
