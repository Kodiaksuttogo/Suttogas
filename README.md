# Suttogás

**Your desktop, whispered.** A small music pill, a panel, a dock and a few quiet tools for Windows 11, in one portable exe.

[![Watch the Suttogás promo video](docs/promo.jpg)](https://youtu.be/OZ_5PoPryhk)

**[▶ Watch the promo video](https://youtu.be/OZ_5PoPryhk)**

## Download

1. Get `Suttogas-2.1.1.zip` from the [latest release](../../releases/latest).
2. Unzip it into any folder you can write to.
3. Run `Suttogas.exe`.

There is no installer. Settings are stored in `suttogas.ini` next to the exe.

**On first launch the dock is on and the Windows taskbar is hidden.** Move the mouse to the bottom edge to open the dock. You can turn both off under Settings > Dock, and the taskbar comes back when you quit Suttogás.

The exe is not code-signed, so Windows may show a "Windows protected your PC" warning on first launch. If you would rather not trust a downloaded exe, you can [build it yourself](#build-it-yourself) in one step.

## What it does

![The panel](docs/panel.jpg)

- **Music pill.** Shows the song that is playing, with bars that follow the beat. It works with YouTube Music in the browser and with other players that report to Windows media controls. Drag it anywhere; when idle at a screen edge it shrinks to a thin line.
- **Panel.** Point at the pill to skip, pause and seek, and to reach the tools below.
- **Album colors.** The accent color follows the cover, or you can pick your own.
- **Bars on the desktop.** A row of bars along the bottom of the desktop that moves with the music.
- **Quiet.** Hides the desktop icons and the taskbar.
- **Focus.** Dims everything behind the active window.
- **Timer and sleep timer.** The sleep timer fades the music out, then pauses it.
- **Search.** `Alt+Space` finds windows and apps, and does math.
- **Clipboard history.** Click the clipboard icon at the right end of the search bar to find text and images you copied, and copy them again. Kept in memory only, and cleared when you quit.
- **Dock.** Can replace the taskbar. Three styles, optional gray icons, clock, sound, language and hidden icons.
- **Tray icon.** Click it for the settings, right-click it to quit.
- **Shortcuts.** Set any key or mouse button for search, quiet mode, focus, play or pause, settings and the pill. `Ctrl+Shift+Space` hides or shows the pill.

![Search](docs/search.jpg)
![The dock](docs/dock.jpg)

The songs, artists and windows in the pictures are made up.

## Privacy

The code makes no network connections. To move the bars it reads the sound your PC is playing (not the microphone). That sound is analyzed in memory and never saved.

## Build it yourself

You need 64-bit Windows 11 and nothing else: the script uses the C# compiler that ships with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Start with `Suttogas.exe --halk` to skip the settings window.

The user interface is in English; the comments in the code are in Hungarian.

## Magyarul

A Suttogás egy kis zenefül, panel, dokk és néhány csendes eszköz Windows 11-re, egyetlen hordozható programban. Töltsd le a `Suttogas-2.1.1.zip` fájlt a [legújabb kiadásból](../../releases/latest), csomagold ki, és indítsd el a `Suttogas.exe`-t. Telepíteni nem kell. Első induláskor a dokk veszi át a tálca helyét: vidd az egeret a képernyő aljára. A Settings > Dock oldalon kikapcsolható, és kilépéskor a tálca visszajön.

## License

[MIT](LICENSE)
