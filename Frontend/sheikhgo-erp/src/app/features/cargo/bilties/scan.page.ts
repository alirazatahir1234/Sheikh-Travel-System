import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { rememberReturn } from '../../../core/utils/return-after-sign-in.util';
import { CargoApi } from '../core/cargo-api.service';

/** /cargo/q/<code>: the code printed on a bilty or a package label. It opens the bilty for people of that company. */
@Component({
  selector: 'cg-scan',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `<main>@if (problem(); as p) { <h1>{{ p }}</h1><a routerLink="/cargo">All bilties</a> } @else { <p role="status">Opening the bilty…</p> }</main>`,
  styles: [`main { max-width: 420px; margin: 18vh auto 0; padding: 0 20px; text-align: center; font-family: Inter, system-ui, sans-serif; color: #0F1F1D; }
    h1 { font-size: 20px; line-height: 1.35; } a { display: inline-flex; min-height: 44px; align-items: center; color: #0B7A70; font-weight: 600; }`],
})
export class CargoScanPage {
  readonly problem = signal<string | null>(null);

  constructor() {
    const router = inject(Router), snapshot = inject(ActivatedRoute).snapshot, code = snapshot.paramMap.get('code') ?? '';
    if (!inject(AuthService).isLoggedIn()) {
      const p = snapshot.queryParamMap.get('p');
      rememberReturn(`/cargo/q/${code}${p ? `?p=${p}` : ''}`);
      void router.navigateByUrl('/auth/login', { replaceUrl: true });
      return;
    }
    inject(CargoApi).findByCode(code).pipe(takeUntilDestroyed()).subscribe({
      next: ({ id }) => void router.navigate(['/cargo', id], { replaceUrl: true }),
      error: (e) => this.problem.set(e instanceof HttpErrorResponse && e.status === 404
        ? 'No bilty with this code in the selected company.' : e instanceof HttpErrorResponse && e.status === 403
          ? 'You do not have permission to open bilties.' : apiErrorMessage(e, 'The bilty could not be opened.')),
    });
  }
}
