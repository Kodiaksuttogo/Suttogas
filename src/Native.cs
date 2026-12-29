using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Suttogas
{
    static class N
    {
        public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WNDCLASS
        {
            public uint style; public WndProc proc; public int a, b; public IntPtr inst, icon, cursor, brush;
            public string menu, name;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct BMI { public int size, w, h; public short planes, bits; public int comp, img, xp, yp, used, imp, c0; }
        [StructLayout(LayoutKind.Sequential)]
        public struct TRACK { public int size; public uint flags; public IntPtr h; public uint time; }
        [StructLayout(LayoutKind.Sequential)]
        public struct APPBAR { public int size; public IntPtr h; public uint msg, edge; public RECT rc; public IntPtr l; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMSTAT { public int len, load; public ulong total, avail, tp, ap, tv, av, ex; }

        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern ushort RegisterClassW(ref WNDCLASS c);
        [DllImport("user32", CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateWindowExW(int ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PeekMessageW(out MSG m, IntPtr h, uint a, uint b, uint rm);
        [DllImport("user32")] public static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr DispatchMessageW(ref MSG m);
        [DllImport("user32")] public static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr[] h, uint ms, uint mask, uint flags);
        [DllImport("user32")] public static extern void PostQuitMessage(int c);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint fl, uint ms, out IntPtr res);
        [DllImport("user32")] public static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32")] public static extern int GetWindowLongW(IntPtr h, int i);
        [DllImport("user32")] public static extern IntPtr GetClassLongPtrW(IntPtr h, int i);
        [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string t);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string s);
        [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32")] public static extern bool TrackMouseEvent(ref TRACK t);
        [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfoW(uint a, uint b, ref RECT r, uint f);
        [DllImport("user32")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32")] public static extern uint GetDpiForSystem();
        [DllImport("user32")] public static extern IntPtr LoadCursorW(IntPtr i, IntPtr n);
        [DllImport("user32")] public static extern IntPtr SetCursor(IntPtr c);
        [DllImport("user32")] public static extern IntPtr SetCapture(IntPtr h);
        [DllImport("user32")] public static extern IntPtr LoadIconW(IntPtr i, IntPtr n);
        [DllImport("user32")] public static extern bool ReleaseCapture();
        [StructLayout(LayoutKind.Sequential)] public struct MONINFO { public int size; public RECT all, work; public uint flags; }
        [DllImport("user32")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(IntPtr m, ref MONINFO i);
        [DllImport("user32")]
        public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pos, ref SIZE sz, IntPtr src, ref POINT sp, int key, ref BLEND b, uint f);
        [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte a, uint f);
        [DllImport("user32")]
        public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("kernel32")] static extern IntPtr GetCurrentProcess(); [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr p, uint code);
        /// <summary>
        /// A legutolsó lépés, amikor már minden vissza van állítva és el van mentve. A .NET szokásos leállása közben még
        /// érkezhet hívás a Windowstól (ablakváltás, hang, média), és az hibaablakot dobna (0xc0020001).
        /// </summary>
        public static void End(int code) { TerminateProcess(GetCurrentProcess(), (uint)code); }
        [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr mod, WinEventProc p, uint pid, uint tid, uint f);
        [DllImport("user32")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(IntPtr m, uint f, IntPtr id, string s);
        [DllImport("user32")] public static extern int TrackPopupMenu(IntPtr m, uint f, int x, int y, int r, IntPtr h, IntPtr rc);
        [DllImport("user32")] public static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32")] public static extern bool MessageBeep(uint t);

        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BMI b, uint u, out IntPtr bits, IntPtr s, uint o);
        [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr o);
        [DllImport("gdi32")] public static extern IntPtr CreateSolidBrush(int c);
        [DllImport("gdi32", EntryPoint = "GetObjectW")] public static extern int GetObject(IntPtr h, int n, ref BITMAP b);
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAP { public int type, w, h, stride; public short planes, bpp; public IntPtr bits; }

        [DllImport("dwmapi")] public static extern int DwmFlush();
        [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
        [DllImport("shell32")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBAR d);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string s);
        [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref MEMSTAT m);
        [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("uxtheme", EntryPoint = "#135")] public static extern int SetPreferredAppMode(int m);
        [DllImport("uxtheme", EntryPoint = "#136")] public static extern void FlushMenuThemes();

        [StructLayout(LayoutKind.Sequential)] struct LASTIN { public int size; public uint time; }
        [DllImport("user32")] static extern bool GetLastInputInfo(ref LASTIN l);
        [DllImport("user32")] static extern IntPtr OpenInputDesktop(uint f, bool inherit, uint access);
        [DllImport("user32")] static extern bool CloseDesktop(IntPtr h);
        /// <summary>Az utolsó egér- vagy billentyűmozdulat ideje (Environment.TickCount szerint).</summary>
        public static int LastInput() { var l = new LASTIN { size = 8 }; GetLastInputInfo(ref l); return (int)l.time; }
        /// <summary>Zárolt vagy éppen jelszót kérő képernyő.</summary>
        public static bool Locked() { IntPtr d = OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return true; CloseDesktop(d); return Text(GetForegroundWindow()) == "" && Class(GetForegroundWindow()) == "Windows.UI.Core.CoreWindow"; }
        public static string Text(IntPtr h) { var s = new StringBuilder(300); GetWindowTextW(h, s, 300); return s.ToString(); }
        public static string Class(IntPtr h) { var s = new StringBuilder(100); GetClassNameW(h, s, 100); return s.ToString(); }
        public static int LoX(IntPtr l) { return (short)((long)l & 0xFFFF); }
        public static int HiY(IntPtr l) { return (short)(((long)l >> 16) & 0xFFFF); }

        public const int EX_LAYERED = 0x80000, EX_TOOL = 0x80, EX_TOP = 0x8, EX_NOACT = 0x8000000, EX_TRANSP = 0x20;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACT = 0x10, SWP_SHOW = 0x40;
    }

    /// <summary>Átlátszó ablak saját, közvetlenül írható képpufferrel. Nincs WPF, nincs WinForms.</summary>
    class Layer : IDisposable
    {
        static readonly Dictionary<IntPtr, Layer> map = new Dictionary<IntPtr, Layer>();
        static readonly N.WndProc proc = Dispatch;
        static bool registered;

        public IntPtr Hwnd;
        public Graphics G;
        public int W, H, X, Y;
        public N.WndProc Handler;
        IntPtr dc, dib, old;
        Bitmap bmp;

        static IntPtr Dispatch(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            Layer t;
            if (!map.TryGetValue(h, out t)) return N.DefWindowProcW(h, m, w, l);
            if (m == 0x47 && t.Back != null) t.Back.Follow(h, (uint)Marshal.ReadInt32(l, IntPtr.Size * 2 + 16)); // WINDOWPOS.flags
            return t.Handler != null ? t.Handler(h, m, w, l) : N.DefWindowProcW(h, m, w, l);
        }

        public readonly Backdrop Back; // az élő üveg a tartalom alatt
        public Layer(string title, int ex, int x, int y, int w, int h, bool surface, bool glass = false)
        {
            if (glass) Back = Backdrop.Make(ex, x, y, w, h);
            var inst = N.GetModuleHandleW(null);
            if (!registered)
            {
                var c = new N.WNDCLASS { proc = proc, inst = inst, name = "SuttogasLayer", cursor = N.LoadCursorW(IntPtr.Zero, (IntPtr)32512), brush = N.CreateSolidBrush(0) };
                N.RegisterClassW(ref c);
                registered = true;
            }
            X = x; Y = y; W = w; H = h;
            Hwnd = N.CreateWindowExW(ex | N.EX_LAYERED | ((ex & 0x40000) != 0 ? 0 : N.EX_TOOL), // 0x40000: rendes app, látszik a tálcán
                "SuttogasLayer", title, 0x80000000u, x, y, w, h, Back == null ? IntPtr.Zero : Back.Hwnd, IntPtr.Zero, inst, IntPtr.Zero);
            map[Hwnd] = this;
            if (surface) Alloc();
        }

        public void Alloc()
        {
            if (G != null) return;
            dc = N.CreateCompatibleDC(IntPtr.Zero);
            var b = new N.BMI { size = 40, w = W, h = -H, planes = 1, bits = 32 };
            IntPtr bits;
            dib = N.CreateDIBSection(dc, ref b, 0, out bits, IntPtr.Zero, 0);
            old = N.SelectObject(dc, dib);
            bmp = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, bits);
            G = Graphics.FromImage(bmp);
            G.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            G.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            G.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        }

        /// <summary>A képpuffer eldobása, amíg az ablak úgysem látszik.</summary>
        public void Free()
        {
            if (G == null) return;
            G.Dispose(); G = null; bmp.Dispose(); bmp = null;
            N.SelectObject(dc, old); N.DeleteObject(dib); N.DeleteDC(dc);
        }

        /// <summary>Az eddig kirajzolt kép egy darabjának másolata.</summary>
        public void Copy(Graphics to, int x, int y, int w, int h) { to.DrawImage(bmp, new Rectangle(0, 0, w, h), x, y, w, h, GraphicsUnit.Pixel); }
        public void Resize(int w, int h) { Free(); W = w; H = h; Alloc(); }

        public void Present(byte alpha)
        {
            G.Flush();
            var s = new N.SIZE { W = W, H = H };
            var p = new N.POINT();
            var b = new N.BLEND { Alpha = alpha, Format = 1 };
            N.UpdateLayeredWindow(Hwnd, IntPtr.Zero, IntPtr.Zero, ref s, dc, ref p, 0, ref b, 2); if (Back != null) Back.Fade(alpha / 255f);
        }

        public void Dispose() { Free(); }
        /// <summary>Kilépés előtt minden ablakot bezár: ami a .NET leállása után is élne, annak a következő üzenete összeomlást okozna.</summary>
        public static void CloseAll() { var l = new List<IntPtr>(map.Keys); map.Clear(); foreach (var h in l) N.DestroyWindow(h); }
    }

    struct Spring
    {
        public float X, V, T;
        public void Set(float v) { X = T = v; V = 0; }
        public void Step(float dt, float k, float d)
        {
            // Két fél lépés: 60 és 144 Hz-en is ugyanúgy mozog.
            float h = dt * 0.5f;
            for (int i = 0; i < 2; i++) { V += ((T - X) * k - V * d) * h; X += V * h; }
        }
        public bool Rest { get { return Math.Abs(T - X) < 0.05f && Math.Abs(V) < 0.5f; } }
    }
}
