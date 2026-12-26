using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("Suttogás")]
[assembly: AssemblyProduct("Suttogás")]
[assembly: AssemblyVersion("2.0.1.0")]

namespace Suttogas
{
    static class Program
    {
        static Island island; static Strip strip; static Dimmer dim; static Search search; static Studio studio; static Dock dock; static float dpi; static Media media; static Beat beat; static Rhythm rh;
        static bool quit, minimized; static uint msgShow, msgTaskbar; static float sleepVol = -1;
        static N.WinEventProc hook;

        [STAThread]
        static void Main(string[] args)
        {
            msgShow = N.RegisterWindowMessageW("SuttogasMutasd");
            bool first;
            using (var one = new Mutex(true, "Suttogas.Egy", out first))
            {
                if (!first) { N.AllowSetForegroundWindow(-1); N.PostMessageW((IntPtr)0xFFFF, msgShow, IntPtr.Zero, IntPtr.Zero); return; }
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Taskbar.Release(); Tray.Remove();
                    try { File.WriteAllText(Path.Combine(dir, "hiba.txt"), e.ExceptionObject.ToString()); } catch (IOException) { }
                };
                Cfg.Load(dir); Opt.Load();
                try { Start(); if (Array.IndexOf(args, "--halk") < 0) studio.Open(Opt.Intro); Loop(); }
                finally { Taskbar.Release(); Tray.Remove(); Keys.Unregister(); if (sleepVol >= 0) Volume.Set(sleepVol); media.Quit(); beat.Quit(); }
            }
        }

        static void Start()
        {
            try { N.SetPreferredAppMode(2); N.FlushMenuThemes(); } catch (EntryPointNotFoundException) { }
            msgTaskbar = N.RegisterWindowMessageW("TaskbarCreated");
            float s = dpi = N.GetDpiForSystem() / 96f;
            Desk.Refresh();
            media = new Media(); beat = new Beat(); rh = new Rhythm(beat);
            strip = new Strip(s); dim = new Dimmer(); island = new Island(s * Opt.Scale, media, rh); search = new Search(s, rh);
            island.Win.Handler = Message; island.OnTile = Tile; island.OnMenu = Menu; search.OnCopied = island.Flash;
            Clips.Set(island.Win.Hwnd, Cfg.On("vagolap", true));
            Keys.Add("sziget", "Hide or show the pill", 6, 0x20, island.ToggleAway);
            Keys.Add("kereso", "Search", 1, 0x20, () => { island.Close(); search.Toggle(false); });
            Keys.Add("vagolap", "Clipboard", 0, 0, () => { island.Close(); search.Toggle(true); });
            Keys.Add("csend", "Quiet mode", 0, 0, () => { Quiet.Toggle(); island.Flash(Quiet.On ? "Quiet mode on" : "Quiet mode off"); });
            Keys.Add("fokusz", "Focus", 0, 0, () => { Tile(1); island.Flash(island.DimOn ? "Focus on" : "Focus off"); });
            Keys.Add("lejatszas", "Play or pause", 0, 0, () => media.Send(Media.Cmd.Toggle, 0));
            Keys.Add("beallitas", "Settings", 0, 0, () => studio.Open(false));
            Keys.Register(island.Win.Hwnd);
            island.OnGear = () => studio.Open(false);
            dock = new Dock(s, rh) { OnSettings = () => studio.OpenAt(4) };
            Panel(s); dock.Apply(); Tray.Show(island.Win.Hwnd);
            hook = (h, ev, w, o, c, t, ms) => { Desk.Refresh(); dim.Follow(); };
            N.SetWinEventHook(3, 3, IntPtr.Zero, hook, 0, 0, 0);
            if (Cfg.On("csend", false)) Quiet.Apply();
        }

