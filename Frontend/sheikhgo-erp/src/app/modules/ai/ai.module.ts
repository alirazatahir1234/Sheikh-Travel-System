import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { AiManagementCenterComponent } from './ai-management-center/ai-management-center.component';
import { AiChatComponent } from './ai-chat/ai-chat.component';
import { permissionGuard } from '../../core/guards/permission.guard';

const routes: Routes = [
  // Design canvas screen 2 — full-screen workspace (conversations · conversation · report).
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./ai-workspace/ai-workspace.component').then(m => m.AiWorkspaceComponent)
  },
  // Screen 4 — morning briefing.
  {
    path: 'briefing',
    loadComponent: () => import('./ai-briefing/ai-briefing.component').then(m => m.AiBriefingComponent)
  },
  // Screen 7 — AI settings, tools, usage and audit (admins only).
  {
    path: 'settings',
    canActivate: [permissionGuard],
    data: { permissions: ['Ai.Manage'] },
    loadComponent: () => import('./ai-settings/ai-settings.component').then(m => m.AiSettingsComponent)
  },
  // Previous AI home: predictions, recommendations, provider health.
  { path: 'manage', component: AiManagementCenterComponent },
  // Legacy /ai/chat → workspace
  { path: 'chat', redirectTo: '', pathMatch: 'full' }
];

@NgModule({
  imports: [RouterModule.forChild(routes), AiManagementCenterComponent, AiChatComponent]
})
export class AiModule {}
