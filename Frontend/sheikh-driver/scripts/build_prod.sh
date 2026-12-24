#!/usr/bin/env bash
# Production / UAT release builds for SheikhGo Tracking.
# Usage:
#   ./scripts/build_prod.sh android
#   ./scripts/build_prod.sh ios
#   ./scripts/build_prod.sh apk
#   ./scripts/build_prod.sh android uat
# Optional overrides:
#   API_BASE_URL=https://... HUB_URL=https://.../hubs ./scripts/build_prod.sh apk
# Public release values (legal links and contact shown inside the app):
#   PRIVACY_URL=https://www.sheikhgo.com/privacy-policy \
#   TERMS_URL=https://www.sheikhgo.com/terms-and-conditions \
#   SUPPORT_EMAIL=info@sheikhgo.com PRIVACY_EMAIL=info@sheikhgo.com \
#   ./scripts/build_prod.sh android
#
# Required for maps (Android native SDK key):
#   android/maps.properties  OR  GOOGLE_MAPS_API_KEY / GOOGLE_MAPS_KEY env
# Optional for FCM/Crashlytics:
#   android/app/google-services.json  (see android/app/GOOGLE_SERVICES.md)
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

TARGET="${1:-android}"
ENV_NAME="${2:-prod}"

# Stable Azure HTTPS (Caddy / sslip.io) — same as ERP environment.prod.ts.
# Do NOT default to:
# - retired Railway / stale *.trycloudflare.com (NXDOMAIN when tunnel dies)
# - cleartext http://20.174.1.230:5082 (carriers often 302-hijack cleartext
#   on mobile data; Wi‑Fi may still work — see cellular login 302 incident)
DEFAULT_PROD_API='https://20-174-1-230.sslip.io/api'
API_BASE_URL="${API_BASE_URL:-$DEFAULT_PROD_API}"
case "$API_BASE_URL" in
  *railway.app*|*trycloudflare.com*)
    echo "ERROR: Refusing retired/stale API host: $API_BASE_URL"
    echo "  Use: $DEFAULT_PROD_API (or a live named tunnel / api.sheikhgo.com)"
    exit 1
    ;;
