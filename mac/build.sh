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
mkdir -p "$app/MacOS" "$app/Frameworks" "$app/Resources" obj/slices

for arch in arm64 x64; do
  dotnet publish PetCore.csproj -c Release -r "osx-$arch" -o "obj/slices/$arch" --nologo -v q
  install_name_tool -id @rpath/PetCore.dylib "obj/slices/$arch/PetCore.dylib"
  swiftc -O -swift-version 5 -target "${arch/x64/x86_64}-apple-macos$min" -import-objc-header PetCore.h ./*.swift \
    "obj/slices/$arch/PetCore.dylib" -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "obj/slices/$arch/MyCursorPet"
done
lipo -create obj/slices/{arm64,x64}/PetCore.dylib -output "$app/Frameworks/PetCore.dylib"
lipo -create obj/slices/{arm64,x64}/MyCursorPet -output "$app/MacOS/MyCursorPet"

cp AppIcon.icns ../src/brand_icon.png ../THIRD_PARTY_NOTICES.md "$app/Resources/"
sed -e "s/VERSION/$version/" -e "s/MINIMUM/$min/" Info.plist > "$app/Info.plist"

# Ad-hoc signature: Apple Silicon refuses unsigned code. It is not a Developer ID, so Gatekeeper still asks once.
codesign --force --sign - "$app/Frameworks/PetCore.dylib"
codesign --force --sign - "$out/MyCursorPet.app"
lipo "$app/Frameworks/PetCore.dylib" -verify_arch arm64 x86_64
lipo "$app/MacOS/MyCursorPet" -verify_arch arm64 x86_64
codesign --verify --deep --strict "$out/MyCursorPet.app"
if [ -n "${GALLERY:-}" ]; then "$app/MacOS/MyCursorPet" --gallery "$GALLERY"; fi

"$app/MacOS/MyCursorPet" --test "$out/characters.png"
if [ "$(uname -m)" = "arm64" ]; then
  if arch -x86_64 /usr/bin/true >/dev/null 2>&1; then
    arch -x86_64 "$app/MacOS/MyCursorPet" --test "$out/characters-x64.png"
  elif [ "${GITHUB_ACTIONS:-}" = "true" ]; then
    echo "ERROR: Rosetta (arch -x86_64) is required on GitHub Actions to verify the Intel x86_64 slice." >&2
    exit 1
  else
    echo "NOTE: Rosetta not installed; skipped x86_64 runtime self-test (slice verified via lipo -verify_arch)." >&2
  fi
fi

ditto -c -k --keepParent "$out/MyCursorPet.app" "$out/MyCursorPet.zip"
verify_dir="$(mktemp -d "${TMPDIR:-/tmp}/mycursorpet-zip-verify.XXXXXX")"
trap 'rm -rf "$verify_dir"' EXIT
ditto -x -k "$out/MyCursorPet.zip" "$verify_dir"
lipo "$verify_dir/MyCursorPet.app/Contents/Frameworks/PetCore.dylib" -verify_arch arm64 x86_64
lipo "$verify_dir/MyCursorPet.app/Contents/MacOS/MyCursorPet" -verify_arch arm64 x86_64
codesign --verify --deep --strict "$verify_dir/MyCursorPet.app"
rm -rf "$verify_dir"
trap - EXIT
