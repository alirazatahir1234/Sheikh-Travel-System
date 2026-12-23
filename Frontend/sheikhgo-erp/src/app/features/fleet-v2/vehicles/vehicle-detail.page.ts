import { queryParam, routeParam } from '../core/route-signals';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, OnDestroy, computed, effect, inject, input, signal, untracked, viewChild, Signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { FleetApi } from '../core/fleet-api.service';
import { FleetLiveService } from '../core/fleet-live.service';
import { DOC_STATE, STATUS, TYPE_LABEL, ago, dur, fmtDate, km } from '../core/format';
import { AlertItem, AssignmentBrief, AuditEntry, DocumentInfo, RoutePoint, TodayActivity, TripRow, VehicleDetail } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DocUploadDialogComponent } from '../shared/doc-upload-dialog.component';
import { vehicleMarkerElement } from '../shared/fleet-map';
import { GoogleMapsLoaderService } from '../../../core/services/google-maps-loader.service';
import { environment } from '../../../../environments/environment';
import { IconComponent } from '../shared/icon.component';
import { DialogComponent } from '../shared/ui';
import { PlaybackDialogComponent } from './playback-dialog.component';
import { VehicleFormDrawerComponent } from './vehicle-form-drawer.component';

type Tab = 'overview' | 'live' | 'trips' | 'fuel' | 'maintenance' | 'documents' | 'assignments' | 'alerts' | 'audit';
const SEG_COLOR: Record<string, string> = { moving: '#16A34A', idle: '#F59E0B', parked: '#2563EB', offline: '#CBD5D3' };
const HEADING = ['N', 'NE', 'E', 'SE', 'S', 'SW', 'W', 'NW'];

