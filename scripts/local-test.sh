#!/usr/bin/env bash
# Usage: ./scripts/local-test.sh [rid]   (default: osx-arm64)
set -euo pipefail

RID="${1:-osx-arm64}"
ARCHIVE="kavita-${RID}.tar.gz"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

cleanup() {
  cd "$ROOT/_output" 2>/dev/null || return 0
  rm -rf Kavita "$ARCHIVE"
}
trap cleanup EXIT

main() {
  BUILD_SERVER_RIDS="Stable=${RID}" kavita-releasetools run --config local-release.yml

  cd _output
  tar xvf "$ARCHIVE"
  cd Kavita
  if [[ "$(uname)" == "Darwin" ]]; then
    xattr -r -d com.apple.quarantine Kavita
  fi
  ./Kavita
}

main "$@"
exit
