# Google Maps browser key — restriction checklist

The browser key ships in the public SPA bundle by design; a stolen key is contained by **HTTP referrer** + **API restrictions** on Google Cloud Console, not by hiding it.

## Where the key lives

- **Source:** never hardcoded. Dev reads from `Frontend/sheikhgo-erp/src/environments/environment.secrets.local.ts` (gitignored). Prod reads from Azure DevOps pipeline variable `GOOGLE_MAPS_API_KEY`, substituted during the build step in `azure-pipelines.yml`.
- **Consumer code:** `Frontend/sheikhgo-erp/src/app/core/google-maps/`.

## Restrictions that must be set on the live key

In Google Cloud Console → APIs & Services → Credentials → the SheikhGo Frontend browser key → Edit:

### Application restrictions → HTTP referrers (web sites)

```
https://sheikhgo.com/*
https://www.sheikhgo.com/*
https://*.sheikhgo.com/*
http://localhost:4200/*
http://127.0.0.1:4200/*
```

### API restrictions → Restrict key, allow only

- Maps JavaScript API
- Places API (new) — enable in APIs & Services → Library first
- Geocoding API
- Routes API

Anything else should be unchecked. The Directions API is covered by Routes.

## If the key is suspected leaked

1. Create a new browser key with the same restrictions above.
2. Set `GOOGLE_MAPS_API_KEY` in Azure DevOps to the new value.
3. Trigger a FORCE_FULL pipeline run.
4. In Cloud Console, delete the old key.

The server-only Directions / Places server key (if any) lives in backend secrets — not covered here.
