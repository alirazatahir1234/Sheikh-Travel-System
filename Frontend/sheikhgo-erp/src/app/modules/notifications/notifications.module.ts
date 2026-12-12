import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { NotificationCenterComponent } from './notification-center/notification-center.component';
import { NotificationHistoryComponent } from './history/notification-history.component';

const routes: Routes = [
  { path: '', component: NotificationCenterComponent },
  {
    path: 'history',
    component: NotificationHistoryComponent,
    // Read-only view over Notifications + NotificationDeliveries + AiDecisionAudit.
    // Notification.View is enough; the backend doubles the check per endpoint.
    data: { permissions: ['Notification.View'] },
  },
];

@NgModule({
  declarations: [NotificationCenterComponent, NotificationHistoryComponent],
  imports: [SharedModule, RouterModule.forChild(routes)]
})
export class NotificationsModule {}
