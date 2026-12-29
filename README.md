# Suttogás

**Your desktop, whispered.** A small glass pill, a panel, a dock, search and a set of quiet tools for Windows 11, in one portable exe. In 13 languages.

[![Watch the Suttogás promo video](docs/promo.jpg)](https://youtu.be/OZ_5PoPryhk)

**[▶ Watch the promo video](https://youtu.be/OZ_5PoPryhk)** (it shows the 2.0 look)

## Download

1. Get `Suttogas-3.0.0.zip` from the [latest release](../../releases/latest).
2. Unzip it into any folder you can write to.
3. Run `Suttogas.exe`.

There is no installer. Settings are stored in `suttogas.ini` next to the exe.

**On first launch the dock is on and the Windows taskbar is hidden.** Move the mouse to the bottom edge to open the dock. You can turn both off under Settings > Dock, and the taskbar comes back when you quit Suttogás.

The exe is not code-signed, so Windows may show a "Windows protected your PC" warning on first launch. If you would rather not trust a downloaded exe, you can [build it yourself](#build-it-yourself) in one step.

## The pill and the panel

![The panel, its tools page and the lyrics page](docs/panel.jpg)

- **Pill.** Shows the time, and what is happening: volume, timers, reminders, keyboard language, sound output, battery, Caps Lock and the song that is playing. Drag it anywhere; when idle at a screen edge it shrinks to a thin line.
- **Panel.** Point at the pill to open it. The first page has the clock, the music, the volume and your four favorite tools. The rest are one click away under More.
- **Volume mixer.** Set the volume of each app and switch the sound output.

## Search

![Search](docs/search.jpg)

`Alt+Space` opens it. Type to find open windows, apps, files, Windows settings and commands such as lock, restart or empty the Recycle Bin. Anything that can't be undone asks for a second Enter.

It also understands:

| Type | What happens |
| --- | --- |
| `12*3.5` | The answer, Enter copies it |
| `10 km in mi`, `72 f to c` | Converts units |
| `timer 10` | Starts a 10 minute timer |
| `volume 40` | Sets the volume |
| `note buy milk` | Saves a note |
| `remind 20m tea`, `remind tomorrow 9:00 post` | Reminds you on the pill |

The icons on the right switch to clipboard history (text and images) and notes.

## Tools

- **Screenshot.** Drag an area or click a window, and it is on the clipboard.
- **Copy text.** Reads the text out of images and videos on the screen. It runs on your PC, with the text recognition built into Windows.
- **Color.** Picks any color on the screen with a magnifier.
- **Notes and reminders**, **timer**, and a **sleep timer** that fades the music out, then pauses it.
- **Night light.** Warmer colors; scroll on it to set the strength. It pauses in full screen apps.
- **Keep awake.** Stops the screen and the PC from going to sleep.
- **On top.** Keeps the last window you used above the others.
- **Focus.** Dims everything behind the active window.
- **Quiet mode.** Hides the desktop icons and the taskbar.
- **Desktop.** Minimizes every window, and brings them back.

## Dock

![The dock](docs/dock.jpg)

Can replace the taskbar. Point at a running app to see its windows. It comes in two styles, with optional gray icons, clock, sound, language and hidden icons.

## Music

![The full screen player with lyrics](docs/player.jpg)

- **Full screen player.** Seven animated scenes that follow the mood of the song: sad, moody, calm, dreamy, happy, energetic or intense. It opens by itself when you go full screen in YouTube Music or Spotify, or when you click the cover in the panel. Each of the two has its own switch under Settings > Music. The mood is estimated from the sound, the genre and the lyrics, so it can be wrong; pick one yourself and it stays for every song until you switch back to Auto. Needs a video card with OpenGL 3.3.
- **Lyrics.** They follow the song in the player, in the panel (click the song title) and, if you like, in the pill. Click a line to jump there. They come from LRCLIB, with lyrics.ovh as a backup, so they also work for songs that have none in YouTube Music or Spotify. A few songs still have no lyrics, and some only have plain text that doesn't follow along.
- **Vinyl.** The cover becomes a spinning record, and the needle shows where you are in the song.
- **Sound print.** The song draws a ring around its cover as it plays, and you can copy it as a picture.
- **Music screensaver.** The player opens by itself when music plays and you have not touched the PC for 5 minutes. Set the time or turn it off under Settings > Music.
- **Album colors** and **bars on the desktop** that move with the music.

![Vinyl](docs/vinyl.jpg)

It works with YouTube Music in the browser, with Spotify (the desktop app and the web player), and with other players that report to Windows media controls.

## Languages

English, Magyar, Deutsch, Español, Français, Italiano, Português, Polski, Čeština, Română, Türkçe, Українська and Русский. A new install starts in the language of Windows if it is one of these, otherwise in English. Change it at the top of Settings > General; it switches right away.

Search commands work in the chosen language and in English. If you spot a translation that sounds off, a correction is welcome.

## Shortcuts

| Key | What it does |
| --- | --- |
| `Alt+Space` | Search |
| `Ctrl+Shift+Space` | Hide or show the pill |

Set any key or mouse button for these and for notes, clipboard, screenshot, copy text, color, on top, quiet mode, focus, play or pause, the full screen player and settings, under Settings > Shortcuts.

In the full screen player: `L` lyrics, `V` look, `M` mood, `C` copy the sound print, `Space` pause, left and right for songs, up and down or the mouse wheel for volume, `Esc` to close.

The tray icon opens the settings; right-click it to quit.

The songs, artists, lyrics and notes in the pictures are made up.

## Report a bug

Use **Report a bug** at the bottom of the settings. It opens a prepared email in your email app or in Gmail, or copies the address. Only the developer receives it, unlike GitHub issues, which are public. The email holds two questions for you, the version of the app and of Windows, the language and, if the app has crashed, the text of that error. You see all of it before you send it.

## Privacy

There is no account, no tracking and no update check. The app goes online for one thing, songs:

- While a song plays, it may look up a sharp album cover, the genre and the lyrics. It sends the artist, the title and your Windows region setting to Apple's iTunes Search, the artist and title to Deezer if Apple has no match, and the artist and title to LRCLIB for the lyrics, or to lyrics.ovh when LRCLIB has none or can't be reached.
- Lyrics are kept in memory only. The last 150 covers are kept in a `covers` folder next to the exe.
- Turn this off under Settings > Music > Look up songs online, and the app makes no network connections at all. A bug report is not sent by the app either: it only opens an email that you send yourself.

"Search the web" in the search opens Google in your browser with what you typed, only when you choose it.

Notes and reminders are stored as plain text in `notes.txt` next to the exe. Clipboard history is kept in memory only and is cleared when you quit.

To move the bars, estimate the mood and draw the sound print, the app reads the sound your PC is playing (not the microphone). The sound itself is never saved. Two small files next to the exe keep what was worked out from it: `known.txt` has the mood of the last 2000 songs, and `print.bin` has the ring of the current song. Both store a hash instead of the artist and title.

## Build it yourself

You need 64-bit Windows 11 and nothing else: the script uses the C# compiler that ships with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Start with `Suttogas.exe --halk` to skip the settings window.

The comments in the code are in Hungarian. Every text of the app is in `src\Lang.cs`, one line per text with all the languages; if one is missing, the app does not compile.

## Magyarul

A Suttogás egy kis üvegfül, panel, dokk, kereső és egy sor csendes eszköz Windows 11-re, egyetlen hordozható programban. Töltsd le a `Suttogas-3.0.0.zip` fájlt a [legújabb kiadásból](../../releases/latest), csomagold ki, és indítsd el a `Suttogas.exe`-t. Telepíteni nem kell. Első induláskor a dokk veszi át a tálca helyét: vidd az egeret a képernyő aljára. A Beállítások > Dokk oldalon kikapcsolható, és kilépéskor a tálca visszajön. A felület 13 nyelven érhető el, köztük magyarul; a nyelv a Beállítások > Általános oldal tetején váltható. Hibát a beállítások alján, a Hibajelentés gombbal tudsz jelezni. A teljes képernyős lejátszó a YouTube Musichoz és a Spotifyhoz is megnyílik.

## License

[MIT](LICENSE)
