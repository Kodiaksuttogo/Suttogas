using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("Suttogás")]
[assembly: AssemblyProduct("Suttogás")]
[assembly: AssemblyVersion("3.0.0.0")]

namespace Suttogas
{
    static class Program
    {
        static Island island; static Strip strip; static Dimmer dim; static Search search; static Studio studio; static Dock dock; static float dpi; static Media media; static Beat beat; static Rhythm rh;
        static Watch watch; static Layer ear; static bool volKeys; static Lens lens;
        static bool quit; static uint msgShow, msgTaskbar; static float sleepVol = -1;
        static N.WinEventProc hook; static IntPtr hooked;

        [STAThread]
        static int Main(string[] args) { int code = Go(args); N.End(code); return code; }
        static int Go(string[] args)
        {
            if (Array.IndexOf(args, "--stage") >= 0) return Stage.Run(args);
            msgShow = N.RegisterWindowMessageW("SuttogasMutasd");
            bool first;
            using (var one = new Mutex(true, "Suttogas.Egy", out first))
            {
                if (!first) { N.AllowSetForegroundWindow(-1); N.PostMessageW(N.FindWindowW("SuttogasLayer", "Suttogás ear"), msgShow, IntPtr.Zero, IntPtr.Zero); return 0; }
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Taskbar.Release(); Tray.Remove(); Pinned.Release();
                    try { File.WriteAllText(Path.Combine(dir, "hiba.txt"), e.ExceptionObject.ToString()); } catch (IOException) { }
                };
                Cfg.Load(dir); L.Load(true); Opt.Load(); Notes.Load(dir); Covers.Load(dir);
                try { Start(); if (Array.IndexOf(args, "--halk") < 0) studio.Open(Opt.Intro); Loop(); }
                finally { N.UnhookWinEvent(hooked); Warm.Release(); Pinned.Release(); CloseStage(); Taskbar.Release(); Tray.Remove(); Keys.Unregister(); if (sleepVol >= 0) Volume.Set(sleepVol); media.Quit(); beat.Quit(); Layer.CloseAll(); }
                return 0;
            }
        }

