using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Suttogas
{
    /// <summary>
    /// Az utolsó 30 kimásolt szöveg. Csak a memóriában él: fájlba nem kerül, kilépéskor eltűnik.
    /// Amit egy jelszókezelő bizalmasnak jelöl, azt nem jegyzi meg.
    /// </summary>
    static class Clips
    {
        [DllImport("user32")] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32")] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32")] static extern bool CloseClipboard();
        [DllImport("user32")] static extern IntPtr GetClipboardData(uint f);
        [DllImport("user32")] static extern bool IsClipboardFormatAvailable(uint f);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string s);
        [DllImport("kernel32")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32")] static extern UIntPtr GlobalSize(IntPtr h);

        const int Keep = 30, MaxChars = 20000;
        public static readonly List<Item> All = new List<Item>();
        public static bool On;
        static readonly uint secret = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
        static readonly uint history = RegisterClipboardFormatW("CanIncludeInClipboardHistory");

        public static void Set(IntPtr h, bool on)
        {
            if (on == On) return;
            On = on;
            if (on) AddClipboardFormatListener(h);
            else { RemoveClipboardFormatListener(h); All.Clear(); }
        }

        /// <summary>A Windows szól, ha új dolog került a vágólapra.</summary>
        public static bool Read(IntPtr h)
        {
            if (!IsClipboardFormatAvailable(13) || IsClipboardFormatAvailable(secret)) return false;
            for (int i = 0; !OpenClipboard(h); i++) { if (i == 4) return false; Thread.Sleep(8); }
            string s = null;
            try
            {
                if (IsClipboardFormatAvailable(history))
                {
                    IntPtr d = GetClipboardData(history), q = d == IntPtr.Zero ? d : GlobalLock(d);
                    if (q != IntPtr.Zero) { bool allowed = (ulong)GlobalSize(d) < 4 || Marshal.ReadInt32(q) != 0; GlobalUnlock(d); if (!allowed) return false; }
                }
                IntPtr m = GetClipboardData(13), p = m == IntPtr.Zero ? m : GlobalLock(m);
                if (p == IntPtr.Zero) return false;
                if ((ulong)GlobalSize(m) <= MaxChars * 2) s = Marshal.PtrToStringUni(p);
                GlobalUnlock(m);
            }
            finally { CloseClipboard(); }
            return Add(s);
        }

        public static bool Add(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            var b = new StringBuilder();
            foreach (char c in s)
            {
                if (b.Length >= 160) break;
                if (!char.IsWhiteSpace(c) && !char.IsControl(c)) b.Append(c); else if (b.Length > 0 && b[b.Length - 1] != ' ') b.Append(' ');
            }
            string line = b.ToString().Trim();
            if (line.Length == 0) return false;
            All.RemoveAll(i => i.Id == s);
            All.Insert(0, new Item { Name = line, Key = Search.Fold(s.Length > 2000 ? s.Substring(0, 2000) : s), Id = s, Kind = DateTime.Now.ToString("HH:mm"), Clip = true, IconTried = true });
            if (All.Count > Keep) All.RemoveAt(Keep);
            return true;
        }
    }
}
