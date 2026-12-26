#!/usr/bin/env bash
set -euo pipefail

# MyCursorPet macOS build & app-bundle packager
# Usage:
#   ./build.sh                 # Universal (arm64 + x86_64) Release .app + .zip + --logictest
#   ./build.sh --native        # Fast native-arch Release build
#   ./build.sh --skip-tests    # Skip running --logictest before packaging

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"
SKINS_SRC="${REPO_ROOT}/skins"
TESTS_JSON="${REPO_ROOT}/packages/core-spec/state-machine.tests.json"

BUILD_MODE="universal"
RUN_TESTS="true"

for arg in "$@"; do
  case "$arg" in
    --universal)
      BUILD_MODE="universal"
      ;;
    --native)
      BUILD_MODE="native"
      ;;
    --skip-tests)
      RUN_TESTS="false"
      ;;
    -h|--help)
      echo "Usage: ./build.sh [--universal | --native] [--skip-tests]"
      exit 0
      ;;
    *)
      echo "Unknown option: $arg" >&2
      exit 1
      ;;
  esac
done

cd "${SCRIPT_DIR}"

echo "[MyCursorPet macOS] Building (${BUILD_MODE} release)..."
if [[ "${BUILD_MODE}" == "universal" ]]; then
  swift build -c release --arch arm64 --arch x86_64
  BINARY_PATH="${SCRIPT_DIR}/.build/apple/Products/Release/MyCursorPet"
  if [[ ! -x "${BINARY_PATH}" ]]; then
    BIN_DIR="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"
    BINARY_PATH="${BIN_DIR}/MyCursorPet"
  fi
else
  swift build -c release
  BIN_DIR="$(swift build -c release --show-bin-path)"
  BINARY_PATH="${BIN_DIR}/MyCursorPet"
fi

if [[ ! -x "${BINARY_PATH}" ]]; then
  echo "ERROR: Built executable not found at ${BINARY_PATH}" >&2
  exit 1
fi

echo "[MyCursorPet macOS] Binary info:"
file "${BINARY_PATH}"
if command -v lipo >/dev/null 2>&1; then
  lipo -info "${BINARY_PATH}" || true
fi

if [[ "${RUN_TESTS}" == "true" ]]; then
  echo "[MyCursorPet macOS] Running Golden Test Vectors (--logictest)..."
  "${BINARY_PATH}" --logictest "${TESTS_JSON}"
fi

BUILD_OUT="${SCRIPT_DIR}/build"
APP_BUNDLE="${BUILD_OUT}/MyCursorPet.app"
ZIP_OUT="${BUILD_OUT}/MyCursorPet-macOS.zip"

rm -rf "${APP_BUNDLE}" "${ZIP_OUT}"
mkdir -p "${APP_BUNDLE}/Contents/MacOS"
mkdir -p "${APP_BUNDLE}/Contents/Resources/skins"

cp "${BINARY_PATH}" "${APP_BUNDLE}/Contents/MacOS/MyCursorPet"
chmod +x "${APP_BUNDLE}/Contents/MacOS/MyCursorPet"
cp "${SCRIPT_DIR}/Info.plist" "${APP_BUNDLE}/Contents/Info.plist"

# Bundle unified brand app icon (.icns) and menu bar icons
if [[ -f "${SCRIPT_DIR}/Resources/AppIcon.icns" ]]; then
  cp "${SCRIPT_DIR}/Resources/AppIcon.icns" "${APP_BUNDLE}/Contents/Resources/AppIcon.icns"
fi
if [[ -f "${SCRIPT_DIR}/Resources/brand-icon.png" ]]; then
  cp "${SCRIPT_DIR}/Resources/brand-icon.png" "${APP_BUNDLE}/Contents/Resources/brand-icon.png"
fi
if [[ -f "${SCRIPT_DIR}/Resources/brand-icon-20.png" ]]; then
  cp "${SCRIPT_DIR}/Resources/brand-icon-20.png" "${APP_BUNDLE}/Contents/Resources/brand-icon-20.png"
fi

# Bundle strictly runtime skin assets (exclude raw/, processed/, qc_*, contact sheets, *.petpack)
if [[ -d "${SKINS_SRC}" ]]; then
  for skin_dir in "${SKINS_SRC}"/*; do
    [[ -d "${skin_dir}" ]] || continue
    [[ -f "${skin_dir}/manifest.json" ]] || continue
    skin_name="$(basename "${skin_dir}")"
    dest="${APP_BUNDLE}/Contents/Resources/skins/${skin_name}"
    mkdir -p "${dest}"
    cp "${skin_dir}/manifest.json" "${dest}/manifest.json"
    for sub in atlas rig props sounds; do
      if [[ -d "${skin_dir}/${sub}" ]]; then
        cp -R "${skin_dir}/${sub}" "${dest}/${sub}"
      fi
    done
    # Copy only preview/avatar.png (exclude all17_contact_sheet.png, qc_*, qc_samples/, *.petpack)
    if [[ -f "${skin_dir}/preview/avatar.png" ]]; then
      mkdir -p "${dest}/preview"
      cp "${skin_dir}/preview/avatar.png" "${dest}/preview/avatar.png"
    fi
    rm -f "${dest}/atlas/phase0_"* 2>/dev/null || true
    echo "  + Bundled runtime skin: ${skin_name}"
  done
fi

cp -R "${SCRIPT_DIR}/Resources/pointers" "${APP_BUNDLE}/Contents/Resources/pointers"

# Ad-hoc sign so Apple Silicon (arm64) executes cleanly without linker signature errors
if command -v codesign >/dev/null 2>&1; then
  echo "[MyCursorPet macOS] Ad-hoc signing MyCursorPet.app..."
  codesign --force --deep --sign - "${APP_BUNDLE}"
fi

# Verify packaged app binary itself passes --logictest
if [[ "${RUN_TESTS}" == "true" ]]; then
  echo "[MyCursorPet macOS] Verifying packaged bundle binary (--logictest)..."
  "${APP_BUNDLE}/Contents/MacOS/MyCursorPet" --logictest "${TESTS_JSON}"
fi

echo "[MyCursorPet macOS] Packaging ${ZIP_OUT}..."
if command -v ditto >/dev/null 2>&1; then
  ditto -c -k --sequesterRsrc --keepParent "${APP_BUNDLE}" "${ZIP_OUT}"
else
  (cd "${BUILD_OUT}" && zip -rq "MyCursorPet-macOS.zip" "MyCursorPet.app")
fi

echo "[MyCursorPet macOS] Done:"
echo "  • App bundle: ${APP_BUNDLE}"
echo "  • Archive:    ${ZIP_OUT}"
