using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Suttogas
{
    /// <summary>
    /// Középső és oldalsó egérgombok gyorsgombként. Csak akkor fut, ha van ilyen beállítva,
    /// és külön szálon, hogy az egér mozgását soha ne lassítsa.
    /// </summary>
    static class MouseKeys
    {
        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern IntPtr SetWindowsHookExW(int id, HookProc p, IntPtr mod, uint tid);
        [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern int GetMessageW(out N.MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32")] static extern bool PostThreadMessageW(uint tid, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32")] static extern uint GetCurrentThreadId();
        [DllImport("user32")] static extern short GetAsyncKeyState(int vk);

        static readonly HookProc proc = Hook;
        static volatile int[] watch = new int[0]; // hármasok: gomb, módosítók, azonosító
        static IntPtr target; static Thread thread; static uint tid; static int held;
        public static bool Active { get { return thread != null; } }

        public static void Start(IntPtr h, int[] triples)
        {
            Stop(); if (triples.Length == 0) return;
            target = h; watch = triples; held = 0;
            var ready = new ManualResetEvent(false);
            thread = new Thread(() =>
            {
                tid = GetCurrentThreadId();
                IntPtr hook = SetWindowsHookExW(14, proc, N.GetModuleHandleW(null), 0);
                N.MSG m; N.PeekMessageW(out m, IntPtr.Zero, 0, 0, 0); ready.Set();
                if (hook == IntPtr.Zero) return;
                while (GetMessageW(out m, IntPtr.Zero, 0, 0) > 0) { }
                UnhookWindowsHookEx(hook);
            }, 128 * 1024) { IsBackground = true, Name = "eger" };
            thread.Start(); ready.WaitOne(1000);
        }

        public static void Stop()
        {
            if (thread == null) return;
            PostThreadMessageW(tid, 0x12, IntPtr.Zero, IntPtr.Zero); thread.Join(500); thread = null; watch = new int[0];
        }

        static IntPtr Hook(int code, IntPtr w, IntPtr l)
        {
            int m = (int)w;
            if (code >= 0 && (m == 0x207 || m == 0x208 || m == 0x20B || m == 0x20C))
            {
                int vk = m <= 0x208 ? 4 : 4 + (Marshal.ReadInt32(l, 8) >> 16);
                if (m == 0x208 || m == 0x20C) { if (held == vk) { held = 0; return (IntPtr)1; } }
                else
                {
                    int mod = (Down(0x12) ? 1 : 0) | (Down(0x11) ? 2 : 0) | (Down(0x10) ? 4 : 0) | (Down(0x5B) || Down(0x5C) ? 8 : 0);
                    var t = watch;
                    for (int i = 0; i < t.Length; i += 3)
                        if (t[i] == vk && t[i + 1] == mod) { held = vk; N.PostMessageW(target, 0x312, (IntPtr)t[i + 2], IntPtr.Zero); return (IntPtr)1; }
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }
        static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }
    }
}