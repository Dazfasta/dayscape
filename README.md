<p align="center"><img src="mac/icon.iconset/icon_256x256.png" width="104" alt=""></p>
<h1 align="center">Dayscape</h1>
<p align="center"><b>Wallpapers that follow the sun – and the moon.</b><br>Bright at noon, warm at sunset, dark at night, with slow, smooth fades worked out for where you live.<br>Free &nbsp;·&nbsp; No ads &nbsp;·&nbsp; No tracking &nbsp;·&nbsp; Linux (GNOME and KDE Plasma), Windows and Mac</p>

<p align="center"><a href="docs/demo.mp4"><img src="docs/demo.webp" alt="Dayscape through a day: the light follows the sun, the moon goes up at night, each screen has a time of its own, and the twelve landscapes"></a></p>

<p align="center">
<a href="https://github.com/Dazfasta/dayscape/releases/latest/download/Dayscape.exe"><img src="docs/get-windows.png" width="230" alt="Download for Windows 10 and 11"></a>
<a href="https://github.com/Dazfasta/dayscape/releases/latest/download/Dayscape.dmg"><img src="docs/get-mac.png" width="230" alt="Download for macOS 13 or newer"></a>
<a href="https://github.com/Dazfasta/dayscape/releases/latest"><img src="docs/get-linux.png" width="230" alt="Download for Linux: .deb, .rpm and Arch"></a>
</p>
<p align="center">How to install it: <a href="#windows">Windows</a> · <a href="#mac">Mac</a> · <a href="#install">Linux</a></p>

## Twelve landscapes of its own, in 8K

![Petra, Angkor Wat, Maja, Everbay, Great Wall, Victoria Falls, Fuji, Oasis, Fjord, Canyon, Winter Lake and Pyramids](docs/originals.jpg)

Made by Dayscape with AI, 95 pictures each. The light follows the real sun, from the first red on the tops to the last glow. When and how high depends on where you live. Click one in the app and it downloads.

## The real moon

![The moon over Everbay: thin, half, almost full, full and close, and red at a total eclipse](docs/moon.jpg)

Is the moon up where you live tonight? Then it is up in your landscape too, just as it looks in your own sky:

- **Its phase**: thin, half or full, leaning the way it does where you are.
- **When it rises and sets** in your city. Below the horizon there is no moon, and the night is a little darker.
- **Its way through the night**, in a low arc, with its light on the water.
- **Bigger when it is close** to the Earth, and **red** on nights with a total eclipse you can see.
- In the daytime it is only a faint hint in the blue.

Ten of the twelve landscapes have it. Fjord and Winter Lake have northern lights instead. Rather without? Right-click a screen, or switch it off in Settings.
Everything is worked out on your own computer.

## Why Dayscape

- **Smooth like a Mac.** The light changes slowly – fades of up to an hour, not a sudden switch.
- **Follows *your* sun.** Sunrise and sunset for your city, anywhere in the world. In winter the summer pictures rest; at midsummer the night ones do.
- **Every screen, exactly.** Each monitor gets a picture made for its exact size and shape – ultrawide, portrait, HiDPI, mixed sizes. Plug in a new screen and the wallpaper fits it a moment later.
- **One theme per screen, and one time** – click a screen and drag: day on one, night on the other. Or the same everywhere. Your real monitor names, not "left" and "right".
- **Leave a screen alone:** want Dayscape on your second screen only? The others keep their own wallpaper.
- **Dayscape's own landscapes in 8K** – twelve of them, where the light changes all day and the moon comes up at night.
- **Bring your own:** `.heic` from a Mac, `.ddw` themes for WinDynamicDesktop, photos of one place at different times – or **one photo, made dynamic**: Dayscape paints dawn, golden hour, dusk and night onto it.
- **Lock screen too.**
- **Light as air.** On GNOME the desktop itself does the fading – Dayscape doesn't even run. A tiny helper only wakes up when something changes.

## Use it

1. Pick a theme (click a card – the grey ones download first).
2. Press play to watch your day in ten seconds, or drag the slider.
3. Press **Use as wallpaper**. Done – it keeps going after a restart.

