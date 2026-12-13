import { NgModule } from '@angular/core';
import { RouterModule } from '@angular/router';
import { SharedModule } from '../shared/shared.module';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatDividerModule } from '@angular/material/divider';
import { ShellComponent } from './shell/shell.component';
import { AiChatComponent } from '../modules/ai/ai-chat/ai-chat.component';
import { AiDockComponent } from '../modules/ai/ai-dock/ai-dock.component';
import { SgAiMarkComponent } from '../modules/ai/shared/ai-brand/sg-ai-mark.component';
import { SgAiRobotComponent } from '../modules/ai/shared/ai-brand/sg-ai-robot.component';
import { SubscriptionBannerComponent } from '../modules/subscriptions/tenant/subscription-banner.component';

@NgModule({
  declarations: [ShellComponent],
  imports: [SharedModule, RouterModule, MatToolbarModule, MatDividerModule, AiChatComponent, AiDockComponent, SgAiMarkComponent, SgAiRobotComponent, SubscriptionBannerComponent],
  exports: [ShellComponent]
})
export class LayoutModule {}