@Component({
  selector: 'sg-vehicle-detail-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DecimalPipe, FormsModule, IconComponent, DialogComponent, PlaybackDialogComponent, VehicleFormDrawerComponent, DocUploadDialogComponent],
  template: `
    @if (v(); as d) {
      <div class="hero">
        <div class="crumb"><a routerLink="/vehicles/register">Vehicles</a> / {{ d.live.plate }}</div>
        <div class="h-row">
          <label class="photo" [class.can-edit]="canEditVehicle()" [style.backgroundImage]="d.photoUrl ? 'url(' + d.photoUrl + ')' : null"
                 [attr.aria-label]="canEditVehicle() ? (d.photoUrl ? 'Change the vehicle photo' : 'Add a vehicle photo') : null">
            @if (!d.photoUrl) {
              <svg width="30" height="30" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round" aria-hidden="true"><path d="M5 16h14M3 16v-3l2-5h14l2 5v3"/><circle cx="7" cy="17" r="2"/><circle cx="17" cy="17" r="2"/></svg>Front view photo
            }
            @if (canEditVehicle()) {
              <input type="file" accept="image/*" hidden [disabled]="uploadingPhoto()" (change)="uploadPhoto(d.live.id, $event)" />
              <span class="photo-act">{{ uploadingPhoto() ? 'Uploading…' : d.photoUrl ? 'Change photo' : 'Add photo' }}</span>
            }
          </label>
          <div class="h-mid">
            <div class="h-title">
              <h1 class="num">{{ d.live.plate }}</h1>
              <span class="pill" [style.background]="st().bg" [style.color]="st().fg"><span class="dot"></span>{{ statusPill() }}</span>
              @if (d.live.status !== 'NoGps') { <span class="pill" [class.ok]="d.tracker.online" [class.neutral]="!d.tracker.online">{{ d.tracker.online ? 'GPS online' : 'GPS offline' }}</span> }
              @if (d.serviceDue) { <span class="pill warn">Service due</span> }
              @if (d.live.isDraft) { <span class="pill neutral">Draft</span> }
            </div>
            <div class="h-sub">{{ specLine() }}</div>
            <div class="h-sub2">{{ codeLine() }}</div>
          </div>
          <div class="h-acts">
            <a class="btn primary lg" routerLink="/vehicles" [queryParams]="{ vehicle: d.live.id }" [class.dis]="d.live.status === 'NoGps'"><sg-icon name="target" [size]="16" />Track live</a>
            <button type="button" class="btn lg" [disabled]="d.live.status === 'NoGps'" (click)="playback.set(true)">Playback</button>
            <a class="btn lg" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: d.live.id }" [class.dis]="d.live.isDraft">{{ d.live.driverId ? 'Reassign driver' : 'Assign driver' }}</a>
            <button type="button" class="btn lg" [disabled]="d.live.status === 'NoGps'" (click)="share()">Share link</button>
            @if (canUpdate) { <button type="button" class="btn lg" (click)="editOpen.set(true)" [disabled]="tenant.isAllCompanies()">Edit</button> }
            <span class="pop-wrap">
              <button type="button" class="btn icon lg" aria-label="More actions" [attr.aria-expanded]="more()" (click)="more.set(!more())"><sg-icon name="more" /></button>
              @if (more()) {
                <div class="pop menu" role="menu">
                  <button role="menuitem" type="button" (click)="serviceOpen.set(true); more.set(false)">Schedule service</button>
                  <button role="menuitem" type="button" (click)="copyLocation(); more.set(false)" [disabled]="d.live.lat == null">Copy location</button>
                  <a role="menuitem" [routerLink]="['/vehicles', d.live.id, 'audit']" (click)="more.set(false)">Audit log</a>
                  @if (d.live.status === 'Idle' && !d.live.driverId) { <button role="menuitem" type="button" (click)="yard(); more.set(false)">Mark yard move</button> }
                  @if (canDelete()) {
                    <div class="menu-sep"></div>
                    <button role="menuitem" type="button" class="danger" (click)="confirmDelete.set(true); more.set(false)">Delete vehicle</button>
                  }
                </div>
              }
            </span>
          </div>
        </div>
        <nav class="tabs" aria-label="Vehicle sections">
          @for (t of tabs(); track t.key) {
            <a [routerLink]="t.key === 'overview' ? ['/vehicles', d.live.id] : ['/vehicles', d.live.id, t.key]" [class.active]="tab() === t.key" [attr.aria-current]="tab() === t.key ? 'page' : null">
              {{ t.label }} @if (t.badge) { <span class="badge">{{ t.badge }}</span> }
            </a>
          }
        </nav>
      </div>

      @switch (tab()) {
        @case ('overview') {
          <main class="grid">
            <div class="col-main">
              <section class="card clip">
                <div class="mini"><div #mini class="mini-map"></div><span class="lbl">Today’s route · dashed</span></div>
                <div class="loc">
                  <div class="spacer" style="flex:1 1 260px">
                    <div class="l-t">{{ d.live.address ?? 'Location unavailable' }}</div>
                    <div class="muted num small">@if (d.live.lat != null) { {{ d.live.lat | number: '1.4-4' }}°, {{ d.live.lng | number: '1.4-4' }}° · updated {{ agoTxt(d.live.lastFixUtc) }} · heading {{ heading(d.live.course) }} } @else { No position yet }</div>
                  </div>
                  <a class="btn md" [href]="gmaps()" target="_blank" rel="noopener" [class.dis]="d.live.lat == null">Open in Google Maps</a>
                  <button type="button" class="btn md" (click)="copyLocation()" [disabled]="d.live.lat == null">Copy location</button>
                </div>
              </section>

              <section class="tele">
                <div><div class="k">Speed</div><div class="v">{{ (d.live.speedKmh ?? 0) | number: '1.0-0' }} <span>km/h</span></div></div>
                <div><div class="k">Ignition</div><div class="v">{{ d.live.ignition == null ? '—' : d.live.ignition ? 'On' : 'Off' }}</div></div>
                <div><div class="k">Odometer</div><div class="v">{{ d.live.odometerKm != null ? (d.live.odometerKm | number: '1.0-0') : '—' }} <span>km</span></div></div>
                <div><div class="k">Fuel average</div><div class="v">{{ d.fuelAverageKmL ?? '—' }} <span>km/L</span></div></div>
                <div><div class="k">Battery</div><div class="v">{{ d.live.batteryPct != null ? (d.live.batteryPct | number: '1.0-0') : '—' }} <span>%</span></div></div>
                <div><div class="k">GSM signal</div>
                  <div class="gsm" [attr.aria-label]="'GSM ' + gsmLabel()">
                    @for (b of [1,2,3,4]; track b) { <span [style.height.px]="4 + b * 4" [style.background]="b <= gsmBars() ? '#15803D' : '#D5DFDD'"></span> }
                    <span class="g-l">{{ gsmLabel() }}</span>
                  </div>
                </div>
              </section>

              <section class="card card-pad">
                <div class="row-sb"><h2>Today’s activity</h2><span class="muted small">00:00 – now</span></div>
                @if (activity(); as a) {
                  <div class="segbar" role="img" [attr.aria-label]="'Moving ' + durTxt(a.movingMin) + ', idle ' + durTxt(a.idleMin) + ', parked ' + durTxt(a.parkedMin)">
                    @for (s of segments(); track $index) { <span [style.width.%]="s.pct" [style.background]="s.color" [title]="s.kind + ' ' + s.from + '–' + s.to"></span> }
                  </div>
                  <div class="legend">
                    <span><b style="color:#15803D">●</b> Moving {{ durTxt(a.movingMin) }}</span><span><b style="color:#B45309">●</b> Idle {{ durTxt(a.idleMin) }}</span>
                    <span><b style="color:#1D4ED8">●</b> Parked {{ durTxt(a.parkedMin) }}</span><span>Distance {{ a.distanceKm | number: '1.0-0' }} km</span><span>Max speed {{ a.maxSpeedKmh }} km/h</span>
                  </div>
                  <ol class="events">
                    @for (e of a.events; track $index) {
                      <li><span class="t num">{{ hhmm(e.atUtc) }}</span><span class="spacer"><b [style.color]="e.severity === 'danger' ? '#B91C1C' : null">{{ e.title }}</b> · {{ e.detail }}</span>
                        @if (e.kind === 'Trip') { <button type="button" class="linkbtn" (click)="playback.set(true)">View route</button> }</li>
                    } @empty { <li class="muted">No activity yet today.</li> }
                  </ol>
                } @else { <div class="skeleton" style="height:80px;margin-top:12px"></div> }
              </section>

              <section class="card clip">
                <div class="row-sb pad"><h2>Assignment history</h2><a class="strong" routerLink="/fleet/assignments">Open timeline →</a></div>
                <div class="tbl-wrap">
                  <table class="tbl" style="min-width:620px">
                    <thead><tr><th>Assignment</th><th>Driver</th><th>Type</th><th>Period</th><th>Status</th></tr></thead>
                    <tbody>
                      @for (a of d.assignments.slice(0, 6); track a.id) {
                        <tr>
                          <td><a class="strong" [routerLink]="['/fleet/assignments', a.id]">{{ a.number }}</a></td>
                          <td>{{ a.driverName ?? '—' }}</td><td>{{ type(a) }}</td><td>{{ period(a) }}</td>
                          <td><span class="pill sq" [class]="asnCls(a)">{{ asnLabel(a) }}</span></td>
                        </tr>
                      } @empty { <tr><td colspan="5" class="empty">No assignments yet.</td></tr> }
                    </tbody>
                  </table>
                </div>
              </section>
            </div>

            <aside class="col-side">
              <section class="card card-pad">
                <div class="eyebrow">Assigned driver</div>
                @if (d.driver; as dr) {
                  <a class="drv" [routerLink]="['/drivers', dr.id]">
                    <span class="avatar soft" style="width:46px;height:46px">{{ dr.initials }}</span>
                    <span class="spacer"><span class="dn">{{ dr.name }}</span><span class="muted small">License {{ dr.licenseNo }} · valid to {{ fmt(dr.licenseExpiresOn, 'MMM yyyy') }}</span></span>
                    <span class="score"><b [style.color]="dr.safetyScore >= 90 ? '#15803D' : dr.safetyScore >= 80 ? '#0F1F1D' : '#B45309'">{{ dr.safetyScore }}</b><span class="muted">score</span></span>
                  </a>
                  <div class="three">
                    <a class="btn md" [href]="dr.phoneE164 ? 'tel:' + dr.phoneE164 : null" [class.dis]="!dr.phoneE164"><sg-icon name="phone" [size]="15" />Call</a>
                    <a class="btn md" [href]="dr.phoneE164 ? 'https://wa.me/' + dr.phoneE164.replace('+', '') : null" target="_blank" rel="noopener" [class.dis]="!dr.phoneE164"><sg-icon name="chat" [size]="15" />WhatsApp</a>
                    <a class="btn md" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: d.live.id }">Reassign</a>
                  </div>
                } @else {
                  <p class="muted" style="margin:12px 0">No driver assigned.</p>
                  @if (!d.live.isDraft) { <a class="btn md dashed-primary" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: d.live.id }">+ Assign driver</a> }
                }
              </section>

              @if (d.serviceDue) {
                <section class="card card-pad svc">
                  <div class="s-t">Service due</div>
                  <div class="s-d">Odometer reached the {{ d.serviceIntervalKm | number: '1.0-0' }} km service interval.</div>
                  <button type="button" class="btn sm-dark" (click)="serviceOpen.set(true)" [disabled]="tenant.isAllCompanies()">Schedule service</button>
                </section>
              }

              <section class="card card-pad">
                <div class="eyebrow">Vehicle</div>
                <dl class="kv" style="margin-top:12px">
                  <div><dt>Registration</dt><dd>{{ d.live.plate }}</dd></div>
                  <div><dt>Vehicle code</dt><dd>{{ d.live.vehicleCode }}</dd></div>
                  <div><dt>VIN</dt><dd class="num" style="word-break:break-all">{{ d.vin ?? 'Not set' }}</dd></div>
                  <div><dt>Make / model</dt><dd>{{ d.make ? d.make + ' ' + (d.modelName ?? '') : 'Not set' }}</dd></div>
                  <div><dt>Year · color</dt><dd>{{ d.live.year ?? '—' }} · {{ d.color ?? '—' }}</dd></div>
                  <div><dt>Type</dt><dd>{{ d.live.vehicleType ?? 'Not set' }}</dd></div>
                  <div><dt>Capacity</dt><dd>{{ d.seats ? d.seats + ' passengers' : 'Not set' }}</dd></div>
                  <div><dt>Branch</dt><dd>{{ d.live.branchName ?? 'Not set' }}</dd></div>
                  <div><dt>Fleet group</dt><dd>{{ d.live.fleetGroupName ?? 'Not set' }}</dd></div>
                </dl>
              </section>

              <section class="card card-pad">
                <div class="row-sb"><span class="eyebrow">Tracker</span><span class="pill" [class.ok]="d.tracker.online" [class.neutral]="!d.tracker.online">{{ d.tracker.online ? 'Online' : d.tracker.imei ? 'Offline' : 'Not linked' }}</span></div>
                <dl class="kv one" style="margin-top:12px">
                  <div><dt>IMEI</dt><dd class="num">{{ d.tracker.imei ?? 'Not linked' }}</dd></div>
                  <div><dt>SIM</dt><dd>{{ d.tracker.sim ?? 'Not linked' }}</dd></div>
                  <div><dt>Last ping</dt><dd>{{ d.tracker.lastFixUtc ? fmt(d.tracker.lastFixUtc, 'd MMM, h:mm a') : '—' }}</dd></div>
                  <div><dt>Ping interval</dt><dd>{{ d.tracker.pingInterval }}</dd></div>
                  <div><dt>Ignition input</dt><dd>{{ d.tracker.ignitionInput ?? '—' }}</dd></div>
                </dl>
              </section>

              <section class="card card-pad">
                <div class="eyebrow">Documents &amp; compliance</div>
                <ul class="docs">
                  @for (doc of d.documents; track doc.docType) {
                    <li><span>{{ doc.label }}</span>
                      @if (doc.state === 'Missing') { <button type="button" class="linkbtn" (click)="uploadDoc.set(doc)" [disabled]="tenant.isAllCompanies()">+ Upload</button> }
                      @else { <span class="pill sq" [class]="docCls(doc)">{{ docText(doc) }}</span> }
                    </li>
                  }
                </ul>
              </section>
            </aside>
          </main>
        }

        @case ('live') {
          <main class="page-body"><section class="card card-pad"><h2 style="margin-bottom:8px">Live &amp; history</h2>
            <sg-playback-dialog [vehicle]="d.live" [inline]="true" /></section></main>
        }
        @case ('trips') {
          <main class="page-body"><section class="card clip">
            <div class="row-sb pad"><h2>Trips · last 30 days</h2></div>
            <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Start</th><th>Route</th><th>Distance</th><th>Duration</th><th>Driver</th><th></th></tr></thead><tbody>
              @for (t of trips(); track t.id) {
                <tr><td>{{ fmt(t.startUtc, 'd MMM, h:mm a') }}</td><td>{{ t.route }}</td><td class="num">{{ t.distanceKm != null ? t.distanceKm + ' km' : '—' }}</td>
                  <td>{{ t.durationMin != null ? durTxt(t.durationMin) : '—' }}</td><td>{{ t.events }}</td>
                  <td style="text-align:right"><button type="button" class="linkbtn" (click)="playback.set(true)">View route</button></td></tr>
              } @empty { <tr><td colspan="6" class="empty">No trips recorded.</td></tr> }
            </tbody></table></div></section></main>
        }
        @case ('fuel') {
          <main class="page-body"><section class="card card-pad">
            <h2>Fuel</h2>
            <p class="muted">Average consumption over the last 90 days: <b>{{ d.fuelAverageKmL ?? '—' }} km/L</b>. Fuel fills, receipts and the fuel-level sensor graph are managed in the Fuel module.</p>
            <a class="btn md" routerLink="/fuel" [queryParams]="{ vehicleId: d.live.id }">Open fuel log for {{ d.live.plate }} →</a>
          </section></main>
        }
        @case ('maintenance') {
          <main class="page-body"><section class="card card-pad">
            <h2>Maintenance</h2>
            @if (d.serviceDue) { <div class="banner warn" style="margin-top:12px">Service due — odometer passed the {{ d.serviceIntervalKm | number: '1.0-0' }} km interval.</div> }
            <p class="muted">{{ d.openMaintenance }} open service item(s). Work orders and history live in the Service module.</p>
            <div style="display:flex;gap:8px;flex-wrap:wrap">
              <button type="button" class="btn primary md" (click)="serviceOpen.set(true)" [disabled]="tenant.isAllCompanies()">Schedule service</button>
              <a class="btn md" [routerLink]="['/fleet-v2/service/vehicles', d.live.id]">Open maintenance profile →</a>
            </div>
          </section></main>
        }
        @case ('documents') {
          <main class="page-body"><section class="card clip">
            <div class="row-sb pad"><h2>Documents</h2></div>
            <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Document</th><th>Status</th><th>Expires</th><th>File</th><th></th></tr></thead><tbody>
              @for (doc of d.documents; track doc.docType) {
                <tr><td><b>{{ doc.label }}</b></td><td><span class="pill sq" [class]="docCls(doc)">{{ doc.state === 'Missing' ? 'Missing' : docText(doc) }}</span></td>
                  <td>{{ doc.expiresOn ? fmt(doc.expiresOn) : '—' }}</td>
                  <td>@if (doc.fileUrl) { <a [href]="doc.fileUrl" target="_blank" rel="noopener">View</a> } @else { — }</td>
                  <td style="text-align:right"><button type="button" class="btn sm" (click)="uploadDoc.set(doc)" [disabled]="tenant.isAllCompanies()">{{ doc.state === 'Missing' ? '+ Upload' : 'Replace' }}</button></td></tr>
              }
            </tbody></table></div></section></main>
        }
        @case ('assignments') {
          <main class="page-body"><section class="card clip">
            <div class="row-sb pad"><h2>All assignments</h2><a class="btn md primary" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: d.live.id }" [class.dis]="d.live.isDraft">+ New assignment</a></div>
            <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Assignment</th><th>Driver</th><th>Type</th><th>Period</th><th>Status</th></tr></thead><tbody>
              @for (a of d.assignments; track a.id) {
                <tr><td><a class="strong" [routerLink]="['/fleet/assignments', a.id]">{{ a.number }}</a></td><td>{{ a.driverName ?? '—' }}</td><td>{{ type(a) }}</td><td>{{ period(a) }}</td>
                  <td><span class="pill sq" [class]="asnCls(a)">{{ asnLabel(a) }}</span></td></tr>
              } @empty { <tr><td colspan="5" class="empty">No assignments yet.</td></tr> }
            </tbody></table></div></section></main>
        }
        @case ('alerts') {
          <main class="page-body"><section class="card clip">
            <div class="row-sb pad"><h2>Alerts</h2></div>
            <ul class="feed">@for (a of alerts(); track a.id) {
              <li><span class="pill sq" [class.bad]="a.severity === 'danger'" [class.warn]="a.severity !== 'danger'">{{ a.kind }}</span><span class="spacer">{{ a.text }}{{ a.driverName ? ' · ' + a.driverName : '' }}</span><span class="muted small">{{ agoTxt(a.atUtc) }}</span></li>
            } @empty { <li class="empty">No alerts.</li> }</ul></section></main>
        }
        @case ('audit') {
          <main class="page-body"><section class="card clip">
            <div class="row-sb pad"><h2>Audit log</h2></div>
            <ul class="feed">@for (a of audit(); track $index) {
              <li><span class="muted small num" style="width:130px">{{ fmt(a.atUtc, 'd MMM, h:mm a') }}</span><span class="spacer"><b>{{ a.action }}</b>{{ a.detail ? ' · ' + a.detail : '' }}</span><span class="muted small">{{ a.by }}</span></li>
            } @empty { <li class="empty">No changes recorded.</li> }</ul></section></main>
        }
      }

      @if (playback()) { <sg-playback-dialog [vehicle]="d.live" (closed)="playback.set(false)" /> }
      @if (editOpen()) { <sg-vehicle-form-drawer [edit]="d" (closed)="editOpen.set(false)" (saved)="editOpen.set(false); reload()" /> }
      @if (uploadDoc(); as doc) {
        <sg-doc-upload-dialog owner="vehicle" [ownerId]="d.live.id" [docType]="doc.docType" [label]="doc.label" (closed)="uploadDoc.set(null)" (uploaded)="uploadDoc.set(null); reload()" />
      }
      @if (serviceOpen()) {
        <sg-dialog title="Schedule service · {{ d.live.plate }}" (closed)="serviceOpen.set(false)">
          <label class="field">Service date<input type="date" [(ngModel)]="serviceDate" [min]="today" /></label>
          <label class="field">Note<textarea rows="2" [(ngModel)]="serviceNote" placeholder="e.g. 18,000 km service"></textarea></label>
          <ng-container foot><button type="button" class="btn" (click)="serviceOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="!serviceDate" (click)="schedule()">Schedule</button></ng-container>
        </sg-dialog>
      }
      @if (confirmDelete()) {
        <sg-dialog title="Delete vehicle · {{ d.live.plate }}" width="min(460px, calc(100vw - 32px))" (closed)="deleting() || confirmDelete.set(false)">
          <p class="del-warn">This permanently removes <b>{{ d.live.plate }}</b>{{ d.live.model ? ' (' + d.live.model + ')' : '' }} from this company. Any tracker link is unlinked and it stops showing on the fleet, lists and reports.</p>
          <p class="del-note">The record is archived (soft-deleted), not erased — its trips and history stay in the database. Contact support if it ever needs to be restored.</p>
          <ng-container foot>
            <button type="button" class="btn" (click)="confirmDelete.set(false)" [disabled]="deleting()">Cancel</button>
            <button type="button" class="btn danger" (click)="deleteVehicle()" [disabled]="deleting()">{{ deleting() ? 'Deleting…' : 'Delete vehicle' }}</button>
          </ng-container>
        </sg-dialog>
      }
    } @else if (notFound()) {
      <div class="page-body"><div class="card card-pad empty">Vehicle not found in this company. <a routerLink="/vehicles/register">Back to register</a></div></div>
    } @else {
      <div class="page-body"><div class="skeleton" style="height:140px"></div><div class="skeleton" style="height:400px"></div></div>
    }
  `,
  styles: [`
    .hero { background: #fff; border-bottom: 1px solid var(--sg-line); padding: 14px 24px 0; }
    .crumb { font-size: 12px; color: var(--sg-muted); } .crumb a { text-decoration: none; font-weight: 600; }
    .h-row { display: flex; flex-wrap: wrap; align-items: center; gap: 18px; margin-top: 12px; }
    .photo { width: 132px; height: 88px; border-radius: 12px; background: #EEF2F1 center/cover no-repeat; border: 1px solid var(--sg-line); display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 4px; color: var(--sg-muted); font-size: 11px; position: relative; overflow: hidden; }
    .photo.can-edit { cursor: pointer; }
    .photo .photo-act { position: absolute; inset: auto 0 0 0; padding: 3px 0; text-align: center; font-size: 11px; font-weight: 600; color: #fff; background: rgba(15, 23, 42, .62); opacity: 0; transition: opacity .15s; }
    .photo.can-edit:hover .photo-act, .photo.can-edit:focus-within .photo-act { opacity: 1; }
    .h-mid { flex: 1 1 320px; min-width: 0; }
    .h-title { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    h1 { margin: 0; font-size: 26px; font-weight: 800; letter-spacing: -0.01em; }
    .h-title .pill { padding: 4px 10px; }
    .h-sub { margin-top: 6px; font-size: 14px; color: var(--sg-ink-2); } .h-sub2 { margin-top: 2px; font-size: 12px; color: var(--sg-muted); }
    .h-acts { display: flex; flex-wrap: wrap; gap: 8px; }
    .h-acts .btn.lg { height: 40px; }
    .tabs { margin-top: 14px; }
    .dis { opacity: .45; pointer-events: none; }
    .pop-wrap { position: relative; display: inline-flex; }
    .pop { position: absolute; top: calc(100% + 6px); right: 0; z-index: 80; min-width: 200px; background: #fff; border: 1px solid var(--sg-line); border-radius: 12px; box-shadow: var(--shadow-pop); padding: 6px; display: flex; flex-direction: column; }
    .menu a, .menu button { text-align: left; padding: 8px 10px; border-radius: 8px; border: 0; background: transparent; color: var(--sg-ink); text-decoration: none; font-size: 13px; cursor: pointer; }
    .menu a:hover, .menu button:hover { background: var(--sg-selected); }
    .menu .danger { color: var(--bad-fg); }
    .menu .danger:hover { background: var(--bad-bg); }
    .menu-sep { height: 1px; background: var(--sg-line); margin: 5px 4px; }
    .del-warn { margin: 0 0 10px; font-size: 14px; color: var(--sg-ink); line-height: 1.55; }
    .del-note { margin: 0; font-size: 12.5px; color: var(--sg-muted); line-height: 1.5; }
    .grid { padding: 20px 24px 28px; display: flex; flex-wrap: wrap; gap: 16px; align-items: flex-start; }
    .col-main { flex: 999 1 560px; min-width: 0; display: flex; flex-direction: column; gap: 16px; }
    .col-side { flex: 1 1 320px; min-width: 0; display: flex; flex-direction: column; gap: 16px; }
    .clip { overflow: hidden; }
    .mini { position: relative; height: 300px; background: #EDF2EE; }
    .mini-map { position: absolute; inset: 0; }
    .lbl { position: absolute; z-index: 500; left: 14px; top: 14px; padding: 6px 10px; border-radius: 8px; background: #fff; font-size: 12px; font-weight: 600; box-shadow: var(--shadow-card); }
    .loc { display: flex; flex-wrap: wrap; align-items: center; gap: 14px; padding: 14px 16px; }
    .l-t { font-size: 15px; font-weight: 700; }
    .small { font-size: 12px; }
    .tele { display: grid; grid-template-columns: repeat(auto-fit, minmax(140px, 1fr)); gap: 12px; }
    .tele > div { background: #fff; border: 1px solid var(--sg-line); border-radius: 12px; padding: 12px 14px; }
    .tele .k { font-size: 12px; color: var(--sg-muted); }
    .tele .v { font-size: 20px; font-weight: 800; margin-top: 2px; font-variant-numeric: tabular-nums; }
    .tele .v span { font-size: 12px; font-weight: 600; color: var(--sg-muted); }
    .gsm { display: flex; align-items: flex-end; gap: 3px; height: 26px; margin-top: 2px; }
    .gsm span:not(.g-l) { width: 6px; border-radius: 2px; }
    .g-l { font-size: 12px; font-weight: 600; margin-left: 6px; }
    .row-sb { display: flex; justify-content: space-between; align-items: center; gap: 10px; }
    .pad { padding: 14px 16px; }
    .segbar { display: flex; height: 14px; border-radius: 7px; overflow: hidden; margin-top: 12px; background: var(--sg-line); }
    .legend { display: flex; flex-wrap: wrap; gap: 16px; margin-top: 8px; font-size: 12px; color: var(--sg-ink-2); }
    .events { list-style: none; margin: 14px 0 0; padding: 0; display: flex; flex-direction: column; gap: 10px; font-size: 13px; }
    .events li { display: flex; gap: 12px; } .events .t { width: 52px; color: var(--sg-muted); }
    .linkbtn { border: 0; background: transparent; color: var(--sg-primary); font-weight: 600; cursor: pointer; padding: 0; font-size: 13px; }
    .linkbtn:disabled { opacity: .5; }
    .strong { font-size: 13px; font-weight: 600; text-decoration: none; }
    .drv { display: flex; align-items: center; gap: 12px; margin-top: 12px; color: var(--sg-ink); text-decoration: none; }
    .dn { display: block; font-size: 15px; font-weight: 700; }
    .score { text-align: right; display: flex; flex-direction: column; } .score b { font-size: 18px; font-weight: 800; } .score span { font-size: 11px; }
    .three { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; margin-top: 14px; }
    .three .btn { height: 36px; font-size: 12px; }
    .svc { background: var(--warn-surface); border-color: var(--warn-line); }
    .s-t { font-size: 14px; font-weight: 700; color: var(--warn-fg); } .s-d { font-size: 13px; color: #78350F; margin-top: 4px; }
    .sm-dark { margin-top: 12px; height: 36px; border: 0; background: var(--warn-fg); color: #fff; font-weight: 700; }
    .sm-dark:hover:not(:disabled) { background: #78350F !important; color: #fff !important; }
    dl.one { grid-template-columns: 1fr; }
    dl.one > div { display: flex; justify-content: space-between; gap: 10px; }
    dl.one dd { margin: 0; text-align: right; }
    .docs { list-style: none; margin: 12px 0 0; padding: 0; display: flex; flex-direction: column; gap: 10px; font-size: 13px; }
    .docs li { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
    .feed { list-style: none; margin: 0; padding: 0 16px 8px; }
    .feed li { display: flex; align-items: center; gap: 12px; padding: 12px 0; border-top: 1px solid var(--sg-line-3); font-size: 13px; }
    /* Phone: hero + cards shrink to 12px gutters, h1 to 20px, mini-map 240px, action buttons grow
       to 42px (44pt tap targets), telemetry tiles stay auto-fit but drop to one row of 2 at 375. */
    @media (max-width: 640px) {
      .hero { padding: 12px 12px 0; }
      .h-row { gap: 12px; margin-top: 10px; }
      .photo { width: 100%; max-width: none; height: 160px; flex: 1 1 100%; }
      .h-mid { flex: 1 1 100%; }
      h1 { font-size: 20px; }
      .h-sub { font-size: 13px; }
      .h-acts { gap: 6px; width: 100%; }
      .h-acts .btn { min-height: 42px; flex: 1 1 auto; }
      .h-acts .btn.lg { height: 42px; }
      .grid { padding: 12px; gap: 12px; }
      .col-main, .col-side { flex: 1 1 100%; }
      .mini { height: 240px; }
      .tele { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; }
      .tele > div { padding: 10px 12px; }
      .tele .v { font-size: 17px; }
      .three .btn { height: 42px; font-size: 12.5px; }
      .pad { padding: 12px; }
      .loc { gap: 10px; padding: 12px; }
      .pop { left: 8px; right: 8px; min-width: 0; }
    }
  `],
})
export class VehicleDetailPage implements OnDestroy {
  private api = inject(FleetApi);
  private live = inject(FleetLiveService);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);
  private activatedRoute = inject(ActivatedRoute);
  private editParam = queryParam('edit');
  private loader = inject(GoogleMapsLoaderService);
  private destroy = inject(DestroyRef);
  private miniEl = viewChild<ElementRef<HTMLDivElement>>('mini');

  /** route params via withComponentInputBinding() */
  id = routeParam('id') as Signal<string>;
  tabParam = routeParam('tab');

  v = signal<VehicleDetail | null>(null);
  activity = signal<TodayActivity | null>(null);
  route = signal<RoutePoint[]>([]);
  trips = signal<TripRow[]>([]);
  alerts = signal<AlertItem[]>([]);
  audit = signal<AuditEntry[]>([]);
  notFound = signal(false);
  playback = signal(false); editOpen = signal(false); more = signal(false); serviceOpen = signal(false);
  confirmDelete = signal(false); deleting = signal(false);
  uploadDoc = signal<DocumentInfo | null>(null);
  uploadingPhoto = signal(false);
  /** As the old /vehicles/:id/edit route required. */
  readonly canUpdate = inject(AuthService).hasPermission('Vehicle.Update');
  canEditVehicle = () => this.canUpdate && !this.tenant.isAllCompanies();
  readonly canDeletePerm = inject(AuthService).hasPermission('Vehicle.Delete');
  canDelete = () => this.canDeletePerm && !this.tenant.isAllCompanies();
  serviceDate = ''; serviceNote = '';
  readonly today = new Date().toISOString().slice(0, 10);

  tab = computed<Tab>(() => (this.tabParam() as Tab) || 'overview');
  st = computed(() => STATUS[this.v()?.live.status ?? 'Offline']);
  statusPill = computed(() => {
    const l = this.v()?.live; if (!l) return '';
    if (l.status === 'NoGps') return 'No tracker';
    const acc = l.ignition == null ? '' : ` · ACC ${l.ignition ? 'on' : 'off'}`;
    return `${STATUS[l.status].label}${l.status === 'Moving' ? ` · ${Math.round(l.speedKmh ?? 0)} km/h` : acc}`;
  });
  specLine = computed(() => {
    const d = this.v(); if (!d) return '';
    return [d.live.model, d.live.year, d.color, d.seats ? `${d.seats} seats` : null, d.fuelType].filter(Boolean).join(' · ');
  });
  tabs = computed(() => {
    const d = this.v();
    return [
      { key: 'overview', label: 'Overview' }, { key: 'live', label: 'Live & history' }, { key: 'trips', label: 'Trips' }, { key: 'fuel', label: 'Fuel' },
      { key: 'maintenance', label: 'Maintenance', badge: d?.openMaintenance || (d?.serviceDue ? 1 : 0) }, { key: 'documents', label: 'Documents' },
      { key: 'assignments', label: 'Assignments' }, { key: 'alerts', label: 'Alerts' }, { key: 'audit', label: 'Audit log' },
    ] as { key: Tab; label: string; badge?: number }[];
  });
  codeLine = computed(() => { const l = this.v()?.live; return l ? [l.vehicleCode, l.branchName, l.fleetGroupName].filter(Boolean).join(' · ') : ''; });
  gsmBars = computed(() => Math.min(4, Math.round(((this.v()?.live.gsmSignal ?? 0) / 5) * 4)));
  gsmLabel = computed(() => (this.v()?.live.gsmSignal == null ? 'No data' : ['No signal', 'Weak', 'Fair', 'Good', 'Good'][this.gsmBars()]));
  segments = computed(() => {
    const a = this.activity(); if (!a) return [];
    const from = new Date(a.fromUtc).getTime(), to = new Date(a.toUtc).getTime(), span = Math.max(1, to - from);
    return a.segments.map((s) => ({
      kind: s.kind, color: SEG_COLOR[s.kind] ?? '#CBD5D3',
      pct: ((new Date(s.endUtc).getTime() - new Date(s.startUtc).getTime()) / span) * 100,
      from: fmtDate(s.startUtc, 'HH:mm'), to: fmtDate(s.endUtc, 'HH:mm'),
    }));
  });
  gmaps = computed(() => { const l = this.v()?.live; return l?.lat != null ? `https://www.google.com/maps?q=${l.lat},${l.lng}` : null; });

  fmt = fmtDate; agoTxt = ago; durTxt = dur; kmTxt = km;
  hhmm = (iso: string) => fmtDate(iso, 'HH:mm');
  heading = (c?: number | null) => HEADING[Math.round(((c ?? 0) % 360) / 45) % 8];
  type = (a: AssignmentBrief) => TYPE_LABEL[a.type];
  period = (a: AssignmentBrief) => {
    const s = fmtDate(a.startUtc), end = a.returnedUtc ?? a.expectedReturnUtc;
    if (!end) return `${s} – open`;
    const e = fmtDate(end);
    return s === e ? s : `${fmtDate(a.startUtc, 'd MMM').replace(/^0/, '')} – ${e}`;
  };
  asnLabel = (a: AssignmentBrief) => a.isOverdue ? 'Overdue' : a.status;
  asnCls = (a: AssignmentBrief) => a.isOverdue ? 'bad' : a.status === 'Active' ? 'teal' : a.status === 'Completed' ? 'neutral' : a.status === 'Cancelled' ? 'neutral' : 'warn';
  docCls = (d: DocumentInfo) => DOC_STATE[d.state].cls;
  docText = (d: DocumentInfo) => d.state === 'Valid' && d.expiresOn ? `Valid · to ${fmtDate(d.expiresOn)}` : d.state === 'ExpiringSoon' ? `Expires ${fmtDate(d.expiresOn)}` : DOC_STATE[d.state].label;

  private map?: google.maps.Map;
  private mapFor?: HTMLElement;
  private routeLine?: google.maps.Polyline;
  private pin?: google.maps.marker.AdvancedMarkerElement;

  constructor() {
    effect(() => {
      const id = Number(this.id());
      this.tenant.version();
      untracked(() => this.load(id));
    });
    // The old edit page's address (/vehicles/:id/edit) redirects here with ?edit=1.
    effect(() => {
      if (!this.v() || this.editParam() !== '1') return;
      untracked(() => {
        if (this.canEditVehicle()) this.editOpen.set(true);
        void this.router.navigate([], { relativeTo: this.activatedRoute, queryParams: { edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
      });
    });
    effect(() => {
      const t = this.tab(); const d = this.v();
      if (!d) return;
      untracked(() => {
        if (t === 'trips') this.api.vehicleTrips(d.live.id).subscribe((x) => this.trips.set(x));
        if (t === 'alerts') this.api.alerts(d.live.id).subscribe((x) => this.alerts.set(x));
        if (t === 'audit') this.api.audit('Vehicle', d.live.id).subscribe((x) => this.audit.set(x));
      });
    });
    // view query is a signal → (re)build the map whenever the Overview element appears
    effect(() => { const el = this.miniEl()?.nativeElement; untracked(() => setTimeout(() => void this.syncMiniMap(el))); });
    this.live.acquire();
    this.live.vehicle$.pipe(takeUntilDestroyed(this.destroy)).subscribe((u) => {
      const d = this.v();
      if (d && u.id === d.live.id) { this.v.set({ ...d, live: u }); this.drawPin(); }
    });
  }

  reload(): void { this.load(Number(this.id())); }

  /** Soft-delete this vehicle after confirmation, then return to the register. */
  deleteVehicle(): void {
    const d = this.v();
    if (!d || this.deleting()) return;
    this.deleting.set(true);
    this.api.deleteVehicle(d.live.id).subscribe({
      next: () => {
        this.deleting.set(false);
        this.confirmDelete.set(false);
        this.toast.show(`${d.live.plate} deleted`);
        void this.router.navigate(['/vehicles']);
      },
      error: () => { this.deleting.set(false); this.toast.error('Could not delete the vehicle. Please try again.'); },
    });
  }

  /** A new main photo for the vehicle (uploaded as VehicleImage and made primary, as the old wizard did). */
  uploadPhoto(vehicleId: number, ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.uploadingPhoto.set(true);
    this.api.uploadVehiclePhoto(vehicleId, file).subscribe({
      next: () => { this.uploadingPhoto.set(false); this.toast.show('Photo saved'); this.reload(); },
      error: () => this.uploadingPhoto.set(false),
    });
  }

  private load(id: number): void {
    this.notFound.set(false);
    let first = true; // a second answer only adds the driver's safety score
    this.api.vehicle(id).subscribe({
      next: (d) => {
        this.v.set(d);
        if (!first) return;
        first = false;
        if (d.live.status !== 'NoGps') {
          this.api.vehicleActivity(id).subscribe((a) => {
            this.activity.set(a);
            this.api.vehicleRoute(id, a.fromUtc, a.toUtc).subscribe((r) => { this.route.set(r); this.drawRoute(); });
          });
        } else this.activity.set({ fromUtc: new Date().toISOString(), toUtc: new Date().toISOString(), segments: [], movingMin: 0, idleMin: 0, parkedMin: 0, distanceKm: 0, maxSpeedKmh: 0, events: [] });
      },
      error: (e) => { if (e.status === 404) this.notFound.set(true); },
    });
  }

  /** The mini map element appears/disappears with the Overview tab, so (re)create it when needed. */
  private async syncMiniMap(el: HTMLDivElement | undefined): Promise<void> {
    if (el && el !== this.mapFor) {
      this.teardownMap();
      this.mapFor = el;
      const ok = await this.loader.load();
      if (!ok || this.loader.authFailed) { this.mapFor = undefined; return; }
      await this.loader.importLibrary('maps');
      await this.loader.importLibrary('marker');
      // the Overview tab may have been left before the library finished loading
      if (this.miniEl()?.nativeElement !== el) { this.mapFor = undefined; return; }
      const l = this.v()?.live;
      this.map = new google.maps.Map(el, {
        center: { lat: l?.lat ?? 31.52, lng: l?.lng ?? 74.35 },
        zoom: 12,
        maxZoom: 20,
        backgroundColor: '#EEF2F1',
        disableDefaultUI: true,
        clickableIcons: false,
        gestureHandling: 'cooperative',
        mapId: (environment as { googleMapsMapId?: string }).googleMapsMapId?.trim() || 'DEMO_MAP_ID',
      });
      this.routeLine = undefined; this.pin = undefined;
      this.drawRoute(); this.drawPin();
    } else if (!el && this.map) {
      this.teardownMap();
    }
  }

  private teardownMap(): void {
    this.pin && (this.pin.map = null);
    this.routeLine?.setMap(null);
    this.pin = undefined; this.routeLine = undefined;
    this.map = undefined; this.mapFor = undefined;
  }

  ngOnDestroy(): void { this.live.release(); this.teardownMap(); }

  private drawRoute(): void {
    if (!this.map) return;
    this.routeLine?.setMap(null);
    const pts = this.route().map((p) => ({ lat: p.lat, lng: p.lng }));
    if (pts.length > 1) {
      // dashed teal route — base line transparent, dashes drawn as repeated symbols
      this.routeLine = new google.maps.Polyline({
        map: this.map,
        path: pts,
        strokeColor: '#0B7A70',
        strokeOpacity: 0,
        icons: [{ icon: { path: 'M 0,-1 0,1', strokeOpacity: 1, strokeColor: '#0B7A70', strokeWeight: 5, scale: 1 }, offset: '0', repeat: '14px' }],
      });
      const bounds = new google.maps.LatLngBounds();
      for (const p of pts) bounds.extend(p);
      this.map.fitBounds(bounds, 40);
    }
    this.drawPin();
  }

  private drawPin(): void {
    const l = this.v()?.live;
    if (!this.map || !l || l.lat == null || l.lng == null) return;
    const content = vehicleMarkerElement(l, true, true);
    if (!this.pin) {
      this.pin = new google.maps.marker.AdvancedMarkerElement({ map: this.map, position: { lat: l.lat, lng: l.lng }, content });
    } else {
      this.pin.position = { lat: l.lat, lng: l.lng };
      this.pin.content = content;
    }
    if (!this.routeLine) { this.map.setCenter({ lat: l.lat, lng: l.lng }); this.map.setZoom(13); }
  }

  async copyLocation(): Promise<void> {
    const l = this.v()?.live; if (!l || l.lat == null) return;
    const txt = `${l.plate}: ${l.address ?? ''} (${l.lat.toFixed(5)}, ${l.lng!.toFixed(5)}) https://www.google.com/maps?q=${l.lat},${l.lng}`;
    try { await navigator.clipboard.writeText(txt); this.toast.show('Location copied'); } catch { this.toast.show(txt, 'info', 10000); }
  }

  share(): void {
    const d = this.v(); if (!d) return;
    this.api.share(d.live.id).subscribe(async (s) => {
      try { await navigator.clipboard.writeText(s.url); this.toast.show(`Live link for ${d.live.plate} copied · expires ${fmtDate(s.expiresUtc, 'h:mm a')}`); }
      catch { this.toast.show(`Live link: ${s.url}`, 'info', 12000); }
    });
  }

  schedule(): void {
    const d = this.v(); if (!d || !this.serviceDate) return;
    this.api.scheduleService([d.live.id], this.serviceDate, this.serviceNote || undefined).subscribe(() => {
      this.toast.show(`Service scheduled for ${this.serviceDate}`); this.serviceOpen.set(false); this.serviceNote = ''; this.reload();
    });
  }

  yard(): void {
    const d = this.v(); if (!d) return;
    this.api.yardMove(d.live.id).subscribe(() => { this.toast.show(`${d.live.plate} marked as yard move for 2 h`); this.reload(); });
  }
}
