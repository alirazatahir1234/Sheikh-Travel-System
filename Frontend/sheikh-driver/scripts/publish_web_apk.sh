#!/usr/bin/env bash
# Publish a release APK for direct download from https://www.sheikhgo.com/download.
#
# Usage:
#   ./scripts/publish_web_apk.sh <path-to.apk> --dry-run   # run every local check, upload nothing
#   ./scripts/publish_web_apk.sh <path-to.apk>             # check, upload, verify the public URL
#
# The script refuses to publish unless the file is exactly what the website promises:
#   1. package id is com.sheikhgo.fleet
#   2. version and build equal pubspec.yaml (x.y.z+build)
#   3. it is a release build (not debuggable)
#   4. its signing certificate is the pinned one in store/web_apk_cert.sha256
#      — the same certificate Google Play delivers, so a phone can move between the website
#      file and the Play Store without uninstalling. If Play signs with its own key, publish
#      the "Signed, universal APK" downloaded from Play Console → App bundle explorer.
#   5. the only API address compiled in is an allowed HTTPS host
#   6. no file with this version is already published (a published file is never replaced)
#
# After upload it downloads the public URL again and compares size + SHA-256, then prints
# the block to paste into Frontend/sheikhgo-erp/src/app/modules/website/core/mobile-app.ts.
#
# One-time setup (not done by this script):
#   - Azure Blob container "app-releases" (public read for blobs) in the storage account
#   - "app-releases" in ALLOWED_CONTAINERS of infra/cloudflare-media-cdn/wrangler.toml, Worker redeployed
#   - store/web_apk_cert.sha256 containing the pinned certificate SHA-256 (public value, safe to commit)
#
# Optional overrides: AZURE_STORAGE_ACCOUNT, WEB_APK_CONTAINER, WEB_APK_PUBLIC_BASE,
#   WEB_APK_CERT_SHA256 (instead of the pin file), ANDROID_HOME.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

EXPECTED_PACKAGE='com.sheikhgo.fleet'
ALLOWED_API_URLS=(
  'https://20-174-1-230.sslip.io/api'
  'https://api.sheikhgo.com/api'
)
STORAGE_ACCOUNT="${AZURE_STORAGE_ACCOUNT:-sheikhtravelblob}"
CONTAINER="${WEB_APK_CONTAINER:-app-releases}"
PUBLIC_BASE="${WEB_APK_PUBLIC_BASE:-https://sheikhgo-media.sheikhgo.workers.dev}"
PIN_FILE="store/web_apk_cert.sha256"

fail() { echo "REFUSED: $*" >&2; exit 1; }
step() { echo "==> $*"; }

APK=""
DRY_RUN=false
for arg in "$@"; do
  case "$arg" in
    --dry-run) DRY_RUN=true ;;
    -h|--help) sed -n '2,29p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    -*) fail "unknown option: $arg" ;;
    *) [[ -z "$APK" ]] || fail "give exactly one APK path"; APK="$arg" ;;
  esac
done
[[ -n "$APK" ]] || fail "usage: ./scripts/publish_web_apk.sh <path-to.apk> [--dry-run]"
[[ -f "$APK" ]] || fail "file not found: $APK"
[[ "$APK" == *.apk ]] || fail "not an .apk file: $APK (an .aab cannot be installed by a phone)"

# ── Tools ────────────────────────────────────────────────────────────────────
SDK="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Library/Android/sdk}}"
[[ -d "$SDK/build-tools" ]] || fail "Android build-tools not found under $SDK (set ANDROID_HOME)"
BUILD_TOOLS="$SDK/build-tools/$(ls "$SDK/build-tools" | sort -V | tail -1)"
AAPT2="$BUILD_TOOLS/aapt2"
APKSIGNER="$BUILD_TOOLS/apksigner"
[[ -x "$AAPT2" && -x "$APKSIGNER" ]] || fail "aapt2 / apksigner missing in $BUILD_TOOLS"
for tool in unzip strings shasum curl; do
  command -v "$tool" >/dev/null || fail "required tool not installed: $tool"
done

