import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { AuthService } from '../../../../core/services/auth.service';
import { selectPrimaryRole } from '../../../../core/auth/role-priority';
import { isRouteAllowedForPrimaryRole } from '../../../../core/navigation/menu-config';

/** Tabs across the SheikhGo AI area: Workspace · Briefing · Settings · Management. */
@Component({
  selector: 'app-ai-area-nav',
  standalone: true,
  imports: [CommonModule, RouterModule],
  template: `
    <nav class="ai-nav" aria-label="SheikhGo AI">
      <a routerLink="/ai" [routerLinkActiveOptions]="{ exact: true }" routerLinkActive="on">Workspace</a>
      <a routerLink="/ai/briefing" routerLinkActive="on">Morning briefing</a>
      <a *ngIf="canManage && canOpen('/ai/settings')" routerLink="/ai/settings" routerLinkActive="on">AI settings</a>
      <a *ngIf="canOpen('/ai/manage')" routerLink="/ai/manage" routerLinkActive="on">Predictions &amp; health</a>
    </nav>
  `,
  styles: [`
    .ai-nav { display: flex; gap: 4px; flex-wrap: wrap; padding: 10px 16px; background: #fff; border-bottom: 1px solid #e2e7e5; }
    .ai-nav a { height: 36px; display: inline-flex; align-items: center; padding: 0 14px; border-radius: 9px;
      font: 600 13.5px Inter, system-ui, sans-serif; color: #4a5753; text-decoration: none; }
    .ai-nav a:hover { background: #f4f6f5; color: #14201e; }
    .ai-nav a.on { background: #f2eefc; color: #5b3db5; }
    .ai-nav a:focus-visible { outline: 2px solid #5b3db5; outline-offset: 2px; }
  `]
})
export class AiAreaNavComponent {
  private readonly auth = inject(AuthService);
  readonly canManage = this.auth.hasPermission('Ai.Manage');
  private readonly primaryRole = selectPrimaryRole(this.auth.getCurrentUser()?.roles ?? [], '');

  /** AI management pages are Super Admin only (same rule as the route guard). */
  canOpen(route: string): boolean {
    return isRouteAllowedForPrimaryRole(route, this.primaryRole);
  }
}
