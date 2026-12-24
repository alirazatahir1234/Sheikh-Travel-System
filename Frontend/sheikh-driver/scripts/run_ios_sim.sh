#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
# Geoapify key for the geofence place search (env or android/maps.properties).
GEOAPIFY_KEY="${GEOAPIFY_KEY:-}"
if [[ -z "$GEOAPIFY_KEY" && -f android/maps.properties ]]; then
  GEOAPIFY_KEY="$(grep -E '^GEOAPIFY_KEY=' android/maps.properties | cut -d= -f2- | tr -d '\r' || true)"
fi
open -a Simulator
flutter run -d "iPhone 17 Pro" \
  --dart-define=API_BASE_URL=http://127.0.0.1:5082/api \
  --dart-define=ENV=dev \
  --dart-define=GEOAPIFY_KEY="$GEOAPIFY_KEY"
