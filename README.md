# Dayscape

**Wallpapers that follow the sun – on GNOME and KDE Plasma.**

Bright at noon, warm at sunset, dark at night – with slow, smooth fades in between, worked out for where you live.
Like the dynamic wallpapers on a Mac, but with every resolution, every screen, and your own photos too.

![Dayscape – drag through the day and watch your desktop change](docs/demo.gif)

## Six landscapes of its own, in 8K

![Fjord, Oasis, Winter Lake, Canyon, Fuji and Pyramids](docs/originals.jpg)

Drawn for Dayscape, 116 pictures each. The light wanders like the real sun: first on the tops, then across the land, and the shadows glide along. How high it gets and when depends on where you live. Click one in the app and it downloads.

## Why Dayscape

- **Smooth like a Mac.** The light changes slowly – fades of up to an hour, not a sudden switch.
- **Follows *your* sun.** Sunrise and sunset for your city, anywhere in the world. In winter the summer pictures rest; at midsummer the night ones do.
- **Every screen, exactly.** Each monitor gets a picture made for its exact size and shape – ultrawide, portrait, HiDPI, mixed sizes. Plug in a new screen and the wallpaper fits it a moment later.
- **One theme per screen** – or the same everywhere. Your real monitor names, not "left" and "right".
- **Leave a screen alone:** want Dayscape on your second screen only? The others keep their own wallpaper.
- **Dayscape's own landscapes in 8K** – Oasis, Fjord, Canyon, Winter Lake, Fuji and Pyramids, where light and shadows move all day.
- **Apple's dynamic wallpapers in 6K** – Mojave to Tahoe, downloaded only when you pick one.
- **Bring your own:** `.heic` from a Mac, `.ddw` themes for WinDynamicDesktop, photos of one place at different times – or **one photo, made dynamic**: Dayscape paints dawn, golden hour, dusk and night onto it.
- **Lock screen too.**
- **Light as air.** On GNOME the desktop itself does the fading – Dayscape doesn't even run. A tiny helper only wakes up when something changes.

## Use it

1. Pick a theme (click a card – the grey ones download first).
2. Drag the slider to watch your day.
3. Press **Use as wallpaper**. Done – it keeps going after a restart.

- **Double-click** a theme to use it straight away.
- **Double-click a picture** in the strip to keep that one all day. **Let go of the slider** and the wallpaper stays at that moment. **Automatic** makes it follow the sun again.
- The **top-bar icon**: right-click for *Dynamic*, *Day* or *Night*, or *Quit* to turn Dayscape off and get your old wallpaper back.

| | |
|---|---|
| ![Night](screenshots/night.png) | ![Settings](screenshots/settings.png) |

## Settings

Transitions (slow, medium or quick) · a new theme every day · dark style at night (GNOME) · accent colour from the picture (GNOME) ·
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
./install.sh uninstall  # removes it again
```

Needs Python 3.10+, GTK 4, libadwaita, Pillow and `heif-dec` (libheif).
For the city search: libgweather 4. The top-bar icon needs nothing extra (on GNOME: the AppIndicator extension, which most distros include).
</details>

## Windows

Download **Dayscape.exe** from the [latest release](https://github.com/Dazfasta/dayscape/releases/latest), open it and press **Install**.
No admin rights needed. It is then in your Start menu and in Windows' list of installed apps, and sleeps by the clock without using the processor.
Pick a theme and press **Use as wallpaper**. **Quit** gives your old wallpaper back; uninstall it in Dayscape's or Windows' settings and everything is removed.
Windows 10 and 11. Apple's macOS wallpapers in 6K are in the theme list – click one to download it. Wallpapers from a Mac (`.heic`) and WinDynamicDesktop themes (`.ddw`) can be added with the **+** card.

## Support

Dayscape is free, without ads or tracking. If it makes your day a little nicer: [ko-fi.com/dazfasta](https://ko-fi.com/dazfasta) ❤️

## How it works

On GNOME, Dayscape writes a time-based wallpaper (the same kind GNOME's own wallpapers use) for today, with
the fades centred on each change. A timer redoes it just after midnight, because the sun moves a little every day.
On KDE Plasma, the small helper sets each picture at the right moment and steps through the fades.

## Pictures and credits

Apple's wallpapers are © Apple. Dayscape does not include them – the gallery downloads them from
[512 Pixels](https://512pixels.net) or Apple's own server only when you choose one. Some preview pictures come from [saint-13/Linux_Dynamic_Wallpapers](https://github.com/saint-13/Linux_Dynamic_Wallpapers). Themes you add stay on your computer.

## License

GPL-3.0-or-later