# ── 1–3. Package, version, release build ─────────────────────────────────────
step "Reading $APK"
BADGING="$("$AAPT2" dump badging "$APK")" || fail "aapt2 could not read the file — is it a real APK?"
PKG_LINE="$(grep -m1 '^package:' <<<"$BADGING" || true)"
[[ -n "$PKG_LINE" ]] || fail "no package information in the file"
PACKAGE="$(sed -E "s/.* name='([^']+)'.*/\1/" <<<"$PKG_LINE")"
VERSION_CODE="$(sed -E "s/.*versionCode='([^']+)'.*/\1/" <<<"$PKG_LINE")"
VERSION_NAME="$(sed -E "s/.*versionName='([^']+)'.*/\1/" <<<"$PKG_LINE")"

[[ "$PACKAGE" == "$EXPECTED_PACKAGE" ]] || fail "package is '$PACKAGE', expected '$EXPECTED_PACKAGE'"

PUBSPEC_VERSION="$(grep -E '^version:' pubspec.yaml | head -1 | awk '{print $2}')"
PUBSPEC_NAME="${PUBSPEC_VERSION%%+*}"
PUBSPEC_CODE="${PUBSPEC_VERSION##*+}"
[[ "$VERSION_NAME" == "$PUBSPEC_NAME" && "$VERSION_CODE" == "$PUBSPEC_CODE" ]] || fail \
  "APK is ${VERSION_NAME}+${VERSION_CODE} but pubspec.yaml says ${PUBSPEC_VERSION} — build the current version, or check out the commit this file was built from"
