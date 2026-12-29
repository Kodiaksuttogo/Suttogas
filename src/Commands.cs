using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Suttogas
{
    /// <summary>A kereső parancsai: zárolás, leállítás, téma, Windows-beállítások. Ami nem vonható vissza, az második Entert kér.</summary>
    static class Commands
    {
        [DllImport("user32")] static extern bool LockWorkStation();
        [DllImport("powrprof")] static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(IntPtr h, string root, uint flags);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, string l, uint f, uint ms, out IntPtr r);

        static List<Item> all; public static Action Quit, Options;
        /// <summary>Nyelvváltás után újra összeállítja a listát.</summary>
        public static void Forget() { all = null; }
        /// <summary>A parancs az angol és a fordított nevén is megtalálható.</summary>
        static void Put(string name, string words, Item it) { it.Name = L.T(name); it.Key = Search.Fold(it.Name + " " + words); if (it.Name != name) it.Alias = Search.Fold(name + " " + words); it.IconTried = true; all.Add(it); }
        static void Add(string name, string glyph, string words, Action run, string ask = null) { Put(name, words, new Item { Glyph = glyph, Kind = L.T("Command"), Run = run, Ask = L.T(ask) }); }
        static void Page(string name, string glyph, string uri, string words = "") { Put(name, "settings " + words, new Item { Glyph = glyph, Kind = L.T("Windows settings"), Run = () => Open("ms-settings:" + uri) }); }
        public static bool Open(string what, string args = null) { try { Process.Start(new ProcessStartInfo(what, args ?? "") { UseShellExecute = true }); return true; } catch (Exception) { return false; } }

        public static List<Item> All()
        {
            if (all != null) return all; all = new List<Item>();
            foreach (var t in Tools.All) { var x = t; if (x.Id == "kereso") continue; Add(x.Key, x.Glyph ?? "\uE756", x.Words, () => { if (x.On != null) Program.Say(x.Id); else x.Run(); }); }
            Add("Lock", "\uE72E", "zarolas screen", () => LockWorkStation());
            Add("Sleep", "\uE708", "alvas pc standby", () => ThreadPool.QueueUserWorkItem(_ => SetSuspendState(false, false, false)));
            Add("Shut down", "\uE7E8", "leallitas power off kikapcsolas", () => Open("shutdown.exe", "/s /t 0"), "Press Enter again to shut down this PC");
            Add("Restart", "\uE777", "ujrainditas reboot", () => Open("shutdown.exe", "/r /t 0"), "Press Enter again to restart this PC");
            Add("Sign out", "\uF3B1", "kijelentkezes log off", () => Open("shutdown.exe", "/l"), "Press Enter again to sign out");
            Add("Empty Recycle Bin", "\uE74D", "lomtar kuka urites trash", () => ThreadPool.QueueUserWorkItem(_ => SHEmptyRecycleBinW(IntPtr.Zero, null, 7)), "Press Enter again. Deleted files can't be brought back");
            Add("Switch dark and light mode", "\uE793", "sotet vilagos theme tema", Theme);
            Add("Mute or unmute", "\uE74F", "nemitas sound hang", () => Program.Mute());
            Add("Task Manager", "\uE9D9", "feladatkezelo", () => Open("taskmgr.exe"));
            Add("Suttogás settings", "\uE713", "beallitasok options", () => Options());
            Add("Quit Suttogás", "\uE8BB", "kilepes exit", () => Quit());
            Page("Display", "\uE7F4", "display", "kepernyo monitor resolution"); Page("Night light", "\uE706", "nightlight", "ejszakai feny"); Page("Sound", "\uE767", "sound", "hang audio"); Page("Bluetooth", "\uE702", "bluetooth", "devices eszkozok");
            Page("Network and internet", "\uE774", "network", "halozat wifi ethernet"); Page("Installed apps", "\uE71D", "appsfeatures", "uninstall telepitett programok"); Page("Startup apps", "\uE7B5", "startupapps", "autostart inditas"); Page("Default apps", "\uE8FD", "defaultapps", "alapertelmezett");
            Page("Windows Update", "\uE895", "windowsupdate", "frissites"); Page("Storage", "\uEDA2", "storagesense", "tarhely disk lemez"); Page("Background", "\uE771", "personalization-background", "hatterkep wallpaper"); Page("Colors", "\uE790", "colors", "szinek transparency");
            Page("Mouse", "\uE962", "mousetouchpad", "eger"); Page("Keyboard", "\uE765", "typing", "billentyuzet"); Page("Language", "\uE775", "regionlanguage", "nyelv region"); Page("Notifications", "\uEA8F", "notifications", "ertesitesek"); Page("Power", "\uE945", "powersleep", "energia battery"); Page("About this PC", "\uE946", "about", "rendszer specs");
            return all;
        }

        const string Themes = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        static void Theme()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Themes)) { int v = Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 0 ? 1 : 0; k.SetValue("AppsUseLightTheme", v); k.SetValue("SystemUsesLightTheme", v); }
            ThreadPool.QueueUserWorkItem(_ => { IntPtr r; SendMessageTimeoutW((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 300, out r); });
        }
        public static void Web(string q) { Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q)); }
    }

    /// <summary>Mértékváltás: "10 km in mi", "72 f to c", "5 gb mb".</summary>
    static class Units
    {
        static readonly Dictionary<string, KeyValuePair<string, double>> u = Make();
        static Dictionary<string, KeyValuePair<string, double>> Make()
        {
            var d = new Dictionary<string, KeyValuePair<string, double>>();
            Action<string, string> set = (kind, list) => { foreach (var p in list.Split(' ')) { var q = p.Split('='); foreach (var n in q[0].Split('/')) d[n] = new KeyValuePair<string, double>(kind, double.Parse(q[1], CultureInfo.InvariantCulture)); } };
            set("length", "mm=0.001 cm=0.01 dm=0.1 m/meter/meters=1 km=1000 in/inch/inches=0.0254 ft/foot/feet=0.3048 yd/yard/yards=0.9144 mi/mile/miles=1609.344 nmi=1852");
            set("mass", "mg=0.000001 g/gram/grams=0.001 dkg/dag=0.01 kg=1 t/ton/tons=1000 oz=0.028349523125 lb/lbs/pound/pounds=0.45359237 st/stone=6.35029318");
            set("volume", "ml=0.001 cl=0.01 dl=0.1 l/liter/liters=1 gal/gallon/gallons=3.785411784 cup/cups=0.2365882365 floz=0.0295735295625 pt/pint/pints=0.473176473");
            set("speed", "kmh/kph=1 mph=1.609344 knot/knots/kn=1.852 mps=3.6"); d["km/h"] = d["kmh"]; d["m/s"] = d["mps"];
            set("data", "b/byte/bytes=1 kb=1000 mb=1000000 gb=1000000000 tb=1000000000000 kib=1024 mib=1048576 gib=1073741824 tib=1099511627776 bit/bits=0.125 kbit=125 mbit=125000 gbit=125000000");
            set("time", "sec/secs/second/seconds=1 min/mins/minute/minutes=60 h/hour/hours=3600 day/days=86400 week/weeks=604800 year/years=31557600");
            set("area", "m2/sqm=1 km2=1000000 ha=10000 ft2/sqft=0.09290304 acre/acres=4046.8564224");
            return d;
        }
        /// <returns>null, ha a szöveg nem mértékváltás.</returns>
        public static string Try(string s)
        {
            var m = Regex.Match(s.Trim().ToLowerInvariant().Replace("°", ""), @"^(-?\d+(?:[.,]\d+)?)\s*([a-z][a-z0-9/]*)\s+(?:(?:in|to|as|=)\s+)?([a-z][a-z0-9/]*)$"); double v; if (!m.Success) return null;
            if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null; string a = m.Groups[2].Value, b = m.Groups[3].Value; double r;
            if ("cfk".Contains(a) && "cfk".Contains(b) && a.Length == 1 && b.Length == 1) { double c = a == "c" ? v : a == "f" ? (v - 32) / 1.8 : v - 273.15; r = b == "c" ? c : b == "f" ? c * 1.8 + 32 : c + 273.15; b = b == "k" ? "K" : "°" + b.ToUpper(); }
            else { KeyValuePair<string, double> x, y; if (!u.TryGetValue(a, out x) || !u.TryGetValue(b, out y) || x.Key != y.Key) return null; r = v * x.Value / y.Value; if (y.Key == "data") b = b.Length <= 3 && !b.StartsWith("bi") ? b.ToUpper() : b; }
            double abs = Math.Abs(r); return r.ToString(abs != 0 && (abs < .001 || abs >= 1e12) ? "0.####E+0" : abs < 1 ? "0.#####" : "#,0.###", CultureInfo.InvariantCulture).Replace(",", " ") + " " + b;
        }
    }

    /// <summary>Fájlok a Windows saját keresőindexéből. Háttérszálon kérdez, és mindig csak a legutolsó kérés számít.</summary>
    static class Files
    {
        static volatile string want; static volatile bool running; public static volatile string Done = ""; public static volatile List<Item> Found = new List<Item>(); static readonly object gate = new object();
        public static void Ask(string q)
        {
            q = Regex.Replace(q, @"['%_\[\]""*]", " ").Trim(); if (q.Length < 3) { want = null; Done = ""; Found = new List<Item>(); return; }
            lock (gate) { want = q; if (running) return; running = true; } var t = new Thread(Work, 512 * 1024) { IsBackground = true, Name = "fajlok" }; t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        static object Call(object o, string name, BindingFlags how, params object[] a) { return o.GetType().InvokeMember(name, how, null, o, a); }
        static void Work()
        {
            object c = null;
            try
            {
                while (true)
                {
                    Thread.Sleep(90); string q; lock (gate) { q = want; if (q == null) { running = false; return; } } // gépelés közben megvárja a szó végét
                    var l = new List<Item>();
                    try
                    {
                        if (c == null) { c = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection")); Call(c, "Open", BindingFlags.InvokeMethod, "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"); }
                        var sql = new StringBuilder("SELECT TOP 40 System.ItemPathDisplay, System.FileName FROM SYSTEMINDEX WHERE SCOPE='file:'"); foreach (var w in q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) sql.Append(" AND System.FileName LIKE '%" + w + "%'"); sql.Append(" ORDER BY System.DateModified DESC");
                        object rs = Call(c, "Execute", BindingFlags.InvokeMethod, sql.ToString());
                        if (!(bool)Call(rs, "EOF", BindingFlags.GetProperty))
                        {
                            var rows = (object[,])Call(rs, "GetRows", BindingFlags.InvokeMethod, 40);
                            for (int i = 0; i < rows.GetLength(1); i++) { string p = rows[0, i] as string, n = rows[1, i] as string; if (p != null && n != null && p.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) < 0 && l.Count < 8) l.Add(new Item { Name = n, Key = Search.Fold(n), Id = p, Path = p, Kind = Folder(p) }); }
                        }
                        Call(rs, "Close", BindingFlags.InvokeMethod); Marshal.ReleaseComObject(rs);
                    }
                    catch (Exception) { if (c != null) Marshal.ReleaseComObject(c); c = null; } // kikapcsolt keresőindex: nincsenek fájlok
                    lock (gate) { if (want == q) { Found = l; Done = q; running = false; return; } }
                }
            }
            finally { if (c != null) try { Call(c, "Close", BindingFlags.InvokeMethod); Marshal.ReleaseComObject(c); } catch (Exception) { } }
        }
        static string Folder(string p) { try { string d = Path.GetFileName(Path.GetDirectoryName(p)); return string.IsNullOrEmpty(d) ? Path.GetPathRoot(p) : d; } catch (ArgumentException) { return L.T("File"); } }
        public static void Drop() { want = null; Found = new List<Item>(); Done = ""; }
    }
}
