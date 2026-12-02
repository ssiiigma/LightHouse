#!/usr/bin/env bash
# Measures the cold start time of the Lighthouse app.
# Usage: scripts/startup-time.sh [measured_runs=10] [warmup_runs=2]
# Metrics:
#   First frame - time until the first frame is drawn (TotalTime reported by `am start -W`)
#   UI ready    - time from process start until the welcome screen is displayed (log mark LH_UI_READY)
export PATH="$PATH:$HOME/Library/Android/sdk/platform-tools"
PKG=com.lighthouse.planner
RUNS=${1:-10}
WARMUP=${2:-2}
LIMIT_MS=5000

COMP=$(adb shell cmd package resolve-activity --brief "$PKG" | tail -1 | tr -d '\r')
[ -z "$COMP" ] && { echo "The app is not installed on the connected device."; exit 1; }

# Kills the process, starts the app from scratch and prints "<first_frame_ms> <ui_ready_ms>".
launch() {
  adb logcat -c
  adb shell am force-stop "$PKG"
  adb shell input keyevent KEYCODE_HOME
  sleep 2
  local frame ready
  frame=$(adb shell am start -W -n "$COMP" | tr -d '\r' | awk '/TotalTime/ {print $2}')
  sleep 6
  ready=$(adb logcat -d -s Lighthouse:I | tr -d '\r' | sed -n 's/.*LH_UI_READY screen=welcome ms=\([0-9]*\).*/\1/p' | head -1)
  echo "${frame:--} ${ready:--}"
}

stats() {
  grep -E '^[0-9]+$' | sort -n | awk '{a[NR]=$1; s+=$1} END {
    if (NR == 0) { print "no data"; exit }
    med = (NR % 2) ? a[(NR+1)/2] : (a[NR/2] + a[NR/2+1]) / 2
    printf "mean %.0f ms | median %.0f ms | min %d ms | max %d ms | n=%d\n", s/NR, med, a[1], a[NR], NR }'
}

echo "Device:    $(adb shell getprop ro.product.model | tr -d '\r') (Android $(adb shell getprop ro.build.version.release | tr -d '\r'))"
echo "Component: $COMP"
echo "Warm-up runs (discarded): $WARMUP; measured runs: $RUNS"

for i in $(seq 1 "$WARMUP"); do launch > /dev/null; echo "warm-up $i done"; done

frames=""; readies=""
printf '%-5s %-18s %-14s\n' "Run" "First frame, ms" "UI ready, ms"
for i in $(seq 1 "$RUNS"); do
  read -r f r <<< "$(launch)"
  printf '%-5s %-18s %-14s\n' "$i" "$f" "$r"
  frames="$frames$f"$'\n'; readies="$readies$r"$'\n'
done

echo
echo "First frame: $(printf '%s' "$frames" | stats)"
echo "UI ready:    $(printf '%s' "$readies" | stats)"

worst=$(printf '%s' "$frames" | grep -E '^[0-9]+$' | sort -n | tail -1)
if [ -n "$worst" ] && [ "$worst" -le "$LIMIT_MS" ]; then
  echo "Requirement (cold start <= ${LIMIT_MS} ms): PASSED (worst run: ${worst} ms)"
else
  echo "Requirement (cold start <= ${LIMIT_MS} ms): NOT CONFIRMED (worst run: ${worst:-no data} ms)"
fi
