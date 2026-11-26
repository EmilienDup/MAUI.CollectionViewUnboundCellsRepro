#!/bin/zsh
# Builds, installs and runs the scenarios on an Android device or emulator, printing the [REPRO] lines (logcat).
#
# Usage: ./run-android.sh [stock|fix] [adb serial]
#   stock: stock MAUI (default)
#   fix:   DisconnectingCollectionViewHandler
# (items1 is an iOS handler: on Android it runs stock MAUI.)
# The device defaults to the first one listed by adb.
#
# Env: SCENARIOS=2,3 (indices, see Harness/Scenarios.cs)  IDLE=15,30 (re-checks after the run, in s)
#      CONFIG=Debug|Release  LOG=path  SKIP_BUILD=1
#
# The options are set as debug.cvcells.* system properties and stay set: launching the app by hand afterwards runs
# the same mode (auto-run is turned off when the script exits).
set -e
cd "${0:A:h}"
MODE=${1:-stock}
ADB="${ANDROID_HOME:-$HOME/Library/Android/sdk}/platform-tools/adb"
SERIAL=${2:-$("$ADB" devices | awk 'NR > 1 && $2 == "device" { print $1; exit }')}
CONFIG=${CONFIG:-Debug}
PKG=com.repro.collectionviewunboundcells
LOG=${LOG:-${TMPDIR:-/tmp}/cvcells-android-$MODE.log}

if [[ -z "$SKIP_BUILD" ]]; then
  # Embed the assemblies: with Debug fast deployment, a plain `adb install` gives an app that cannot start.
  dotnet build -f net11.0-android -c "$CONFIG" -p:EmbedAssembliesIntoApk=true -v q -nologo | grep -E " error |Build succeeded" | sort -u
  "$ADB" -s "$SERIAL" install -r "bin/$CONFIG/net11.0-android/$PKG-Signed.apk" > /dev/null 2>&1
fi

# The options are passed as system properties: MainApplication turns them into REPRO_* environment variables.
setprop() { "$ADB" -s "$SERIAL" shell setprop "debug.cvcells.$1" "'$2'"; }
setprop autorun 1; setprop mode "$MODE"; setprop scenarios "$SCENARIOS"; setprop idle "$IDLE"

"$ADB" -s "$SERIAL" shell am force-stop $PKG
"$ADB" -s "$SERIAL" logcat -c
"$ADB" -s "$SERIAL" shell monkey -p $PKG -c android.intent.category.LAUNCHER 1 > /dev/null 2>&1

: > "$LOG"
"$ADB" -s "$SERIAL" logcat -v raw -s DOTNET:I > "$LOG" 2>&1 &
LOGCAT=$!
# Stop logging, and don't auto-run on the next manual launch.
trap 'kill $LOGCAT 2>/dev/null; setprop autorun 0' EXIT
for i in {1..900}; do grep -qE '\[REPRO\] (DONE|ERROR)' "$LOG" && break; sleep 1; done
grep -o '\[REPRO\].*' "$LOG"
echo "device: $("$ADB" -s "$SERIAL" shell getprop ro.product.model) (Android $("$ADB" -s "$SERIAL" shell getprop ro.build.version.release)), app pid: $("$ADB" -s "$SERIAL" shell pidof $PKG)"
