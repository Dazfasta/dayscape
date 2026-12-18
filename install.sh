#!/bin/sh
# Dayscape installer – installs for the current user only (no admin needed).
#   ./install.sh            install or update
#   ./install.sh uninstall  remove everything again
set -e
APP=io.github.dazfasta.Dayscape
HERE=$(cd "$(dirname "$0")" && pwd)
DEST="$HOME/.local/lib/dayscape"   # code only – your themes live in ~/.local/share/dayscape
BIN="$HOME/.local/bin/dayscape"
DESKTOP="$HOME/.local/share/applications/$APP.desktop"
ICON="$HOME/.local/share/icons/hicolor/scalable/apps/$APP.svg"

if [ "$1" = "uninstall" ]; then
    rm -rf "$DEST" "$BIN" "$DESKTOP" "$ICON" "$HOME/.config/autostart/$APP.Tray.desktop"
    pkill -f "dayscape/src/(tray.py|dayscape-helper-)" 2>/dev/null || true
    systemctl --user disable --now dayscape-update.timer 2>/dev/null || true
    rm -f "$HOME/.config/systemd/user/dayscape-update.service" "$HOME/.config/systemd/user/dayscape-update.timer"
    echo "Dayscape removed. Turn it off in the app first to get your old wallpaper back."
    echo "Your themes are in ~/.local/share/dayscape, settings in ~/.config/dayscape (delete them if you like)."
    exit 0
fi

# GTK 4 + libadwaita for Python – install them if they're missing
if ! python3 -c 'import gi, PIL; gi.require_version("Gtk","4.0"); gi.require_version("Adw","1"); gi.require_version("Rsvg","2.0"); from gi.repository import Adw, Rsvg; import cairo' 2>/dev/null || ! command -v heif-dec heif-convert >/dev/null; then
    . /etc/os-release
    case " $ID $ID_LIKE " in
        *" arch "*)   CMD="pacman -S --needed --noconfirm python-gobject gtk4 libadwaita python-pillow python-cairo librsvg libheif libgweather-4 " ;;
        *" debian "*|*" ubuntu "*) CMD="apt-get install -y python3-gi gir1.2-gtk-4.0 gir1.2-adw-1 python3-pil python3-gi-cairo gir1.2-rsvg-2.0 libheif-examples libheif-plugin-libde265 gir1.2-gweather-4.0" ;;
        *" fedora "*) CMD="dnf install -y python3-gobject gtk4 libadwaita python3-pillow python3-cairo librsvg2 libheif-tools libgweather4" ;;
        *suse*)       CMD="zypper --non-interactive install python3-gobject typelib-1_0-Gtk-4_0 typelib-1_0-Adw-1 python3-Pillow python3-pillow-heif python3-gobject-cairo typelib-1_0-Rsvg-2_0 typelib-1_0-GWeather-4_0" ;;
        *) echo "Please install: Python GObject, GTK 4 and libadwaita"; exit 1 ;;
    esac
    echo "Installing what Dayscape needs (needs your password)…"
    if command -v pkexec >/dev/null; then pkexec $CMD; else sudo $CMD; fi
fi

rm -rf "$DEST"
mkdir -p "$DEST" "$(dirname "$BIN")" "$(dirname "$DESKTOP")" "$(dirname "$ICON")"
cp -r "$HERE/src" "$HERE/data" "$DEST/"
# the background helper in C (about 7 MB) – built here if there's a compiler, otherwise the Python one is used
sh "$HERE/helper/build.sh" "$DEST/src" 2>/dev/null || true
# the daily update points at the installed copy
[ -f "$HOME/.config/systemd/user/dayscape-update.service" ] && sed -i "s|ExecStart=.*|ExecStart=/usr/bin/python3 -I $DEST/src/core.py --update|" "$HOME/.config/systemd/user/dayscape-update.service" && systemctl --user daemon-reload
find "$DEST" -name __pycache__ -prune -exec rm -rf {} +
printf '#!/bin/sh\nexec python3 -I "%s/src/app.py" "$@"\n' "$DEST" > "$BIN"
chmod +x "$BIN"
sed "s|^Exec=.*|Exec=$BIN|" "$HERE/data/$APP.desktop" > "$DESKTOP"
cp "$HERE/data/icons/hicolor/scalable/apps/$APP.svg" "$ICON"
update-desktop-database "$(dirname "$DESKTOP")" 2>/dev/null || true
gtk-update-icon-cache -f -t "$HOME/.local/share/icons/hicolor" 2>/dev/null || true
echo "Dayscape is installed – find it in your app menu."
