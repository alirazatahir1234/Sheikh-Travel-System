import { queryParam, routeParam } from '../core/route-signals';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked, Signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { FleetApi } from '../core/fleet-api.service';
import { DOC_STATE, DUTY, STATUS, TYPE_LABEL, ago, dur, fmtDate } from '../core/format';
import { AssignmentBrief, DocumentInfo, DriverDetail, DriverProfileData, DutyLog, DutyStatus, FormChoices, SafetyEvent } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DocUploadDialogComponent } from '../shared/doc-upload-dialog.component';
import { IconComponent } from '../shared/icon.component';
import { DialogComponent } from '../shared/ui';
import { toZonedDateInput } from '../../../core/utils/zoned-time.util';
import { DRIVER_GENDERS, DRIVER_NATIONALITIES, SETTABLE_DRIVER_STATUSES } from './driver-choices';
import { adultBornBy } from './drivers-layout.component';

type Tab = 'overview' | 'trips' | 'safety' | 'duty' | 'documents' | 'assignments' | 'timeline';

@Component({
  selector: 'sg-driver-detail-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, FormsModule, IconComponent, DialogComponent, DocUploadDialogComponent],
  template: `
    @if (d(); as d) {
      <div class="hero">
        <div class="crumb"><a routerLink="/drivers">Drivers</a> / {{ d.row.name }}</div>
        <div class="h-row">
          <label class="big-av" [class.can-edit]="canEditProfile()" [attr.title]="canEditProfile() ? (d.photoUrl ? 'Change photo' : 'Add photo') : null">
            @if (d.photoUrl) { <img [src]="d.photoUrl" alt="" /> } @else { {{ d.row.initials }} }
            @if (canEditProfile()) { <input type="file" accept="image/*" hidden [disabled]="uploadingPhoto()" (change)="uploadPhoto(d.row.id, $event)" /> }
            <span class="presence" [style.background]="dutyMeta().dot"></span>
          </label>
          <div class="h-mid">
            <div class="h-title">
              <h1>{{ d.row.name }}</h1>
              <span class="pill" [style.background]="dutyMeta().bg" [style.color]="dutyMeta().fg">{{ d.row.duty === 'OnLeave' ? 'On leave' : dutyMeta().label }}{{ d.row.vehiclePlate && d.row.availability !== 'OffDuty' ? ' · ' + d.row.vehiclePlate : '' }}</span>
              <span class="pill" [class.ok]="d.row.verification === 'Verified'" [class.warn]="d.row.verification === 'Pending'" [class.bad]="d.row.verification === 'Rejected'">{{ d.row.verification }}</span>
              @if (d.row.licenseSeverity === 2) { <span class="pill bad">Cannot dispatch</span> }
            </div>
            <div class="h-sub">Driver · {{ d.address ?? 'Address not set' }} · {{ d.row.phone }}</div>
          </div>
          <div class="h-acts">
            <span class="seg" role="radiogroup" aria-label="Duty status">
              @for (o of dutyOptions; track o.v) {
                <button type="button" role="radio" [attr.aria-checked]="d.row.duty === o.v" [class.on]="d.row.duty === o.v" (click)="setDuty(o.v)" [disabled]="busy() || tenant.isAllCompanies()">{{ o.l }}</button>
              }
            </span>
            <a class="btn lg" [href]="d.phoneE164 ? 'https://wa.me/' + d.phoneE164.replace('+', '') : null" target="_blank" rel="noopener" [class.dis]="!d.phoneE164"><sg-icon name="chat" [size]="16" />WhatsApp</a>
            <a class="btn lg primary" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ driverId: d.row.id }" [class.dis]="d.row.blocked">Assign vehicle</a>
            <span class="pop-wrap">
              <button type="button" class="btn icon lg" aria-label="More actions" (click)="more.set(!more())"><sg-icon name="more" /></button>
              @if (more()) {
                <div class="pop menu" role="menu">
                  @if (canUpdate) { <button role="menuitem" type="button" (click)="openEdit(); more.set(false)">Edit profile</button> }
                  @if (d.phoneE164) { <a role="menuitem" [href]="'tel:' + d.phoneE164">Call</a> }
                  @if (d.row.verification === 'Pending') { <a role="menuitem" routerLink="/drivers/verification">Review verification</a> }
                </div>
              }
            </span>
          </div>
        </div>
        <nav class="tabs" aria-label="Driver sections">
          @for (t of tabs; track t.key) {
            <a [routerLink]="t.key === 'overview' ? ['/drivers', d.row.id] : ['/drivers', d.row.id, t.key]" [class.active]="tab() === t.key">{{ t.label }}</a>
          }
        </nav>
      </div>

      @switch (tab()) {
        @case ('overview') {
          <main class="grid">
            <div class="col-main">
              <section class="card card-pad safety">
                <div class="score-ring">
                  <svg width="150" height="150" viewBox="0 0 150 150" role="img" [attr.aria-label]="'Safety score ' + d.safety.score + ' out of 100'">
                    <circle cx="75" cy="75" r="62" fill="none" stroke="#E3E9E8" stroke-width="14" />
                    <circle cx="75" cy="75" r="62" fill="none" [attr.stroke]="scoreColor(d.safety.score)" stroke-width="14" stroke-linecap="round"
                            [attr.stroke-dasharray]="(d.safety.score / 100) * 389.6 + ' 390'" transform="rotate(-90 75 75)" />
                  </svg>
                  <div class="ring-t"><span class="num">{{ d.safety.score }}</span><span>safety score</span></div>
                </div>
                <div class="s-body">
                  <div class="row-sb"><h2>Safety · last 7 days</h2><span class="pill sq teal">Top {{ d.safety.rank }} of {{ d.safety.of }} drivers</span></div>
                  <div class="muted small" style="margin-top:4px">Overall driver score · safety {{ d.safety.gpsSafety }} (weights from GPS settings)</div>
                  <div class="four">
                    <div><b>{{ d.safety.harshBrakes }}</b><span>Harsh braking</span></div>
                    <div><b>{{ d.safety.harshAccels }}</b><span>Harsh accel.</span></div>
                    <div [class.hot]="d.safety.overspeeds > 0"><b>{{ d.safety.overspeeds }}</b><span>Overspeed</span></div>
                    <div><b>{{ d.safety.idlingMin }}<small> min</small></b><span>Idling</span></div>
                  </div>
                </div>
              </section>

              <section class="card card-pad">
                <div class="row-sb"><h2>Driving hours this week</h2><span class="muted small">{{ durTxt(d.weekDriveMin) }} · {{ d.weekKm }} km</span></div>
                <div class="bars" role="img" aria-label="Driving hours per day">
                  @for (w of d.week; track w.day) {
                    <div class="b"><span class="b-v">{{ w.hours ? w.hours + ' h' : 'off' }}</span><span class="b-bar" [style.height.px]="Math.max(4, w.hours * 26)" [style.background]="w.isToday ? '#0B7A70' : '#9ED9D1'"></span></div>
                  }
                </div>
                <div class="days">@for (w of d.week; track w.day) { <span [class.today]="w.isToday">{{ w.isToday ? 'Today' : w.day }}</span> }</div>
              </section>

              <section class="card clip">
                <div class="row-sb pad"><h2>Recent trips</h2><a class="strong" [routerLink]="['/drivers', d.row.id, 'trips']">All trips →</a></div>
                <div class="tbl-wrap"><table class="tbl" style="min-width:620px"><thead><tr><th>Date</th><th>Route</th><th>Vehicle</th><th>Distance</th><th>Duration</th><th>Events</th></tr></thead><tbody>
                  @for (t of d.recentTrips; track t.id) {
                    <tr><td>{{ tripDate(t.startUtc) }}</td><td>{{ t.route }}</td><td>{{ t.vehiclePlate }}</td><td class="num">{{ t.distanceKm != null ? t.distanceKm + ' km' : '—' }}</td>
                      <td>{{ t.durationMin != null ? durTxt(t.durationMin) : '—' }}</td>
                      <td><span class="pill sq" [class.ok]="t.events === 'Clean'" [class.warn]="t.events.includes('overspeed') || t.events.includes('harsh')" [class.neutral]="t.events.startsWith('ASN')">{{ t.events }}</span></td></tr>
                  } @empty { <tr><td colspan="6" class="empty">No trips in the last 30 days.</td></tr> }
                </tbody></table></div>
              </section>
            </div>

            <aside class="col-side">
              <section class="card card-pad">
                <div class="eyebrow">Current vehicle</div>
                @if (d.currentAssignment; as a) {
                  <a class="veh" [routerLink]="['/vehicles', a.vehicleId]">
                    <span class="vt" [style.background]="d.currentVehicleStatus ? st(d.currentVehicleStatus).bg : '#EEF2F1'" [style.color]="d.currentVehicleStatus ? st(d.currentVehicleStatus).fg : '#33433F'">
                      <sg-icon name="truck" [size]="20" /></span>
                    <span><b style="display:block;font-size:15px">{{ a.vehiclePlate }}</b><span class="muted small">{{ d.currentVehicleModel }} · {{ (d.currentVehicleStatus ? st(d.currentVehicleStatus).label : '').toLowerCase() }} at {{ (d.currentVehiclePlace ?? '').split(',')[0] }}</span></span>
                  </a>
                  <div class="muted small" style="margin-top:10px">{{ a.number }} · {{ typeLabel(a).toLowerCase() }} · since {{ fmt(a.startUtc) }} ({{ daysSince(a.startUtc) }} days)</div>
                  <div class="two">
                    <a class="btn md" routerLink="/vehicles" [queryParams]="{ vehicle: a.vehicleId }"><sg-icon name="target" [size]="15" />Track live</a>
                    <a class="btn md" [routerLink]="['/fleet/assignments', a.id]">End assignment</a>
                  </div>
                } @else {
                  <p class="muted" style="margin:12px 0">No vehicle assigned.</p>
                  <a class="btn md dashed-primary" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ driverId: d.row.id }" [class.dis]="d.row.blocked">+ Assign vehicle</a>
                }
              </section>

              <section class="card card-pad">
                <div class="row-sb"><span class="eyebrow">Profile</span><span class="small" style="font-weight:700;color:#92400E">{{ d.profileCompletePct }}% complete</span></div>
                <div class="prog"><span [style.width.%]="d.profileCompletePct"></span></div>
                <dl class="kv" style="margin-top:12px">
                  <div><dt>Phone</dt><dd>{{ d.row.phone }}</dd></div>
                  <div><dt>Email</dt><dd>{{ d.email ?? 'Not set' }}</dd></div>
                  <div><dt>Date of birth</dt><dd>{{ d.dateOfBirth ? fmt(d.dateOfBirth) : 'Not set' }}</dd></div>
                  <div><dt>Nationality</dt><dd>{{ d.nationality ?? 'Not set' }}</dd></div>
                  <div><dt>Address</dt><dd>{{ d.address ?? 'Not set' }}</dd></div>
                  <div><dt>Branch</dt><dd>{{ d.branchName ?? 'Not set' }}</dd></div>
                  <div><dt>Department</dt><dd>{{ d.department ?? 'Not set' }}</dd></div>
                  <div><dt>Hire date</dt><dd>{{ d.hireDate ? fmt(d.hireDate) : 'Not set' }}</dd></div>
                  <div><dt>Emergency contact</dt><dd>{{ d.emergencyContact ?? 'Not set' }}</dd></div>
                  <div><dt>CNIC</dt><dd class="num">{{ maskedCnic(d.cnic) }}</dd></div>
                  @if (d.isActive === false) { <div><dt>Account</dt><dd>Inactive: cannot log in or be assigned</dd></div> }
                </dl>
                @if (canUpdate && d.profileCompletePct < 100) { <button type="button" class="btn md" style="margin-top:14px;width:100%" (click)="openEdit()" [disabled]="tenant.isAllCompanies()">Complete profile</button> }
              </section>

              <section class="card card-pad">
                <div class="eyebrow">License &amp; documents</div>
                <div class="lic" [class.bad]="d.row.licenseSeverity === 2" [class.warn]="d.row.licenseSeverity === 1">
                  <div class="row-sb"><b class="num">{{ d.row.licenseNo ?? 'No license' }}</b><span class="pill sq" [class.ok]="d.row.licenseSeverity === 0" [class.warn]="d.row.licenseSeverity === 1" [class.bad]="d.row.licenseSeverity === 2">{{ ['Valid', 'Expiring', 'Expired'][d.row.licenseSeverity] }}</span></div>
                  <div class="muted small" style="margin-top:4px">{{ licLine() }}</div>
                </div>
                <ul class="docs">
                  @for (doc of d.documents; track doc.docType) {
                    <li><span>{{ doc.label }}</span>
                      @if (doc.state === 'Missing') { <button type="button" class="linkbtn" (click)="upload.set(doc)" [disabled]="tenant.isAllCompanies()">+ Upload</button> }
                      @else { <span class="pill sq" [class]="docCls(doc)">{{ doc.state === 'Valid' ? 'Verified' : docLabel(doc) }}</span> }
                    </li>
                  }
                </ul>
              </section>
            </aside>
          </main>
        }
        @case ('trips') {
          <main class="page-body"><section class="card clip"><div class="row-sb pad"><h2>Trips · last 30 days</h2></div>
            <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Date</th><th>Route</th><th>Vehicle</th><th>Distance</th><th>Duration</th><th>Events</th></tr></thead><tbody>
              @for (t of d.recentTrips; track t.id) { <tr><td>{{ tripDate(t.startUtc) }}</td><td>{{ t.route }}</td><td>{{ t.vehiclePlate }}</td><td>{{ t.distanceKm != null ? t.distanceKm + ' km' : '—' }}</td><td>{{ t.durationMin != null ? durTxt(t.durationMin) : '—' }}</td><td>{{ t.events }}</td></tr> }
              @empty { <tr><td colspan="6" class="empty">No trips.</td></tr> }
            </tbody></table></div></section></main>
        }
        @case ('safety') {
          <main class="page-body"><section class="card clip"><div class="row-sb pad"><h2>Safety events · 30 days</h2></div>
            <ul class="feed">@for (e of events(); track e.id) {
              <li><span class="pill sq" [class.bad]="e.kind === 'Overspeed'" [class.warn]="e.kind !== 'Overspeed'">{{ e.kind }}</span><span class="spacer">{{ e.detail }} · {{ e.vehiclePlate }}</span><span class="muted small">{{ fmt(e.atUtc, 'd MMM, h:mm a') }}</span></li>
            } @empty { <li class="empty">No safety events. 👏</li> }</ul></section></main>
        }
        @case ('duty') {
          <main class="page-body"><section class="card clip"><div class="row-sb pad"><h2>Duty log</h2></div>
            <ul class="feed">@for (l of dutyLog(); track $index) {
              <li><span class="muted small num" style="width:140px">{{ fmt(l.atUtc, 'd MMM, h:mm a') }}</span><span class="spacer"><b>{{ dutyLabel(l.duty) }}</b></span><span class="muted small">{{ l.by }}</span></li>
            } @empty { <li class="empty">No duty changes recorded.</li> }</ul></section></main>
        }
        @case ('documents') {
          <main class="page-body"><section class="card clip"><div class="row-sb pad"><h2>License &amp; documents</h2></div>
            <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Document</th><th>Status</th><th>Expires</th><th>File</th><th></th></tr></thead><tbody>
              <tr><td><b>Driving license</b> <span class="num muted">{{ d.row.licenseNo }}</span></td><td><span class="pill sq" [class.ok]="d.row.licenseSeverity === 0" [class.warn]="d.row.licenseSeverity === 1" [class.bad]="d.row.licenseSeverity === 2">{{ ['Valid', 'Expiring', 'Expired'][d.row.licenseSeverity] }}</span></td>
                <td>{{ d.row.licenseExpiresOn ? fmt(d.row.licenseExpiresOn) : '—' }}</td><td>—</td><td style="text-align:right">@if (canUpdate) { <button type="button" class="btn sm" (click)="openEdit()">Update</button> }</td></tr>
              @for (doc of d.documents; track doc.docType) {
                <tr><td><b>{{ doc.label }}</b></td><td><span class="pill sq" [class]="docCls(doc)">{{ doc.state === 'Missing' ? 'Missing' : docLabel(doc) }}</span></td><td>{{ doc.expiresOn ? fmt(doc.expiresOn) : '—' }}</td>
                  <td>@if (doc.fileUrl) { <a [href]="doc.fileUrl" target="_blank" rel="noopener">View</a> } @else { — }</td>
                  <td style="text-align:right"><button type="button" class="btn sm" (click)="upload.set(doc)" [disabled]="tenant.isAllCompanies()">{{ doc.state === 'Missing' ? '+ Upload' : 'Replace' }}</button></td></tr>
              }
            </tbody></table></div></section></main>
        }
        @case ('assignments') {
          <main class="page-body"><section class="card clip"><div class="row-sb pad"><h2>Assignments</h2></div>
            <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Assignment</th><th>Vehicle</th><th>Type</th><th>Start</th><th>Status</th></tr></thead><tbody>
              @for (a of asn(); track a.id) { <tr><td><a class="strong" [routerLink]="['/fleet/assignments', a.id]">{{ a.number }}</a></td><td>{{ a.vehiclePlate }}</td><td>{{ typeLabel(a) }}</td><td>{{ fmt(a.startUtc) }}</td>
                <td><span class="pill sq" [class.bad]="a.isOverdue" [class.teal]="!a.isOverdue && a.status === 'Active'" [class.neutral]="a.status === 'Completed' || a.status === 'Cancelled'">{{ a.isOverdue ? 'Overdue' : a.status }}</span></td></tr> }
              @empty { <tr><td colspan="5" class="empty">No assignments.</td></tr> }
            </tbody></table></div></section></main>
        }
        @case ('timeline') {
          <main class="page-body"><section class="card clip"><div class="row-sb pad"><h2>Timeline</h2></div>
            <ul class="feed">@for (x of timeline(); track $index) {
              <li><span class="muted small num" style="width:140px">{{ fmt(x.at, 'd MMM, h:mm a') }}</span><span class="spacer">{{ x.text }}</span><span class="muted small">{{ x.kind }}</span></li>
            } @empty { <li class="empty">Nothing yet.</li> }</ul></section></main>
        }
      }

      @if (editOpen()) {
        <sg-dialog title="Edit profile · {{ d.row.name }}" (closed)="editOpen.set(false)" width="min(640px, calc(100vw - 32px))">
          <div class="egrid">
            <label class="field">Full name<input [(ngModel)]="edit.fullName" maxlength="120" /></label>
            <label class="field">Phone<input [(ngModel)]="edit.phone" inputmode="tel" maxlength="20" /></label>
            <label class="field">Email<input [(ngModel)]="edit.email" type="email" maxlength="200" autocomplete="off" /></label>
            <label class="field">Date of birth<input [(ngModel)]="edit.dateOfBirth" type="date" [max]="maxBirthDate" /></label>
            <label class="field">Gender<select [(ngModel)]="edit.gender">
              <option [ngValue]="null">Not set</option>
              @for (x of genderChoices(); track x) { <option [ngValue]="x">{{ x }}</option> }
            </select></label>
            <label class="field">Nationality<select [(ngModel)]="edit.nationality">
              <option [ngValue]="null">Not set</option>
              @for (x of nationalityChoices(); track x) { <option [ngValue]="x">{{ x }}</option> }
            </select></label>
            <label class="field">CNIC<input [(ngModel)]="edit.cnic" inputmode="numeric" maxlength="15" placeholder="35202-1234567-1" autocomplete="off" /></label>
            <label class="field">Address<input [(ngModel)]="edit.address" /></label>
            <label class="field">Branch<select [(ngModel)]="edit.branchId">
              <option [ngValue]="null">Not set</option>
              @for (b of choices().branches; track b.id) { <option [ngValue]="b.id">{{ b.name }}</option> }
            </select></label>
            <label class="field">Department<select [(ngModel)]="edit.departmentId">
              <option [ngValue]="null">Not set</option>
              @for (x of departmentsFor(edit.branchId); track x.id) { <option [ngValue]="x.id">{{ x.name }}</option> }
            </select></label>
            <label class="field">Hire date<input type="date" [(ngModel)]="edit.hireDate" /></label>
            <label class="field">Emergency contact name<input [(ngModel)]="edit.emergencyContactName" maxlength="100" /></label>
            <label class="field">Emergency contact phone<input [(ngModel)]="edit.emergencyContact" inputmode="tel" maxlength="200" /></label>
            <label class="field">License no.<input [(ngModel)]="edit.licenseNo" maxlength="30" /></label>
            <label class="field">License expires<input type="date" [(ngModel)]="edit.licenseExpiresOn" /></label>
            <label class="field">Status<select [(ngModel)]="edit.status">
              @for (x of statusChoices(); track x.value) { <option [ngValue]="x.value">{{ x.label }}</option> }
            </select></label>
            <label class="field check"><span><input type="checkbox" [(ngModel)]="edit.isActive" /> Active account</span>
              <small class="muted">Can log in and be assigned</small></label>
          </div>
          <ng-container foot><button type="button" class="btn" (click)="editOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="busy()" (click)="saveEdit()">Save</button></ng-container>
        </sg-dialog>
      }
      @if (upload(); as doc) {
        <sg-doc-upload-dialog owner="driver" [ownerId]="d.row.id" [docType]="doc.docType" [label]="doc.label" [hasExpiry]="doc.docType !== 'CNIC'" (closed)="upload.set(null)" (uploaded)="upload.set(null); reload()" />
      }
    } @else if (notFound()) {
      <div class="page-body"><div class="card card-pad empty">Driver not found. <a routerLink="/drivers">Back to roster</a></div></div>
    } @else { <div class="page-body"><div class="skeleton" style="height:130px"></div><div class="skeleton" style="height:420px"></div></div> }
  `,
  styles: [`
    .hero { background: #fff; border-bottom: 1px solid var(--sg-line); padding: 14px 24px 0; }
    .crumb { font-size: 12px; color: var(--sg-muted); } .crumb a { text-decoration: none; font-weight: 600; }
    .h-row { display: flex; flex-wrap: wrap; align-items: center; gap: 18px; margin-top: 12px; }
    .big-av { position: relative; width: 72px; height: 72px; border-radius: 50%; background: var(--sg-primary-tint); color: var(--sg-primary-dark); display: flex; align-items: center; justify-content: center; font-size: 24px; font-weight: 800; }
    .big-av img { width: 100%; height: 100%; border-radius: 50%; object-fit: cover; }
    .big-av.can-edit { cursor: pointer; } .big-av.can-edit:hover img, .big-av.can-edit:hover { filter: brightness(.95); }
    .presence { position: absolute; right: 2px; bottom: 2px; width: 16px; height: 16px; border-radius: 50%; border: 3px solid #fff; }
    .h-mid { flex: 1 1 320px; min-width: 0; }
    .h-title { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    h1 { margin: 0; font-size: 26px; font-weight: 800; letter-spacing: -0.01em; }
    .h-title .pill { padding: 4px 10px; }
    .h-sub { margin-top: 6px; font-size: 14px; color: var(--sg-ink-2); }
    .h-acts { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
    .seg { display: flex; gap: 2px; background: var(--sg-line-3); border-radius: 10px; padding: 3px; }
    .seg button { height: 34px; padding: 0 12px; border: 0; border-radius: 8px; background: transparent; font-size: 13px; font-weight: 600; color: var(--sg-ink-2); cursor: pointer; }
    .seg button.on { background: #fff; color: var(--sg-primary-dark); box-shadow: 0 1px 3px rgba(12,42,39,.15); }
    .tabs { margin-top: 14px; }
    .dis { opacity: .45; pointer-events: none; }
    .pop-wrap { position: relative; display: inline-flex; }
    .pop { position: absolute; top: calc(100% + 6px); right: 0; z-index: 80; min-width: 200px; background: #fff; border: 1px solid var(--sg-line); border-radius: 12px; box-shadow: var(--shadow-pop); padding: 6px; display: flex; flex-direction: column; }
    .menu a, .menu button { text-align: left; padding: 8px 10px; border-radius: 8px; border: 0; background: transparent; color: var(--sg-ink); text-decoration: none; font-size: 13px; cursor: pointer; }
    .menu a:hover, .menu button:hover { background: var(--sg-selected); }
    .grid { padding: 20px 24px 28px; display: flex; flex-wrap: wrap; gap: 16px; align-items: flex-start; }
    .col-main { flex: 999 1 560px; min-width: 0; display: flex; flex-direction: column; gap: 16px; }
    .col-side { flex: 1 1 320px; min-width: 0; display: flex; flex-direction: column; gap: 16px; }
    .clip { overflow: hidden; } .pad { padding: 14px 16px; } .small { font-size: 12px; }
    .row-sb { display: flex; justify-content: space-between; align-items: center; gap: 10px; }
    .safety { display: flex; flex-wrap: wrap; gap: 24px; align-items: center; }
    .score-ring { position: relative; width: 150px; height: 150px; flex-shrink: 0; }
    .ring-t { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; }
    .ring-t .num { font-size: 38px; font-weight: 800; line-height: 1; } .ring-t span:last-child { font-size: 12px; color: var(--sg-muted); }
    .s-body { flex: 1 1 300px; min-width: 0; }
    .four { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; margin-top: 14px; }
    .four div { background: var(--sg-surface-2); border: 1px solid var(--sg-line); border-radius: 10px; padding: 10px; display: flex; flex-direction: column; }
    .four b { font-size: 20px; font-weight: 800; } .four small { font-size: 12px; color: var(--sg-muted); } .four span { font-size: 11px; color: var(--sg-muted); }
    .four .hot { background: var(--warn-surface); border-color: var(--warn-line); } .four .hot b { color: var(--warn-fg); }
    .bars { display: grid; grid-template-columns: repeat(7, 1fr); gap: 10px; align-items: end; height: 130px; margin-top: 14px; }
    .b { display: flex; flex-direction: column; align-items: center; gap: 4px; justify-content: flex-end; height: 100%; }
    .b-v { font-size: 11px; color: var(--sg-muted); } .b-bar { width: 100%; max-width: 44px; border-radius: 6px 6px 2px 2px; }
    .days { display: grid; grid-template-columns: repeat(7, 1fr); gap: 10px; margin-top: 6px; text-align: center; font-size: 12px; color: var(--sg-muted); }
    .days .today { color: var(--sg-primary); font-weight: 700; }
    .strong { font-size: 13px; font-weight: 600; text-decoration: none; }
    .veh { display: flex; align-items: center; gap: 12px; margin-top: 12px; text-decoration: none; color: var(--sg-ink); }
    .vt { width: 44px; height: 44px; border-radius: 11px; display: flex; align-items: center; justify-content: center; }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; margin-top: 12px; }
    .prog { height: 6px; border-radius: 3px; background: var(--sg-line); margin-top: 10px; overflow: hidden; } .prog span { display: block; height: 100%; background: #F59E0B; }
    .lic { margin-top: 12px; padding: 12px; border-radius: 10px; background: #F0FDF4; border: 1px solid #BBF7D0; }
    .lic.warn { background: var(--warn-surface); border-color: var(--warn-line); } .lic.bad { background: #FEF2F2; border-color: #FECACA; }
    .docs { list-style: none; margin: 12px 0 0; padding: 0; display: flex; flex-direction: column; gap: 10px; font-size: 13px; }
    .docs li { display: flex; justify-content: space-between; align-items: center; }
    .linkbtn { border: 0; background: transparent; color: var(--sg-primary); font-weight: 600; cursor: pointer; padding: 0; font-size: 13px; }
    .feed { list-style: none; margin: 0; padding: 0 16px 8px; }
    .feed li { display: flex; align-items: center; gap: 12px; padding: 12px 0; border-top: 1px solid var(--sg-line-3); font-size: 13px; }
    .egrid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; }
    .field.check span { display: flex; align-items: center; gap: 8px; font-weight: 600; } .field.check small { font-size: 12px; }
  `],
})
export class DriverDetailPage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  readonly Math = Math;

  id = routeParam('id') as Signal<string>;
  tabParam = routeParam('tab');
  private editParam = queryParam('edit');
  private router = inject(Router);
  private route = inject(ActivatedRoute);

  d = signal<DriverDetail | null>(null);
  notFound = signal(false);
  busy = signal(false);
  more = signal(false);
  editOpen = signal(false);
  /** As the old /drivers/:id/edit route required. */
  readonly canUpdate = inject(AuthService).hasPermission('Driver.Update');
  canEditProfile = () => this.canUpdate && !this.tenant.isAllCompanies();
  uploadingPhoto = signal(false);
  readonly maxBirthDate = adultBornBy(toZonedDateInput(new Date()));
  upload = signal<DocumentInfo | null>(null);
  events = signal<SafetyEvent[]>([]);
  dutyLog = signal<DutyLog[]>([]);
  asn = signal<AssignmentBrief[]>([]);
  edit: DriverProfileData = {};
  choices = signal<FormChoices>({ branches: [], departments: [], currencies: [] });

  readonly tabs: { key: Tab; label: string }[] = [
    { key: 'overview', label: 'Overview' }, { key: 'trips', label: 'Trips' }, { key: 'safety', label: 'Safety events' }, { key: 'duty', label: 'Duty log' },
    { key: 'documents', label: 'License & documents' }, { key: 'assignments', label: 'Assignments' }, { key: 'timeline', label: 'Timeline' },
  ];
  readonly dutyOptions: { v: DutyStatus; l: string }[] = [{ v: 'OnDuty', l: 'On duty' }, { v: 'OffDuty', l: 'Off duty' }, { v: 'OnLeave', l: 'On leave' }];

  tab = computed<Tab>(() => (this.tabParam() as Tab) || 'overview');
  dutyMeta = computed(() => DUTY[this.d()?.row.availability ?? 'OffDuty']);
  licLine = computed(() => {
    const r = this.d()?.row; if (!r?.licenseExpiresOn) return 'No license on file';
    const months = Math.round((new Date(r.licenseExpiresOn).getTime() - Date.now()) / (30.44 * 86400000));
    return r.licenseSeverity === 2 ? `Expired ${fmtDate(r.licenseExpiresOn)} · blocked from dispatch` : `Expires ${fmtDate(r.licenseExpiresOn)} · ${months} months left`;
  });
  timeline = computed(() => {
    const items: { at: string; text: string; kind: string }[] = [];
    for (const l of this.dutyLog()) items.push({ at: l.atUtc, text: `Duty set to ${this.dutyLabel(l.duty)}`, kind: 'Duty' });
    for (const e of this.events()) items.push({ at: e.atUtc, text: `${e.kind} · ${e.detail} · ${e.vehiclePlate}`, kind: 'Safety' });
    for (const a of this.asn()) items.push({ at: a.startUtc, text: `${a.number} started on ${a.vehiclePlate}`, kind: 'Assignment' });
    return items.sort((a, b) => b.at.localeCompare(a.at));
  });

  st = (s: keyof typeof STATUS) => STATUS[s];
  fmt = fmtDate; durTxt = dur; agoTxt = ago;
  typeLabel = (a: AssignmentBrief) => TYPE_LABEL[a.type];
  scoreColor = (s: number) => (s >= 90 ? '#15803D' : s >= 80 ? '#0B7A70' : '#B45309');
  daysSince = (iso: string) => Math.floor((Date.now() - new Date(iso).getTime()) / 86400000);
  dutyLabel = (d: DutyStatus) => this.dutyOptions.find((o) => o.v === d)?.l ?? d;
  docCls = (d: DocumentInfo) => DOC_STATE[d.state].cls;
  docLabel = (d: DocumentInfo) => DOC_STATE[d.state].label;
  tripDate(iso: string): string {
    const day = fmtDate(iso), today = fmtDate(new Date().toISOString());
    return day === today ? `Today ${fmtDate(iso, 'HH:mm')}` : fmtDate(iso, 'd MMM yyyy');
  }

  constructor() {
    effect(() => { const id = Number(this.id()); this.tenant.version(); untracked(() => this.load(id)); });
    // The old edit page's address (/drivers/:id/edit) redirects here with ?edit=1.
    effect(() => {
      if (!this.d() || this.editParam() !== '1') return;
      untracked(() => {
        if (this.canEditProfile()) this.openEdit();
        void this.router.navigate([], { relativeTo: this.route, queryParams: { edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
      });
    });
    effect(() => {
      const t = this.tab(); const d = this.d(); if (!d) return;
      untracked(() => {
        if (t === 'safety' || t === 'timeline') this.api.safetyEvents(d.row.id, 30).subscribe((e) => this.events.set(e));
        if (t === 'duty' || t === 'timeline') this.api.dutyLog(d.row.id).subscribe((l) => this.dutyLog.set(l));
        if (t === 'assignments' || t === 'timeline') this.api.assignments('history').subscribe((h) =>
          this.api.assignments('list').subscribe((o) => this.asn.set([...o, ...h].filter((a) => a.driverId === d.row.id))));
      });
    });
  }

  reload(): void { this.load(Number(this.id())); }
  private load(id: number): void {
    this.notFound.set(false);
    this.api.driver(id).subscribe({ next: (d) => this.d.set(d), error: (e) => { if (e.status === 404) this.notFound.set(true); } });
  }

  setDuty(duty: DutyStatus): void {
    const d = this.d(); if (!d || d.row.duty === duty) return;
    this.busy.set(true);
    this.api.setDuty(d.row.id, duty).subscribe({
      next: () => { this.busy.set(false); this.toast.show(`${d.row.name} is now ${this.dutyLabel(duty).toLowerCase()}`); this.reload(); },
      error: () => this.busy.set(false),
    });
  }

  openEdit(): void {
    const d = this.d(); if (!d) return;
    const day = (v?: string | null) => v?.slice(0, 10) ?? '';
    // CNIC is edited in full, as the old driver form did (the API returns it unmasked); elsewhere it shows masked.
    this.edit = { fullName: d.row.name, phone: d.phoneE164 ?? '', email: d.email ?? '', dateOfBirth: day(d.dateOfBirth), gender: d.gender ?? null,
      nationality: d.nationality ?? null, address: d.address ?? '', hireDate: day(d.hireDate),
      emergencyContactName: d.emergencyContactName ?? '', emergencyContact: d.emergencyContactPhone ?? '',
      licenseNo: d.row.licenseNo ?? '', licenseExpiresOn: day(d.row.licenseExpiresOn), branchId: d.row.branchId ?? null,
      departmentId: d.departmentId ?? null, cnic: d.cnic ?? '', status: d.status ?? null, isActive: d.isActive ?? true };
    this.api.formChoices().subscribe((c) => this.choices.set(c));
    this.editOpen.set(true);
  }

  /** The settable statuses, plus the current one when the system set it (On trip). */
  statusChoices() {
    const cur = this.d()?.status;
    return SETTABLE_DRIVER_STATUSES.some((x) => x.value === cur) || cur == null ? SETTABLE_DRIVER_STATUSES : [...SETTABLE_DRIVER_STATUSES, { value: cur, label: 'On trip' }];
  }
  /** The old form's lists, plus a stored value that is not on them. */
  genderChoices = () => withStored(DRIVER_GENDERS, this.d()?.gender);
  nationalityChoices = () => withStored(DRIVER_NATIONALITIES, this.d()?.nationality);

  /** A new profile photo (the old driver form took one). */
  uploadPhoto(driverId: number, ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.uploadingPhoto.set(true);
    this.api.uploadDriverPhoto(driverId, file).subscribe({
      next: () => { this.uploadingPhoto.set(false); this.toast.show('Photo saved'); this.reload(); },
      error: () => this.uploadingPhoto.set(false),
    });
  }

  departmentsFor(branchId?: number | null) {
    const all = this.choices().departments;
    return branchId ? all.filter((x) => !x.branchId || x.branchId === branchId) : all;
  }

  /** Only the last four digits on screen (a CNIC is 5-7-1 digits: •••••-••••123-4). */
  maskedCnic(cnic?: string | null): string {
    const digits = (cnic ?? '').replace(/\D/g, '');
    if (digits.length < 4) return 'Not set';
    const last4 = digits.slice(-4);
    return `•••••-••••${last4.slice(0, 3)}-${last4.slice(3)}`;
  }

  saveEdit(): void {
    const d = this.d(); if (!d) return;
    this.busy.set(true);
    const data = Object.fromEntries(Object.entries(this.edit).map(([k, v]) => [k, v === '' ? null : v])) as DriverProfileData;
    this.api.updateDriverProfile(d.row.id, data).subscribe({
      next: () => { this.busy.set(false); this.editOpen.set(false); this.toast.show('Profile saved'); this.reload(); },
      error: () => this.busy.set(false),
    });
  }
}

function withStored(list: readonly string[], stored?: string | null): readonly string[] {
  return stored && !list.includes(stored) ? [...list, stored] : list;
}
