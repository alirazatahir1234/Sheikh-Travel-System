import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { NotificationCenterComponent } from './notification-center/notification-center.component';
import { NotificationPreferencesComponent } from './preferences/notification-preferences.component';

const routes: Routes = [
  { path: '', component: NotificationCenterComponent },
  {
    path: 'preferences',
    component: NotificationPreferencesComponent,
    // The grid lets Admin/Manager roles turn SMS/Push/Web on or off per event.
    // Backend already enforces Notification.Manage on the PUT/DELETE endpoints, but we
    // gate the page itself here so users without Manage see nothing and can't fire 403s.
    data: { permissions: ['Notification.Manage'] },
  },
];

@NgModule({
  declarations: [NotificationCenterComponent, NotificationPreferencesComponent],
  imports: [SharedModule, RouterModule.forChild(routes)]
})
export class NotificationsModule {}
