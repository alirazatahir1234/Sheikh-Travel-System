import { Component, OnInit, inject } from '@angular/core';
import { SettingsService } from '../services/settings.service';
import { SettingsCategory } from '../models/settings.model';
import { SETTINGS_CATEGORIES_FALLBACK } from '../config/settings-categories';

export interface SettingsNavGroup {
  id: string;
  label: string;
  items: SettingsCategory[];
}

const GROUP_DEFINITIONS: Array<{ id: string; label: string; categoryIds: string[] }> = [
  {
    id: 'organization',
    label: 'Organization',
    categoryIds: ['general', 'tenant', 'localization', 'branding']
  },
  {
    id: 'messaging',
    label: 'Alerts & Messaging',
    categoryIds: ['notifications', 'alertmanagement', 'notificationretention']
  },
  {
    id: 'operations',
    label: 'Operations & Files',
    categoryIds: ['documents', 'workflows', 'numbering', 'filemanagement']
  },
  {
    id: 'platform',
    label: 'Platform & AI',
    categoryIds: ['security', 'audit', 'system', 'integrations', 'features', 'ai']
  }
];

@Component({
  standalone: false,
  selector: 'app-settings-layout',
  templateUrl: './settings-layout.component.html',
  styleUrls: ['./settings-layout.component.scss']
})
export class SettingsLayoutComponent implements OnInit {
  private readonly settings = inject(SettingsService);

  /** Always start with local catalog so nav is never empty while API loads. */
  categories: SettingsCategory[] = [...SETTINGS_CATEGORIES_FALLBACK];
  searchQuery = '';
  groupedCategories: SettingsNavGroup[] = [];
  filteredCount = 0;

  constructor() {
    this.rebuildGroups();
  }

  trackByGroup = (_: number, group: SettingsNavGroup): string => group.id;
  trackByCategory = (_: number, category: SettingsCategory): string => category.id;

  onSearchInput(event: Event): void {
    this.searchQuery = (event.target as HTMLInputElement)?.value ?? '';
    this.rebuildGroups();
  }

  clearSearch(): void {
    this.searchQuery = '';
    this.rebuildGroups();
  }

  ngOnInit(): void {
    this.settings.getCategories().subscribe({
      next: (categories) => {
        const list = categories?.length ? [...categories] : [...SETTINGS_CATEGORIES_FALLBACK];
        if (!list.some(c => c.id.toLowerCase() === 'alertmanagement')) {
          const fallbackItem = SETTINGS_CATEGORIES_FALLBACK.find(c => c.id === 'AlertManagement');
          if (fallbackItem) list.splice(5, 0, fallbackItem);
        }
        this.categories = list;
        this.rebuildGroups();
      },
      error: () => {
        this.categories = [...SETTINGS_CATEGORIES_FALLBACK];
        this.rebuildGroups();
      }
    });
  }

  private rebuildGroups(): void {
    const q = this.searchQuery.trim().toLowerCase();
    const visible = q
      ? this.categories.filter(
          c =>
            c.label.toLowerCase().includes(q) ||
            c.id.toLowerCase().includes(q) ||
            (c.description ?? '').toLowerCase().includes(q)
        )
      : this.categories;

    this.filteredCount = visible.length;
    if (!visible.length) {
      this.groupedCategories = [];
      return;
    }

    const assigned = new Set<string>();
    const groups: SettingsNavGroup[] = [];

    for (const def of GROUP_DEFINITIONS) {
      const items: SettingsCategory[] = [];
      for (const id of def.categoryIds) {
        const match = visible.find(c => c.id.toLowerCase() === id);
        if (match) {
          items.push(match);
          assigned.add(match.id.toLowerCase());
        }
      }
      if (items.length) {
        groups.push({ id: def.id, label: def.label, items });
      }
    }

    const ungrouped = visible.filter(c => !assigned.has(c.id.toLowerCase()));
    if (ungrouped.length) {
      groups.push({ id: 'other', label: 'Other', items: ungrouped });
    }

    this.groupedCategories = groups;
  }
}