        /// <summary>A beállító app oldalai.</summary>
        static void Panel(float s)
        {
            studio = new Studio(s, rh) { Quit = () => quit = true, Released = () => Keys.Register(island.Win.Hwnd) };
            foreach (var b in Keys.All) studio.Key(0, b);

            studio.Tint(1, "Color", "The first one follows the album cover");
            studio.Seg(1, "Size", new[] { "Small", "Normal", "Large" }, () => Opt.Size, v => { Opt.Size = v; Cfg.Set("meret", v); island.SetScale(dpi * Opt.Scale); });
            studio.Toggle(2, "Clock", null, () => Opt.Clock, v => { Opt.Clock = v; Cfg.Set("ora", v ? 1 : 0); island.Touch(); });
            studio.Button(1, "Pill position", "Back to center", island.Home);

            studio.Part(2, "Album cover", null, Opt.PillCover);
            studio.Part(2, "Artist", null, Opt.PillArtist);
            studio.Part(2, "Beat bars", null, Opt.PillBars);
            studio.Part(2, "Eye button", "The shortcut still hides and shows the pill", Opt.PillEye);

            studio.Chips(3, "Buttons", "Click to hide or show", Island.Glyphs, new[] { "Quiet mode", "Focus", "Timer", "Sleep timer", "Search", "Desktop", "Clipboard" });
            studio.Part(3, "Album cover", null, Opt.Cover);
            studio.Part(3, "Playback controls", null, Opt.Controls);
            studio.Part(3, "Wave and seek bar", null, Opt.Wave);
            studio.Part(3, "App name", "For example YouTube Music", Opt.Source);
            studio.Part(3, "Processor and memory", "Shown when no music is playing", Opt.System);

            studio.Toggle(4, "Dock", "Move the mouse to the bottom edge to open it", () => dock.Enabled, v => { dock.Enabled = v; Cfg.Set("dock", v ? 1 : 0); dock.Apply(); dock.Peek(); });
            studio.Toggle(4, "Hide the Windows taskbar", "It comes back when you quit Suttogás", () => dock.HideTaskbar, v => { dock.HideTaskbar = v; Cfg.Set("dock_talca", v ? 1 : 0); dock.Apply(); });
            studio.Toggle(4, "Keep it open on the desktop", null, () => dock.Stay, v => { dock.Stay = v; Cfg.Set("dock_marad", v ? 1 : 0); });
            studio.Seg(4, "Size", new[] { "Small", "Normal", "Large" }, () => dock.Size, v => { dock.SetSize(v); dock.Peek(); });
            studio.Seg(4, "Style", new[] { "Tiles", "One bar", "Icons only" }, () => dock.Look, v => { dock.Look = v; Cfg.Set("dock_stilus", v); dock.Peek(); });
            studio.Toggle(4, "Gray icons", "Colors come back when you point at them", () => dock.Mono, v => { dock.Mono = v; Cfg.Set("dock_szurke", v ? 1 : 0); dock.Peek(); });
            studio.Toggle(4, "Start button", null, () => dock.StartButton, v => { dock.StartButton = v; Cfg.Set("dock_start", v ? 1 : 0); dock.Peek(); });
            studio.Toggle(4, "Clock and system icons", "Hidden icons, language, sound and date", () => dock.Status, v => { dock.Status = v; Cfg.Set("dock_gyors", v ? 1 : 0); dock.Peek(); });

            studio.Toggle(5, "Bars on the desktop", "Along the bottom while music plays", () => strip.Enabled, v => { strip.Enabled = v; Cfg.Set("csikok", v ? 1 : 0); });
            studio.Slide(5, "Height", 20, 100, 5, "%", () => Opt.StripHeight * 100, v => { Opt.StripHeight = v / 100; Cfg.Set("csik_magassag", (int)v); });
            studio.Slide(5, "Opacity", 20, 100, 5, "%", () => Opt.StripAlpha * 100, v => { Opt.StripAlpha = v / 100; Cfg.Set("csik_latszik", (int)v); });
            studio.Slide(5, "Beat strength", 0, 100, 5, "%", () => Opt.Pulse * 100, v => { Opt.Pulse = v / 100; Cfg.Set("utem", (int)v); });

            studio.Slide(6, "Focus dimming", 20, 85, 5, "%", () => Opt.Dim, v => { Opt.Dim = (int)v; Cfg.Set("sotetites", (int)v); dim.Follow(); });
            studio.Slide(6, "Timer", 5, 120, 5, " min", () => island.FocusMin, v => { island.FocusMin = (int)v; Cfg.Set("idozito_perc", (int)v); });
            studio.Slide(6, "Sleep timer", 5, 120, 5, " min", () => island.SleepMin, v => { island.SleepMin = (int)v; Cfg.Set("altato_perc", (int)v); });
            studio.Toggle(6, "Clipboard history", "Kept in memory only, cleared when you quit", () => Clips.On, v => { Clips.Set(island.Win.Hwnd, v); Cfg.Set("vagolap", v ? 1 : 0); });

            studio.Toggle(7, "Open on hover", "When off, click the pill to open it", () => Opt.Hover, v => { Opt.Hover = v; Cfg.Set("ramutatas", v ? 1 : 0); });
            studio.Toggle(7, "Shrink to a line when idle", "Only when the pill sits at a screen edge", () => island.Tuck, v => { island.Tuck = v; Cfg.Set("visszahuzodik", v ? 1 : 0); });
            studio.Slide(7, "Shrink after", 5, 60, 5, " s", () => island.TuckAfter, v => { island.TuckAfter = (int)v; Cfg.Set("visszahuzodik_mp", (int)v); });
            studio.Toggle(7, "Show new songs", "The pill comes out for a moment when the song changes", () => island.NewSongs, v => { island.NewSongs = v; Cfg.Set("uj_szam", v ? 1 : 0); });
            studio.Toggle(7, "Start with Windows", "Starts quietly, without this window", () => Autostart.On, v => Autostart.On = v);
            studio.Toggle(7, "Intro on launch", null, () => Opt.Intro, v => { Opt.Intro = v; Cfg.Set("intro", v ? 1 : 0); });
            studio.Button(7, "Close Suttogás", "Quit", () => quit = true);
        }