        static void Start()
        {
            try { N.SetPreferredAppMode(2); N.FlushMenuThemes(); } catch (EntryPointNotFoundException) { }
            msgTaskbar = N.RegisterWindowMessageW("TaskbarCreated");
            float s = dpi = N.GetDpiForSystem() / 96f;
            Desk.Refresh(); Ui.Load();
            stageAuto = Cfg.On("szinpad_auto", true); stageSpotify = Cfg.On("szinpad_spotify", true); stageIdle = Cfg.Int("szinpad_pihen", 5); msgLook = N.RegisterWindowMessageW("SuttogasKinezet"); media = new Media(); beat = new Beat(); rh = new Rhythm(beat);
            strip = new Strip(s); dim = new Dimmer(); Kit(); island = new Island(s * Opt.Scale, media, rh); island.Sort(); watch = new Watch(island); volKeys = Cfg.On("hangero_gomb", true); search = new Search(s, rh);
            // A fül az üveglap birtokában van, az ilyen ablakhoz pedig nem érnek el a mindenkinek szóló üzenetek: ezeket egy láthatatlan ablak veszi át.
            ear = new Layer("Suttogás ear", N.EX_NOACT, 0, 0, 1, 1, false); ear.Handler = (h, m, w, l) => m == msgShow || m == msgTaskbar || m == 0x1A || m == 0x7E || m == 0x16 ? Message(island.Win.Hwnd, m, w, l) : m == 0x11 ? (IntPtr)1 : N.DefWindowProcW(h, m, w, l);
            island.Win.Handler = Message; island.OnMenu = Menu; search.OnCopied = island.Flash; island.OnCover = () => OpenStage(IntPtr.Zero);
            lens = new Lens(s, rh) { Say = island.Tell, Copy = search.Copy, owner = island.Win.Hwnd }; Warm.Load();
            Clips.Set(island.Win.Hwnd, Cfg.On("vagolap", true));
            Keys.Add("sziget", "Hide or show the pill", 6, 0x20, island.ToggleAway);
            Keys.Add("kereso", "Search", 1, 0x20, () => { island.Close(); search.Toggle(false); });
            Keys.Add("jegyzet", "Notes", 0, 0, () => { island.Close(); search.Toggle(2); });
            Keys.Add("vagolap", "Clipboard", 0, 0, () => { island.Close(); search.Toggle(1); });
            Keys.Add("kep", "Screenshot", 0, 0, () => Tools.Run("kep"));
            Keys.Add("szoveg", "Copy text from the screen", 0, 0, () => Tools.Run("szoveg"));
            Keys.Add("pipetta", "Pick a color", 0, 0, () => Tools.Run("pipetta"));
            Keys.Add("felul", "Keep window on top", 0, 0, () => Tools.Run("felul"));
            Keys.Add("csend", "Quiet mode", 0, 0, () => Say("csend"));
            Keys.Add("fokusz", "Focus", 0, 0, () => Say("fokusz"));
            Keys.Add("lejatszas", "Play or pause", 0, 0, () => media.Send(Media.Cmd.Toggle, 0));
            Keys.Add("szinpad", "Full screen player", 0, 0, () => { if (stage != null) CloseStage(); else OpenStage(IntPtr.Zero); });
            Keys.Add("beallitas", "Settings", 0, 0, () => studio.Open(false));
            Keys.Register(island.Win.Hwnd);
            island.OnGear = () => studio.Open(false); island.Soon = Notes.Soon; Commands.Options = () => studio.Open(false); Commands.Quit = () => quit = true;
            dock = new Dock(s, rh) { OnSettings = () => studio.OpenAt(Studio.DockPage) };
            Panel(s); dock.Apply(); Tray.Show(island.Win.Hwnd);
            hook = (h, ev, w, o, c, t, ms) => { Desk.Refresh(); dim.Follow(); };
            hooked = N.SetWinEventHook(3, 3, IntPtr.Zero, hook, 0, 0, 0);
            if (Cfg.On("csend", false)) Quiet.Apply();
        }

