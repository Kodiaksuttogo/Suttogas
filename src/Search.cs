using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Suttogas
{
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr ctx, ref Guid bhid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int GetParent(out IShellItem p);
        [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumShellItems { [PreserveSig] int Next(uint n, out IShellItem item, out uint got); }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(N.SIZE size, int flags, out IntPtr bmp); }

    class Item
    {
        public string Name, Key, Alias, Id, Kind, Glyph, Path, Ask; public bool Value; /* számolás vagy mértékváltás eredménye */ public IntPtr Hwnd; public Bitmap Icon; public bool IconTried, Clip; public byte[] Png; public long Stamp; public Action Run; public Memo Memo;
    }

    /// <summary>
    /// A parancsközpont: nyitott ablakok, appok, fájlok, számolás, mértékváltás és parancsok egy mezőben; mellette a vágólap és a jegyzetek lapja.
    /// Bezárva semmit nem tart a memóriában.
    /// </summary>
    class Search
    {
        [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("user32")] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32")] static extern bool EmptyClipboard();
        [DllImport("user32")] static extern IntPtr SetClipboardData(uint f, IntPtr h);
        [DllImport("user32")] static extern bool CloseClipboard();
        [DllImport("user32")] static extern IntPtr GetClipboardData(uint f);
        [DllImport("kernel32")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32")] static extern bool GlobalUnlock(IntPtr h);

        const float WW = 640, Row = 46, Head = 62, M = 24, TabX = WW - 122, TextX = 58; const int Max = 8, Long = 300; const int IdTab = 10, IdRow = 100;
        static readonly string[] Tabs = { "\uE721", "\uE77F", "\uE70B" }, Asks = { "Search, calculate or type a command", "Search what you copied", "Write a note, or: remind 20m tea" };
        readonly float S; readonly Rhythm rh; readonly Layer win; readonly Ink ink;
        string q = ""; int at, mark; /* kurzor és a kijelölés másik vége */ int sel, tab; bool open, dirty; float vis; Spring height, bar;
        volatile List<Item> apps; readonly List<Item> windows = new List<Item>(); readonly List<Item> hits = new List<Item>(); Item armed;
        List<Item> appsSeen, filesSeen; volatile bool loading; string note = ""; int noteUntil;
        public Action<string> OnCopied;

        public Search(float s, Rhythm r)
        {
            S = s; rh = r; Clips.Scale = s; Clips.Changed = () => { if (open && tab == 1) { Filter(); sel = Math.Min(sel, Math.Max(0, hits.Count - 1)); dirty = true; } };
            int w = (int)((WW + 2 * M) * S), h = (int)((Head + Max * Row + 46 + 2 * M) * S);
            win = new Layer("Suttogás Search", N.EX_TOP, (N.GetSystemMetrics(0) - w) / 2, (int)(N.GetSystemMetrics(1) * 0.18f), w, h, false, true); win.Handler = Message; ink = new Ink(win, S);
        }

        public bool IsOpen { get { return open; } }
        public bool Busy { get { return dirty || !height.Rest || !bar.Rest || ink.Warm || (open ? vis < 1 : vis > 0) || (open && (apps != appsSeen || Files.Found != filesSeen || IconsLeft() || noteUntil != 0 && Environment.TickCount - noteUntil > 0)); } }

        public void Toggle(bool clipboard) { Toggle(clipboard ? 1 : 0); }
        /// <param name="t">0: kereső, 1: vágólap, 2: jegyzetek</param>
        public void Toggle(int t)
        {
            if (open) { if (t != tab) Mode(t); else Close(); return; }
            q = ""; at = mark = 0; open = true; armed = null; note = ""; noteUntil = 0; int sw = N.GetSystemMetrics(0); N.SetWindowPos(win.Hwnd, IntPtr.Zero, (sw - win.W) / 2, (int)(N.GetSystemMetrics(1) * 0.18f), 0, 0, N.SWP_NOSIZE | N.SWP_NOACT | 4);
            Mode(t); height.Set(Target()); bar.Set(0); win.Alloc(); Draw();
            N.ShowWindow(win.Hwnd, 5); N.SetForegroundWindow(win.Hwnd);
        }
        /// <summary>Átváltás a lapok között; a beírt szöveg megmarad.</summary>
        void Mode(int t)
        {
            tab = t; sel = 0; armed = null; dirty = true;
            if (tab == 0) { ListWindows(); if (apps == null && !loading) { loading = true; var th = new Thread(LoadApps) { IsBackground = true }; th.SetApartmentState(ApartmentState.STA); th.Start(); } }
            Filter();
        }
        public void Close() { open = false; dirty = true; Files.Drop(); }
        string Foot { get { return noteUntil != 0 ? note : hits.Count == 0 ? "" : tab == 1 ? L.T("Enter to copy     Delete to remove") : tab == 2 ? L.T(hits[0].Memo == null && hits.Count == 1 ? "Enter to save" : "Enter to save or copy     Delete to remove     Ctrl+Z to undo") : ""; } }
        float Target() { return Head + (hits.Count > 0 ? hits.Count * Row + 10 : q.Length > 0 || tab > 0 ? 40 : 0) + (Foot != "" ? 26 : 0); }
        void ListWindows()
        {
            windows.Clear(); uint me = (uint)Process.GetCurrentProcess().Id;
            N.EnumWindows((h, l) =>
            {
                uint pid; int cloak;
                if (!N.IsWindowVisible(h) || N.GetWindow(h, 4) != IntPtr.Zero || (N.GetWindowLongW(h, -20) & N.EX_TOOL) != 0) return true;
                N.GetWindowThreadProcessId(h, out pid); if (pid == me) return true;
                if (N.DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0) return true;
                string t = N.Text(h); if (t.Length == 0 || N.Class(h) == "Progman") return true;
                windows.Add(new Item { Name = t, Key = Fold(t), Hwnd = h, Kind = L.T("Open#window") });
                return true;
            }, IntPtr.Zero);
        }

        void LoadApps() { try { ReadApps(); } catch (Exception) { apps = apps ?? new List<Item>(); } finally { loading = false; } }
        void ReadApps()
        {
            var list = new List<Item>(); object o;
            var iid = typeof(IShellItem).GUID;
            if (SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref iid, out o) == 0)
            {
                var bhid = new Guid("94f60519-2850-4924-aa5a-d15e84868039"); var eid = typeof(IEnumShellItems).GUID; object eo;
                if (((IShellItem)o).BindToHandler(IntPtr.Zero, ref bhid, ref eid, out eo) == 0)
                {
                    var en = (IEnumShellItems)eo; IShellItem it; uint got;
                    while (en.Next(1, out it, out got) == 0 && got == 1)
                    {
                        string n, id; it.GetDisplayName(0, out n); it.GetDisplayName(0x80018001, out id);
                        if (!string.IsNullOrEmpty(n) && !string.IsNullOrEmpty(id)) list.Add(new Item { Name = n, Key = Fold(n), Id = id, Kind = L.T("App#kind") });
                        Marshal.ReleaseComObject(it);
                    }
                    Marshal.ReleaseComObject(en);
                }
            }
            apps = list;
        }

        public static string Fold(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
            return b.ToString();
        }

        /// <summary>100 körül: így kezdődik, 70: egy szava így kezdődik, 60: minden szó megvan más sorrendben, 30: valahol benne van, -1: nincs benne.</summary>
        public static int Score(string key, string f)
        {
            int i = key.IndexOf(f, StringComparison.Ordinal), cut = Math.Min(20, key.Length / 3);
            if (i >= 0) return (i == 0 ? (key.Length == f.Length || key[f.Length] == ' ' ? 108 : 100) : key[i - 1] == ' ' ? 70 : 30) - cut;
            if (f.IndexOf(' ') < 0) return -1; bool starts = true, any = false;
            foreach (var w in f.Split(' '))
            {
                if (w == "" || w == "a" || w == "an" || w == "the" || w == "my" || w == "to" || w == "az") continue; // "pick a color"
                int p = key.IndexOf(w, StringComparison.Ordinal); if (p < 0) return -1; any = true; if (p > 0 && key.IndexOf(" " + w, StringComparison.Ordinal) < 0) starts = false;
            }
            return any ? (starts ? 60 : 32) - cut : -1;
        }
        static Item Line(string glyph, string name, string kind, Action run) { return new Item { Glyph = glyph, Name = name, Key = "", Kind = kind, Run = run, IconTried = true }; }

        /// <summary>Beírt utasítások: "timer 10", "volume 40", "note …", "remind 20m …".</summary>
        Item Phrase(string raw)
        {
            string s = raw.Trim(); int sp = s.IndexOf(' '); if (sp < 0) return null; string verb = Fold(s.Substring(0, sp)), arg = s.Substring(sp + 1).Trim(); int n; if (arg == "") return null; bool num = int.TryParse(arg.TrimEnd('%', 'm').Trim(), out n);
            if (Verb(verb, "Timer") && num && n >= 1 && n <= 600) return Line("\uE916", L.F("Start a {0} minute timer", n), L.T("Timer"), () => Program.Timer(n));
            if ((verb == "vol" || Verb(verb, "Volume")) && num && n >= 0 && n <= 100) return Line("\uE767", L.F("Set volume to {0}%", n), L.T("Sound"), () => { Volume.Set(n / 100f); Program.Loud(); });
            if (Verb(verb, "Note") || verb == "jegyzet") return Line("\uE70B", arg, L.T("Save note"), () => { Notes.Add(arg, DateTime.MinValue); Say(Kept(L.T("Note saved"))); });
            if (Reminds(verb)) return Remind(arg) ?? Line("\uEA8F", L.T("Add a time, for example: remind 20m tea"), L.T("Reminder"), null);
            return null;
        }
        Item Remind(string arg)
        {
            DateTime d; string rest; if (!Notes.Parse(arg, out d, out rest)) return null; if (rest == "") rest = L.T("Reminder");
            return Line("\uEA8F", rest, Notes.When(d), () => { Notes.Add(rest, d); Say(Kept(L.F("Reminder set for {0}", Notes.When(d)))); });
        }
        /// <summary>Az utasítás szava angolul és a felület nyelvén is érthető.</summary>
        static bool Verb(string word, string en) { return word == Fold(en) || word == Fold(L.T(en)); }
        static bool Reminds(string word) { return Verb(word, "remind") || Verb(word, "Reminder") || word == "emlekeztess" || word == "emlekezteto"; }
        static string Kept(string s) { return Notes.Saved ? s : L.T("Couldn't write notes.txt, so this won't survive a restart"); }
        void Say(string s) { if (OnCopied != null) OnCopied(s); }

        void Filter()
        {
            hits.Clear(); appsSeen = apps; filesSeen = Files.Found; armed = null; string f = Fold(q.Trim());
            if (tab == 1) { foreach (var c in Clips.All) if (hits.Count < Max && (f.Length == 0 || c.Key.Contains(f))) hits.Add(c); return; }
            if (tab == 2)
            {
                if (f.Length > 0)
                {
                    string raw = q.Trim(), body = Regex(raw); var r = body != raw ? Remind(body) : null; hits.Add(r ?? Line("\uE710", raw, L.T("Save note"), () => { Notes.Add(raw, DateTime.MinValue); Say(Kept(L.T("Note saved"))); }));
                }
                foreach (var m in Notes.All) if (hits.Count < Max && (f.Length == 0 || Fold(m.Text).Contains(f))) hits.Add(new Item { Memo = m, Name = m.Text, Key = "", Id = m.Text, Glyph = m.Due != DateTime.MinValue ? "\uEA8F" : "\uE70B", Kind = m.Due != DateTime.MinValue ? Notes.When(m.Due) : m.Made.Date == DateTime.Today ? m.Made.ToString("HH:mm") : L.Date(m.Made), IconTried = true });
                return;
            }
            if (f.Length == 0) { for (int i = 0; i < windows.Count && i < Max; i++) hits.Add(windows[i]); return; }
            Files.Ask(f); double v; string conv; var first = Phrase(q); if (first != null) hits.Add(first);
            if (Calc.Try(f, out v)) hits.Add(new Item { Name = v.ToString("#,0.######", CultureInfo.InvariantCulture).Replace(",", " "), Id = v.ToString("0.##########", CultureInfo.InvariantCulture), Kind = L.T("Copy"), Value = true, Glyph = "\uE8EF", IconTried = true });
            else if ((conv = Units.Try(q)) != null) hits.Add(new Item { Name = conv, Id = conv, Kind = L.T("Copy"), Value = true, Glyph = "\uE8EF", IconTried = true });
            var scored = new List<KeyValuePair<int, Item>>(); string recent = "|" + Cfg.Str("legutobbi", "") + "|";
            foreach (var w in windows) { int s = Score(w.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s + 8, w)); }
            if (apps != null) foreach (var a in apps) { int s = Score(a.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s + (recent.Contains("|" + a.Id + "|") ? 25 : 0), a)); }
            foreach (var c in Commands.All()) { int s = Score(c.Key, f); if (c.Alias != null) s = Math.Max(s, Score(c.Alias, f)); if (s >= 30) scored.Add(new KeyValuePair<int, Item>(s - (c.Ask != null && f.Length < 4 ? 40 : s >= 80 ? 4 : 14), c)); }
            if (f.Length > 1) foreach (var c in Clips.All) { int s = Score(c.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s - 45, c)); }
            foreach (var c in Files.Found) { int s = Score(c.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s - 30, c)); }
            scored.Sort((a, b) => b.Key != a.Key ? b.Key.CompareTo(a.Key) : string.CompareOrdinal(a.Value.Key, b.Value.Key));
            foreach (var p in scored) { if (hits.Count >= Max - 1) break; hits.Add(p.Value); }
            string web = q.Trim(); hits.Add(Line("\uE774", web, L.T("Search the web"), () => Commands.Web(web)));
        }
        /// <summary>A jegyzetek lapján a "remind" szó utáni rész; ha nincs ott, maga a szöveg.</summary>
        static string Regex(string s) { int i = s.IndexOf(' '); string v = i < 0 ? "" : Fold(s.Substring(0, i)); return Reminds(v) ? s.Substring(i + 1) : s; }

        void Run(Item it, bool folder = false)
        {
            if (it.Ask != null && armed != it) { armed = it; dirty = true; return; }
            if (it.Glyph != null && it.Run == null && it.Id == null) return;
            if (tab == 2 && it.Run != null) { it.Run(); q = ""; at = mark = 0; sel = 0; Filter(); dirty = true; return; } // jegyzetnél nyitva marad, jöhet a következő
            Close();
            if (it.Run != null) it.Run();
            else if (it.Hwnd != IntPtr.Zero) { if (N.IsIconic(it.Hwnd)) N.ShowWindow(it.Hwnd, 9); N.SetForegroundWindow(it.Hwnd); }
            else if (it.Path != null) { if (folder) Commands.Open("explorer.exe", "/select,\"" + it.Path + "\""); else if (!Commands.Open(it.Path)) Say(L.T("Windows couldn't open that file")); }
            else if (it.Clip || it.Value || it.Memo != null) { if (it.Png != null ? Clips.CopyImage(win.Hwnd, it) : Copy(it.Id)) Say(L.T("Copied, press Ctrl+V to paste")); }
            else
            {
                var r = new List<string>(Cfg.Str("legutobbi", "").Split('|')); r.Remove(it.Id); r.Remove(""); r.Insert(0, it.Id); if (r.Count > 12) r.RemoveAt(12);
                Cfg.Set("legutobbi", string.Join("|", r.ToArray())); Commands.Open("explorer.exe", "\"shell:AppsFolder\\" + it.Id + "\"");
            }
        }
        void Remove(Item it)
        {
            if (it.Memo != null) { Notes.Remove(it.Memo); Filter(); } else if (tab == 1) { Clips.All.Remove(it); Filter(); } else return; sel = Math.Min(sel, Math.Max(0, hits.Count - 1)); dirty = true;
        }
        public bool Copy(string s)
        {
            if (!OpenClipboard(win.Hwnd)) return false;
            EmptyClipboard(); bool ok = SetClipboardData(13, Marshal.StringToHGlobalUni(s)) != IntPtr.Zero; CloseClipboard();
            return ok;
        }

        IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            switch (m)
            {
                case 0x6: if (((long)w & 0xFFFF) == 0 && open) Close(); return IntPtr.Zero;
                case 0x102:
                    char c = (char)(long)w; if (!open) return IntPtr.Zero;
                    if (c == 8) { if (at == mark) mark = Math.Max(0, at - (at > 1 && char.IsLowSurrogate(q[at - 1]) ? 2 : 1)); Insert(""); }
                    else if (c == 127) { if (at == mark) mark = Jump(-1); Insert(""); } // Ctrl+Backspace: egy szó
                    else if (c >= 32) Insert(c.ToString());
                    return IntPtr.Zero;
                case 0x100:
                    int k = (int)w, mods = Keys.Mods(); if (!open) return IntPtr.Zero;
                    if (k == 46 && at == q.Length && at == mark && sel < hits.Count && tab > 0) { Remove(hits[sel]); return IntPtr.Zero; }
                    if (k == 'Z' && (mods & 11) == 2) { if (tab == 2 && Notes.Undo()) { Filter(); dirty = true; } return IntPtr.Zero; }
                    if (k == 9) { Mode((tab + ((mods & 4) != 0 ? 2 : 1)) % 3); return IntPtr.Zero; }
                    if (Edit(k, mods)) return IntPtr.Zero;
                    if (k == 27) { if (armed != null) { armed = null; dirty = true; } else Close(); }
                    else if (k == 13 && sel < hits.Count) Run(hits[sel], (mods & 2) != 0);
                    else if (k == 40 && hits.Count > 0) { sel = (sel + 1) % hits.Count; armed = null; dirty = true; }
                    else if (k == 38 && hits.Count > 0) { sel = (sel + hits.Count - 1) % hits.Count; armed = null; dirty = true; }
                    break;
                case 0x200:
                {
                    int id = ink.At(l); if (ink.Point(id)) { dirty = true; var tr = new N.TRACK { size = Marshal.SizeOf(typeof(N.TRACK)), flags = 2, h = h }; N.TrackMouseEvent(ref tr); }
                    if (l != seen) { seen = l; if (id >= IdRow && id - IdRow != sel) { sel = id - IdRow; armed = null; dirty = true; } } return IntPtr.Zero; // álló egér alatt ne ugorjon el a kijelölés
                }
                case 0x2A3: if (ink.Point(-1)) dirty = true; return IntPtr.Zero;
                case 0x202: { int id = ink.At(l); if (!open) return IntPtr.Zero; if (id >= IdTab && id < IdTab + 3) Mode(id - IdTab); else if (id >= IdRow && id - IdRow < hits.Count) Run(hits[id - IdRow], (Keys.Mods() & 2) != 0); return IntPtr.Zero; }
                case 0x20A: if (hits.Count > 0) { sel = Math.Max(0, Math.Min(hits.Count - 1, sel + ((short)(((long)w >> 16) & 0xFFFF) > 0 ? -1 : 1))); armed = null; dirty = true; } return IntPtr.Zero;
            }
            return N.DefWindowProcW(h, m, w, l);
        }
        IntPtr seen;
        /// <summary>A kijelölés helyére ír; üres szöveggel töröl.</summary>
        void Insert(string t)
        {
            int a = Math.Min(at, mark), n = Math.Abs(at - mark); t = t.Substring(0, Math.Min(t.Length, Math.Max(0, Long - (q.Length - n)))); if (n == 0 && t.Length == 0) return;
            q = q.Remove(a, n).Insert(a, t); at = mark = a + t.Length; sel = 0; Filter(); dirty = true;
        }        /// <summary>Az előző vagy a következő szó határa.</summary>
        int Jump(int d)
        {
            int i = at;
            if (d < 0) { while (i > 0 && q[i - 1] == ' ') i--; while (i > 0 && q[i - 1] != ' ') i--; }
            else { while (i < q.Length && q[i] != ' ') i++; while (i < q.Length && q[i] == ' ') i++; }
            return i;
        }
        /// <summary>Szövegszerkesztő gombok. Az AltGr Ctrl+Alt-nak látszik, azzal írni lehet, ezért az nem számít.</summary>
        bool Edit(int k, int mods)
        {
            bool ctrl = (mods & 11) == 2, shift = (mods & 4) != 0; int a = Math.Min(at, mark), n = Math.Abs(at - mark), to;
            if (ctrl && k == 'A') { mark = 0; at = q.Length; dirty = true; return true; }
            if (ctrl && (k == 'C' || k == 'X')) { if (n > 0 && Copy(q.Substring(a, n)) && k == 'X') Insert(""); return true; }
            if (ctrl && k == 'V' || shift && !ctrl && k == 45) { string t = Paste(); if (t.Length > 0) Insert(t); return true; }
            if (k == 46) { if (n == 0) mark = ctrl ? Jump(1) : Math.Min(q.Length, at + 1); Insert(""); return true; }
            if (k == 37) to = ctrl ? Jump(-1) : n > 0 && !shift ? a : Math.Max(0, at - 1);
            else if (k == 39) to = ctrl ? Jump(1) : n > 0 && !shift ? a + n : Math.Min(q.Length, at + 1);
            else if (k == 36) to = 0; else if (k == 35) to = q.Length; else return false;
            at = to; if (!shift) mark = to; dirty = true; return true;
        }
        string Paste()
        {
            if (!OpenClipboard(win.Hwnd)) return "";
            try
            {
                IntPtr m = GetClipboardData(13), p = m == IntPtr.Zero ? m : GlobalLock(m); if (p == IntPtr.Zero) return "";
                string t = Marshal.PtrToStringUni(p); GlobalUnlock(m); var b = new StringBuilder();
                foreach (char c in t.Trim()) { if (b.Length == Long) break; b.Append(c < 32 ? ' ' : c); }
                return b.ToString();
            }
            finally { CloseClipboard(); }
        }
        float Width(int n) { return n == 0 ? 0 : ink.Width(q.Substring(0, n), Ui.Input); }
        bool IconsLeft() { foreach (var i in hits) if (!i.IconTried) return true; return false; }

        void LoadIcon(Item it)
        {
            it.IconTried = true;
            try
            {
                if (it.Hwnd != IntPtr.Zero)
                {
                    IntPtr ic; N.SendMessageTimeoutW(it.Hwnd, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 60, out ic); if (ic == IntPtr.Zero) ic = N.GetClassLongPtrW(it.Hwnd, -14);
                    if (ic != IntPtr.Zero) using (var i = Icon.FromHandle(ic)) it.Icon = i.ToBitmap(); return;
                }
                it.Icon = ShellInfo.Icon(it.Path ?? "shell:AppsFolder\\" + it.Id, (int)(32 * S));
            }
            catch (Exception) { }
        }

        public void Frame(float dt)
        {
            dirty = false; if (noteUntil != 0 && Environment.TickCount - noteUntil > 0) noteUntil = 0;
            if (open && (apps != appsSeen || Files.Found != filesSeen)) { var was = sel < hits.Count ? hits[sel] : null; var ask = armed; Filter(); if (ask != null && hits.Contains(ask)) armed = ask; int i = was == null ? -1 : hits.IndexOf(was); if (i >= 0) sel = i; if (sel >= hits.Count) sel = Math.Max(0, hits.Count - 1); }
            if (open) { int n = 0; foreach (var i in hits) if (!i.IconTried) { LoadIcon(i); if (++n == 2) break; } }
            height.T = Target(); height.Step(dt, 420, 36); if (height.Rest) height.Set(height.T); bar.T = sel; bar.Step(dt, 700, 48); if (Math.Abs(bar.T - bar.X) < .01f) bar.Set(bar.T); ink.Step(dt);
            vis = open ? Math.Min(1, vis + dt * 7) : Math.Max(0, vis - dt * 11);
            if (!open && vis <= 0)
            {
                N.ShowWindow(win.Hwnd, 0); win.Free(); ink.Free(); hits.Clear(); windows.Clear(); apps = null; appsSeen = filesSeen = null; GC.Collect(); return;
            }
            Draw();
        }

        void Draw()
        {
            var acc = Ui.Tone(rh.Accent); float ease = Ui.Out(vis), h = Math.Max(Head, height.X); ink.Begin(); ink.Shift(M, M - (1 - ease) * 10); var g = win.G;
            ink.Glass(0, 0, WW, h, 26, 1, .3f, 1.3f); ink.Str(tab == 0 ? "\uE721" : Tabs[tab], Ui.Icon, .6f, 18, 0, 28, Head, Al.Center);
            for (int i = 0; i < 3; i++) ink.Round(IdTab + i, Tabs[i], Ui.IconM, TabX + 16 + i * 38, Head / 2, 34, 1, 0, rh.Accent, tab == i ? .13f : 0);
            float right = TabX - 14, cx = TextX + Width(at), shift = Math.Max(0, cx - (right - 4)); // hosszú szövegnél a kurzorral együtt gördül
            if (q.Length == 0) ink.Str(L.T(Asks[tab]), Ui.Input, .42f, TextX, 0, right - TextX, Head);
            else
            {
                ink.Clip(TextX - 2, 0, right - TextX + 4, Head);
                if (at != mark) { float m = TextX + Width(mark); g.FillRectangle(ink.Of(.35f, acc), Math.Min(cx, m) - shift, Head / 2 - 13, Math.Abs(m - cx), 26); }
                ink.Str(q, Ui.Input, 1, TextX - shift, 0, 6000, Head); ink.Unclip();
            }
            ink.Fill(cx - shift + (q.Length == 0 ? -4 : at == q.Length ? 2 : -1), Head / 2 - 11, 2, 22, 1, 1, acc);
            ink.Clip(0, 0, WW, h - 2);
            if (hits.Count == 0 && (q.Length > 0 || tab > 0))
                ink.Str(L.T(tab == 1 ? (!Clips.On ? "Clipboard history is off. Turn it on in Settings, under Tools." : q.Length > 0 ? "Nothing you copied matches that." : "Nothing yet. Copy some text or an image and it shows up here.") : tab == 2 ? "No notes yet. Type one and press Enter." : "Loading apps…"), Ui.Row, .6f, TextX, Head - 6, WW - 80, 30);
            if (hits.Count > 0) { if (armed != null && sel < hits.Count && hits[sel] == armed) ink.Fill(8, Head + bar.X * Row, WW - 16, Row, 15, .24f, Color.FromArgb(255, 90, 80)); else ink.Fill(8, Head + bar.X * Row, WW - 16, Row, 15, .1f); }
            for (int i = 0; i < hits.Count; i++)
            {
                float y = Head + i * Row; var it = hits[i]; if (y > h) break; ink.Mark(IdRow + i, 8, y, WW - 16, Row); float tx = TextX;
                if (it.Png != null) { ink.Str("\uE8B9", Ui.Icon, .75f, acc, 20, y + 11, 24, 24, Al.Center); g.DrawImage(it.Icon, tx, y + (Row - Clips.ThumbH) / 2, Clips.ThumbW, Clips.ThumbH); tx += Clips.ThumbW + 12; }
                else if (it.Icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(it.Icon, 20, y + 11, 24, 24); }
                else if (it.Clip) ink.Str("\uE8C8", Ui.Icon, .75f, acc, 20, y + 11, 24, 24, Al.Center);
                else if (it.Glyph != null) ink.Str(it.Glyph, Ui.Icon, .85f, it == armed ? Ui.Fg : acc, 20, y + 11, 24, 24, Al.Center);
                else { ink.Fill(20, y + 11, 24, 24, 8, .22f, acc); ink.Str(it.Name.Substring(0, 1).ToUpper(), Ui.Bold, 1, acc, 20, y + 11, 24, 24, Al.Center); }
                string kind = it == armed ? L.T("Esc to cancel") : it.Kind; float kw = Math.Min(200, ink.Width(kind, Ui.Small) + 4); ink.Str(kind, Ui.Small, i == sel ? .75f : .5f, WW - 24 - kw, y, kw, Row, Al.Right);
                ink.Str(it == armed ? it.Ask : it.Png != null ? L.T("Image") + "  " + it.Name : it.Name, Ui.Row, 1, tx, y, WW - tx - kw - 40, Row);
            }
            if (Foot != "") ink.Str(Foot, Ui.Small, .5f, TextX, h - 32, WW - TextX - 20, 22);
            ink.Unclip(); ink.End(ease);
        }
    }
    /// <summary>Kis számológép: + - * / ^ % és zárójel.</summary>
    static class Calc
    {
        static string s; static int i;
        public static bool Try(string t, out double v)
        {
            v = 0; s = t.Replace(" ", "").Replace(',', '.').Replace('×', '*').Replace('x', '*'); i = 0;
            bool digit = false, op = false;
            for (int k = 0; k < s.Length; k++) { if (char.IsDigit(s[k])) digit = true; else if ("+-*/^%".IndexOf(s[k]) >= 0) op |= k > 0; else if ("().".IndexOf(s[k]) < 0) return false; }
            if (!digit || !op) return false;
            try { v = Sum(); return i == s.Length && !double.IsNaN(v) && !double.IsInfinity(v); } catch (FormatException) { return false; }
        }
        static bool Eat(char c) { if (i < s.Length && s[i] == c) { i++; return true; } return false; }
        static double Sum() { double v = Mul(); while (true) { if (Eat('+')) v += Mul(); else if (Eat('-')) v -= Mul(); else return v; } }
        static double Mul() { double v = Neg(); while (true) { if (Eat('*')) v *= Neg(); else if (Eat('/')) v /= Neg(); else return v; } }
        static double Neg() { if (Eat('-')) return -Neg(); return Pow(); }
        static double Pow() { double v = Atom(); if (Eat('^')) return Math.Pow(v, Neg()); return v; }
        static double Atom()
        {
            double v;
            if (Eat('(')) { v = Sum(); if (!Eat(')')) throw new FormatException(); }
            else { int a = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; v = double.Parse(s.Substring(a, i - a), CultureInfo.InvariantCulture); }
            while (Eat('%')) v /= 100;
            return v;
        }
    }
}
