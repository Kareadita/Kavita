#!/usr/bin/env bash
# Builds the UI and copies it into the kavita-test pod (kareadita namespace), replacing /kavita/wwwroot.
# Usage: ./scripts/deploy-ui-test.sh
set -euo pipefail

CONTEXT="menou"
NAMESPACE="kareadita"
APP_LABEL="app=kavita-test"
CONTAINER="kavita-test"
REMOTE_ROOT="/kavita/wwwroot"
CONFIG_ARGS="--configuration production"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WEB="$ROOT/UI/Web"

echo "==> Building UI (${CONFIG_ARGS:-dev})"
cd "$WEB"
npm run cache-locale
# shellcheck disable=SC2086
npx ng build $CONFIG_ARGS

DIST="$WEB/dist/browser"
[[ -f "$DIST/index.html" ]] || { echo "Build output not found at $DIST" >&2; exit 1; }

echo "==> Finding pod"
POD="$(kubectl --context "$CONTEXT" get pod -n "$NAMESPACE" -l "$APP_LABEL" --field-selector=status.phase=Running -o jsonpath='{.items[0].metadata.name}')"
[[ -n "$POD" ]] || { echo "No running pod with label $APP_LABEL in $NAMESPACE" >&2; exit 1; }
echo "    $POD"

echo "==> Clearing $REMOTE_ROOT"
# Remove the contents (not the dir itself) so it works regardless of mount/permissions on the folder
kubectl exec -n "$NAMESPACE" "$POD" -c "$CONTAINER" -- sh -c "rm -rf '$REMOTE_ROOT'/* '$REMOTE_ROOT'/.[!.]*"

echo "==> Copying build"
kubectl cp -n "$NAMESPACE" -c "$CONTAINER" "$DIST/." "$POD:$REMOTE_ROOT"

echo "==> Done. Hard refresh the page (cache) to pick up the new build."