        /// <summary>A beállító app oldalai.</summary>
        static void Panel(float s)
        {
            studio = new Studio(s, rh) { Copy = search.Copy, Quit = () => quit = true, Released = () => { Keys.Register(island.Win.Hwnd); Keys.Volume(volKeys); }, IsPinned = t => island.IsQuick(t), Pin = t => island.Pin(t) };
            const int general = Studio.General, pill = Studio.Pill, panel = Studio.Panel, dk = Studio.DockPage, music = Studio.Music, tools = Studio.ToolPage;

            studio.Group("Look");
            studio.Choice(general, "Language#ui", null, () => L.Names[L.Now], studio.Languages);
            studio.Seg(general, "Theme", null, new[] { "Windows", "Dark", "Light" }, () => Ui.Theme, v => { Ui.Theme = v; Cfg.Set("tema", v); Ui.Refresh(); Repaint(); });
            studio.Seg(general, "Glass", Backdrop.Allowed ? null : "Transparency is off in Windows", new[] { "Clear", "Balanced", "Solid" }, () => Ui.Clear, v => { Ui.Clear = v; Cfg.Set("uveg", v); Repaint(); });
            studio.Tint(general, "Accent", "The first one follows the album cover");
            studio.Group("App");
            studio.Toggle(general, "Start with Windows", "Starts quietly, without this window", () => Autostart.On, v => Autostart.On = v);
            studio.Toggle(general, "Intro on launch", null, () => Opt.Intro, v => { Opt.Intro = v; Cfg.Set("intro", v ? 1 : 0); });
            studio.Button(general, "Close Suttogás", null, "Quit", () => quit = true);

            studio.Group("What it shows");
            studio.Toggle(pill, "Clock", null, () => Opt.Clock, v => { Opt.Clock = v; Cfg.Set("ora", v ? 1 : 0); island.Touch(); });
            studio.Part(pill, "Album cover", null, Opt.PillCover);
            studio.Part(pill, "Beat bars", null, Opt.PillBars);
            studio.Seg(pill, "Song title", null, new[] { "Never", "New songs", "Always", "Lyrics" }, () => island.Titles, v => { island.Titles = v; Cfg.Set("ful_cim", v); island.Touch(); });
            studio.Toggle(pill, "Volume keys", "Shows the level here instead of the Windows popup", () => volKeys, v => { volKeys = v; Cfg.Set("hangero_gomb", v ? 1 : 0); Keys.Volume(v); });
            studio.Toggle(pill, "Small notices", "Keyboard language, sound output, battery and Caps Lock", () => watch.On, v => { watch.On = v; Cfg.Set("jelzesek", v ? 1 : 0); });
            studio.Group("Behavior");
            studio.Seg(pill, "Size", null, new[] { "Small", "Normal", "Large" }, () => Opt.Size, v => { Opt.Size = v; Cfg.Set("meret", v); island.SetScale(dpi * Opt.Scale); });
            studio.Toggle(pill, "Open on hover", "When off, click the pill to open it", () => Opt.Hover, v => { Opt.Hover = v; Cfg.Set("ramutatas", v ? 1 : 0); });
            studio.Toggle(pill, "Shrink to a line when idle", "Only when the pill sits at a screen edge", () => island.Tuck, v => { island.Tuck = v; Cfg.Set("visszahuzodik", v ? 1 : 0); });
            studio.Slide(pill, "Shrink after", 5, 60, 5, " s", () => island.TuckAfter, v => { island.TuckAfter = (int)v; Cfg.Set("visszahuzodik_mp", (int)v); });
            studio.Button(pill, "Position", "You can also drag it anywhere", "Back to center", island.Center);

            studio.Group("First page");
            studio.Part(panel, "Music", "Shown while something is playing", Opt.Music);
            studio.Part(panel, "Volume", null, Opt.Vol);
            studio.Chips(panel, "Quick buttons", "Pick up to three. The others stay under More.", Tools.All.FindAll(x => x.Glyph != null));
            studio.Group("Tools page");
            studio.Part(panel, "Processor and memory", null, Opt.System);

            studio.Group("Dock");
            studio.Toggle(dk, "Dock", "Move the mouse to the bottom edge to open it", () => dock.Enabled, v => { dock.Enabled = v; Cfg.Set("dock", v ? 1 : 0); dock.Apply(); dock.Glance(); });
            studio.Toggle(dk, "Hide the Windows taskbar", "It comes back when you quit Suttogás", () => dock.HideTaskbar, v => { dock.HideTaskbar = v; Cfg.Set("dock_talca", v ? 1 : 0); dock.Apply(); });
            studio.Toggle(dk, "Keep it open on the desktop", null, () => dock.Stay, v => { dock.Stay = v; Cfg.Set("dock_marad", v ? 1 : 0); });
            studio.Toggle(dk, "Window previews", "Point at a running app to see its windows", () => dock.Previews, v => { dock.Previews = v; Cfg.Set("dock_elonezet", v ? 1 : 0); });
            studio.Group("Look");
            studio.Seg(dk, "Size", null, new[] { "Small", "Normal", "Large" }, () => dock.Size, v => { dock.SetSize(v); dock.Glance(); });
            studio.Seg(dk, "Style", null, new[] { "Split", "One bar" }, () => dock.Look, v => { dock.Look = v; Cfg.Set("dock_stilus", v); dock.Glance(); });
            studio.Toggle(dk, "Gray icons", "Colors come back when you point at them", () => dock.Mono, v => { dock.Mono = v; Cfg.Set("dock_szurke", v ? 1 : 0); dock.Glance(); });
            studio.Toggle(dk, "Start button", null, () => dock.StartButton, v => { dock.StartButton = v; Cfg.Set("dock_start", v ? 1 : 0); dock.Glance(); });
            studio.Toggle(dk, "Clock and system icons", "Hidden icons, language, sound and date", () => dock.Status, v => { dock.Status = v; Cfg.Set("dock_gyors", v ? 1 : 0); dock.Glance(); });

            studio.Group("Full screen player");
            studio.Button(music, "Full screen player", "Cover, vinyl or sound print, with lyrics", "Open", () => OpenStage(IntPtr.Zero));
            studio.Seg(music, "Look", null, new[] { "Cover", "Vinyl", "Sound print" }, () => Cfg.Int("szinpad_kinezet", 0), v => Cfg.Set("szinpad_kinezet", v));
            studio.Toggle(music, "Lyrics", "Next to the cover, press L to switch", () => Cfg.On("szinpad_szoveg", false), v => Cfg.Set("szinpad_szoveg", v ? 1 : 0));
            studio.Toggle(music, "Use it for YouTube Music", "Opens when you go full screen in YouTube Music", () => stageAuto, v => { stageAuto = v; Cfg.Set("szinpad_auto", v ? 1 : 0); });
            studio.Toggle(music, "Use it for Spotify", "Opens when you go full screen in Spotify, in the app or in a browser", () => stageSpotify, v => { stageSpotify = v; Cfg.Set("szinpad_spotify", v ? 1 : 0); });
            studio.Seg(music, "Screensaver", "While music plays", new[] { "Off", "2 min", "5 min", "10 min" }, () => Math.Max(0, Array.IndexOf(Waits, stageIdle)), v => { stageIdle = Waits[v]; Cfg.Set("szinpad_pihen", stageIdle); });
            studio.Toggle(music, "Look up songs online", "Covers, lyrics and moods, from Apple, Deezer, LRCLIB and lyrics.ovh", () => Cfg.On("borito_net", true), v => Cfg.Set("borito_net", v ? 1 : 0));
            studio.Group("Beat");
            studio.Slide(music, "Beat strength", 0, 100, 5, "%", () => Opt.Pulse * 100, v => { Opt.Pulse = v / 100; Cfg.Set("utem", (int)v); });
            studio.Toggle(music, "Bars on the desktop", "Along the bottom while music plays", () => strip.Enabled, v => { strip.Enabled = v; Cfg.Set("csikok", v ? 1 : 0); });
            studio.Slide(music, "Bar height", 20, 100, 5, "%", () => Opt.StripHeight * 100, v => { Opt.StripHeight = v / 100; Cfg.Set("csik_magassag", (int)v); });
            studio.Slide(music, "Bar opacity", 20, 100, 5, "%", () => Opt.StripAlpha * 100, v => { Opt.StripAlpha = v / 100; Cfg.Set("csik_latszik", (int)v); });

            studio.Group("Strength and length");
            studio.Slide(tools, "Focus dimming", 20, 85, 5, "%", () => Opt.Dim, v => { Opt.Dim = (int)v; Cfg.Set("sotetites", (int)v); dim.Follow(); });
            studio.Slide(tools, "Night light warmth", 20, 100, 5, "%", () => Warm.Strength, v => { Warm.Strength = (int)v; Cfg.Set("meleg_ero", (int)v); });
            studio.Slide(tools, "Timer", 5, 120, 5, " min", () => Math.Min(120, island.FocusMin), v => { island.FocusMin = (int)v; Cfg.Set("idozito_perc", (int)v); });
            studio.Slide(tools, "Sleep timer", 5, 120, 5, " min", () => island.SleepMin, v => { island.SleepMin = (int)v; Cfg.Set("altato_perc", (int)v); });
            studio.Group("Clipboard");
            studio.Toggle(tools, "Clipboard history", "Text and images, kept in memory only, cleared when you quit", () => Clips.On, v => { Clips.Set(island.Win.Hwnd, v); Cfg.Set("vagolap", v ? 1 : 0); });

            studio.Group("Click to change"); foreach (var b in Keys.All) studio.Key(Studio.Shortcuts, b);
        }
        /// <summary>Téma- vagy üvegváltás után minden látható felület újrarajzolódik.</summary>
        public static void Repaint() { island.Touch(); studio.Touch(); dock.Touch(); }
        static void Loop()
        {
            var clock = Stopwatch.StartNew(); double last = 0; int poll = 0;
            while (!quit)
            {
                Pump();
                if (Environment.TickCount - poll > 400) { poll = Environment.TickCount; Desk.Refresh(); if (!studio.Listening) Keys.Volume(volKeys && !Desk.Fullscreen); Timers(); watch.Poll(); Taskbar.Keep(); }

                bool playing = media.Playing && !Desk.Fullscreen;
                beat.Wanted = playing;
                bool draw = island.Tick(); dock.Tick();
                bool music = playing || !rh.Resting;
                var accent = Opt.Tint >= 0 ? Opt.Colors[Opt.Tint] : media.Current != null ? media.Current.Accent : Media.DefaultAccent;
                bool active = draw || strip.Busy(playing) || dim.Busy || lens.Busy || Warm.Busy || search.Busy || studio.Busy(music) || dock.Busy || (music && island.Beats) || (rh.Resting && Far(accent));
                if (!active)
                {
                    N.MsgWaitForMultipleObjectsEx(0, null, (uint)Math.Min(island.Poll, dock.Poll), 0x4FF, 4);
                    last = clock.Elapsed.TotalSeconds - 0.012;
                    continue;
                }
                double now = clock.Elapsed.TotalSeconds; float dt = (float)Math.Min(0.034, Math.Max(0.001, now - last)); last = now;
                rh.Step(dt, accent); if (playing) sound.Step(Song, media.Position, media.Duration, true, rh, dt);
                if (!island.Hidden && (draw || island.Beats)) island.Frame(dt);
                strip.Frame(dt, rh, playing);
                dim.Step(dt); Warm.Step(dt); if (lens.Busy) lens.Frame(dt);
                if (dock.Busy) dock.Frame(dt);
                if (search.Busy) search.Frame(dt);
                if (studio.Busy(music)) studio.Frame(dt);
                Pump(); // az üveg változásai üzenetként várnak: így ugyanabban a képkockában látszanak, mint a rajz
                if (N.DwmFlush() != 0) Thread.Sleep(15); // a képernyő frissítéséhez igazodik
            }
        }
        static void Pump() { N.MSG m; while (N.PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) { if (m.m == 0x12) { quit = true; return; } N.TranslateMessage(ref m); N.DispatchMessageW(ref m); } }

