using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Suttogas
{
    /// <summary>A videokártya elérése az OpenGL-en át, ami minden Windowsban ott van. Csak a Stage használja.</summary>
    class Gl : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PFD { public short size, ver; public int flags; public byte type, color, r, rs, g, gs, b, bs, a, as_, acc, ar, ag, ab, aa, depth, stencil, aux, layer, res; public int lm, vm, dm; }
        [DllImport("gdi32")] static extern int ChoosePixelFormat(IntPtr dc, ref PFD p);
        [DllImport("gdi32")] static extern bool SetPixelFormat(IntPtr dc, int i, ref PFD p);
        [DllImport("gdi32")] static extern bool SwapBuffers(IntPtr dc);
        [DllImport("opengl32")] static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32")] static extern bool wglMakeCurrent(IntPtr dc, IntPtr c);
        [DllImport("opengl32")] static extern bool wglDeleteContext(IntPtr c);
        [DllImport("opengl32", CharSet = CharSet.Ansi)] static extern IntPtr wglGetProcAddress(string n);
        [DllImport("opengl32")] static extern IntPtr glGetString(int n);
        [DllImport("opengl32")] static extern void glGenTextures(int n, out int t);
        [DllImport("opengl32")] static extern void glDeleteTextures(int n, ref int t);
        [DllImport("opengl32")] static extern void glBindTexture(int target, int t);
        [DllImport("opengl32")] static extern void glTexImage2D(int target, int lv, int inner, int w, int h, int border, int fmt, int type, IntPtr d);
        [DllImport("opengl32")] static extern void glTexSubImage2D(int target, int lv, int x, int y, int w, int h, int fmt, int type, float[] d);
        [DllImport("opengl32")] static extern void glTexParameteri(int target, int p, int v);
        [DllImport("opengl32")] static extern void glPixelStorei(int p, int v);
        [DllImport("opengl32")] public static extern void glViewport(int x, int y, int w, int h);
        [DllImport("opengl32")] static extern void glEnable(int c);
        [DllImport("opengl32")] static extern void glDisable(int c);
        [DllImport("opengl32")] static extern void glBlendFunc(int a, int b);
        [DllImport("opengl32")] public static extern void glDrawArrays(int mode, int first, int n);
        [DllImport("opengl32")] static extern void glReadPixels(int x, int y, int w, int h, int fmt, int type, IntPtr d);
        [DllImport("opengl32")] public static extern void glFinish();

        delegate int DI(int a); delegate void DV(int a); delegate void DSrc(int s, int n, string[] t, int[] len); delegate void DGet(int o, int p, out int v); delegate void DLog(int o, int max, out int n, StringBuilder s);
        delegate int DNew(); delegate void D2(int a, int b); [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)] delegate int DLoc(int p, string n);
        delegate void U1(int l, float a); delegate void U2(int l, float a, float b); delegate void U4(int l, float a, float b, float c, float d); delegate void U1I(int l, int a); delegate void UV(int l, int n, float[] v);
        delegate void DGen(int n, out int id); delegate void DFb(int t, int att, int tt, int tex, int lv);
        static T Get<T>(string n) where T : class
        {
            IntPtr p = wglGetProcAddress(n); if ((long)p >= -1 && (long)p <= 3) throw new NotSupportedException(n);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }
        DI create, status; DV compile, link, use, active, vao, mips; DSrc source; DGet shaderGet, progGet; DLog shaderLog, progLog; DNew program; D2 attach, bindFb; DLoc loc; U1 u1; U2 u2; U4 u4; U1I u1i; UV u1v, u3v; DGen genVao, genFb; DFb fbTex; DI swap;

        readonly IntPtr dc, ctx, hwnd;
        /// <exception cref="NotSupportedException">Nincs hozzá való videokártya-meghajtó.</exception>
        public Gl(IntPtr h)
        {
            hwnd = h; dc = N.GetDC(h);
            var p = new PFD { size = 40, ver = 1, flags = 0x25, color = 32 }; // rajzolható, OpenGL, két puffer
            int f = ChoosePixelFormat(dc, ref p); if (f == 0 || !SetPixelFormat(dc, f, ref p)) throw new NotSupportedException("pixel format");
            ctx = wglCreateContext(dc); if (ctx == IntPtr.Zero || !wglMakeCurrent(dc, ctx)) throw new NotSupportedException("context");
            string v = Marshal.PtrToStringAnsi(glGetString(0x1F02)) ?? "0"; Version = v; if (v[0] < '3' || v.StartsWith("3.0") || v.StartsWith("3.1") || v.StartsWith("3.2")) throw new NotSupportedException("OpenGL " + v);
            create = Get<DI>("glCreateShader"); status = Get<DI>("glCheckFramebufferStatus"); compile = Get<DV>("glCompileShader"); link = Get<DV>("glLinkProgram"); use = Get<DV>("glUseProgram"); active = Get<DV>("glActiveTexture"); vao = Get<DV>("glBindVertexArray"); mips = Get<DV>("glGenerateMipmap");
            source = Get<DSrc>("glShaderSource"); shaderGet = Get<DGet>("glGetShaderiv"); progGet = Get<DGet>("glGetProgramiv"); shaderLog = Get<DLog>("glGetShaderInfoLog"); progLog = Get<DLog>("glGetProgramInfoLog"); program = Get<DNew>("glCreateProgram"); attach = Get<D2>("glAttachShader"); bindFb = Get<D2>("glBindFramebuffer");
            loc = Get<DLoc>("glGetUniformLocation"); u1 = Get<U1>("glUniform1f"); u2 = Get<U2>("glUniform2f"); u4 = Get<U4>("glUniform4f"); u1i = Get<U1I>("glUniform1i"); u1v = Get<UV>("glUniform1fv"); u3v = Get<UV>("glUniform3fv"); genVao = Get<DGen>("glGenVertexArrays"); genFb = Get<DGen>("glGenFramebuffers"); fbTex = Get<DFb>("glFramebufferTexture2D");
            try { swap = Get<DI>("wglSwapIntervalEXT"); swap(0); } catch (NotSupportedException) { }
            int va; genVao(1, out va); vao(va); glPixelStorei(0xCF5, 1); glDisable(0xB71);
        }
        public readonly string Version;

        public class Prog
        {
            readonly Gl g; public readonly int Id; readonly System.Collections.Generic.Dictionary<string, int> at = new System.Collections.Generic.Dictionary<string, int>();
            public Prog(Gl gl, int id) { g = gl; Id = id; }
            int L(string n) { int v; if (!at.TryGetValue(n, out v)) at[n] = v = g.loc(Id, n); return v; }
            public void Use() { g.use(Id); }
            public void Set(string n, float a) { g.u1(L(n), a); }
            public void Set(string n, float a, float b) { g.u2(L(n), a, b); }
            public void Set(string n, float a, float b, float c, float d) { g.u4(L(n), a, b, c, d); }
            public void Int(string n, int a) { g.u1i(L(n), a); }
            public void Many(string n, float[] v) { g.u1v(L(n), v.Length, v); }
            public void Many3(string n, float[] v) { g.u3v(L(n), v.Length / 3, v); }
        }

        const string Vert = "#version 330\nvoid main(){ vec2 p=vec2((gl_VertexID<<1)&2,gl_VertexID&2); gl_Position=vec4(p*2.-1.,0,1); }";
        public Prog Build(string frag, string vert = null)
        {
            int p = program(); foreach (int kind in new[] { 0x8B31, 0x8B30 })
            {
                int s = create(kind), ok, n; string t = kind == 0x8B31 ? vert ?? Vert : frag; source(s, 1, new[] { t }, new[] { Encoding.ASCII.GetByteCount(t) }); compile(s); shaderGet(s, 0x8B81, out ok);
                if (ok == 0) { var log = new StringBuilder(4000); shaderLog(s, 4000, out n, log); throw new NotSupportedException(log.ToString()); }
                attach(p, s);
            }
            int good, m; link(p); progGet(p, 0x8B82, out good); if (good == 0) { var log = new StringBuilder(4000); progLog(p, 4000, out m, log); throw new NotSupportedException(log.ToString()); }
            return new Prog(this, p);
        }

        public class Tex { public int Id, W, H; }
        void Edge(bool mip, bool repeat) { glTexParameteri(0xDE1, 0x2801, mip ? 0x2703 : 0x2601); glTexParameteri(0xDE1, 0x2800, 0x2601); int e = repeat ? 0x8370 : 0x812F; glTexParameteri(0xDE1, 0x2802, e); glTexParameteri(0xDE1, 0x2803, e); }
        public Tex Load(Bitmap b, bool mip, bool mirror)
        {
            var t = new Tex { W = b.Width, H = b.Height }; glGenTextures(1, out t.Id); glBindTexture(0xDE1, t.Id);
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            glTexImage2D(0xDE1, 0, 0x8058, b.Width, b.Height, 0, 0x80E1, 0x1401, d.Scan0); b.UnlockBits(d); if (mip) mips(0xDE1); Edge(mip, mirror); return t;
        }
        /// <summary>Lebegőpontos, egycsatornás tábla (a hangsávok története).</summary>
        public Tex Table(int w, int h) { var t = new Tex { W = w, H = h }; glGenTextures(1, out t.Id); glBindTexture(0xDE1, t.Id); glTexImage2D(0xDE1, 0, 0x822D, w, h, 0, 0x1903, 0x1406, IntPtr.Zero); Edge(false, false); return t; }
        public void Fill(Tex t, float[] d) { glBindTexture(0xDE1, t.Id); glTexSubImage2D(0xDE1, 0, 0, 0, t.W, t.H, 0x1903, 0x1406, d); }
        public void Drop(Tex t) { if (t != null) glDeleteTextures(1, ref t.Id); }
        public void Bind(int unit, Tex t) { active(0x84C0 + unit); glBindTexture(0xDE1, t.Id); active(0x84C0); }

        public class Target { public int Fb; public Tex Tex; }
        public Target Canvas(int w, int h, bool deep)
        {
            var t = new Target { Tex = new Tex { W = w, H = h } }; glGenTextures(1, out t.Tex.Id); glBindTexture(0xDE1, t.Tex.Id); glTexImage2D(0xDE1, 0, deep ? 0x881A : 0x8058, w, h, 0, 0x1908, deep ? 0x1406 : 0x1401, IntPtr.Zero); Edge(false, false);
            genFb(1, out t.Fb); bindFb(0x8D40, t.Fb); fbTex(0x8D40, 0x8CE0, 0xDE1, t.Tex.Id, 0); if (status(0x8D40) != 0x8CD5) throw new NotSupportedException("framebuffer"); bindFb(0x8D40, 0); return t;
        }
        public void Into(Target t, int w, int h) { bindFb(0x8D40, t == null ? 0 : t.Fb); glViewport(0, t == null ? 1 : 0, w, h); } // az ablak egy képponttal lejjebb ér a képernyőnél
        public void Blend(bool on) { if (on) { glEnable(0xBE2); glBlendFunc(1, 0x303); } else glDisable(0xBE2); }
        public void Triangle() { glDrawArrays(4, 0, 3); }
        public void Quad() { glDrawArrays(5, 0, 4); }
        public void Swap() { SwapBuffers(dc); }

        public Bitmap Read(int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppRgb); var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb); glReadPixels(0, 0, w, h, 0x80E1, 0x1401, d.Scan0); b.UnlockBits(d); b.RotateFlip(RotateFlipType.RotateNoneFlipY); return b;
        }
        public void Dispose() { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(ctx); N.ReleaseDC(hwnd, dc); }
    }
}
