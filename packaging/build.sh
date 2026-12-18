#!/bin/sh
# Builds dayscape_<ver>_all.deb and dayscape-<ver>-1.noarch.rpm into OUT (default: dist/).
# Needs dpkg-deb, rpmbuild, gcc and the GLib headers (on Ubuntu: apt install rpm gcc libglib2.0-dev). Used by .github/workflows/packages.yml.
set -e
HERE=$(cd "$(dirname "$0")/.." && pwd)
OUT=$(mkdir -p "${1:-$HERE/dist}" && cd "${1:-$HERE/dist}" && pwd)
APP=io.github.dazfasta.Dayscape
VER=$(sed -n 's/^VERSION = "\(.*\)"/\1/p' "$HERE/src/core.py")
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT

# ---- the files, laid out as on the installed system ----
R="$TMP/root"
mkdir -p "$R/usr/share/dayscape" "$R/usr/bin" "$R/usr/share/applications" \
         "$R/usr/share/icons/hicolor/scalable/apps" "$R/usr/share/metainfo"
cp -r "$HERE/src" "$HERE/data" "$R/usr/share/dayscape/"
sh "$HERE/helper/build.sh" "$R/usr/share/dayscape/src"     # other processors fall back to tray.py
find "$R" -name __pycache__ -prune -exec rm -rf {} +
printf '#!/bin/sh\nexec python3 -I /usr/share/dayscape/src/app.py "$@"\n' > "$R/usr/bin/dayscape"
chmod 755 "$R/usr/bin/dayscape"
sed "s|^Exec=.*|Exec=dayscape|" "$HERE/data/$APP.desktop" > "$R/usr/share/applications/$APP.desktop"
cp "$HERE/data/icons/hicolor/scalable/apps/$APP.svg" "$R/usr/share/icons/hicolor/scalable/apps/"
sed "s|@VERSION@|$VER|" "$HERE/packaging/$APP.metainfo.xml" > "$R/usr/share/metainfo/$APP.metainfo.xml"
chmod -R u=rwX,go=rX "$R"

SUMMARY="Wallpapers that follow the sun"
DESC="Dayscape turns your desktop into a dynamic wallpaper: bright at noon, warm at sunset, dark at night, with slow fades in between, worked out for where you live. Apple's 6K wallpapers, .heic and .ddw files, or your own photos. GNOME and KDE Plasma, every screen sized exactly."

# ---- .deb (Ubuntu, Linux Mint, Pop!_OS, Debian) ----
D="$TMP/deb"
cp -a "$R" "$D"
mkdir -p "$D/DEBIAN"
cat > "$D/DEBIAN/control" <<CTL
Package: dayscape
Version: $VER
Architecture: all
Maintainer: Dazfasta <Dazfasta@users.noreply.github.com>
Depends: python3 (>= 3.10), ca-certificates, python3-gi, gir1.2-gtk-4.0, gir1.2-adw-1 (>= 1.5), python3-pil, python3-gi-cairo, gir1.2-rsvg-2.0, gir1.2-gweather-4.0, libheif-examples, libheif-plugin-libde265
Recommends: gir1.2-geoclue-2.0
Section: graphics
Priority: optional
Homepage: https://github.com/Dazfasta/dayscape
Installed-Size: $(du -sk "$R" | cut -f1)
Description: $SUMMARY
 $DESC
CTL
dpkg-deb --root-owner-group --build "$D" "$OUT/dayscape_${VER}_all.deb" >/dev/null

# ---- .rpm (Fedora, openSUSE) ----
S="$TMP/rpm"
mkdir -p "$S/SPECS"
cat > "$S/SPECS/dayscape.spec" <<SPEC
%global _binaries_in_noarch_packages_terminate_build 0
%global __requires_exclude_from ^/usr/share/dayscape/.*$
Name:      dayscape
Version:   $VER
Release:   1
Summary:   $SUMMARY
License:   GPL-3.0-or-later
URL:       https://github.com/Dazfasta/dayscape
BuildArch: noarch
Requires:  python3 >= 3.10
Requires:  python3-gobject
Requires: (typelib-1_0-Gtk-4_0 if openSUSE-release)
Requires: (gtk4 or openSUSE-release)
Requires: (typelib-1_0-Adw-1 if openSUSE-release)
Requires: (libadwaita or openSUSE-release)
Requires: (python3-Pillow if openSUSE-release)
Requires: (python3-pillow or openSUSE-release)
Requires: (libheif-tools or openSUSE-release)
Requires: (python3-cairo or openSUSE-release)
Requires: (librsvg2 or openSUSE-release)
Requires: (libgweather4 or openSUSE-release)
Requires: (python3-gobject-cairo if openSUSE-release)
Requires: (typelib-1_0-Rsvg-2_0 if openSUSE-release)
Requires: (typelib-1_0-GWeather-4_0 if openSUSE-release)
Requires: (python3-pillow-heif if openSUSE-release)
Recommends: (libheif-ffmpeg if openSUSE-release)

%description
$DESC

%install
cp -a $R/. %{buildroot}/

%files
/usr/bin/dayscape
/usr/share/dayscape
/usr/share/applications/$APP.desktop
/usr/share/icons/hicolor/scalable/apps/$APP.svg
/usr/share/metainfo/$APP.metainfo.xml
SPEC
rpmbuild --quiet -bb --define "_topdir $S" --define "_rpmdir $OUT" --define "_build_name_fmt %%{NAME}-%%{VERSION}-%%{RELEASE}.%%{ARCH}.rpm" \
    --define "__brp_mangle_shebangs %{nil}" --define "debug_package %{nil}" "$S/SPECS/dayscape.spec"
ls -l "$OUT"