        static bool Far(System.Drawing.Color c) { return Math.Abs(c.R - rh.Accent.R) + Math.Abs(c.G - rh.Accent.G) + Math.Abs(c.B - rh.Accent.B) > 6; }

        static void Timers()
        {
            dim.Follow(); WatchStage(); Remind();
            if (island.FocusEnd != DateTime.MinValue && DateTime.Now >= island.FocusEnd)
            {
                island.FocusEnd = DateTime.MinValue; N.MessageBeep(0x40); rung.Enqueue(new Memo { Text = L.T("Time is up") });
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
        /// <summary>Emlékeztető. Teljes képernyős játék vagy film alatt csak hang jön, az üzenet utána jelenik meg.</summary>
        static void Remind()
        {
            var m = Notes.Ring(); if (m != null) { N.MessageBeep(0x40); rung.Enqueue(m); }
            if (rung.Count == 0 || Desk.Fullscreen) return; var r = rung.Dequeue(); island.Post(new Notice { Glyph = "\uEA8F", Text = r.Text, Stay = true, Until = Environment.TickCount + 60000 });
        }
        static readonly System.Collections.Generic.Queue<Memo> rung = new System.Collections.Generic.Queue<Memo>();
        public static void Timer(int min) { island.FocusLen = min; island.FocusEnd = DateTime.Now.AddMinutes(min); island.Tell("\uE916", L.F("{0} minute timer started", min)); }
        public static void Loud() { island.Nudge(0); }
        public static void Mute() { island.ToggleMute(); }

        // ---------- teljes képernyős lejátszó: külön folyamat, lásd Stage ----------
        static Process stage; static bool stageAuto, stageSpotify; static IntPtr stageSkip; static int stageIdle; static readonly int[] Waits = { 0, 2, 5, 10 }; static readonly Print sound = new Print(); static uint msgLook;
        static string Song { get { var t = media.Current; return t == null ? "" : t.Title + " - " + t.Artist; } }
        static void OpenStage(IntPtr over, bool idle = false)
        {
            if (stage != null) return; if (!idle) { island.Close(); studio.Close(); } sound.Save(); N.AllowSetForegroundWindow(-1);
            try { stage = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--stage " + (long)over + (idle ? " --idle" : "")) { UseShellExecute = false }); }
            catch (System.ComponentModel.Win32Exception) { stage = null; island.Flash("The full screen player couldn't start"); }
        }
        static void CloseStage() { if (stage == null) return; IntPtr h = N.FindWindowW(Stage.Cls, null); if (h != IntPtr.Zero) N.PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
        static void WatchStage()
        {
            if (stage != null)
            {
                if (!stage.HasExited) return;
                if (stage.ExitCode == 3) { stageAuto = stageSpotify = false; stageIdle = 0; island.Flash("This video card can't run the full screen player"); }
                stage.Dispose(); stage = null; sound.Load(Song); stageSkip = Desk.Fullscreen ? Desk.Fg : IntPtr.Zero; return;
            }
            // Képernyővédő: szól a zene, rég nem nyúltak a géphez, és nem fut teljes képernyős program vagy YouTube-videó.
            if (stageIdle > 0 && media.Playing && media.Current != null && media.Current.Source != "YouTube" && !Desk.Fullscreen && Environment.TickCount - N.LastInput() > stageIdle * 60000 && !N.Locked()) { OpenStage(IntPtr.Zero, true); return; }
            if (Desk.Fg == stageSkip && Desk.Fullscreen) return; // ugyanaz a teljes képernyő, amelyikből már kiléptek
            if (Desk.Fg == stageSkip) stageSkip = IntPtr.Zero;
            if ((stageAuto || stageSpotify) && Desk.Fullscreen && media.Current != null && N.GetForegroundWindow() == Desk.Fg) { int who = Media.Player(Desk.Fg, Desk.FgRect, media.Current); if (who == 1 && stageAuto || who == 2 && stageSpotify) OpenStage(Desk.Fg); }
        }

        /// <summary>Az eszközök. Ugyanez a lista adja a panel gombjait és a kereső parancsait.</summary>
        static void Kit()
        {
            var l = Tools.All;
            l.Add(new Tool { Id = "kereso", Key = "Search", Glyph = "\uE721", Tip = () => L.T("Windows, apps, files and commands") + (Keys.Label("kereso") == "" ? "" : " (" + Keys.Label("kereso") + ")"), Run = () => search.Toggle(false) });
            l.Add(new Tool { Id = "fokusz", Key = "Focus", Glyph = "\uE890", Words = "dim fokusz sotetites", Keep = true, On = () => dim.On, Tip = () => L.T(dim.On ? "Turn off dimming" : "Dim everything behind your window"), Run = () => dim.Set(!dim.On) });
            l.Add(new Tool { Id = "jegyzet", Key = "Note", Glyph = "\uE70B", Words = "notes reminder jegyzet emlekezteto", Tip = () => L.T("Notes and reminders"), Run = () => search.Toggle(2) });
            l.Add(new Tool { Id = "vagolap", Key = "Clipboard", Glyph = "\uE77F", Words = "copy paste vagolap", Tip = () => L.T("Things you copied earlier"), Run = () => search.Toggle(true) });
            l.Add(new Tool { Id = "kep", Key = "Screenshot", Glyph = "\uE722", Words = "kepernyokep snip capture", Tip = () => L.T("Copy an area or a window as an image"), Run = () => lens.Begin(Lens.Shot) });
            l.Add(new Tool { Id = "szoveg", Key = "Copy text", Glyph = "\uE8E9", Words = "ocr szoveg read screen", Tip = () => L.T("Copy text out of images and videos"), Run = () => lens.Begin(Lens.Text) });
            l.Add(new Tool { Id = "pipetta", Key = "Color", Glyph = "\uEF3C", Words = "szin pick color pipetta eyedropper hex", Tip = () => L.T("Pick any color on the screen"), Run = () => lens.Begin(Lens.Color_) });
            l.Add(new Tool { Id = "idozito", Key = "Timer", Glyph = "\uE916", Words = "idozito", Keep = true, On = () => island.FocusEnd != DateTime.MinValue, Label = () => island.FocusEnd != DateTime.MinValue ? Island.Clock(Math.Max(0, (island.FocusEnd - DateTime.Now).TotalSeconds)) : L.T("Timer"), Tip = () => island.FocusEnd != DateTime.MinValue ? L.T("Stop the timer") : L.F("{0} min, scroll to change", island.FocusMin), Run = () => { island.FocusLen = island.FocusMin; island.FocusEnd = island.FocusEnd == DateTime.MinValue ? DateTime.Now.AddMinutes(island.FocusMin) : DateTime.MinValue; },
                Wheel = d => { island.FocusMin = Math.Max(5, Math.Min(120, island.FocusMin + d * 5)); Cfg.Set("idozito_perc", island.FocusMin); if (island.FocusEnd != DateTime.MinValue) { island.FocusEnd = island.FocusEnd.AddMinutes(d * 5); if (island.FocusEnd < DateTime.Now) island.FocusEnd = DateTime.Now.AddMinutes(1); } island.Hint(L.F("Timer: {0} min", island.FocusMin)); } });
            l.Add(new Tool { Id = "altato", Key = "Sleep timer", Glyph = "\uE708", Words = "altato music stop", Keep = true, On = () => island.SleepEnd != DateTime.MinValue, Tip = () => island.SleepEnd != DateTime.MinValue ? L.F("Music stops in {0}", Island.Clock(Math.Max(0, (island.SleepEnd - DateTime.Now).TotalSeconds))) : L.F("Fade out and stop music in {0} min", island.SleepMin), Run = () => { island.SleepEnd = island.SleepEnd == DateTime.MinValue ? DateTime.Now.AddMinutes(island.SleepMin) : DateTime.MinValue; restoreAt = Environment.TickCount; },
                Wheel = d => { island.SleepMin = Math.Max(5, Math.Min(120, island.SleepMin + d * 5)); Cfg.Set("altato_perc", island.SleepMin); if (island.SleepEnd != DateTime.MinValue) island.SleepEnd = island.SleepEnd.AddMinutes(d * 5); island.Hint(L.F("Sleep timer: {0} min", island.SleepMin)); } });
            l.Add(new Tool { Id = "meleg", Key = "Night light", Glyph = "\uE706", Words = "meleg feny ejszaka warm", Keep = true, On = () => Warm.On, Tip = () => L.F("Warmer colors, {0}%, scroll to change", Warm.Strength), Run = () => Warm.On = !Warm.On, Wheel = d => { Warm.Strength = Math.Max(20, Math.Min(100, Warm.Strength + d * 5)); Cfg.Set("meleg_ero", Warm.Strength); island.Hint(L.F("Night light: {0}%", Warm.Strength)); } });
            l.Add(new Tool { Id = "ebren", Key = "Keep awake", Glyph = "\uEC32", Words = "ebren alvas caffeine", Keep = true, On = () => Awake.On, Tip = () => L.T(Awake.On ? "Let the PC sleep again" : "The screen and the PC stay on"), Run = () => Awake.On = !Awake.On });
            l.Add(new Tool { Id = "felul", Key = "On top", Glyph = "\uE718", Words = "pin window felul ablak always", On = () => Pinned.On, Tip = () => Pinned.Title == "" ? L.T("Open a window first") : L.F(Pinned.On ? "Unpin {0}" : "Keep on top: {0}", Pinned.Title), Run = () => { bool was = Pinned.On; string t = Pinned.Title; island.Tell("\uE718", !Pinned.Toggle() ? L.T("This window can't be pinned") : L.F(was ? "Unpinned {0}" : "On top: {0}", t)); } });
            l.Add(new Tool { Id = "csend", Key = "Quiet mode", Glyph = "\uE7F4", Words = "csend hide icons taskbar", Keep = true, On = () => Quiet.On, Tip = () => L.T(Quiet.On ? "Bring back icons and taskbar" : "Hide desktop icons and taskbar"), Run = Quiet.Toggle });
            l.Add(new Tool { Id = "asztal", Key = "Desktop", Glyph = "\uE921", Words = "asztal minimize", Tip = () => L.T("Minimize all windows, again to restore"), Run = Desk.ToggleDesktop });
        }
        /// <summary>Kapcsoló gyorsbillentyűről vagy a keresőből: a fül kiírja, mi lett belőle.</summary>
        public static void Say(string id) { var t = Tools.Get(id); t.Run(); if (id != "felul") island.Tell(t.Glyph, L.F(t.On() ? "{0} on" : "{0} off", t.Name)); }

        static void Menu()
        {
            IntPtr m = N.CreatePopupMenu();
            N.AppendMenuW(m, 0, (IntPtr)1, L.T("Settings"));
            N.AppendMenuW(m, 0, (IntPtr)4, L.T("Full screen player"));
            N.AppendMenuW(m, 0, (IntPtr)2, L.T(island.Away ? "Show the pill" : "Hide the pill"));
            N.AppendMenuW(m, 0, (IntPtr)3, L.T("Back to top center"));
            N.AppendMenuW(m, 0x800, IntPtr.Zero, null);
            N.AppendMenuW(m, 0, (IntPtr)9, L.T("Quit"));
            N.POINT p; N.GetCursorPos(out p);
            N.SetForegroundWindow(island.Win.Hwnd);
            int c = N.TrackPopupMenu(m, 0x100, p.X, p.Y, 0, island.Win.Hwnd, IntPtr.Zero);
            N.DestroyMenu(m);
            if (c == 1) studio.Open(false);
            if (c == 2) island.ToggleAway();
            if (c == 3) island.Center();
            if (c == 4) OpenStage(IntPtr.Zero);
            if (c == 9) quit = true;
            island.Touch();
        }

        static IntPtr Message(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (m == msgShow) { island.Reveal(); studio.Open(false); return IntPtr.Zero; }
            if (m == msgLook && msgLook != 0) { if ((int)l == 1) Cfg.Set("szinpad_hangulat", Math.Max(0, Math.Min(7, (int)w)) - 1); else if ((int)l == 2) Cfg.Set("szinpad_szoveg", (int)w != 0 ? 1 : 0); else Cfg.Set("szinpad_kinezet", Math.Max(0, Math.Min(2, (int)w))); return IntPtr.Zero; }
            if (m == Tray.Msg) { if ((int)l == 0x202) studio.Open(false); else if ((int)l == 0x205) { Menu(); N.PostMessageW(h, 0, IntPtr.Zero, IntPtr.Zero); } return IntPtr.Zero; }
            if (m == msgTaskbar) { Tray.Show(h); if (Quiet.On) Quiet.Apply(); Taskbar.Update(); dock.Place(); }
            if (m == 0x312) { int id = (int)w; if (id == Keys.VolUp || id == Keys.VolDown) island.Nudge(id == Keys.VolUp ? .02f : -.02f); else if (id == Keys.VolMute) island.ToggleMute(); else Keys.Fire(id); return IntPtr.Zero; }
            if (m == Lens.Msg) { lens.Land(); return IntPtr.Zero; }
            if (m == Clips.Msg) { Clips.Land(); return IntPtr.Zero; }
            if (m == 0x31D) { if (Clips.On) Clips.Read(h); return IntPtr.Zero; }
            if (m == 0x10) { quit = true; return IntPtr.Zero; }          // WM_CLOSE
            if (m == 0x16 && w != IntPtr.Zero) { Taskbar.Release(); Tray.Remove(); } // kijelentkezés, leállítás
            if (m == 0x1A && Ui.Refresh() && studio != null && dock != null) Repaint();
            if (m == 0x7E || m == 0x1A) { island.Place(); strip.Place(); if (dock != null) dock.Place(); } // felbontás vagy munkaterület változott
            return island.Message(h, m, w, l);
        }
    }
}
