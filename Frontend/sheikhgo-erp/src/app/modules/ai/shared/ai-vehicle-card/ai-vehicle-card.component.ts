import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  EventEmitter,
  Input,
  OnDestroy,
  Output,
  ViewChild
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import type * as Leaflet from 'leaflet';
import { AiAnswerAction, AiAnswerCard } from '../../../../core/services/ai-platform.service';
import { MAP_TILE_STACKS } from '../../../../core/leaflet/leaflet-map-tiles';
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
export class AiVehicleCardComponent implements AfterViewInit, OnDestroy {
  @Input({ required: true }) card!: AiAnswerCard;
  /** A button was used (the dock may want to close on small screens). */
  @Output() opened = new EventEmitter<AiAnswerAction>();

  @ViewChild('map') mapEl?: ElementRef<HTMLDivElement>;
  private map?: Leaflet.Map;
  private destroyed = false;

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

  get actions(): AiAnswerAction[] {
    return (this.card?.actions ?? []).filter(a => isSafeRoute(a.route));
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
    }).setView(at, 14);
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
