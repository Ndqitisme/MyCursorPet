#!/usr/bin/env bash
# Builds dist/mac/MyCursorPet.app (Apple Silicon + Intel). Needs macOS, the .NET 10 SDK and the Xcode command line tools.
# Usage: mac/build.sh [version]
set -euo pipefail
cd "$(dirname "$0")"
version="${1:-0.0.0}"
min=14.0 # oldest macOS that .NET 10 supports
out=../dist/mac
app="$out/MyCursorPet.app/Contents"
rm -rf "$out" obj/slices
mkdir -p "$app/MacOS" "$app/Frameworks" "$app/Resources/sounds" obj/slices

for arch in arm64 x64; do
  dotnet publish PetCore.csproj -c Release -r "osx-$arch" -o "obj/slices/$arch" --nologo -v q
  install_name_tool -id @rpath/PetCore.dylib "obj/slices/$arch/PetCore.dylib"
  swiftc -O -swift-version 5 -target "${arch/x64/x86_64}-apple-macos$min" -import-objc-header PetCore.h App.swift \
    "obj/slices/$arch/PetCore.dylib" -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "obj/slices/$arch/MyCursorPet"
done
lipo -create obj/slices/{arm64,x64}/PetCore.dylib -output "$app/Frameworks/PetCore.dylib"
lipo -create obj/slices/{arm64,x64}/MyCursorPet -output "$app/MacOS/MyCursorPet"

cp ../sounds/*.wav "$app/Resources/sounds/"
cp AppIcon.icns ../src/brand_icon.png ../THIRD_PARTY_NOTICES.md "$app/Resources/"
sed -e "s/VERSION/$version/" -e "s/MINIMUM/$min/" Info.plist > "$app/Info.plist"

# Ad-hoc signature: Apple Silicon refuses unsigned code. It is not a Developer ID, so Gatekeeper still asks once.
codesign --force --sign - "$app/Frameworks/PetCore.dylib"
codesign --force --sign - "$out/MyCursorPet.app"
codesign --verify --deep --strict "$out/MyCursorPet.app"
"$app/MacOS/MyCursorPet" --test "$out/characters.png"
ditto -c -k --keepParent "$out/MyCursorPet.app" "$out/MyCursorPet.zip"