esac
# Refuse cleartext prod overrides (cellular hijack → HTTP 302 on login).
if [[ "$API_BASE_URL" == http://* ]]; then
  echo "ERROR: Refusing cleartext API_BASE_URL for release builds: $API_BASE_URL"
  echo "  Carriers often rewrite/block cleartext HTTP → 302. Use HTTPS:"
  echo "  $DEFAULT_PROD_API"
  exit 1
fi

# Native Maps key → Gradle manifest placeholder (android/maps.properties).
# Dart Directions/ETA key → --dart-define=GOOGLE_MAPS_KEY.
GOOGLE_MAPS_KEY="${GOOGLE_MAPS_KEY:-${GOOGLE_MAPS_API_KEY:-}}"
if [[ -z "$GOOGLE_MAPS_KEY" && -f android/maps.properties ]]; then
  GOOGLE_MAPS_KEY="$(grep -E '^GOOGLE_MAPS_API_KEY=' android/maps.properties | cut -d= -f2- | tr -d '\r' || true)"
fi
if [[ -z "$GOOGLE_MAPS_KEY" && -f android/local.properties ]]; then
  GOOGLE_MAPS_KEY="$(grep -E '^GOOGLE_MAPS_API_KEY=' android/local.properties | cut -d= -f2- | tr -d '\r' || true)"
fi

# Geoapify key for the geofence place search (env or android/maps.properties).
GEOAPIFY_KEY="${GEOAPIFY_KEY:-}"
if [[ -z "$GEOAPIFY_KEY" && -f android/maps.properties ]]; then
  GEOAPIFY_KEY="$(grep -E '^GEOAPIFY_KEY=' android/maps.properties | cut -d= -f2- | tr -d '\r' || true)"
fi

# Keep in-app footer / User-Agent in sync with pubspec (x.y.z+build).
APP_VERSION_NAME="$(grep -E '^version:' pubspec.yaml | head -1 | awk '{print $2}' | cut -d+ -f1)"
APP_VERSION_CODE="$(grep -E '^version:' pubspec.yaml | head -1 | awk '{print $2}' | cut -d+ -f2)"
APP_VERSION_LABEL="${APP_VERSION_NAME}+${APP_VERSION_CODE}"

# Smaller libapp.so and unreadable Dart symbols in the shipped binary.
# Upload build/symbols to Crashlytics so stack traces stay readable:
#   firebase crashlytics:symbols:upload --app=<APP_ID> build/symbols
SYMBOLS_DIR="build/symbols/${APP_VERSION_LABEL:-local}"
RELEASE_FLAGS=(
  "--obfuscate"
  "--split-debug-info=${SYMBOLS_DIR}"
)

DEFINES=(
  "--dart-define=ENV=${ENV_NAME}"
  "--dart-define=API_BASE_URL=${API_BASE_URL}"
  "--dart-define=TENANT_SLUG=${TENANT_SLUG:-default}"
  "--dart-define=APP_VERSION=${APP_VERSION_LABEL}"
)

if [[ -n "${HUB_URL:-}" ]]; then
  DEFINES+=("--dart-define=HUB_URL=${HUB_URL}")
fi
if [[ -n "${GOOGLE_MAPS_KEY}" ]]; then
  DEFINES+=("--dart-define=GOOGLE_MAPS_KEY=${GOOGLE_MAPS_KEY}")
  # Ensure Gradle manifest placeholder is set even without maps.properties copy
  # on CI agents that only export the env var.
  export GOOGLE_MAPS_API_KEY="${GOOGLE_MAPS_KEY}"
else
  echo "WARNING: No Google Maps key found."
  echo "  Blank maps in release — set GOOGLE_MAPS_API_KEY or create android/maps.properties"
  echo "  (see android/maps.properties.example)."
fi
if [[ -n "$GEOAPIFY_KEY" ]]; then
  DEFINES+=("--dart-define=GEOAPIFY_KEY=${GEOAPIFY_KEY}")
else
  echo "WARNING: No Geoapify key — place search in the geofence editor will be off."
  echo "  Set GEOAPIFY_KEY or add it to android/maps.properties."
fi
if [[ -n "${PRIVACY_URL:-}" ]]; then
  DEFINES+=("--dart-define=PRIVACY_URL=${PRIVACY_URL}")
fi
if [[ -n "${TERMS_URL:-}" ]]; then
  DEFINES+=("--dart-define=TERMS_URL=${TERMS_URL}")
fi
if [[ -n "${SUPPORT_EMAIL:-}" ]]; then
  # Shown in Help & Support. The in-app default is a placeholder mailbox.
  DEFINES+=("--dart-define=SUPPORT_EMAIL=${SUPPORT_EMAIL}")
else
  echo "WARNING: SUPPORT_EMAIL not set — Help & Support shows the placeholder support@sheikhgo.local."
fi
if [[ -n "${PRIVACY_EMAIL:-}" ]]; then
  DEFINES+=("--dart-define=PRIVACY_EMAIL=${PRIVACY_EMAIL}")
fi
if [[ -n "${CERT_PIN_1:-}" ]]; then
  DEFINES+=("--dart-define=CERT_PIN_1=${CERT_PIN_1}")
fi
if [[ -n "${CERT_PIN_2:-}" ]]; then
  DEFINES+=("--dart-define=CERT_PIN_2=${CERT_PIN_2}")
fi
if [[ -n "${CERT_PIN_3:-}" ]]; then
  DEFINES+=("--dart-define=CERT_PIN_3=${CERT_PIN_3}")
fi
if [[ -n "${SUPPORT_PHONE:-}" ]]; then
  # Shown as "Call dispatch" / "Text dispatch" on the SOS screen when the
  # SOS request cannot reach the server.
  DEFINES+=("--dart-define=SUPPORT_PHONE=${SUPPORT_PHONE}")
else
  echo "WARNING: SUPPORT_PHONE not set — SOS offline fallback shows only 112."
fi

if [[ ! -f android/app/google-services.json ]]; then
  echo "WARNING: android/app/google-services.json missing — Firebase/FCM/Crashlytics disabled."
  echo "  See android/app/GOOGLE_SERVICES.md (app still launches; push will not work)."
fi

echo "==> SheikhGo Tracking ${ENV_NAME} build (${TARGET})"
echo "    version=${APP_VERSION_LABEL}"
echo "    API_BASE_URL=${API_BASE_URL}"
echo "    GOOGLE_MAPS_KEY=$([ -n "${GOOGLE_MAPS_KEY}" ] && echo set || echo missing)"
echo "    GEOAPIFY_KEY=$([ -n "${GEOAPIFY_KEY}" ] && echo set || echo missing)"
flutter pub get

case "$TARGET" in
  android|aab|appbundle)
    flutter build appbundle --release "${RELEASE_FLAGS[@]}" "${DEFINES[@]}"
    echo "AAB: build/app/outputs/bundle/release/app-release.aab"
    ;;
  apk)
    flutter build apk --release --split-per-abi "${RELEASE_FLAGS[@]}" "${DEFINES[@]}"
    echo "APKs (one per ABI): build/app/outputs/flutter-apk/app-*-release.apk"
    echo "  Phones: install app-arm64-v8a-release.apk"
    ;;
  ios|ipa)
    flutter build ipa --release "${RELEASE_FLAGS[@]}" "${DEFINES[@]}"
    echo "IPA under build/ios/ipa/"
    ;;
  *)
    echo "Unknown target: $TARGET (use android|apk|ios)"
    exit 1
    ;;
esac
