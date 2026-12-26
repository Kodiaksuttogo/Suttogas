using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Suttogas
{
    /// <summary>A nyers hangszintekből képkockánként lágy mozgást csinál. A sziget és az asztali csíkok közösen használják.</summary>
    class Rhythm
    {
        public readonly float[] Bar = new float[Beat.Bands];
        public float Kick;                     // ütéskor 1, aztán lecseng
        public readonly float[] Wave = new float[4]; // középről kifutó hullámok helye, 2 = nincs
        public Color Accent = Media.DefaultAccent;
        float r = 154, g = 217, b = 198;
        readonly Beat beat; int seen, slot;

        public Rhythm(Beat b) { beat = b; for (int i = 0; i < 4; i++) Wave[i] = 2; }

        public void Step(float dt, Color target)
        {
            float up = 1 - (float)Math.Exp(-dt * 38), down = 1 - (float)Math.Exp(-dt * 8.5f), sum = 0;
            for (int i = 0; i < Bar.Length; i++) { float l = beat.Level[i]; Bar[i] += (l - Bar[i]) * (l > Bar[i] ? up : down); sum += Bar[i]; }
            Kick *= (float)Math.Exp(-dt * 6.5f);
            if (beat.BeatNo != seen) { seen = beat.BeatNo; Kick = Opt.Pulse; Wave[slot] = 0; slot = (slot + 1) % 4; }
            for (int i = 0; i < 4; i++) if (Wave[i] < 2) Wave[i] += dt * 1.25f;
            float c = 1 - (float)Math.Exp(-dt * 5);
            r += (target.R - r) * c; g += (target.G - g) * c; b += (target.B - b) * c;
            Accent = Color.FromArgb((int)r, (int)g, (int)b);
            Resting = sum < 0.05f && Kick < 0.01f && Math.Abs(target.R - r) + Math.Abs(target.G - g) + Math.Abs(target.B - b) < 3;
        }
        public bool Resting = true;

        /// <summary>Csíkmagasság 0..1, ahol d = 0 a közép (mély hang) és d = 1 a szél (magas hang).</summary>
        public float At(float d)
        {
            float p = d * (Bar.Length - 1); int i = (int)p; float f = p - i;
            float v = i >= Bar.Length - 1 ? Bar[Bar.Length - 1] : Bar[i] * (1 - f) + Bar[i + 1] * f;
            for (int k = 0; k < 4; k++)
                if (Wave[k] < 1.2f) { float q = (d - Wave[k]) / 0.07f; if (q > -3 && q < 3) v += 0.28f * Opt.Pulse * (1 - Wave[k] * 0.8f) * (float)Math.Exp(-q * q); }
            return v;
        }
    }

    /// <summary>Az asztal alján futó csíkok. Az ablakok mögött van, kattintani át lehet rajta.</summary>
    class Strip
    {
        readonly float S; Layer win; float vis; bool shown;
        LinearGradientBrush brush; Color made;
        readonly GraphicsPath path = new GraphicsPath();
        public bool Enabled;

        public Strip(float scale) { S = scale; Enabled = Cfg.On("csikok", true); }

        public bool Wants(bool playing) { return Enabled && playing && !Desk.Fullscreen && !Desk.Maximized; }
        public bool Busy(bool playing) { return Wants(playing) || vis > 0.01f; }

        public void Place()
        {
            if (win == null) return;
            var r = Desk.WorkArea();
            N.SetWindowPos(win.Hwnd, (IntPtr)1, r.L, r.B - win.H, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT);
        }

        public void Frame(float dt, Rhythm rh, bool playing)
        {
            bool want = Wants(playing);
            vis += ((want ? 1 : 0) - vis) * (1 - (float)Math.Exp(-dt * (want ? 4 : 7)));
            if (!want && vis < 0.01f)
            {
                vis = 0;
                if (shown) { N.ShowWindow(win.Hwnd, 0); win.Free(); shown = false; }
                return;
            }
            if (win == null)
            {
                var r = Desk.WorkArea();
                win = new Layer("Suttogás csíkok", N.EX_TRANSP | N.EX_NOACT, r.L, r.B - (int)(170 * S), r.R - r.L, (int)(170 * S), false);
            }
            win.Alloc();
            Draw(rh);
            win.Present((byte)(255 * vis * Opt.StripAlpha));
            if (!shown) { N.ShowWindow(win.Hwnd, 4); shown = true; Place(); }
        }

        void Draw(Rhythm rh)
        {
            var g = win.G; g.Clear(Color.Transparent);
            if (brush == null || Math.Abs(made.R - rh.Accent.R) + Math.Abs(made.G - rh.Accent.G) + Math.Abs(made.B - rh.Accent.B) > 4)
            {
                if (brush != null) brush.Dispose();
                made = rh.Accent;
                brush = new LinearGradientBrush(new Rectangle(0, -1, 8, win.H + 2), Color.FromArgb(235, made), Color.FromArgb(70, made), 90f);
            }
            float step = 15 * S, bw = 5 * S, baseY = win.H - 12 * S, max = 140 * S * Opt.StripHeight;
            int half = (int)(win.W / 2 / step);
            path.Reset();
            for (int i = -half; i <= half; i++)
            {
                float d = Math.Abs(i) / (float)half;
                float h = Math.Min(1, rh.At(d) * (1 + 0.12f * rh.Kick)) * max * (1 - 0.45f * d) + bw;
                float x = win.W / 2f + i * step - bw / 2;
                Pill(path, x, baseY - h, bw, h);
            }
            g.FillPath(brush, path);
        }

        public static void Pill(GraphicsPath p, float x, float y, float w, float h)
        {
            p.AddArc(x, y, w, w, 180, 180);
            p.AddArc(x, y + h - w, w, w, 0, 180);
            p.CloseFigure();
        }
    }
}
