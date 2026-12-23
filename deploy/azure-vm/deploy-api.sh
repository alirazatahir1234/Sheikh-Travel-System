#!/usr/bin/env bash
# Build (or promote prebuilt) + deploy Sheikh Travel API on SheikhGo Azure VM (systemd).
# Safe to run from Azure Pipelines self-hosted agent or manually via SSH.
# Supports both Production (defaults) and Staging (via APP_ROOT / SERVICE_NAME / HEALTH_URL).
# Automatically rolls back the `current` symlink if post-deploy health checks fail.
# Does NOT touch Traccar, SQL Server, or Docker containers.
set -euo pipefail

APP_ROOT="${APP_ROOT:-/opt/sheikhgo-api}"
SRC_DIR="${SRC_DIR:-$APP_ROOT/src}"
RELEASES_DIR="$APP_ROOT/releases"
SERVICE_NAME="${SERVICE_NAME:-sheikhgo-api}"
DEPLOY_ENV="${DEPLOY_ENV:-production}"
HEALTH_URL="${HEALTH_URL:-http://127.0.0.1:5082/health}"
BRANCH="${DEPLOY_BRANCH:-main}"
KEEP_RELEASES="${KEEP_RELEASES:-5}"
PREBUILT_DIR="${PREBUILT_DIR:-}"
RELEASE_SHA="${RELEASE_SHA:-${BUILD_SOURCEVERSION:-unknown}}"
RELEASE_BUILD_ID="${RELEASE_BUILD_ID:-${BUILD_BUILDNUMBER:-manual}}"

if [[ "$(id -u)" -eq 0 ]]; then
  echo "Do not run as root; run as azureuser (systemd User=azureuser)." >&2
  exit 1
fi

mkdir -p "$RELEASES_DIR"
PREV_TARGET="$(readlink -f "$APP_ROOT/current" 2>/dev/null || true)"

echo "==> Deploying SheikhGo API (env=$DEPLOY_ENV service=$SERVICE_NAME branch=$BRANCH sha=$RELEASE_SHA)"

STAMP="$(date -u +%Y%m%d%H%M%S)"
OUT="$RELEASES_DIR/$STAMP"
mkdir -p "$OUT"

if [[ -n "$PREBUILT_DIR" && -f "$PREBUILT_DIR/SheikhTravelSystem.API.dll" ]]; then
  echo "==> Promoting immutable prebuilt artifact: $PREBUILT_DIR -> $OUT"
  cp -a "$PREBUILT_DIR/." "$OUT/"
else
  if [[ -n "${BUILD_SOURCESDIRECTORY:-}" && -d "${BUILD_SOURCESDIRECTORY}/Backend" ]]; then
    SRC_DIR="$BUILD_SOURCESDIRECTORY"
    echo "==> Using pipeline checkout: $SRC_DIR"
  elif [[ -d "$SRC_DIR/.git" ]]; then
    cd "$SRC_DIR"
    echo "==> git fetch/reset $BRANCH"
    git fetch --depth 1 origin "$BRANCH"
    git checkout -B "$BRANCH" "origin/$BRANCH"
  else
    echo "Missing git clone at $SRC_DIR (and PREBUILT_DIR not set)" >&2
    exit 1
  fi

  cd "$SRC_DIR/Backend/SheikhTravelSystem.API"
  echo "==> dotnet publish -> $OUT"
  dotnet publish SheikhTravelSystem.API.csproj -c Release -r linux-x64 --self-contained false -o "$OUT"
fi

test -f "$OUT/SheikhTravelSystem.API.dll"

# Write immutable release audit metadata
cat > "$OUT/release.json" <<EOF
{"stamp":"${STAMP}","env":"${DEPLOY_ENV}","service":"${SERVICE_NAME}","sha":"${RELEASE_SHA}","build":"${RELEASE_BUILD_ID}","deployedAtUtc":"$(date -u +%Y-%m-%dT%H:%M:%SZ)"}
EOF

ln -sfn "$OUT" "$APP_ROOT/current"
echo "==> current -> $OUT (previous: ${PREV_TARGET:-none})"

echo "==> systemctl restart $SERVICE_NAME"
sudo systemctl restart "$SERVICE_NAME"
sudo systemctl is-active "$SERVICE_NAME"

HTTP=""; BODY=""
health_ok() {
  # Accept legacy plain "Healthy" or JSON {"status":"Healthy",...}.
  [[ "$HTTP" == "200" ]] || return 1
  [[ "$BODY" == "Healthy" ]] && return 0
  echo "$BODY" | grep -Eqi '"status"[[:space:]]*:[[:space:]]*"Healthy"'
}

for i in 1 2 3 4 5 6 7 8 9 10; do
  sleep 3
  HTTP="$(curl -s -m 20 -o /tmp/sheikhgo-health-${SERVICE_NAME}.txt -w '%{http_code}' "$HEALTH_URL" || true)"
  BODY="$(cat /tmp/sheikhgo-health-${SERVICE_NAME}.txt 2>/dev/null || true)"
  echo "==> ${HEALTH_URL} try=$i => HTTP $HTTP body=$BODY"
  if health_ok; then
    break
  fi
done

if ! health_ok; then
  echo "ERROR: Health check failed for $SERVICE_NAME ($OUT)." >&2
  sudo journalctl -u "$SERVICE_NAME" -n 40 --no-pager || true

  if [[ -n "$PREV_TARGET" && -f "$PREV_TARGET/SheikhTravelSystem.API.dll" ]]; then
    echo "==> AUTO-ROLLBACK: reverting $APP_ROOT/current -> $PREV_TARGET" >&2
    ln -sfn "$PREV_TARGET" "$APP_ROOT/current"
    sudo systemctl restart "$SERVICE_NAME" || true
    sleep 3
    ROLLBACK_HTTP="$(curl -s -m 15 -o /dev/null -w '%{http_code}' "$HEALTH_URL" || true)"
    echo "==> AUTO-ROLLBACK health status: HTTP $ROLLBACK_HTTP" >&2
  fi
  exit 1
fi

# Prune old releases ONLY after health check passes
cd "$RELEASES_DIR"
ls -1dt */ 2>/dev/null | tail -n +"$((KEEP_RELEASES + 1))" | xargs -r rm -rf

echo "==> Deploy OK (${DEPLOY_ENV} / ${SERVICE_NAME} -> ${STAMP})"
free -h | head -3
