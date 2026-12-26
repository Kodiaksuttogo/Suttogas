using System;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Ikon a tálca jobb szélén. Kattintásra a megadott ablak kap Msg üzenetet, l = az egér üzenete.</summary>
    static class Tray
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DATA
        {
            public int size; public IntPtr hwnd; public uint id, flags, msg; public IntPtr icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip; public uint state, mask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info; public uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string title; public uint infoFlags; public Guid guid; public IntPtr balloon;
        }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint what, ref DATA d);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr LoadImageW(IntPtr inst, IntPtr name, uint type, int w, int h, uint flags);

        public const uint Msg = 0x8011;
        static DATA d; static bool on;

        /// <summary>Az Intéző újraindulása után is ez teszi vissza.</summary>
        public static void Show(IntPtr hwnd)
        {
            if (d.icon == IntPtr.Zero) d.icon = LoadImageW(N.GetModuleHandleW(null), (IntPtr)32512, 1, N.GetSystemMetrics(49), N.GetSystemMetrics(50), 0);
            d.size = Marshal.SizeOf(typeof(DATA)); d.hwnd = hwnd; d.id = 1; d.flags = 7; d.msg = Msg; d.tip = "Suttogás";
            on = Shell_NotifyIconW(0, ref d) || on;
        }
        public static void Remove() { if (on) { on = false; Shell_NotifyIconW(2, ref d); } }
    }
}