import {
  ChangeDetectionStrategy,
  Component,
  EventEmitter,
  Input,
  Output
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { AiAnswerAction, AiAnswerCard } from '../../../../core/services/ai-platform.service';
import { buildStaticMapUrl } from '../../../../core/google-maps/gmap-static-urls';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';
import { Freshness, actionIcon, agoLabel, cardStatusMeta, freshness, ignitionLabel, isSafeRoute, speedLabel } from './ai-vehicle-card.util';

/**
 * Answer card for one vehicle: plate and status, a small static map, address, speed, ignition,
 * how long ago the last fix was, and buttons to the live map, playback and alerts.
 */
@Component({
  selector: 'app-ai-vehicle-card',
  standalone: true,
  imports: [CommonModule, RouterLink, MatIconModule, TenantDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ai-vehicle-card.component.html',
  styleUrls: ['./ai-vehicle-card.component.scss']
})
export class AiVehicleCardComponent {
  @Input({ required: true }) card!: AiAnswerCard;
  /** A button was used (the dock may want to close on small screens). */
  @Output() opened = new EventEmitter<AiAnswerAction>();

  readonly icon = actionIcon;

  get meta() {
    return cardStatusMeta(this.card?.status);
  }

  get title(): string {
    return this.card?.plate || this.card?.name || `Vehicle ${this.card?.vehicleId ?? ''}`.trim();
  }

  get ago(): string {
    return agoLabel(this.card?.lastUpdateUtc);
  }

  get freshness(): Freshness {
    return freshness(this.card?.lastUpdateUtc);
  }

  get ignition(): string {
    return ignitionLabel(this.card?.ignition);
  }

  get speed(): string {
    return speedLabel(this.card?.speedKmh);
  }

  get hasPosition(): boolean {
    return typeof this.card?.latitude === 'number' && typeof this.card?.longitude === 'number';
  }

  /** A lightweight Google Static Maps snapshot — the AI dock never loads an interactive map library. */
  get mapUrl(): string | null {
    if (!this.hasPosition) return null;
    const color = (this.meta.fg || '#0f766e').replace('#', '0x');
    return buildStaticMapUrl({
      width: 376,
      height: 132,
      zoom: 14,
      scale: 2,
      center: { lat: this.card.latitude!, lng: this.card.longitude! },
      markers: [{ lat: this.card.latitude!, lng: this.card.longitude!, color }]
    });
  }

  get actions(): AiAnswerAction[] {
    return (this.card?.actions ?? []).filter(a => isSafeRoute(a.route));
  }
}