        static void Loop()
        {
            var clock = Stopwatch.StartNew(); double last = 0; int poll = 0; N.MSG m;
            while (!quit)
            {
                while (N.PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) { if (m.m == 0x12) return; N.TranslateMessage(ref m); N.DispatchMessageW(ref m); }
                if (Environment.TickCount - poll > 400) { poll = Environment.TickCount; Desk.Refresh(); Timers(); Taskbar.Keep(); }

                bool playing = media.Playing && !Desk.Fullscreen;
                beat.Wanted = playing;
                bool draw = island.Tick(); dock.Tick();
                bool music = playing || !rh.Resting;
                var accent = Opt.Tint >= 0 ? Opt.Colors[Opt.Tint] : media.Current != null ? media.Current.Accent : Media.DefaultAccent;
                bool active = draw || strip.Busy(playing) || dim.Busy || search.Busy || studio.Busy(music) || dock.Busy || (music && !island.Hidden) || (rh.Resting && Far(accent));
                if (!active)
                {
                    N.MsgWaitForMultipleObjectsEx(0, null, (uint)Math.Min(island.Poll, dock.Poll), 0x4FF, 4);
                    last = clock.Elapsed.TotalSeconds - 0.012;
                    continue;
                }
                double now = clock.Elapsed.TotalSeconds; float dt = (float)Math.Min(0.034, Math.Max(0.001, now - last)); last = now;
                rh.Step(dt, accent);
                if (!island.Hidden) island.Frame(dt);
                strip.Frame(dt, rh, playing);
                dim.Step(dt);
                if (dock.Busy) dock.Frame(dt);
                if (search.Busy) search.Frame(dt);
                if (studio.Busy(music)) studio.Frame(dt);
                if (N.DwmFlush() != 0) Thread.Sleep(15); // a képernyő frissítéséhez igazodik
            }
        }

        static bool Far(System.Drawing.Color c) { return Math.Abs(c.R - rh.Accent.R) + Math.Abs(c.G - rh.Accent.G) + Math.Abs(c.B - rh.Accent.B) > 6; }

