import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { environment } from '../../../environments/environment';
import { DEFAULT_CURRENCY } from '../models/platform.model';

/**
 * The signed-in company's currency, as the API resolves it (company branding, else an active branch).
 * Loaded once; until it arrives (or when the company has none set) the platform default is used.
 */
@Injectable({ providedIn: 'root' })
export class CompanyCurrencyService {
  private readonly http = inject(HttpClient);
  private readonly code = signal<string | null>(null);
  private requested = false;
  readonly version = signal(0);

  currency(): string {
    if (!this.requested) this.load();
    return this.code() || DEFAULT_CURRENCY;
  }

  private load(): void {
    this.requested = true;
    this.http.get<{ currencyCode?: string | null } | null>(`${environment.apiUrl}/maintenance/settings`)
      .pipe(catchError(() => of(null)))
      .subscribe((r) => {
        const c = r?.currencyCode?.trim();
        if (c) { this.code.set(c.toUpperCase()); this.version.update((v) => v + 1); }
      });
  }
}
