import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatIconModule } from '@angular/material/icon';
import { AiChatSession, AiPlatformService } from '../../../core/services/ai-platform.service';
import { AI_TECHNICAL_DETAILS_PERMISSION, AiDockComponent, AiDockBubble } from '../ai-dock/ai-dock.component';
import { AuthService } from '../../../core/services/auth.service';
import { AiAssistantResultComponent } from '../shared/ai-assistant-result/ai-assistant-result.component';
import { AiAreaNavComponent } from '../shared/ai-area-nav/ai-area-nav.component';

interface SessionGroup {
  label: string;
  sessions: AiChatSession[];
}

/**
 * Full-screen AI workspace (design canvas screen 2): conversations on the left, the
 * conversation in the middle, and the latest structured answer as a report on the right.
 */
@Component({
  selector: 'app-ai-workspace',
  standalone: true,
  imports: [CommonModule, FormsModule, MatIconModule, AiDockComponent, AiAssistantResultComponent, AiAreaNavComponent],
  templateUrl: './ai-workspace.component.html',
  styleUrls: ['./ai-workspace.component.scss']
})
export class AiWorkspaceComponent implements OnInit {
  private readonly ai = inject(AiPlatformService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);
  /** Admins (Ai.Manage) see the tool trace and answer mode under a report. */
  readonly showTechnical = this.auth.hasPermission(AI_TECHNICAL_DETAILS_PERMISSION);

  sessions: AiChatSession[] = [];
  loading = true;
  search = '';
  activeSessionId: string | null = null;
  report: AiDockBubble | null = null;

  ngOnInit(): void {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(q => {
      this.activeSessionId = q.get('session');
    });
    this.loadSessions();
  }

  get groups(): SessionGroup[] {
    const q = this.search.trim().toLowerCase();
    const list = q ? this.sessions.filter(s => (s.title || '').toLowerCase().includes(q)) : this.sessions;
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    const yesterday = new Date(today);
    yesterday.setDate(yesterday.getDate() - 1);
    const buckets: Record<string, AiChatSession[]> = { Today: [], Yesterday: [], Earlier: [] };
    for (const s of list) {
      const d = new Date(s.updatedAt || s.createdAt);
      if (Number.isNaN(d.getTime())) buckets['Earlier'].push(s);
      else if (d >= today) buckets['Today'].push(s);
      else if (d >= yesterday) buckets['Yesterday'].push(s);
      else buckets['Earlier'].push(s);
    }
    return Object.entries(buckets)
      .filter(([, s]) => s.length)
      .map(([label, s]) => ({ label, sessions: s }));
  }

  /** The report pane only shows answers that carry structured data (tables, KPIs, charts). */
  get hasReport(): boolean {
    return !!this.report?.data;
  }

  open(session: AiChatSession): void {
    this.selectSession(session.id);
  }

  newChat(): void {
    this.report = null;
    this.selectSession(null);
  }

  onSessionChange(id: string | null): void {
    if (id !== this.activeSessionId) {
      this.activeSessionId = id;
      void this.router.navigate([], { relativeTo: this.route, queryParams: { session: id }, replaceUrl: true });
    }
    this.loadSessions(false);
  }

  onAnswer(b: AiDockBubble): void {
    if (b.data) this.report = b;
  }

  stamp(s: AiChatSession): string {
    const d = new Date(s.updatedAt || s.createdAt);
    if (Number.isNaN(d.getTime())) return '';
    const today = new Date();
    return d.toDateString() === today.toDateString()
      ? d.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit' })
      : d.toLocaleDateString(undefined, { month: 'short', day: 'numeric' });
  }

  private selectSession(id: string | null): void {
    this.activeSessionId = id;
    if (!id) this.report = null;
    void this.router.navigate([], { relativeTo: this.route, queryParams: { session: id }, replaceUrl: true });
  }

  private loadSessions(showLoading = true): void {
    if (showLoading) this.loading = true;
    this.ai.listChatSessions().subscribe({
      next: s => {
        this.sessions = s ?? [];
        this.loading = false;
      },
      error: () => {
        this.sessions = [];
        this.loading = false;
      }
    });
  }
}
