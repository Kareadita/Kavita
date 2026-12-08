set -euo pipefail

CONFIG="local-release.yml"

if [[ $# -gt 1 ]]; then
  echo "Usage: $0 [rid]" >&2
  exit 1
fi

if [[ $# -eq 1 ]]; then
  BUILD_SERVER_RIDS="Stable=$1" kavita-releasetools run --config "$CONFIG"
else
  kavita-releasetools run --config "$CONFIG"
fi
