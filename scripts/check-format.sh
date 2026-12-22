#!/usr/bin/env bash
# Check that the C# code of TS4Tools.sln matches .editorconfig (whitespace, code style, analyzers).
# CI runs this script, so a pull request with a formatting problem fails.
#
# Usage: scripts/check-format.sh [--fix] [--no-restore]
#   (no option)    only check: print each problem with its file and line, change nothing
#   --fix          rewrite the files that have problems
#   --no-restore   skip the package restore (use it after `dotnet restore`)
#
# Exit codes: 0 no problems (or --fix finished), 1 problems found, 2 usage error.
# The script skips every file that .gitignore excludes. legacy_references/ is not in the solution, so the
# script never reads or changes it.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"

usage() {
  echo "usage: scripts/check-format.sh [--fix] [--no-restore]" >&2
}

fix=0
options=()
for arg in "$@"; do
  case "$arg" in
    --fix) fix=1 ;;
    --no-restore) options+=(--no-restore) ;;
    -h|--help) usage; exit 0 ;;
    *) echo "error: unknown option: $arg" >&2; usage; exit 2 ;;
  esac
done

# A project takes every .cs file below its folder, also one that .gitignore excludes (a scratch file, a
# generated report). Git never commits such a file, so the script skips it. Git lists an ignored folder as one
# path, so the list stays short.
if git -C "$repo" rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  mapfile -t ignored < <(git -C "$repo" ls-files --others --ignored --exclude-standard --directory)
  if [[ ${#ignored[@]} -gt 0 ]]; then
    options+=(--exclude "${ignored[@]}")
  fi
fi

if [[ $fix -eq 1 ]]; then
  dotnet format "$repo/TS4Tools.sln" "${options[@]}"
  exit 0
fi

status=0
dotnet format "$repo/TS4Tools.sln" --verify-no-changes "${options[@]}" || status=$?
if [[ $status -ne 0 ]]; then
  echo "error: formatting problems found. To fix them, run: scripts/check-format.sh --fix" >&2
  exit 1
fi
echo "Formatting is correct." >&2
