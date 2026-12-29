using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Hangkeverő: a kimenetek listája és váltása, valamint a hangerő alkalmazásonként.</summary>
    static class Mixer
    {
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
        [StructLayout(LayoutKind.Sequential)] struct PKEY { public Guid g; public int id; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVAR { public ushort vt, a, b, c; public IntPtr p, q; }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProps { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PKEY k); [PreserveSig] int GetValue(ref PKEY k, out PROPVAR v); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager { [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int GetSessionEnumerator(out ISessions s); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IControl
        {
            [PreserveSig] int GetState(out int s); [PreserveSig] int GetDisplayName(out IntPtr s); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E(); [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I();
            [PreserveSig] int GetSessionIdentifier(out IntPtr s); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s); [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int IsSystemSoundsSession();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVol { [PreserveSig] int SetMasterVolume(float v, ref Guid g); [PreserveSig] int GetMasterVolume(out float v); [PreserveSig] int SetMute(int on, ref Guid g); [PreserveSig] int GetMute(out int on); }
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy
        {
            [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E(); [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I(); [PreserveSig] int J();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyClient { }
        [DllImport("ole32")] static extern int PropVariantClear(ref PROPVAR v);

        public class Output { public string Id, Name; public bool On; }
        /// <summary>Egy program hangja. Több hangcsatornája is lehet, azok együtt mozognak.</summary>
        public class App
        {
            public string Name; public bool Muted; public float Level; internal readonly List<object> Parts = new List<object>();
            public void Set(float v) { Level = v; Muted = false; var g = Guid.Empty; foreach (IVol p in Parts) { p.SetMasterVolume(v, ref g); p.SetMute(0, ref g); } }
            public void Mute(bool on) { Muted = on; var g = Guid.Empty; foreach (IVol p in Parts) p.SetMute(on ? 1 : 0, ref g); }
        }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();

        static string Label(IMMDevice d)
        {
            IntPtr p; if (d.OpenPropertyStore(0, out p) != 0) return ""; var st = (IProps)Marshal.GetObjectForIUnknown(p); Marshal.Release(p);
            var k = new PKEY { g = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), id = 14 }; PROPVAR v; string s = "";
            if (st.GetValue(ref k, out v) == 0) { if (v.vt == 31) s = Marshal.PtrToStringUni(v.p); PropVariantClear(ref v); }
            Marshal.ReleaseComObject(st); return s;
        }
        static IMMDevice Device(out string id)
        {
            IMMDevice d; id = ""; var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); if (en.GetDefaultAudioEndpoint(0, 1, out d) != 0) return null; d.GetId(out id); return d;
        }
        /// <summary>Az éppen használt kimenet azonosítója; üres, ha nincs.</summary>
        public static string Current { get { string id; var d = Device(out id); if (d != null) Marshal.ReleaseComObject(d); return id; } }

        public static List<Output> Outputs()
        {
            var l = new List<Output>(); string main; var m = Device(out main); if (m != null) Marshal.ReleaseComObject(m); IntPtr p; int n; var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); if (en.EnumAudioEndpoints(0, 1, out p) != 0) return l;
            var all = (IDevices)Marshal.GetObjectForIUnknown(p); Marshal.Release(p); all.GetCount(out n);
            for (int i = 0; i < n; i++) { IMMDevice d; if (all.Item(i, out d) != 0) continue; string id; d.GetId(out id); l.Add(new Output { Id = id, Name = Label(d), On = id == main }); Marshal.ReleaseComObject(d); }
            Marshal.ReleaseComObject(all); return l;
        }
        public static bool Use(string id)
        {
            try { var c = (IPolicy)new PolicyClient(); bool ok = c.SetDefaultEndpoint(id, 0) == 0; c.SetDefaultEndpoint(id, 1); c.SetDefaultEndpoint(id, 2); Marshal.ReleaseComObject(c); return ok; } catch (Exception) { return false; }
        }

        static string NameOf(uint pid)
        {
            string path = ShellInfo.PathOf(pid), n; if (path == null) return null;
            if (names.TryGetValue(path, out n)) return n;
            try { n = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch (Exception) { }
            if (string.IsNullOrWhiteSpace(n)) n = Path.GetFileNameWithoutExtension(path); return names[path] = n.Trim();
        }
        public static List<App> Apps()
        {
            var l = new List<App>(); string id, own = L.T("System sounds"); var d = Device(out id); if (d == null) return l; var iid = typeof(IManager).GUID; object o; ISessions s; int n;
            if (d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 && ((IManager)o).GetSessionEnumerator(out s) == 0)
            {
                s.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object c; int state; uint pid; if (s.GetSession(i, out c) != 0) continue; var k = c as IControl; if (k == null) continue;
                    k.GetState(out state); k.GetProcessId(out pid); bool sys = k.IsSystemSoundsSession() == 0; if (state == 2) continue;
                    string name = sys ? own : NameOf(pid); if (name == null) continue;
                    var a = l.Find(x => x.Name == name); var v = (IVol)c;
                    if (a == null) { l.Add(a = new App { Name = name }); int mute; v.GetMasterVolume(out a.Level); v.GetMute(out mute); a.Muted = mute != 0; }
                    a.Parts.Add(c);
                }
                Marshal.ReleaseComObject(s);
            }
            Marshal.ReleaseComObject(d);
            l.Sort((a, b) => (a.Name == own) != (b.Name == own) ? (a.Name == own ? 1 : -1) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)); return l;
        }
    }
}
