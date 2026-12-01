import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { AiBriefing, AiPlatformService } from '../../../core/services/ai-platform.service';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { AiAreaNavComponent } from '../shared/ai-area-nav/ai-area-nav.component';
import { BriefingItem, parseBriefingBody, sortBriefing } from '../shared/ai-dock.util';
import { AiDockComponent } from '../ai-dock/ai-dock.component';
import { AiDockService } from '../services/ai-dock.service';

/**
 * Morning briefing (design canvas screen 4): the latest AI digest as a short to-do list,
 * each item one tap away from a follow-up question in the assistant beside it.
 */
@Component({
  selector: 'app-ai-briefing',
  standalone: true,
  imports: [CommonModule, MatIconModule, AiAreaNavComponent, AiDockComponent],
  templateUrl: './ai-briefing.component.html',
  styleUrls: ['./ai-briefing.component.scss']
})
export class AiBriefingComponent implements OnInit {
  private readonly ai = inject(AiPlatformService);
  private readonly toast = inject(UiToastService);
  private readonly dock = inject(AiDockService);
  readonly canGenerate = inject(AuthService).hasPermission('Ai.Manage');

  loading = true;
  generating = false;
  briefing: AiBriefing | null = null;
  items: BriefingItem[] = [];
  stats: { label: string; value: number }[] = [];
  error = false;

  ngOnInit(): void {
    this.load();
  }

  get needsYou(): number {
    return this.items.filter(i => i.tone !== 'neutral').length;
  }

  ask(item: BriefingItem): void {
    // The dock on this page listens to the same bus as the floating one.
    this.dock.ask(item.question);
  }

  generate(): void {
    if (this.generating) return;
    this.generating = true;
    this.ai.generateDigest().subscribe({
      next: () => {
        this.generating = false;
        this.load();
      },
      error: () => {
        this.generating = false;
        this.toast.error('Could not prepare the briefing. Check that briefings are switched on in AI settings.');
      }
    });
  }

  load(): void {
    this.loading = true;
    this.error = false;
    this.ai.getLatestBriefing().subscribe({
      next: b => {
        this.loading = false;
        this.briefing = b;
        this.items = sortBriefing(parseBriefingBody(b?.body));
        this.stats = this.readStats(b?.statsJson);
      },
      error: () => {
        this.loading = false;
        this.error = true;
      }
    });
  }

  private readStats(json: string | null | undefined): { label: string; value: number }[] {
    if (!json) return [];
    const labels: Record<string, string> = {
      offline: 'Vehicles offline',
      maintenanceDue: 'Maintenance due (7 days)',
      overspeed: 'Overspeed events today',
      critical: 'Critical alerts open'
    };
    try {
      const o = JSON.parse(json) as Record<string, unknown>;
      return Object.entries(o)
        .filter(([, v]) => typeof v === 'number')
        .map(([k, v]) => ({ label: labels[k] ?? k, value: v as number }));
    } catch {
      return [];
    }
  }
}