[[ "$VERSION_NAME" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || fail "version '$VERSION_NAME' is not x.y.z"
[[ "$VERSION_CODE" =~ ^[0-9]+$ ]] || fail "build '$VERSION_CODE' is not a whole number"

if grep -q '^application-debuggable' <<<"$BADGING"; then
  fail "this is a DEBUG build (debuggable) — publish a release build only"
fi

# ── 4. Signing certificate ───────────────────────────────────────────────────
EXPECTED_CERT="${WEB_APK_CERT_SHA256:-}"
if [[ -z "$EXPECTED_CERT" && -f "$PIN_FILE" ]]; then
  EXPECTED_CERT="$(grep -v '^[[:space:]]*#' "$PIN_FILE" | tr -d '[:space:]:' | head -c 64)"
fi
EXPECTED_CERT="$(tr 'A-F' 'a-f' <<<"$EXPECTED_CERT" | tr -d ':[:space:]')"
[[ "$EXPECTED_CERT" =~ ^[0-9a-f]{64}$ ]] || fail \
  "no pinned signing certificate. Put the SHA-256 that Google Play shows as the 'App signing key certificate' into $PIN_FILE (see store/RELEASE_CHECKLIST.md)"

CERTS="$("$APKSIGNER" verify --print-certs "$APK" 2>&1)" || fail "signature does not verify: $CERTS"
SIGNER_COUNT="$(grep -c 'certificate SHA-256 digest' <<<"$CERTS" || true)"
[[ "$SIGNER_COUNT" == "1" ]] || fail "expected exactly one signer, found $SIGNER_COUNT"
ACTUAL_CERT="$(grep -m1 'certificate SHA-256 digest' <<<"$CERTS" | awk '{print $NF}')"
[[ "$ACTUAL_CERT" == "$EXPECTED_CERT" ]] || fail \
  "signed with certificate $ACTUAL_CERT, but the pinned certificate is $EXPECTED_CERT — phones could not update between this file and the Play Store version"

# ── 5. API address compiled into the app ─────────────────────────────────────
ABIS="$(unzip -Z1 "$APK" 'lib/*/libapp.so' 2>/dev/null | sed -E 's#lib/([^/]+)/libapp.so#\1#' | sort | tr '\n' ' ' || true)"
[[ "$ABIS" == *arm64-v8a* ]] || fail "no arm64-v8a code inside (found: ${ABIS:-none}) — modern phones could not install this file"
# LC_ALL=C + grep -a: the compiled code is not text, and macOS grep skips non-text input otherwise.
API_URLS="$(unzip -p "$APK" lib/arm64-v8a/libapp.so | LC_ALL=C strings -n 6 | LC_ALL=C grep -a -o -E 'https?://[A-Za-z0-9.:-]+/api' | sort -u || true)"
[[ -n "$API_URLS" ]] || fail "could not find the API address inside the app — was it built with ./scripts/build_prod.sh?"
while IFS= read -r url; do
  ok=false
  for allowed in "${ALLOWED_API_URLS[@]}"; do
    [[ "$url" == "$allowed" ]] && ok=true
  done
  $ok || fail "app is built for API address '$url' — only ${ALLOWED_API_URLS[*]} may be published"
done <<<"$API_URLS"

# ── Facts ────────────────────────────────────────────────────────────────────
SIZE_BYTES="$(wc -c <"$APK" | tr -d '[:space:]')"
SHA256="$(shasum -a 256 "$APK" | awk '{print $1}')"
FILE_NAME="SheikhGo-Tracking-${VERSION_NAME}-${VERSION_CODE}.apk"
BLOB_NAME="android/${FILE_NAME}"
PUBLIC_URL="${PUBLIC_BASE%/}/${CONTAINER}/${BLOB_NAME}"
TODAY="$(date -u +%Y-%m-%d)"

echo "    package   $PACKAGE"
echo "    version   ${VERSION_NAME}+${VERSION_CODE}"
echo "    phones    ${ABIS}"
echo "    API       $(tr '\n' ' ' <<<"$API_URLS")"
echo "    signer    $ACTUAL_CERT (matches the pin)"
echo "    size      $SIZE_BYTES bytes"
echo "    sha256    $SHA256"
echo "    public    $PUBLIC_URL"

print_snippet() {
  cat <<EOF

Paste into Frontend/sheikhgo-erp/src/app/modules/website/core/mobile-app.ts (android.apk):

    apk: {
      url: '${PUBLIC_URL}',
      version: '${VERSION_NAME}',
      build: ${VERSION_CODE},
      sizeBytes: ${SIZE_BYTES},
      sha256: '${SHA256}',
      releasedOn: '${TODAY}',
    },
EOF
}

if $DRY_RUN; then
  step "Dry run: every local check passed. Nothing was uploaded."
  print_snippet
  exit 0
fi

# ── 6. Never replace a published file ────────────────────────────────────────
command -v az >/dev/null || fail "Azure CLI (az) not installed"
step "Checking that ${BLOB_NAME} is not already published"
EXISTS="$(az storage blob exists --account-name "$STORAGE_ACCOUNT" --container-name "$CONTAINER" \
  --name "$BLOB_NAME" --query exists -o tsv --only-show-errors)" || fail "could not reach container '$CONTAINER' in '$STORAGE_ACCOUNT' — does it exist and are you signed in (az login)?"
[[ "$EXISTS" == "false" ]] || fail \
  "${BLOB_NAME} is already published. A published file is never replaced — raise the build number in pubspec.yaml and build again"

step "Uploading"
az storage blob upload --account-name "$STORAGE_ACCOUNT" --container-name "$CONTAINER" \
  --name "$BLOB_NAME" --file "$APK" \
  --content-type 'application/vnd.android.package-archive' \
  --content-disposition "attachment; filename=\"${FILE_NAME}\"" \
  --content-cache-control 'public, max-age=31536000, immutable' \
  --overwrite false --only-show-errors --output none

# ── Verify what the public actually gets ─────────────────────────────────────
step "Downloading the public URL to verify it"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
curl -fsSL --retry 3 -D "$TMP/headers" -o "$TMP/download.apk" "$PUBLIC_URL" \
  || fail "uploaded, but the public URL does not download: $PUBLIC_URL (is '$CONTAINER' in the Worker's ALLOWED_CONTAINERS and public?)"
GOT_SHA="$(shasum -a 256 "$TMP/download.apk" | awk '{print $1}')"
GOT_SIZE="$(wc -c <"$TMP/download.apk" | tr -d '[:space:]')"
[[ "$GOT_SHA" == "$SHA256" && "$GOT_SIZE" == "$SIZE_BYTES" ]] || fail \
  "the public URL returns a different file (sha256 $GOT_SHA, $GOT_SIZE bytes). Do NOT put this URL on the website"
grep -qi '^content-type: *application/vnd.android.package-archive' "$TMP/headers" \
  || fail "the public URL does not say it is an Android app file (content-type) — phones may not offer to install it"

step "Published and verified: $PUBLIC_URL"
print_snippet
