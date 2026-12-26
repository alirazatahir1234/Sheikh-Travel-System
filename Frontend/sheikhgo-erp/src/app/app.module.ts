import { APP_INITIALIZER, ErrorHandler, NgModule } from '@angular/core';
import { BrowserModule } from '@angular/platform-browser';
import { BrowserAnimationsModule } from '@angular/platform-browser/animations';
import { HttpClientModule, HTTP_INTERCEPTORS } from '@angular/common/http';

import { AppRoutingModule } from './app-routing.module';
import { AppComponent } from './app.component';
import { LayoutModule } from './layout/layout.module';
import { AuthInterceptor } from './core/interceptors/auth.interceptor';
import { ApiEnvelopeInterceptor } from './core/interceptors/api-envelope.interceptor';
import { AppSplashComponent } from './shared/components/app-splash/app-splash.component';
import { AppConfigService } from './core/services/app-config.service';
import { TitleStrategy } from '@angular/router';
import { AppTitleStrategy } from './core/navigation/app-title.strategy';
import { ChunkLoadErrorHandler } from './core/error-handlers/chunk-load-error.handler';

@NgModule({
  declarations: [AppComponent],
  imports: [
    BrowserModule,
    BrowserAnimationsModule,
    HttpClientModule,
    AppRoutingModule,
    LayoutModule,
    AppSplashComponent
  ],
  providers: [
    // Runs before any other service is created: loads assets/config.json (API host, auth mode).
    {
      provide: APP_INITIALIZER,
      multi: true,
      deps: [AppConfigService],
      useFactory: (config: AppConfigService) => () => config.load()
    },
    { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true },
    { provide: HTTP_INTERCEPTORS, useClass: ApiEnvelopeInterceptor, multi: true },
    // A page without a route title must not keep the previous page's tab title.
    { provide: TitleStrategy, useClass: AppTitleStrategy },
    // NEW-001: reload once when a lazy chunk from a previous deploy is missing.
    { provide: ErrorHandler, useClass: ChunkLoadErrorHandler }
  ],
  bootstrap: [AppComponent]
})
export class AppModule { }
