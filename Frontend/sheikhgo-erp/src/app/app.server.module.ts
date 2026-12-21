import { NgModule } from '@angular/core';
import { ServerModule } from '@angular/platform-server';
import { provideServerRendering, withRoutes, RenderMode, ServerRoute } from '@angular/ssr';

import { AppModule } from './app.module';
import { AppComponent } from './app.component';

/**
 * Marketing (public, static) routes get prerendered at build time.
 * Everything else — ERP app routes, invoices, prints, etc. — is Client mode,
 * meaning the server sends the shell HTML and the SPA bootstraps on the client.
 *
 * The order matters: Angular matches the first entry that fits.
 */
const serverRoutes: ServerRoute[] = [
  { path: '', renderMode: RenderMode.Prerender },
  { path: 'logistics-fleet', renderMode: RenderMode.Prerender },
  { path: 'fleet-management', renderMode: RenderMode.Prerender },
  { path: 'gps-tracking', renderMode: RenderMode.Prerender },
  { path: 'vehicle-rental', renderMode: RenderMode.Prerender },
  { path: 'transportation-operations', renderMode: RenderMode.Prerender },
  { path: 'ai-fleet-insights', renderMode: RenderMode.Prerender },
  { path: 'fuel-management', renderMode: RenderMode.Prerender },
  { path: 'electric-fleet', renderMode: RenderMode.Prerender },
  { path: 'anomaly-detection', renderMode: RenderMode.Prerender },
  { path: 'document-tracker', renderMode: RenderMode.Prerender },
  { path: 'request-demo', renderMode: RenderMode.Prerender },
  { path: 'fleet-assessment', renderMode: RenderMode.Prerender },
  { path: 'live-tracking', renderMode: RenderMode.Prerender },
  { path: 'gps-alerts', renderMode: RenderMode.Prerender },
  { path: 'ai-solutions', renderMode: RenderMode.Prerender },
  { path: 'features', renderMode: RenderMode.Prerender },
  { path: 'services', renderMode: RenderMode.Prerender },
  { path: 'pricing', renderMode: RenderMode.Prerender },
  { path: 'about', renderMode: RenderMode.Prerender },
  { path: 'contact', renderMode: RenderMode.Prerender },
  { path: 'news', renderMode: RenderMode.Prerender },
  { path: 'client-tracking', renderMode: RenderMode.Prerender },
  { path: 'accident-risk', renderMode: RenderMode.Prerender },
  { path: 'driver-performance', renderMode: RenderMode.Prerender },
  { path: 'driver-ratings', renderMode: RenderMode.Prerender },
  { path: 'predictive-maintenance', renderMode: RenderMode.Prerender },
  { path: 'privacy-policy', renderMode: RenderMode.Prerender },
  { path: 'terms-and-conditions', renderMode: RenderMode.Prerender },
  { path: 'cookie-policy', renderMode: RenderMode.Prerender },
  { path: 'delete-account', renderMode: RenderMode.Prerender },
  // Everything else — ERP, print pages, dynamic routes — stays client-only so no SSR
  // is attempted and no :param routes trip the prerender validation.
  { path: '**', renderMode: RenderMode.Client },
];

@NgModule({
  imports: [AppModule, ServerModule],
  bootstrap: [AppComponent],
  providers: [provideServerRendering(withRoutes(serverRoutes))],
})
export class AppServerModule {}