- **Double-click** a theme to use it straight away.
- **Double-click a picture** in the strip to keep that one all day. **Let go of the slider** and the wallpaper stays at that moment. **Automatic** makes it follow the sun again.
- The **top-bar icon**: right-click for *Dynamic*, *Day* or *Night*, or *Quit* to close the icon. The wallpaper stays; turn Dayscape off in *Settings* to get your old one back.

| | |
|---|---|
| ![Night](screenshots/night.png) | ![Settings](screenshots/settings.png) |

## Settings

Transitions (slow, medium or quick) · a new theme every day · accent colour from the picture (GNOME) ·
picture size from *same as my screens* up to the 6016 × 6016 original · light/dark look · space used · updates from inside the app · 8 languages
(English, Deutsch, Español, Français, Polski, Português, Русский, Svenska).

## Install

**Download, double-click, install** – from the [latest release](https://github.com/Dazfasta/dayscape/releases/latest):

| Your Linux | Download |
|---|---|
| Ubuntu 24.04+, Linux Mint 22+, Pop!_OS, Zorin, Debian 13 | `dayscape_<version>_all.deb` |
| Fedora, openSUSE | `dayscape-<version>-1.noarch.rpm` |

<details><summary>Arch, Manjaro, EndeavourOS – or install from source</summary>

```sh
git clone https://github.com/Dazfasta/dayscape
cd dayscape
./install.sh            # installs for your user only, asks for anything missing
./install.sh uninstall  # removes everything again (or the button in Settings)
```

Needs Python 3.10+, GTK 4, libadwaita, Pillow and `heif-dec` (libheif).
For the city search: libgweather 4. The top-bar icon needs nothing extra (on GNOME: the AppIndicator extension, which most distros include).
</details>

## Windows

<p align="center"><a href="docs/windows.mp4"><img src="docs/windows.webp" alt="Dayscape on Windows: drag through the day and the whole desktop follows, and the window takes the colours of the picture"></a></p>

| | |
|---|---|
| ![Sunrise: the desktop and the window in the same light](screenshots/windows-sunrise.jpg) | ![The settings in the same window](screenshots/windows-settings.jpg) |

It looks like a part of Windows, and wears the colours of your wallpaper, on Windows 10 too. Still one small file of 4 MB.

Download **Dayscape.exe** from the [latest release](https://github.com/Dazfasta/dayscape/releases/latest), open it and press **Install**.
No admin rights needed. It is then in your Start menu and in Windows' list of installed apps, and sleeps by the clock without using the processor.
Pick a theme and press **Use as wallpaper**. **Quit** closes Dayscape and leaves the wallpaper as it is; **Turn off Dayscape** in Settings gives your old one back; uninstall it in Dayscape's or Windows' settings and everything is removed.
Windows 10 and 11. Wallpapers from a Mac (`.heic`) and WinDynamicDesktop themes (`.ddw`) can be added with the **+** card.

## Mac

Download **Dayscape.dmg** from the [latest release](https://github.com/Dazfasta/dayscape/releases/latest), open it and drag **Dayscape** to Applications.
For Intel and Apple silicon, macOS 13 or later. The app isn't registered with Apple, so the first time macOS stops it: open **System Settings →
Privacy & Security**, scroll down and press **Open Anyway**. After that it opens like any other app and lives in the menu bar.
To remove it, use **Uninstall Dayscape** in its Settings: then the landscapes and settings go too, and your old wallpaper comes back.

## Support

Dayscape is free, without ads or tracking. If it makes your day a little nicer: [ko-fi.com/dazfasta](https://ko-fi.com/dazfasta) ❤️

## How it works

On GNOME, Dayscape writes a time-based wallpaper (the same kind GNOME's own wallpapers use) for today, with
the fades centred on each change. A timer redoes it just after midnight and at noon, because the sun and the moon move a little every day.
On KDE Plasma, the small helper sets each picture at the right moment and steps through the fades.

## Pictures and credits

The landscapes are Dayscape's own, made with AI: an image model paints seven times of day from our own descriptions, and Dayscape's tools turn them into 95 pictures with the right light for every moment. The moon is drawn by the app. Dayscape does not offer anyone else's wallpapers: what you add yourself stays on your computer,
and the rights to it stay with whoever made it.

## License

GPL-3.0-or-later
