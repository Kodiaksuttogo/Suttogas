using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Suttogas
{
    /// <summary>Élő ablakképek a dock fölött. A képet a Windows adja, a program nem lát bele az ablakokba.</summary>
    class Peek
    {
        [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr t);
        [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr t);
        [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr t, out N.SIZE s);
        [StructLayout(LayoutKind.Sequential)] struct PROPS { public uint flags; public N.RECT to, from; public byte opacity; public int visible, client; }
        [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr t, ref PROPS p);
        [DllImport("user32")] static extern bool IsWindow(IntPtr h);
        class Card { public IntPtr Win, Thumb; public string Title; }

        const float High = 196, CardW = 214, CardH = 164, Gap = 8, Edge = 12; const int IdCard = 100, IdShut = 200;
        readonly float S; readonly Rhythm rh; Layer win; Ink ink; readonly List<Card> cards = new List<Card>(); Spring cx, w; bool open, dirty, shown; float vis, fresh, size = CardW; int titles;
        public Action<IntPtr> Pick;
        public Peek(float s, Rhythm r) { S = s; rh = r; }
        public bool Open { get { return open; } }
        public bool Busy { get { return shown && (dirty || !cx.Rest || !w.Rest || ink.Warm || fresh < 1 || (open ? vis < 1 : vis > 0)) || open && !shown; } }

        /// <param name="at">A gomb közepe a képernyőn, képpontban.</param><param name="bottom">Ennek a tetején áll meg.</param>
        public void Show(List<IntPtr> wins, float at, int bottom)
        {
            int sw = N.GetSystemMetrics(0), h = (int)(High * S); if (win == null) { win = new Layer("Suttogás preview", N.EX_TOP | N.EX_NOACT, 0, bottom - h, sw, h, false, true); win.Handler = Message; ink = new Ink(win, S); }
            else if (win.W != sw) { bool had = win.G != null; win.Free(); win.W = sw; win.H = h; if (had) win.Alloc(); }
            bool same = open && cards.Count == Math.Min(8, wins.Count); for (int i = 0; same && i < cards.Count; i++) same = cards[i].Win == wins[i];
            if (!same)
            {
                Drop(); for (int i = 0; i < wins.Count && i < 8; i++) { var c = new Card { Win = wins[i], Title = N.Text(wins[i]) }; if (DwmRegisterThumbnail(win.Back != null ? win.Back.Hwnd : win.Hwnd, c.Win, out c.Thumb) != 0) c.Thumb = IntPtr.Zero; cards.Add(c); }
                fresh = 0; ink.Point(-1);
            }
            size = Math.Min(CardW, (sw / S - 40 - 2 * Edge) / cards.Count - Gap); w.T = cards.Count * (size + Gap) - Gap + 2 * Edge; float half = w.T / 2 + 12; cx.T = Math.Max(half, Math.Min(sw / S - half, at / S));
            if (!open && vis <= 0) { w.Set(w.T); cx.Set(cx.T); }
            open = true; dirty = true; if (win.Y != bottom - h) { win.Y = bottom - h; N.SetWindowPos(win.Hwnd, (IntPtr)(-1), 0, win.Y, 0, 0, N.SWP_NOSIZE | N.SWP_NOACT); }
        }
        public void Hide() { if (open) { open = false; dirty = true; } }
        void Drop() { foreach (var c in cards) if (c.Thumb != IntPtr.Zero) DwmUnregisterThumbnail(c.Thumb); cards.Clear(); }
        /// <summary>Az egér a képek fölött van, vagy útban a gomb és a képek között.</summary>
        public bool Over(N.POINT p) { if (!open || win == null) return false; float x = p.X / S, y = (p.Y - win.Y) / S; return Math.Abs(x - cx.X) < w.X / 2 + 6 && y > High - CardH - 34 && y < High + 14; }

        IntPtr Message(IntPtr h, uint m, IntPtr wp, IntPtr l)
        {
            switch (m)
            {
                case 0x21: return (IntPtr)3;
                case 0x200: { if (ink.Point(ink.At(l))) dirty = true; var tr = new N.TRACK { size = Marshal.SizeOf(typeof(N.TRACK)), flags = 2, h = h }; N.TrackMouseEvent(ref tr); return IntPtr.Zero; }
                case 0x2A3: if (ink.Point(-1)) dirty = true; return IntPtr.Zero;
                case 0x202: case 0x208:
                {
                    int id = ink.At(l); if (id < IdCard) return IntPtr.Zero; bool shut = id >= IdShut || m == 0x208; int i = id >= IdShut ? id - IdShut : id - IdCard; if (i >= cards.Count) return IntPtr.Zero; IntPtr t = cards[i].Win;
                    if (shut) N.PostMessageW(t, 0x10, IntPtr.Zero, IntPtr.Zero); else { Hide(); Pick(t); } return IntPtr.Zero;
                }
            }
            return N.DefWindowProcW(h, m, wp, l);
        }

        public void Frame(float dt)
        {
            if (win == null) return; dirty = false; win.Alloc(); cx.Step(dt, 420, 38); w.Step(dt, 420, 38); if (cx.Rest) cx.Set(cx.T); if (w.Rest) w.Set(w.T); ink.Step(dt); vis = open ? Math.Min(1, vis + dt * 7) : Math.Max(0, vis - dt * 9); fresh = Math.Min(1, fresh + dt * 6);
            if (!open && vis <= 0) { N.ShowWindow(win.Hwnd, 0); Drop(); win.Free(); ink.Free(); shown = false; return; }
            if (Environment.TickCount - titles > 500) { titles = Environment.TickCount; foreach (var c in cards) if (IsWindow(c.Win)) c.Title = N.Text(c.Win); }
            Draw(); if (!shown) { N.ShowWindow(win.Hwnd, 4); shown = true; }
        }
        void Draw()
        {
            float e = Ui.Out(vis), top = High - CardH - 14 - 12 + (1 - e) * 10, x0 = cx.X - w.X / 2, f = Ui.Out(fresh); ink.Begin(); var g = win.G;
            ink.Glass(x0, top, w.X, CardH + 14, 22, 1, .35f); ink.Clip(x0 + 2, top, w.X - 4, CardH + 14); float start = cx.X - (cards.Count * (size + Gap) - Gap) / 2; bool room = w.X > w.T - 14;
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i]; float x = start + i * (size + Gap), y = top + 7, hv = ink.Heat(IdCard + i), sh = ink.Heat(IdShut + i); ink.Fill(x - 4, y, size + 8, CardH, 16, f * .09f * Math.Max(hv, sh)); ink.Mark(IdCard + i, x - 4, y, size + 8, CardH);
                ink.Str(c.Title, Ui.Small, f * .9f, x + 6, y + 4, size - 34, 24); if (hv + sh > .02f) ink.Round(IdShut + i, "\uE8BB", Ui.IconS, x + size - 11, y + 16, 24, f * Math.Max(hv, sh), 0, rh.Accent, .06f); else ink.Mark(IdShut + i, x + size - 23, y + 4, 24, 24);
                if (c.Thumb == IntPtr.Zero) continue; N.SIZE s; if (DwmQueryThumbnailSourceSize(c.Thumb, out s) != 0 || s.W < 1 || s.H < 1) continue;
                float bw = size - 4, bh = CardH - 38, k = Math.Min(bw / s.W, bh / s.H), tw = s.W * k, th = s.H * k, tx = x + (size - tw) / 2, ty = y + 32 + (bh - th) / 2;
                var p = new PROPS { flags = 1 | 4 | 8, opacity = (byte)(255 * e * f), visible = room ? 1 : 0, to = new N.RECT { L = (int)Math.Round(tx * S), T = (int)Math.Round(ty * S), R = (int)Math.Round((tx + tw) * S), B = (int)Math.Round((ty + th) * S) } }; DwmUpdateThumbnailProperties(c.Thumb, ref p);
                if (win.Back != null && room) { g.CompositingMode = CompositingMode.SourceCopy; g.FillPath(ink.Of(.01f, Color.Black), ink.Box(tx + .5f, ty + .5f, tw - 1, th - 1, 9)); g.CompositingMode = CompositingMode.SourceOver; } // kerekített ablak az üvegben: alatta van a kép
            }
            ink.Unclip(); ink.End(e);
        }
    }
}
