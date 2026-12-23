#!/bin/zsh
# Builds Dayscape.app for both Intel and Apple silicon with Apple's Command Line Tools. No Xcode needed.
set -e
[ "$1" = test ] && FLAGS=(-D TEST) || FLAGS=()
cd "$(dirname "$0")"
VER=$(sed -n 's/^let VERSION = "\(.*\)"/\1/p' Core.swift)
APP=build/Dayscape.app
rm -rf build; mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
for A in arm64 x86_64; do
  swiftc -O $FLAGS -parse-as-library -swift-version 5 -target $A-apple-macos13.0 -o build/$A Core.swift App.swift Own.swift Extras.swift Strings.swift Test.swift &
done
wait
lipo -create build/arm64 build/x86_64 -output "$APP/Contents/MacOS/Dayscape"; strip -x "$APP/Contents/MacOS/Dayscape"
[ -d icon.iconset ] && iconutil -c icns icon.iconset -o "$APP/Contents/Resources/AppIcon.icns"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>io.github.dazfasta.Dayscape</string>
  <key>CFBundleName</key><string>Dayscape</string>
  <key>CFBundleExecutable</key><string>Dayscape</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VER</string>
  <key>CFBundleVersion</key><string>$VER</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSAppleEventsUsageDescription</key><string>Dayscape switches your Mac to dark at sunset and to light at sunrise.</string>
  <key>NSLocationUsageDescription</key><string>Dayscape works out when the sun rises and sets where you are. The place stays on your Mac.</string>
  <key>NSLocationWhenInUseUsageDescription</key><string>Dayscape works out when the sun rises and sets where you are. The place stays on your Mac.</string>
  <key>NSHumanReadableCopyright</key><string>GPL-3.0-or-later</string>
</dict></plist>
PLIST
codesign --force --sign - "$APP"
# what people download: open it and drag Dayscape to Applications
if [ "$1" != test ]; then
  mkdir build/dmg; ditto "$APP" build/dmg/Dayscape.app; ln -s /Applications build/dmg/Applications
  hdiutil create -quiet -volname Dayscape -srcfolder build/dmg -fs HFS+ -format UDZO -ov build/Dayscape.dmg; rm -rf build/dmg
fi
lipo -info "$APP/Contents/MacOS/Dayscape"; du -sh "$APP"
