#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CONFIGURATION=Release
CHECK=0
for arg in "$@"; do
  case "$arg" in
    Debug|Release) CONFIGURATION="$arg" ;;
    --check) CHECK=1 ;;
    -h|--help) echo "Usage: $(basename "$0") [Debug|Release] [--check]"; exit 0 ;;
    *) echo "Usage: $(basename "$0") [Debug|Release] [--check]" >&2; exit 2 ;;
  esac
done

for tool in dotnet powershell.exe wslpath python3; do
  command -v "$tool" >/dev/null 2>&1 || { echo "Missing required tool: $tool" >&2; exit 1; }
done
PLUGIN_ID="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["id"])' "$ROOT/plugin.json")"
ENTRY_ASSEMBLY="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["entryAssembly"])' "$ROOT/plugin.json")"
PROJECT="$(find "$ROOT" -maxdepth 1 -name '*.csproj' -print -quit)"
[ -n "$PROJECT" ] || { echo "Plugin project file not found." >&2; exit 1; }

dotnet build "$PROJECT" -c "$CONFIGURATION" --nologo
if [ "$CHECK" -eq 1 ]; then
  SMOKE="$(find "$ROOT/tests" -name '*Smoke.csproj' -print -quit)"
  [ -n "$SMOKE" ] || { echo "Smoke project not found." >&2; exit 1; }
  dotnet run --project "$SMOKE" -c "$CONFIGURATION"
fi

BUILD="$ROOT/bin/$CONFIGURATION"
[ -f "$BUILD/$ENTRY_ASSEMBLY" ] || { echo "Build output missing: $BUILD/$ENTRY_ASSEMBLY" >&2; exit 1; }
USERPROFILE_WIN="$(powershell.exe -NoProfile -Command '[Environment]::GetFolderPath("UserProfile")' | tr -d '\r')"
[ -n "$USERPROFILE_WIN" ] || { echo "Could not resolve Windows UserProfile path." >&2; exit 1; }
DEST="$(wslpath -u "$USERPROFILE_WIN")/.config/LoupixDeck/plugins/$PLUGIN_ID"

# The running app locks the plugin DLL. Quit it only now that the build is good, and start it again whatever happens.
APP="$(powershell.exe -NoProfile -Command '(Get-Process -Name LoupixDeck -ErrorAction SilentlyContinue | Select-Object -First 1).Path' | tr -d '\r' || true)"
app_running() {
  powershell.exe -NoProfile -Command 'if (Get-Process -Name LoupixDeck -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }' >/dev/null 2>&1
}
start_app() {
  echo "Starting LoupixDeck..."
  LOUPIXDECK_APP="$APP" WSLENV="${WSLENV:+$WSLENV:}LOUPIXDECK_APP" powershell.exe -NoProfile -Command \
    'Start-Process -FilePath $env:LOUPIXDECK_APP -WorkingDirectory (Split-Path $env:LOUPIXDECK_APP)' ||
    echo "Could not start LoupixDeck. Start it yourself." >&2
}
if app_running; then
  [ -n "$APP" ] || { echo "Could not find where LoupixDeck runs from. Close it, then rerun." >&2; exit 1; }
  echo "Closing LoupixDeck..."
  timeout 10 "$(wslpath -u "$APP")" quit >/dev/null 2>&1 || true
  for _ in $(seq 20); do app_running || break; sleep 0.5; done
  # Never killed: that could lose settings it has not saved yet.
  if app_running; then echo "LoupixDeck did not close. Close it, then rerun." >&2; exit 1; fi
  trap start_app EXIT
fi

mkdir -p "$DEST"
find "$BUILD" -mindepth 1 -maxdepth 1 ! -name 'LoupixDeck.PluginSdk.*' -exec cp -r -- {} "$DEST/" \;
cp "$ROOT/plugin.json" "$DEST/plugin.json"
[ -f "$DEST/$ENTRY_ASSEMBLY" ] && [ -f "$DEST/plugin.json" ] || { echo "Deploy verification failed in $DEST." >&2; exit 1; }
echo "Deployed $PLUGIN_ID ($CONFIGURATION)."
