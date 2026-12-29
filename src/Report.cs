using System;
using System.IO;
using System.Reflection;

namespace Suttogas
{
    /// <summary>
    /// Hibajelentés e-mailben. Az app maga semmit nem küld: megnyit egy előre kitöltött levelet, és a felhasználó dönti el, elküldi-e.
    /// A levélben a kérdések mellett csak az app és a Windows verziója, a nyelv és a legutóbbi összeomlás szövege van, az is láthatóan.
    /// </summary>
    static class Report
    {
        public const string Version = "3.0", To = "kodiakcica6@gmail.com";
        const int Longest = 1900; // ennél hosszabb mailto-címet a Windows már nem ad át

        public static bool Mail() { return Commands.Open(Link("mailto:" + To + "?subject=", Crash())); }
        public static bool Gmail() { return Commands.Open(Link("https://mail.google.com/mail/?view=cm&fs=1&to=" + Uri.EscapeDataString(To) + "&su=", Crash())); }

        /// <summary>A kész hivatkozás. A hibaszöveg annyira rövidül, hogy az egész beleférjen a korlátba.</summary>
        public static string Link(string start, string crash)
        {
            string head = start + Uri.EscapeDataString("Suttogás " + Version + " bug report") + "&body=";
            string body = L.T("What went wrong?") + "\r\n\r\n\r\n" + L.T("What did you do right before it?") + "\r\n\r\n\r\n---\r\nSuttogás " + Version + ", Windows " + Build() + ", " + L.Codes[L.Now];
            for (int n = Math.Min(crash.Length, 700); n > 0; n -= 40)
            {
                string s = head + Uri.EscapeDataString(body + "\r\n" + crash.Substring(0, char.IsHighSurrogate(crash[n - 1]) ? n - 1 : n)); if (s.Length <= Longest) return s;
            }
            return head + Uri.EscapeDataString(body);
        }

        /// <summary>Az utolsó összeomlás leírása, a mappák neve nélkül: abban benne lehet a felhasználó neve.</summary>
        static string Crash()
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            try { return Clean(File.ReadAllText(Path.Combine(dir, "hiba.txt")), dir, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; }
        }
        public static string Clean(string s, string dir, string home) { return Hide(Hide(s, dir, "<app>"), home, "<user>").Trim(); }
        static string Hide(string s, string what, string with) { if (string.IsNullOrEmpty(what)) return s; int i; while ((i = s.IndexOf(what, StringComparison.OrdinalIgnoreCase)) >= 0) s = s.Remove(i, what.Length).Insert(i, with); return s; }

        static string Build()
        {
            try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) return k == null ? "?" : k.GetValue("CurrentBuild") + "." + k.GetValue("UBR"); } catch (Exception) { return "?"; }
        }
    }
}
