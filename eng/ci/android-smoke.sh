#!/usr/bin/env bash
# Runs the Android smoke host on the connected emulator or device (T02.05.04, FR-PLT-015).
#
#   bash eng/ci/android-smoke.sh <apk> <log>
#
# Installs the APK, starts its activity and copies what the app logs (tag "PowerSharp", see tests/PowerSharp.Smoke.Android) into <log> until the scenario
# is done, the app is gone, or SMOKE_TIMEOUT seconds are over (300). eng/ci/smoke-report.sh then says whether it passed. An app that
# died leaves its reason in <log>.device.
set -euo pipefail
if [ $# -ne 2 ]; then
  echo "usage: android-smoke.sh <apk> <log>" >&2
  exit 2
fi
apk="$1"
log="$2"
package="org.powersharp.smoke"
adb="${ADB:-${ANDROID_HOME:+$ANDROID_HOME/platform-tools/}adb}"

mkdir -p "$(dirname "$log")"
: > "$log"
"$adb" install -r "$apk"
"$adb" logcat -c
"$adb" shell am start -W -n "$package/$package.MainActivity"

deadline=$((SECONDS + ${SMOKE_TIMEOUT:-300}))
missing=0
while true; do
  "$adb" logcat -d -v raw -s PowerSharp:I > "$log"
  if grep -q '^SMOKE DONE ' "$log"; then break; fi
  # Twice in a row: the last lines may come after the process has ended.
  if "$adb" shell pidof "$package" > /dev/null; then missing=0; else missing=$((missing + 1)); fi
  if [ "$missing" -ge 2 ]; then
    echo "The app is not running any more."
    break
  fi
  if [ "$SECONDS" -ge "$deadline" ]; then
    echo "The scenario was not done after ${SMOKE_TIMEOUT:-300} s."
    break
  fi
  sleep "${SMOKE_POLL:-2}"
done

"$adb" logcat -d -v time '*:W' > "$log.device" || true
"$adb" shell am force-stop "$package" || true
