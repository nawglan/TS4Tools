#!/usr/bin/env bash
# Put the read-only TS4 MorphMaker reference in legacy_references/TS4MorphMaker/, at the pinned commit.
#
# Usage: scripts/get-morphmaker-reference.sh [--source <git URL or path>] [--force]
#   (no option)   clone https://github.com/CmarNYC-Tools/TS4MorphMaker.git
#   --source      clone from another place, for example a local checkout (no network needed)
#   --force       replace a folder that holds another commit
#
# Exit codes: 0 the folder holds the pinned commit, 1 failure, 2 usage error.
#
# The folder is git-ignored (legacy_references/ in .gitignore), like legacy_references/Sims4Tools/. Never git add it.
# The checkout leaves out the files that TS4Tools never copies or ships (docs/licensing.md, "TS4 MorphMaker"):
# the signing key (*.pfx), the native DLLs (*.dll) and the folders bin/ and obj/. Git keeps them out with a sparse
# checkout, so `git status` in the folder stays clean and `git rev-parse HEAD` shows the pinned commit.
set -euo pipefail

# The pinned commit: upstream head on 2025-09-06 ("Add fairy occult type"). Change it only together with the
# commit named in AGENTS.md and docs/licensing.md.
pinned=a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3
source_url=https://github.com/CmarNYC-Tools/TS4MorphMaker.git

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
target="$repo/legacy_references/TS4MorphMaker"

usage() {
  echo "usage: scripts/get-morphmaker-reference.sh [--source <git URL or path>] [--force]" >&2
}

force=0
while [[ $# -gt 0 ]]; do
  case "$1" in
    --source)
      [[ $# -ge 2 ]] || { echo "error: --source needs a value" >&2; usage; exit 2; }
      source_url="$2"
      shift 2
      ;;
    --force) force=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "error: unknown option: $1" >&2; usage; exit 2 ;;
  esac
done

# A local path must be absolute for git, because the clone runs in the target folder.
if [[ -d "$source_url" ]]; then
  source_url="$(cd "$source_url" && pwd)"
fi

if [[ -e "$target" ]]; then
  current="$(git -C "$target" rev-parse HEAD 2>/dev/null || true)"
  if [[ "$current" == "$pinned" ]]; then
    echo "legacy_references/TS4MorphMaker already holds the pinned commit $pinned"
    exit 0
  fi
  if [[ $force -eq 0 ]]; then
    echo "error: legacy_references/TS4MorphMaker exists and does not hold the pinned commit $pinned" >&2
    echo "       (it holds: ${current:-no git commit}). Give --force to replace it." >&2
    exit 1
  fi
  rm -rf -- "$target"
fi

mkdir -p "$repo/legacy_references"
work="$(mktemp -d "$repo/legacy_references/.TS4MorphMaker.tmp-XXXXXXXX")"
trap 'rm -rf -- "$work"' EXIT

git -C "$work" init --quiet
git -C "$work" remote add origin "$source_url"
# A sparse checkout with patterns (not cone mode): everything, except the files that are never copied.
git -C "$work" sparse-checkout set --no-cone '/*' '!*.pfx' '!*.dll' '!bin/' '!obj/'
git -C "$work" fetch --quiet --depth 1 origin "$pinned"
git -C "$work" checkout --quiet --detach FETCH_HEAD

got="$(git -C "$work" rev-parse HEAD)"
if [[ "$got" != "$pinned" ]]; then
  echo "error: the fetch gave commit $got, not the pinned commit $pinned" >&2
  exit 1
fi

mv -- "$work" "$target"
trap - EXIT
echo "legacy_references/TS4MorphMaker now holds the pinned commit $pinned (no *.pfx, *.dll, bin/ or obj/)"
