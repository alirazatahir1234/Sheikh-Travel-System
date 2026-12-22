import { Component, Input } from '@angular/core';

/**
 * Greeting for an hour of the user's own clock (0-23).
 * 05-11 morning, 12-16 afternoon, 17-21 evening. Late night (22-04) gets a neutral greeting:
 * "Good Evening" reads wrong at 11:44 PM and "Good night" is a farewell, not a greeting.
 */
export function greetingForHour(hour: number): string {
  if (hour >= 5 && hour < 12) return 'Good Morning';
  if (hour >= 12 && hour < 17) return 'Good Afternoon';
  if (hour >= 17 && hour < 22) return 'Good Evening';
  return 'Hello';
}

@Component({
  standalone: false,
  selector: 'stb-greeting-banner',
  templateUrl: './greeting-banner.component.html',
  styleUrls: ['./greeting-banner.component.scss']
})
export class GreetingBannerComponent {
  @Input() userName = 'there';
  @Input() notificationsCount = 0;
  @Input() subject = 'notifications';
  /** Route for the unread-count link (default: notification center). */
  @Input() notificationsLink = '/notifications';
  /** Tighter layout for dashboard header row. */
  @Input() compact = false;
  /** Clock to greet by. Leave unset to follow the user's own clock, so an open page never goes stale. */
  @Input() date?: Date;

  get greeting(): string {
    return greetingForHour((this.date ?? new Date()).getHours());
  }
}
