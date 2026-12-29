using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Apró változások, amelyekről a fül szól: billentyűzetnyelv, hangkimenet, akkumulátor, Caps Lock.</summary>
    class Watch
    {
        [DllImport("user32")] static extern IntPtr GetKeyboardLayout(uint tid);
        [StructLayout(LayoutKind.Sequential)] struct POWER { public byte line, flag, percent, saver; public int left, full; }
        [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out POWER p);

        public bool On = Cfg.On("jelzesek", true); readonly Island island;
        IntPtr fg; int lang; string output; int line = -1, percent = 101, caps = -1, slow;
        public Watch(Island i) { island = i; }

        /// <summary>Kb. két és félszer másodpercenként hívják; a lassabb kérdések ritkábban futnak.</summary>
        public void Poll()
        {
            if (!On) { lang = 0; output = null; line = caps = -1; return; }
            IntPtr h = N.GetForegroundWindow(); uint pid, tid = N.GetWindowThreadProcessId(h, out pid); int l = (int)((long)GetKeyboardLayout(tid) & 0xFFFF);
            if (l != 0) { if (h == fg && lang != 0 && l != lang) island.Tell("\uE775", Name(l)); fg = h; lang = l; } // ablakváltáskor nem szól, csak ha tényleg átváltottak
            int c = Keys.GetKeyState(0x14) & 1; if (caps >= 0 && c != caps) island.Tell("\uE8E9", L.T(c == 1 ? "Caps Lock on" : "Caps Lock off")); caps = c;
            if (++slow % 5 != 0) return;
            string o = Mixer.Current; if (output != null && o != output && o != "") { var d = Mixer.Outputs().Find(x => x.Id == o); if (d != null) island.Tell("\uE7F5", d.Name); } if (o != "") output = o;
            POWER p; if (!GetSystemPowerStatus(out p) || (p.flag & 128) != 0 || p.percent > 100 || p.line > 1) return;
            if (line >= 0 && p.line != line) island.Tell(p.line == 1 ? "\uE945" : "\uE83F", L.F(p.line == 1 ? "Charging, {0}%" : "On battery, {0}%", p.percent));
            else if (p.line == 0 && (p.percent <= 20 && percent > 20 || p.percent <= 10 && percent > 10) && line >= 0) island.Post(new Notice { Glyph = "\uE850", Text = L.F("Battery low, {0}%", p.percent), Until = Environment.TickCount + 6000 });
            line = p.line; percent = p.percent;
        }
        static string Name(int id) { try { var c = CultureInfo.GetCultureInfo(id); string n = c.IsNeutralCulture ? c.NativeName : c.Parent.NativeName; return char.ToUpper(n[0]) + n.Substring(1); } catch (CultureNotFoundException) { return L.T("Keyboard changed"); } }
    }
}
