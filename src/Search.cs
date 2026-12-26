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
        public string Name, Key, Id, Kind; public IntPtr Hwnd; public Bitmap Icon; public bool IconTried, Clip; public byte[] Png; public long Stamp;
    }

    /// <summary>Kereső: nyitott ablakok, telepített appok, gyors számolás, és a jobb szélső ikonnal a vágólap előzményei. Bezárva semmit nem tart a memóriában.</summary>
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

        const float WW = 580, Row = 46, Head = 60, BtnX = WW - 50, BtnW = 38, TextR = BtnX - 10; const int Max = 7;
        readonly float S; readonly Rhythm rh; readonly Layer win;
        string q = ""; int at, mark; /* kurzor és a kijelölés másik vége */ int sel; bool open, dirty; float vis; Spring height;
        volatile List<Item> apps; readonly List<Item> windows = new List<Item>(); readonly List<Item> hits = new List<Item>();
        List<Item> appsSeen; bool clips, hot; volatile bool loading;
        public Action<string> OnCopied;
        readonly SolidBrush br = new SolidBrush(Color.White); readonly GraphicsPath path = new GraphicsPath();
        readonly Font fInput = new Font("Segoe UI Variable Display", 21, GraphicsUnit.Pixel), fRow = new Font("Segoe UI Variable Text", 14, GraphicsUnit.Pixel),
            fKind = new Font("Segoe UI Variable Small", 11.5f, GraphicsUnit.Pixel), fIcon = new Font("Segoe Fluent Icons", 18, GraphicsUnit.Pixel);
        readonly StringFormat left, right, center; readonly Smooth text;

        public Search(float s, Rhythm r)
        {
            S = s; rh = r; text = new Smooth(s); Clips.Scale = s; Clips.Changed = () => { if (open && clips) { Filter(); sel = 0; dirty = true; } };
            left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
            right = new StringFormat(left) { Alignment = StringAlignment.Far }; center = new StringFormat(left) { Alignment = StringAlignment.Center };
            int w = (int)((WW + 20) * S), h = (int)((Head + Max * Row + 28) * S);
            win = new Layer("Suttogás Search", N.EX_TOP, (N.GetSystemMetrics(0) - w) / 2, (int)(N.GetSystemMetrics(1) * 0.2f), w, h, false);
            win.Handler = Message;
        }

        public bool IsOpen { get { return open; } }
        public bool Busy { get { return dirty || !height.Rest || (open ? vis < 1 : vis > 0) || (open && apps != appsSeen) || (open && IconsLeft()); } }

        /// <param name="clipboard">Igaz: a vágólap előzményeit mutatja ablakok és appok helyett.</param>
        public void Toggle(bool clipboard)
        {
            if (open) { Close(); return; }
            q = ""; at = mark = 0; open = true; hot = false;
            Mode(clipboard); height.Set(Target());
            win.Alloc(); Draw();
            N.ShowWindow(win.Hwnd, 5); N.SetForegroundWindow(win.Hwnd);
        }

        /// <summary>Átváltás a kereső és a vágólap között; a beírt szöveg megmarad.</summary>
        void Mode(bool clipboard)
        {
            clips = clipboard; sel = 0; dirty = true;
            if (!clips) ListWindows();
            if (!clips && apps == null && !loading) { loading = true; var t = new Thread(LoadApps) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
            Filter();
        }

        public void Close() { open = false; dirty = true; }

        float Target() { return Head + (hits.Count > 0 ? hits.Count * Row + 10 : q.Length > 0 || clips ? 40 : 0); }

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
                windows.Add(new Item { Name = t, Key = Fold(t), Hwnd = h, Kind = "Open" });
                return true;
            }, IntPtr.Zero);
        }

        void LoadApps()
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
                        if (!string.IsNullOrEmpty(n) && !string.IsNullOrEmpty(id)) list.Add(new Item { Name = n, Key = Fold(n), Id = id, Kind = "App" });
                        Marshal.ReleaseComObject(it);
                    }
                    Marshal.ReleaseComObject(en);
                }
            }
            apps = list; loading = false;
        }

        public static string Fold(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
            return b.ToString();
        }

        static int Score(string key, string f)
        {
            int i = key.IndexOf(f, StringComparison.Ordinal);
            if (i < 0) return -1;
            return (i == 0 ? 100 : key[i - 1] == ' ' ? 70 : 30) - Math.Min(20, key.Length / 3);
        }

        void Filter()
        {
            hits.Clear(); appsSeen = apps; string f = Fold(q.Trim());
            if (clips) { foreach (var c in Clips.All) if (hits.Count < Max && (f.Length == 0 || c.Key.Contains(f))) hits.Add(c); return; }
            if (f.Length == 0) { for (int i = 0; i < windows.Count && i < Max; i++) hits.Add(windows[i]); return; }
            double v;
            if (Calc.Try(f, out v)) hits.Add(new Item { Name = v.ToString("#,0.######", CultureInfo.InvariantCulture).Replace(",", " "), Id = v.ToString("0.##########", CultureInfo.InvariantCulture), Kind = "Copy", IconTried = true });
            var scored = new List<KeyValuePair<int, Item>>();
            string recent = "|" + Cfg.Str("legutobbi", "") + "|";
            foreach (var w in windows) { int s = Score(w.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s + 8, w)); }
            if (apps != null) foreach (var a in apps) { int s = Score(a.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s + (recent.Contains("|" + a.Id + "|") ? 25 : 0), a)); }
            if (f.Length > 1) foreach (var c in Clips.All) { int s = Score(c.Key, f); if (s >= 0) scored.Add(new KeyValuePair<int, Item>(s - 15, c)); }
            scored.Sort((a, b) => b.Key != a.Key ? b.Key.CompareTo(a.Key) : string.CompareOrdinal(a.Value.Key, b.Value.Key));
            foreach (var p in scored) { if (hits.Count >= Max) break; hits.Add(p.Value); }
        }

        void Run(Item it)
        {
            Close();
            if (it.Hwnd != IntPtr.Zero) { if (N.IsIconic(it.Hwnd)) N.ShowWindow(it.Hwnd, 9); N.SetForegroundWindow(it.Hwnd); }
            else if (it.Clip || it.Kind == "Copy") { if ((it.Png != null ? Clips.CopyImage(win.Hwnd, it) : Copy(it.Id)) && OnCopied != null) OnCopied("Copied, press Ctrl+V to paste"); }
            else
            {
                var r = new List<string>(Cfg.Str("legutobbi", "").Split('|')); r.Remove(it.Id); r.Remove(""); r.Insert(0, it.Id); if (r.Count > 12) r.RemoveAt(12);
                Cfg.Set("legutobbi", string.Join("|", r.ToArray()));
                try { Process.Start("explorer.exe", "\"shell:AppsFolder\\" + it.Id + "\""); } catch (Exception) { }
            }
        }

        bool Copy(string s)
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
                    char c = (char)(long)w;
                    if (c == 8) { if (at == mark) mark = Math.Max(0, at - 1); Insert(""); }
                    else if (c == 127) { if (at == mark) mark = Jump(-1); Insert(""); } // Ctrl+Backspace: egy szó
                    else if (c >= 32) Insert(c.ToString());
                    return IntPtr.Zero;
                case 0x100:
                    int k = (int)w;
                    if (Edit(k, Keys.Mods())) return IntPtr.Zero;
                    if (k == 27) Close();
                    else if (k == 13 && sel < hits.Count) Run(hits[sel]);
                    else if ((k == 40 || k == 9) && hits.Count > 0) { sel = (sel + 1) % hits.Count; dirty = true; }
                    else if (k == 38 && hits.Count > 0) { sel = (sel + hits.Count - 1) % hits.Count; dirty = true; }
                    break;
                case 0x200: { bool b = OnButton(l); if (b != hot) { hot = b; dirty = true; if (b) { var tr = new N.TRACK { size = Marshal.SizeOf(typeof(N.TRACK)), flags = 2, h = h }; N.TrackMouseEvent(ref tr); } } int r = RowAt(l); if (r >= 0 && r != sel) { sel = r; dirty = true; } return IntPtr.Zero; }
                case 0x2A3: if (hot) { hot = false; dirty = true; } return IntPtr.Zero;
                case 0x202: { if (OnButton(l)) { Mode(!clips); return IntPtr.Zero; } int r = RowAt(l); if (r >= 0) Run(hits[r]); return IntPtr.Zero; }
            }
            return N.DefWindowProcW(h, m, w, l);
        }
        /// <summary>A kijelölés helyére ír; üres szöveggel töröl.</summary>
        void Insert(string t)
        {
            int a = Math.Min(at, mark), n = Math.Abs(at - mark);
            t = t.Substring(0, Math.Min(t.Length, Math.Max(0, 60 - (q.Length - n))));
            if (n == 0 && t.Length == 0) return;
            q = q.Remove(a, n).Insert(a, t); at = mark = a + t.Length; sel = 0; Filter(); dirty = true;
        }
        /// <summary>Az előző vagy a következő szó határa.</summary>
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
                foreach (char c in t.Trim()) { if (b.Length == 60) break; b.Append(c < 32 ? ' ' : c); }
                return b.ToString();
            }
            finally { CloseClipboard(); }
        }
        float Width(int n) { return n == 0 ? 0 : text.Width(q.Substring(0, n), fInput, left); }

        bool OnButton(IntPtr l) { float x = N.LoX(l) / S - 10, y = N.HiY(l) / S - 10; return x >= BtnX - 4 && x < WW && y >= 0 && y < Head; }
        int RowAt(IntPtr l) { float y = N.HiY(l) / S - 10 - Head; int r = (int)(y / Row); return y >= 0 && r < hits.Count ? r : -1; }

        bool IconsLeft() { foreach (var i in hits) if (!i.IconTried) return true; return false; }

        void LoadIcon(Item it)
        {
            it.IconTried = true;
            try
            {
                if (it.Hwnd != IntPtr.Zero)
                {
                    IntPtr ic; N.SendMessageTimeoutW(it.Hwnd, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 60, out ic);
                    if (ic == IntPtr.Zero) ic = N.GetClassLongPtrW(it.Hwnd, -14);
                    if (ic != IntPtr.Zero) using (var i = Icon.FromHandle(ic)) it.Icon = i.ToBitmap();
                    return;
                }
                it.Icon = ShellInfo.Icon("shell:AppsFolder\\" + it.Id, (int)(32 * S));
            }
            catch (Exception) { }
        }

        public void Frame(float dt)
        {
            dirty = false;
            if (open && apps != appsSeen) Filter();
            if (open) { int n = 0; foreach (var i in hits) if (!i.IconTried) { LoadIcon(i); if (++n == 2) break; } }
            height.T = Target(); height.Step(dt, 480, 40); if (height.Rest) height.Set(height.T);
            vis = open ? Math.Min(1, vis + dt * 9) : Math.Max(0, vis - dt * 11);
            if (!open && vis <= 0)
            {
                N.ShowWindow(win.Hwnd, 0); win.Free(); text.Free();
                hits.Clear(); windows.Clear(); apps = null; appsSeen = null;
                GC.Collect(); return;
            }
            Draw();
        }

        static Color Tone(float a, Color c) { return Color.FromArgb((int)(255 * a), c); }
        SolidBrush Ink(float a, Color c) { br.Color = Color.FromArgb((int)(255 * a), c); return br; }
        void Round(float x, float y, float w, float h, float r)
        {
            float d = r * 2; path.Reset();
            path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90); path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90); path.CloseFigure();
        }

        void Draw()
        {
            var g = win.G; var white = Color.White; g.ResetTransform(); g.ResetClip(); g.Clear(Color.Transparent); g.ScaleTransform(S, S);
            g.TranslateTransform(10, 10 + (1 - vis) * -8);
            float h = Math.Max(Head, height.X);
            for (int i = 6; i >= 1; i--) { Round(-i, -i + 2, WW + 2 * i, h + 2 * i, 24 + i); g.FillPath(Ink(0.04f, Color.Black), path); }
            Round(0, 0, WW, h, 24); g.FillPath(Ink(1, Color.FromArgb(14, 14, 17)), path);
            using (var p = new Pen(Color.FromArgb(28, 255, 255, 255))) g.DrawPath(p, path);
            g.SetClip(path);
            text.Draw(g, "\uE721", fIcon, Tone(0.6f, white), new RectangleF(16, 0, 30, Head), center);
            if (q.Length == 0) text.Draw(g, clips ? "Search what you copied" : "Search windows, apps or do math", fInput, Tone(0.42f, white), new RectangleF(58, 0, TextR - 58, Head), left);
            float cx = 58 + Width(at), shift = Math.Max(0, cx - (TextR - 4)); // hosszú szövegnél a kurzorral együtt gördül
            if (q.Length > 0)
            {
                g.SetClip(new RectangleF(56, 0, TextR - 54, Head), CombineMode.Intersect);
                if (at != mark) { float m = 58 + Width(mark); g.FillRectangle(Ink(0.35f, rh.Accent), Math.Min(cx, m) - shift, Head / 2 - 14, Math.Abs(m - cx), 28); }
                text.Draw(g, q, fInput, Tone(1, white), new RectangleF(58 - shift, 0, 4000, Head), left);
                g.SetClip(path);
            }
            g.FillRectangle(Ink(1, rh.Accent), cx - shift + (q.Length == 0 ? -4 : at == q.Length ? 2 : -1), Head / 2 - 12, 2, 24);
            if (hot || clips) { Round(BtnX, (Head - BtnW) / 2, BtnW, BtnW, 12); g.FillPath(clips ? Ink(hot ? 0.32f : 0.22f, rh.Accent) : Ink(0.1f, white), path); }
            text.Draw(g, "\uE77F", fIcon, clips ? Tone(1, rh.Accent) : Tone(hot ? 0.95f : 0.6f, white), new RectangleF(BtnX, 0, BtnW, Head), center);
            if (hits.Count == 0 && (q.Length > 0 || clips))
                text.Draw(g, clips ? (!Clips.On ? "Clipboard history is off. Turn it on in Settings, under Tools." : q.Length > 0 ? "Nothing you copied matches that." : "Nothing yet. Copy some text or an image and it shows up here.") : apps == null ? "Loading apps…" : "No matching window or app.", fRow, Tone(0.6f, white), new RectangleF(58, Head - 6, WW - 80, 30), left);
            for (int i = 0; i < hits.Count; i++)
            {
                float y = Head + i * Row; var it = hits[i];
                if (i == sel) { Round(8, y, WW - 16, Row, 14); g.FillPath(Ink(0.1f, white), path); }
                if (it.Png != null) text.Draw(g, "\uE8B9", fIcon, Tone(0.7f, rh.Accent), new RectangleF(20, y + 11, 24, 24), center);
                else if (it.Icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(it.Icon, 20, y + 11, 24, 24); }
                else if (it.Clip) text.Draw(g, "\uE8C8", fIcon, Tone(0.7f, rh.Accent), new RectangleF(20, y + 11, 24, 24), center);
                else { Round(20, y + 11, 24, 24, 7); g.FillPath(Ink(0.25f, rh.Accent), path); text.Draw(g, it.Kind == "Copy" ? "=" : it.Name.Substring(0, 1).ToUpper(), fRow, Tone(1, rh.Accent), new RectangleF(20, y + 11, 24, 24), center); }
                float tx = 58; if (it.Png != null) { g.DrawImage(it.Icon, tx, y + (Row - Clips.ThumbH) / 2, Clips.ThumbW, Clips.ThumbH); tx += Clips.ThumbW + 12; }
                text.Draw(g, it.Name, fRow, Tone(1, white), new RectangleF(tx, y, WW - tx - 96, Row), left);
                text.Draw(g, it.Kind, fKind, Tone(i == sel ? 0.75f : 0.5f, white), new RectangleF(WW - 92, y, 72, Row), right);
            }
            g.ResetClip();
            win.Present((byte)(255 * vis));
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
