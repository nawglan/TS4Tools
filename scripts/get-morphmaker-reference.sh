#!/usr/bin/env bash
# Put the read-only TS4 MorphMaker reference in legacy_references/TS4MorphMaker/, at the pinned commit.
#
# Usage: scripts/get-morphmaker-reference.sh [--source <git URL or path>] [--force]
#   (no option)   clone https://github.com/CmarNYC-Tools/TS4MorphMaker.git
#   --source      clone from another place, for example a local checkout (no network needed)
#   --force       replace a folder that holds another commit, or the pinned commit with changed files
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

# CDPATH is emptied for each cd: with it set, cd can go to a folder of the same name below one of its entries, and
# it then prints that path, so the value would hold another folder, two times.
repo="$(CDPATH= cd -- "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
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
  source_url="$(CDPATH= cd -- "$source_url" && pwd)"
fi

if [[ -e "$target" ]]; then
  # The folder is good only if it is a checkout of its own, at the pinned commit, with no changed, deleted or added
  # file. A port cites the file and the lines of the reference, so a changed file gives wrong citations. A folder
  # with no .git of its own is not asked: git would answer for the TS4Tools repository above it.
  current=""
  changes=""
  if [[ -e "$target/.git" ]]; then
    current="$(git -C "$target" rev-parse HEAD 2>/dev/null || true)"
    changes="$(git -C "$target" status --porcelain 2>/dev/null || echo "git status failed")"
  fi
  if [[ "$current" == "$pinned" && -z "$changes" ]]; then
    echo "legacy_references/TS4MorphMaker already holds the pinned commit $pinned"
    exit 0
  fi
  if [[ $force -eq 0 ]]; then
    if [[ "$current" == "$pinned" ]]; then
      echo "error: legacy_references/TS4MorphMaker holds the pinned commit $pinned, but its files differ from it:" >&2
      printf '%s\n' "$changes" | head -n 10 | sed 's/^/         /' >&2
      echo "       Give --force to replace the folder. The reference must not be modified." >&2
    else
      echo "error: legacy_references/TS4MorphMaker exists and does not hold the pinned commit $pinned" >&2
      echo "       (it holds: ${current:-no git commit}). Give --force to replace it." >&2
    fi
    exit 1
  fi
fi

# Build the new checkout in a temporary folder. The existing folder stays as it is until the new checkout holds the
# pinned commit, so a failed fetch loses nothing.
mkdir -p "$repo/legacy_references"
work="$(mktemp -d "$repo/legacy_references/.TS4MorphMaker.tmp-XXXXXXXX")"
old=""
cleanup() {
  rm -rf -- "$work"
  # The old folder was moved aside but the new one is not in place: put the old one back.
  if [[ -n "$old" && -e "$old" && ! -e "$target" ]]; then
    mv -- "$old" "$target"
  fi
}
trap cleanup EXIT

fail() {
  echo "error: $1 (source: $source_url, pinned commit: $pinned)" >&2
  exit 1
}

git -C "$work" init --quiet || fail "git init failed"
git -C "$work" remote add origin "$source_url" || fail "git remote add failed"
# A sparse checkout with patterns (not cone mode): everything, except the files that are never copied.
git -C "$work" sparse-checkout set --no-cone '/*' '!*.pfx' '!*.dll' '!bin/' '!obj/' \
  || fail "git sparse-checkout set --no-cone failed (this git may be too old for the option --no-cone)"
git -C "$work" fetch --quiet --depth 1 origin "$pinned" || fail "could not fetch the pinned commit"
git -C "$work" checkout --quiet --detach FETCH_HEAD || fail "could not check out the pinned commit"

got="$(git -C "$work" rev-parse HEAD)" || fail "could not read the commit of the new checkout"
if [[ "$got" != "$pinned" ]]; then
  fail "the fetch gave commit $got, not the pinned commit"
fi

# Replace the old folder: move it aside, move the new one in, then delete the old one.
if [[ -e "$target" ]]; then
  old="$(mktemp -d "$repo/legacy_references/.TS4MorphMaker.old-XXXXXXXX")"
  rmdir -- "$old"
  mv -- "$target" "$old" || fail "could not move the old folder aside"
fi
mv -- "$work" "$target" || fail "could not move the new checkout into place"
if [[ -n "$old" ]]; then
  rm -rf -- "$old"
  old=""
fi
trap - EXIT
echo "legacy_references/TS4MorphMaker now holds the pinned commit $pinned (no *.pfx, *.dll, bin/ or obj/)"
