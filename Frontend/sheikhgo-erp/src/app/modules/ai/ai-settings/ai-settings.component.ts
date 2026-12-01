import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import {
  AiAuditEntry,
  AiAuditOutcome,
  AiPlatformService,
  AiProviderConfig,
  AiProviderHealth,
  AiToolDescriptor,
  AiUsageOverview
} from '../../../core/services/ai-platform.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { AiAreaNavComponent } from '../shared/ai-area-nav/ai-area-nav.component';
import { humanizeTool } from '../shared/ai-dock.util';

const OUTCOME_LABEL: Record<AiAuditOutcome, string> = {
  answered: 'Answered',
  waiting_approval: 'Waiting for approval',
  approved: 'Approved · done',
  failed: 'Failed'
};

/** AI settings, tools, usage and audit (design canvas screen 7). Requires Ai.Manage. */
@Component({
  selector: 'app-ai-settings',
  standalone: true,
  imports: [CommonModule, FormsModule, AiAreaNavComponent],
  templateUrl: './ai-settings.component.html',
  styleUrls: ['./ai-settings.component.scss']
})
export class AiSettingsComponent implements OnInit {
  private readonly ai = inject(AiPlatformService);
  private readonly toast = inject(UiToastService);

  loading = true;
  saving = false;
  usage: AiUsageOverview | null = null;
  config: AiProviderConfig | null = null;
  health: AiProviderHealth | null = null;
  tools: AiToolDescriptor[] = [];
  audit: AiAuditEntry[] = [];

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading = true;
    forkJoin({
      usage: this.ai.getUsageOverview().pipe(catchError(() => of(null))),
      config: this.ai.getConfig().pipe(catchError(() => of(null))),
      health: this.ai.getProviderHealth().pipe(catchError(() => of(null))),
      tools: this.ai.listTools().pipe(catchError(() => of([] as AiToolDescriptor[]))),
      audit: this.ai.getAuditLog(50).pipe(catchError(() => of([] as AiAuditEntry[])))
    }).subscribe(r => {
      this.loading = false;
      this.usage = r.usage;
      this.config = r.config ? { ...r.config } : null;
      this.health = r.health;
      this.tools = [...(r.tools ?? [])].sort((a, b) => a.kind.localeCompare(b.kind) || a.name.localeCompare(b.name));
      this.audit = r.audit ?? [];
    });
  }

  get budgetUsedPercent(): number | null {
    const cap = this.usage?.monthlyBudgetUsd;
    if (!this.usage || !cap || cap <= 0) return null;
    return Math.round((this.usage.costUsd / cap) * 100);
  }

  save(): void {
    if (!this.config || this.saving) return;
    this.saving = true;
    this.ai.saveConfig(this.config).subscribe({
      next: c => {
        this.saving = false;
        this.config = { ...c };
        this.toast.success('AI settings saved');
      },
      error: () => {
        this.saving = false;
        this.toast.error('Could not save AI settings');
      }
    });
  }

  toolLabel(t: AiToolDescriptor): string {
    return humanizeTool(t.name);
  }

  outcomeLabel(o: AiAuditOutcome): string {
    return OUTCOME_LABEL[o] ?? o;
  }

  exportCsv(): void {
    const esc = (v: string) => `"${(v ?? '').replace(/"/g, '""')}"`;
    const rows = [
      ['Time (UTC)', 'User', 'Request', 'Tools used', 'Result'].map(esc).join(','),
      ...this.audit.map(a =>
        [a.atUtc, a.userName, a.request, a.toolsUsed.join(' · '), this.outcomeLabel(a.outcome)].map(esc).join(',')
      )
    ];
    const blob = new Blob([rows.join('\r\n')], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `sheikhgo-ai-audit-${new Date().toISOString().slice(0, 10)}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }
}
