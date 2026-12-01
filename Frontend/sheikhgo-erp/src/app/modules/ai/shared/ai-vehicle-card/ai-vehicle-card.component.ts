import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  EventEmitter,
  Input,
  OnDestroy,
  Output,
  ViewChild,
  inject
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import type * as Leaflet from 'leaflet';
import { AiAnswerAction, AiAnswerCard } from '../../../../core/services/ai-platform.service';
import { MAP_TILE_STACKS } from '../../../../core/leaflet/leaflet-map-tiles';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';
import { AuthService } from '../../../../core/services/auth.service';
import {
  CARD_BUTTONS,
  Freshness,
  actionIcon,
  agoLabel,
  cardStatusMeta,
  coordinatesLabel,
  externalMapUrl,
  freshness,
  initials,
  isSafeRoute,
  placeLabel,
  speedLabel,
  telHref
} from './ai-vehicle-card.util';

/** Assign trip opens the new-trip form; hide it from users who cannot create trips. */
const BUTTON_PERMISSION: Record<string, string> = { assign_trip: 'Trip.Create' };

/**
 * Answer card for one vehicle: a small map with the place and an "Open map" link, plate, model and
 * status, location / speed / coordinates / last update, the assigned driver with a call button,
 * and buttons to track it live, open its history or assign it a trip.
 */
@Component({
  selector: 'app-ai-vehicle-card',
  standalone: true,
  imports: [CommonModule, RouterLink, MatIconModule, TenantDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ai-vehicle-card.component.html',
  styleUrls: ['./ai-vehicle-card.component.scss']
})
export class AiVehicleCardComponent implements AfterViewInit, OnDestroy {
  @Input({ required: true }) card!: AiAnswerCard;
  /** A button was used (the dock may want to close on small screens). */
  @Output() opened = new EventEmitter<AiAnswerAction>();

  @ViewChild('map') mapEl?: ElementRef<HTMLDivElement>;
  private map?: Leaflet.Map;
  private destroyed = false;

  readonly icon = actionIcon;
  private readonly auth = inject(AuthService);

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

  get model(): string {
    return this.card?.model || (this.card?.plate ? this.card?.name ?? '' : '');
  }

  get place(): string {
    return placeLabel(this.card?.address, 2);
  }

  get town(): string {
    return placeLabel(this.card?.address, 1);
  }

  get coordinates(): string {
    return coordinatesLabel(this.card?.latitude, this.card?.longitude);
  }

  get mapUrl(): string {
    return this.hasPosition ? externalMapUrl(this.card.latitude!, this.card.longitude!) : '';
  }

  get driverInitials(): string {
    return initials(this.card?.driverName);
  }

  get tel(): string {
    return telHref(this.card?.driverPhone);
  }

  get speed(): string {
    return speedLabel(this.card?.speedKmh);
  }

  get hasPosition(): boolean {
    return typeof this.card?.latitude === 'number' && typeof this.card?.longitude === 'number';
  }

  get actions(): AiAnswerAction[] {
    const safe = (this.card?.actions ?? []).filter(a => isSafeRoute(a.route));
    return CARD_BUTTONS.map(kind => safe.find(a => a.kind === kind)).filter(
      (a): a is AiAnswerAction => !!a && (!BUTTON_PERMISSION[a.kind] || this.auth.hasPermission(BUTTON_PERMISSION[a.kind]))
    );
  }

  /** Leaflet is loaded on demand: the dock sits in the startup bundle, the map library does not. */
  async ngAfterViewInit(): Promise<void> {
    const el = this.mapEl?.nativeElement;
    if (!el || !this.hasPosition) return;
    const L = await import('leaflet');
    if (this.destroyed || this.map || !el.isConnected) return;
    const at: Leaflet.LatLngTuple = [this.card.latitude!, this.card.longitude!];
    this.map = L.map(el, {
      zoomControl: false,
      attributionControl: false,
      dragging: false,
      scrollWheelZoom: false,
      doubleClickZoom: false,
      boxZoom: false,
      keyboard: false,
      touchZoom: false
    }).setView(at, 15);
    L.tileLayer(MAP_TILE_STACKS.street[0].url, { maxZoom: 19 }).addTo(this.map);
    const m = this.meta;
    L.marker(at, {
      interactive: false,
      keyboard: false,
      icon: L.divIcon({
        className: 'ai-card-pin',
        iconSize: [0, 0],
        html: `<span style="display:block;width:16px;height:16px;border-radius:50%;background:${m.fg};border:3px solid #fff;box-shadow:0 2px 6px rgba(12,42,39,.35);transform:translate(-50%,-50%)"></span>`
      })
    }).addTo(this.map);
    // The dock animates in; measure again once it has its final width.
    setTimeout(() => this.map?.invalidateSize(), 250);
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.map?.remove();
    this.map = undefined;
  }
}
