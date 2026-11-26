#!/bin/zsh
# Builds, installs and runs the scenarios on an iOS simulator, printing the [REPRO] lines.
#
# Usage: ./run-ios.sh [stock|items1|fix] [simulator udid]
#   stock:  stock MAUI, CollectionViewHandler2 (default)
#   items1: the legacy CollectionViewHandler (Items)
#   fix:    DisconnectingCollectionViewHandler
# The simulator defaults to the first booted one.
#
# Env: SCENARIOS=2,3 (indices, see Harness/Scenarios.cs)  IDLE=10,30 (re-checks after the run, in s)
#      CONFIG=Debug|Release  LOG=path  SKIP_BUILD=1
set -e
cd "${0:A:h}"
MODE=${1:-stock}
UDID=${2:-$(xcrun simctl list devices booted | grep -oE '[0-9A-F-]{36}' | head -1)}
CONFIG=${CONFIG:-Debug}
BUNDLE=com.repro.collectionviewunboundcells
LOG=${LOG:-${TMPDIR:-/tmp}/cvcells-ios-$MODE.log}

if [[ -z "$SKIP_BUILD" ]]; then
  dotnet build -f net11.0-ios -r iossimulator-arm64 -c "$CONFIG" -v q -nologo | grep -E " error |Build succeeded" | sort -u
  xcrun simctl install "$UDID" "bin/$CONFIG/net11.0-ios/iossimulator-arm64/CollectionViewUnboundCellsRepro.app"
fi

: > "$LOG"
SIMCTL_CHILD_REPRO_AUTORUN=1 SIMCTL_CHILD_REPRO_MODE=$MODE SIMCTL_CHILD_REPRO_SCENARIOS=$SCENARIOS SIMCTL_CHILD_REPRO_IDLE=$IDLE \
  xcrun simctl launch --console-pty --terminate-running-process "$UDID" "$BUNDLE" > "$LOG" 2>&1 &
for i in {1..900}; do grep -qE '\[REPRO\] (DONE|ERROR)' "$LOG" && break; sleep 1; done
grep -o '\[REPRO\].*' "$LOG"
