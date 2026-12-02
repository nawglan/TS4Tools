#!/usr/bin/env bash
# Scan a Sims 4 game folder with `ts4tools scan` and write the wrapper coverage report:
#   docs/unsupported-resources.md      (committed)
#   artifacts/unsupported-resources.json (gitignored)
#
# Usage: scripts/scan-unsupported.sh [game-folder] [extra scan options...]
#   game-folder defaults to "/mnt/ai/SteamLibrary/steamapps/common/The Sims 4"
#   game-folder is the folder that holds Data/ and Delta/:
#     Linux, Steam:  <SteamLibrary>/steamapps/common/The Sims 4 (the packs are subfolders)
#     macOS, EA app: "/Applications/EA Games/The Sims 4.app/Contents"; the packs are in
#                    "/Applications/EA Games/The Sims 4 Packs", which the script adds to the scan itself
#   extra options are passed to `ts4tools scan` (default: --roundtrip)
#
# The game folder is only read. Package paths in the report are relative to it.
# The report starts with an "Installs checked" table, one row per system (Linux, macOS, Windows): this run
# replaces the row of its own system and keeps the others (scripts/installs_table.py).
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
game="${1:-/mnt/ai/SteamLibrary/steamapps/common/The Sims 4}"
shift || true
if [[ $# -eq 0 ]]; then
  set -- --roundtrip
fi

if [[ ! -d "$game" ]]; then
  echo "error: game folder not found: $game" >&2
  exit 2
fi

cli="$repo/src/TS4Tools.Cli/bin/Release/net10.0/ts4tools.dll"
# Build in Release if the CLI is missing or any source is newer than it.
if [[ ! -f "$cli" ]] || [[ -n "$(find "$repo/src" -name '*.cs' -newer "$cli" -print -quit)" ]]; then
  echo "Building ts4tools (Release)..." >&2
  dotnet build "$repo/src/TS4Tools.Cli/TS4Tools.Cli.csproj" -c Release --nologo -v quiet >&2
fi

# macOS keeps the packs next to the app, not inside the game folder.
roots=("$game")
game_abs="$(cd "$game" && pwd)"
if [[ "$game_abs" == *.app/Contents ]]; then
  app="$(dirname "$game_abs")"
  packs="$(dirname "$app")/$(basename "$app" .app) Packs"
  if [[ -d "$packs" ]]; then
    roots+=("$packs")
  fi
fi

mkdir -p "$repo/artifacts" "$repo/docs"
doc="$repo/docs/unsupported-resources.md"
json="$repo/artifacts/unsupported-resources.json"
previous="$(mktemp)"
trap 'rm -f "$previous"' EXIT
if [[ -f "$doc" ]]; then
  cp "$doc" "$previous"
fi

status=0
dotnet "$cli" scan "${roots[@]}" "$@" --markdown "$doc" --json "$json" || status=$?

# Exit code 1 only means "problems were found", which is the expected result of a coverage scan.
if [[ $status -gt 1 ]]; then
  exit "$status"
fi
python3 "$repo/scripts/installs_table.py" --doc "$doc" --json "$json" --game-dir "$game" --previous "$previous"
echo "Wrote docs/unsupported-resources.md and artifacts/unsupported-resources.json" >&2
