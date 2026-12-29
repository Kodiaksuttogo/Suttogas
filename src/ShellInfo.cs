using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Suttogas
{
    /// <summary>Ikonok és nevek a Windowstól: exe, parancsikon vagy telepített app.</summary>
    static class ShellInfo
    {
        [DllImport("shell32", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [StructLayout(LayoutKind.Sequential)] struct DIBSECTION { public N.BITMAP bm; public int size, w, h; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 60)] public byte[] rest; }
        [DllImport("gdi32", EntryPoint = "GetObjectW")] static extern int GetDib(IntPtr h, int n, ref DIBSECTION b);

        public static Bitmap Icon(string item, int px)
        {
            var iid = typeof(IShellItemImageFactory).GUID; object o; IntPtr hb; Bitmap copy = null;
            if (SHCreateItemFromParsingName(item, IntPtr.Zero, ref iid, out o) != 0) return null;
            if (((IShellItemImageFactory)o).GetImage(new N.SIZE { W = px, H = px }, 4, out hb) == 0)
            {
                var d = new DIBSECTION(); GetDib(hb, Marshal.SizeOf(typeof(DIBSECTION)), ref d);
                if (d.bm.bits != IntPtr.Zero && d.bm.bpp == 32)
                    using (var raw = new Bitmap(d.bm.w, d.bm.h, d.bm.stride, PixelFormat.Format32bppPArgb, d.bm.bits))
                    {
                        copy = new Bitmap(d.bm.w, d.bm.h, PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(copy)) g.DrawImageUnscaled(raw, 0, 0);
                        if (d.h > 0) copy.RotateFlip(RotateFlipType.RotateNoneFlipY);
                    }
                N.DeleteObject(hb);
            }
            Marshal.ReleaseComObject(o);
            return copy;
        }

        public static string Name(string item)
        {
            var iid = typeof(IShellItem).GUID; object o; string n;
            if (SHCreateItemFromParsingName(item, IntPtr.Zero, ref iid, out o) != 0) return null;
            ((IShellItem)o).GetDisplayName(0, out n); Marshal.ReleaseComObject(o);
            return n;
        }

        // ---------- parancsikon célja ----------
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW { [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, IntPtr fd, uint f); }

        public static string Target(string lnk)
        {
            var l = new ShellLink();
            try { ((IPersistFile)l).Load(lnk, 0); var s = new StringBuilder(600); ((IShellLinkW)l).GetPath(s, 600, IntPtr.Zero, 0); return s.ToString(); }
            catch (Exception) { return ""; }
            finally { Marshal.ReleaseComObject(l); }
        }

        // ---------- melyik apphoz tartozik egy ablak ----------
        [StructLayout(LayoutKind.Sequential)] struct PKEY { public Guid g; public int id; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVAR { public ushort vt, a, b, c; public IntPtr p, q; }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PKEY k); [PreserveSig] int GetValue(ref PKEY k, out PROPVAR v); }
        [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s);
        [DllImport("ole32")] static extern int PropVariantClear(ref PROPVAR v);
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint f, StringBuilder s, ref int n);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);

        /// <summary>"app:azonosító" telepített appnál, különben az exe teljes útja.</summary>
        public static string Owner(IntPtr h)
        {
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            try
            {
                int n = 600; var s = new StringBuilder(600);
                if (!QueryFullProcessImageNameW(p, 0, s, ref n)) return null;
                string path = s.ToString();
                if (path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) { string a = WindowApp(h); return a == null ? null : "app:" + a; }
                n = 300; var id = new StringBuilder(300);
                if (path.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0 && GetApplicationUserModelId(p, ref n, id) == 0) return "app:" + id;
                return path;
            }
            finally { CloseHandle(p); }
        }

        /// <summary>Egy futó program exe fájljának útja, vagy null.</summary>
        public static string PathOf(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            int n = 600; var s = new StringBuilder(600); bool ok = QueryFullProcessImageNameW(p, 0, s, ref n); CloseHandle(p); return ok ? s.ToString() : null;
        }

        static string WindowApp(IntPtr h)
        {
            var iid = typeof(IPropertyStore).GUID; IPropertyStore st;
            if (SHGetPropertyStoreForWindow(h, ref iid, out st) != 0) return null;
            var k = new PKEY { g = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), id = 5 }; PROPVAR v; string r = null;
            if (st.GetValue(ref k, out v) == 0) { if (v.vt == 31) r = Marshal.PtrToStringUni(v.p); PropVariantClear(ref v); }
            Marshal.ReleaseComObject(st);
            return r;
        }
    }
}
