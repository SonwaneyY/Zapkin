#!/bin/bash
# Builds "Zapkin.dmg" on a Mac. Needs only Apple's command line tools: xcode-select --install
#   bash mac/build.sh
# To share it with other people you need a paid Apple developer account. Set both of these, or macOS blocks the download:
#   SIGN_ID         your "Developer ID Application: ..." certificate
#   NOTARY_PROFILE  a profile saved with: xcrun notarytool store-credentials
set -euo pipefail
cd "$(dirname "$0")"

NAME="Zapkin"
ID="local.zapkin.app" # keep this the same in every version, or people lose their settings
VERSION="1.0.0"

if [ "$(uname)" != "Darwin" ]; then echo "This only works on a Mac." >&2; exit 1; fi
if ! xcrun --find swiftc >/dev/null 2>&1; then echo "Install Apple's command line tools first: xcode-select --install" >&2; exit 1; fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
APP="$WORK/disk/$NAME.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

# One app for both Apple silicon and Intel
for ARCH in arm64 x86_64; do
  echo "Building for $ARCH"
  xcrun swiftc -O -swift-version 5 -parse-as-library -module-name Zapkin -target "$ARCH-apple-macos13.0" -o "$WORK/$ARCH" ./*.swift
done
lipo -create "$WORK/arm64" "$WORK/x86_64" -output "$APP/Contents/MacOS/$NAME"
cp app.icns "$APP/Contents/Resources/app.icns"

cat > "$APP/Contents/Info.plist" <<END
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>$NAME</string>
  <key>CFBundleDisplayName</key><string>$NAME</string>
  <key>CFBundleExecutable</key><string>$NAME</string>
  <key>CFBundleIdentifier</key><string>$ID</string>
  <key>CFBundleIconFile</key><string>app</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
END
plutil -lint "$APP/Contents/Info.plist"

if [ -n "${SIGN_ID:-}" ]; then
  codesign --force --options runtime --timestamp --sign "$SIGN_ID" "$APP"
else
  codesign --force --sign - "$APP"
fi
codesign --verify --strict "$APP"

ln -s /Applications "$WORK/disk/Applications"
hdiutil create -quiet -ov -format UDZO -volname "$NAME" -srcfolder "$WORK/disk" "../$NAME.dmg"
if [ -n "${SIGN_ID:-}" ]; then
  codesign --force --timestamp --sign "$SIGN_ID" "../$NAME.dmg"
  if [ -n "${NOTARY_PROFILE:-}" ]; then
    xcrun notarytool submit "../$NAME.dmg" --keychain-profile "$NOTARY_PROFILE" --wait
    xcrun stapler staple "../$NAME.dmg"
  else
    echo "Signed but not notarized: set NOTARY_PROFILE too before you share it."
  fi
fi
echo "Done: $(cd .. && pwd)/$NAME.dmg"