        static void Timers()
        {
            dim.Follow();
            if (island.FocusEnd != DateTime.MinValue && DateTime.Now >= island.FocusEnd)
            {
                island.FocusEnd = DateTime.MinValue; N.MessageBeep(0x40); island.Flash("Time is up. Take a short break.");
            }
            if (island.SleepEnd != DateTime.MinValue)
            {
                double left = (island.SleepEnd - DateTime.Now).TotalSeconds;
                if (left <= 0)
                {
                    media.Send(Media.Cmd.Pause, 0); island.SleepEnd = DateTime.MinValue; restoreAt = Environment.TickCount + 2500;
                }
                else if (left < 60)
                {
                    if (sleepVol < 0) sleepVol = Volume.Get();
                    Volume.Set((float)(sleepVol * left / 60));
                }
                else if (sleepVol >= 0) { Volume.Set(sleepVol); sleepVol = -1; } // meghosszabbították
            }
            else if (sleepVol >= 0 && Environment.TickCount - restoreAt > 0) { Volume.Set(sleepVol); sleepVol = -1; } // szünet után a régi hangerő
        }
        static int restoreAt;

        static void Tile(int i)
        {
            switch (i)
            {
                case 0: Quiet.Toggle(); break;
                case 1: island.DimOn = !island.DimOn; dim.Set(island.DimOn); break;
                case 2: island.FocusEnd = island.FocusEnd == DateTime.MinValue ? DateTime.Now.AddMinutes(island.FocusMin) : DateTime.MinValue; break;
                case 3: island.SleepEnd = island.SleepEnd == DateTime.MinValue ? DateTime.Now.AddMinutes(island.SleepMin) : DateTime.MinValue; restoreAt = Environment.TickCount; break;
                case 4: island.Close(); search.Toggle(false); break;
                case 6: island.Close(); search.Toggle(true); break;
                case 5: minimized = !minimized; N.PostMessageW(N.FindWindowW("Shell_TrayWnd", null), 0x111, (IntPtr)(minimized ? 419 : 416), IntPtr.Zero); break;
            }
        }

        static void Menu()
        {
            IntPtr m = N.CreatePopupMenu();
            N.AppendMenuW(m, 0, (IntPtr)1, "Settings");
            N.AppendMenuW(m, 0, (IntPtr)2, island.Away ? "Show the pill" : "Hide the pill");
            N.AppendMenuW(m, 0, (IntPtr)3, "Back to top center");
            N.AppendMenuW(m, 0x800, IntPtr.Zero, null);
            N.AppendMenuW(m, 0, (IntPtr)9, "Quit");
            N.POINT p; N.GetCursorPos(out p);
            N.SetForegroundWindow(island.Win.Hwnd);
            int c = N.TrackPopupMenu(m, 0x100, p.X, p.Y, 0, island.Win.Hwnd, IntPtr.Zero);
            N.DestroyMenu(m);
            if (c == 1) studio.Open(false);
            if (c == 2) island.ToggleAway();
            if (c == 3) island.Home();
            if (c == 9) quit = true;
            island.Touch();
        }

        static IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (m == msgShow) { island.Reveal(); studio.Open(false); return IntPtr.Zero; }
            if (m == Tray.Msg) { if ((int)l == 0x202) studio.Open(false); else if ((int)l == 0x205) { Menu(); N.PostMessageW(h, 0, IntPtr.Zero, IntPtr.Zero); } return IntPtr.Zero; }
            if (m == msgTaskbar) { Tray.Show(h); if (Quiet.On) Quiet.Apply(); Taskbar.Update(); dock.Place(); }
            if (m == 0x312) { Keys.Fire((int)w); return IntPtr.Zero; }
            if (m == 0x31D) { if (Clips.On) Clips.Read(h); return IntPtr.Zero; }
            if (m == 0x10) { quit = true; return IntPtr.Zero; }          // WM_CLOSE
            if (m == 0x16 && w != IntPtr.Zero) { Taskbar.Release(); Tray.Remove(); } // kijelentkezés, leállítás
            if (m == 0x7E || m == 0x1A) { island.Place(); strip.Place(); if (dock != null) dock.Place(); } // felbontás vagy munkaterület változott
            return island.Message(h, m, w, l);
        }
    }
}
