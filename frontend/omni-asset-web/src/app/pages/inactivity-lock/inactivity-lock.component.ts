import { Component, OnInit, computed, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../services/auth.service';
import { InactivityLockService } from '../../services/api.services';
import {
  DeviceUnlockKeyLogDto,
  GeneratedUnlockKeyDto,
  InactivityLockDeviceDto,
  InactivityLockPolicyDto
} from '../../models/models';

@Component({
  selector: 'app-inactivity-lock',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="inactivity-page">
      <div class="page-header">
        <div>
          <h2>Inactivity Lock &amp; Offline Unlock</h2>
          <p class="subtitle">Enforce offline check-in deadlines and issue per-device HMAC offline unlock keys</p>
        </div>
      </div>

      @if (feedbackMessage()) {
        <div class="alert-banner mb-3" [class.alert-error]="feedbackIsError()">
          <span>{{ feedbackMessage() }}</span>
          <button type="button" class="btn btn-secondary btn-sm" (click)="feedbackMessage.set(null)">Dismiss</button>
        </div>
      }

      <!-- Summary Cards -->
      <div class="summary-counters mb-3">
        <div class="card counter-card">
          <div class="small-copy text-muted">Total Monitored</div>
          <div class="summary-val">{{ summary().total }}</div>
        </div>
        <div class="card counter-card">
          <div class="small-copy text-muted">Active</div>
          <div class="summary-val text-success">{{ summary().active }}</div>
        </div>
        <div class="card counter-card">
          <div class="small-copy text-muted">Approaching Limit</div>
          <div class="summary-val text-warning">{{ summary().warning }}</div>
        </div>
        <div class="card counter-card">
          <div class="small-copy text-muted">Overdue / Locked</div>
          <div class="summary-val text-danger">{{ summary().overdueOrLocked }}</div>
        </div>
      </div>

      <!-- Tabs -->
      <div class="tab-bar mb-3">
        <button type="button" class="tab-btn" [class.active]="activeTab() === 'devices'" (click)="activeTab.set('devices')">
          Policy &amp; Monitored Devices ({{ devices().length }})
        </button>
        <button type="button" class="tab-btn" [class.active]="activeTab() === 'history'" (click)="activeTab.set('history'); loadHistory()">
          Unlock Key History ({{ history().length }})
        </button>
      </div>

      @if (activeTab() === 'devices') {
        <!-- Global Policy Card -->
        <div class="card mb-3">
          <div class="d-flex justify-content-between align-items-center mb-2">
            <h3 class="section-title">Global Organization Policy</h3>
            <label class="checkbox-label">
              <input type="checkbox" [(ngModel)]="globalForm.isEnabled" [disabled]="!canEdit()" />
              <span><strong>Enable Inactivity Lock</strong></span>
            </label>
          </div>
          <div class="form-grid">
            <div>
              <label class="field-label">Policy Mode</label>
              <select [(ngModel)]="globalForm.policyMode" [disabled]="!canEdit()">
                <option [ngValue]="1">Offline Duration (Hours / Days)</option>
                <option [ngValue]="2">Cutoff Date &amp; Time (UTC)</option>
              </select>
            </div>
            @if (globalForm.policyMode === 1) {
              <div>
                <label class="field-label">Max Offline Duration</label>
                <div class="inline-pair">
                  <input type="number" min="1" [(ngModel)]="globalForm.durationValue" [disabled]="!canEdit()" />
                  <select [(ngModel)]="globalForm.durationUnit" class="unit-select" [disabled]="!canEdit()">
                    <option value="hours">Hours</option>
                    <option value="days">Days</option>
                  </select>
                </div>
              </div>
            } @else {
              <div>
                <label class="field-label">Check-In Cutoff (Local -> UTC)</label>
                <input type="datetime-local" [(ngModel)]="globalForm.cutoffLocal" [disabled]="!canEdit()" />
              </div>
            }
          </div>
          @if (canEdit()) {
            <div class="mt-2">
              <button type="button" class="btn btn-primary btn-sm" [disabled]="savingPolicy()" (click)="saveGlobalPolicy()">
                {{ savingPolicy() ? 'Saving...' : 'Save Global Policy' }}
              </button>
            </div>
          }
        </div>

        <!-- Filter Bar -->
        <div class="card mb-3 filter-bar">
          <input type="text" [(ngModel)]="searchTerm" (ngModelChange)="loadDevices()" placeholder="Search hostname, user, department..." class="search-input" />
          <select [(ngModel)]="statusFilter" (ngModelChange)="loadDevices()" class="filter-select">
            <option [ngValue]="null">All Statuses</option>
            <option [ngValue]="1">Active</option>
            <option [ngValue]="2">Approaching Limit</option>
            <option [ngValue]="3">Lock Due</option>
            <option [ngValue]="4">Locked</option>
            <option [ngValue]="0">Disabled</option>
          </select>
          <button type="button" class="btn btn-secondary btn-sm" (click)="loadDevices()">Refresh</button>
        </div>

        <!-- Monitoring Table -->
        <div class="card">
          <div class="table-container">
            <table>
              <thead>
                <tr>
                  <th>Device &amp; User</th>
                  <th>Last Heartbeat</th>
                  <th>Offline Duration</th>
                  <th>Effective Policy</th>
                  <th>Status</th>
                  <th>Last Unlock</th>
                  @if (canEdit()) {
                    <th>Actions</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (d of devices(); track d.deviceId) {
                  <tr>
                    <td>
                      <strong>{{ d.hostname }}</strong>
                      @if (d.assignedEmployeeName) {
                        <div class="small-copy text-muted">{{ d.assignedEmployeeName }}@if (d.department) { · {{ d.department }} }</div>
                      }
                    </td>
                    <td>{{ d.lastHeartbeatUtc ? (d.lastHeartbeatUtc | date:'short') : 'Never' }}</td>
                    <td>{{ formatDuration(d.elapsedOfflineMinutes) }}</td>
                    <td>
                      <span class="badge" [class.badge-primary]="d.hasDeviceOverride" [class.badge-neutral]="!d.hasDeviceOverride">
                        {{ d.hasDeviceOverride ? 'Override' : 'Global' }}
                      </span>
                      <span class="small-copy" style="margin-left: 0.4rem;">{{ formatEffectivePolicy(d) }}</span>
                    </td>
                    <td>
                      <span class="badge" [ngClass]="getStatusBadgeClass(d.status)">
                        {{ getStatusLabel(d.status) }}
                      </span>
                    </td>
                    <td>{{ d.lastUnlockAtUtc ? (d.lastUnlockAtUtc | date:'short') : '—' }}</td>
                    @if (canEdit()) {
                      <td class="action-buttons">
                        <button type="button" class="btn btn-secondary btn-sm" (click)="openOverrideModal(d)">Set Custom Rule</button>
                        <button type="button" class="btn btn-primary btn-sm" (click)="generateKey(d)">Generate Unlock Key</button>
                        @if (d.hasDeviceOverride) {
                          <button type="button" class="btn btn-outline-danger btn-sm" (click)="clearOverride(d)">Clear</button>
                        }
                      </td>
                    }
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="7" class="text-center text-muted py-4">No enrolled devices found.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      @if (activeTab() === 'history') {
        <div class="card">
          <h3 class="section-title mb-2">Generated Offline Unlock Keys</h3>
          <div class="table-container">
            <table>
              <thead>
                <tr>
                  <th>Device</th>
                  <th>Counter</th>
                  <th>Generated By</th>
                  <th>Generated At</th>
                  <th>Expires At</th>
                  <th>Unlocked At</th>
                </tr>
              </thead>
              <tbody>
                @for (h of history(); track h.id) {
                  <tr>
                    <td><strong>{{ h.hostname }}</strong></td>
                    <td><code>#{{ h.counterUsed }}</code></td>
                    <td>{{ h.generatedByEmail }}</td>
                    <td>{{ h.generatedAtUtc | date:'short' }}</td>
                    <td>{{ h.expiresAtUtc ? (h.expiresAtUtc | date:'short') : '—' }}</td>
                    <td>
                      @if (h.unlockedAtUtc) {
                        <span class="badge badge-success">{{ h.unlockedAtUtc | date:'short' }}</span>
                      } @else {
                        <span class="badge badge-neutral">Pending / Unused</span>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="6" class="text-center text-muted py-4">No unlock keys generated yet.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- Custom Rule Modal -->
      @if (overrideTarget(); as ot) {
        <div class="modal-backdrop" (click)="overrideTarget.set(null)">
          <div class="modal-card" (click)="$event.stopPropagation()">
            <h3 class="section-title mb-2">Custom Inactivity Rule — {{ ot.hostname }}</h3>
            <div class="form-grid-single">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="overrideForm.isEnabled" />
                <span>Enable rule for this device</span>
              </label>
              <div>
                <label class="field-label">Policy Mode</label>
                <select [(ngModel)]="overrideForm.policyMode">
                  <option [ngValue]="1">Offline Duration</option>
                  <option [ngValue]="2">Cutoff Date &amp; Time</option>
                </select>
              </div>
              @if (overrideForm.policyMode === 1) {
                <div>
                  <label class="field-label">Duration</label>
                  <div class="inline-pair">
                    <input type="number" min="1" [(ngModel)]="overrideForm.durationValue" />
                    <select [(ngModel)]="overrideForm.durationUnit" class="unit-select">
                      <option value="hours">Hours</option>
                      <option value="days">Days</option>
                    </select>
                  </div>
                </div>
              } @else {
                <div>
                  <label class="field-label">Cutoff Date &amp; Time</label>
                  <input type="datetime-local" [(ngModel)]="overrideForm.cutoffLocal" />
                </div>
              }
            </div>
            <div class="card-actions mt-3">
              <button type="button" class="btn btn-primary" (click)="saveOverride(ot.deviceId)">Save Override</button>
              <button type="button" class="btn btn-secondary" (click)="overrideTarget.set(null)">Cancel</button>
            </div>
          </div>
        </div>
      }

      <!-- Generated Key Modal -->
      @if (generatedKey(); as gk) {
        <div class="modal-backdrop" (click)="generatedKey.set(null)">
          <div class="modal-card" (click)="$event.stopPropagation()">
            <h3 class="section-title mb-2">Offline Unlock Key — {{ gk.hostname }}</h3>
            <p class="small-copy text-muted mb-2">Provide this one-time key to the user at the lock screen. It is shown once and works completely offline.</p>
            <div class="key-display mb-3">
              <code>{{ gk.unlockKey }}</code>
              <button type="button" class="btn btn-secondary btn-sm" (click)="copyKey(gk.unlockKey)">Copy</button>
            </div>
            <div class="small-copy text-muted mb-3">Counter #{{ gk.counterUsed }} · Valid until {{ gk.expiresAtUtc | date:'medium' }}</div>
            <div class="card-actions">
              <button type="button" class="btn btn-primary" (click)="generatedKey.set(null)">Done</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .page-header { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; margin-bottom: 1rem; }
    .subtitle { color: var(--text-muted); font-size: 0.9rem; margin-top: 0.2rem; }
    .mb-2 { margin-bottom: 0.65rem; }
    .mb-3 { margin-bottom: 1rem; }
    .mt-2 { margin-top: 0.75rem; }
    .mt-3 { margin-top: 1rem; }
    .py-4 { padding-top: 1.5rem; padding-bottom: 1.5rem; }
    .text-center { text-align: center; }
    .text-muted { color: var(--text-muted); }
    .small-copy { font-size: 0.82rem; }
    .d-flex { display: flex; }
    .justify-content-between { justify-content: space-between; }
    .align-items-center { align-items: center; }
    .summary-counters { display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 0.75rem; }
    .counter-card { padding: 0.75rem 0.9rem; }
    .summary-val { font-size: 1.35rem; font-weight: 700; margin-top: 0.2rem; }
    .text-success { color: var(--success); }
    .text-warning { color: #b45309; }
    .text-danger { color: var(--danger); }
    .tab-bar { display: flex; gap: 0.5rem; }
    .tab-btn { padding: 0.55rem 1rem; border: 1px solid var(--border); background: #fff; color: #424d64; font-weight: 600; font-size: 0.86rem; }
    .tab-btn.active { background: var(--primary-light); color: var(--primary); border-color: #c8c9f5; }
    .section-title { font-size: 1rem; font-weight: 700; color: var(--text-main); }
    .field-label { display: block; font-size: 0.78rem; font-weight: 650; color: #4d5870; margin-bottom: 0.3rem; }
    .form-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 0.85rem; }
    .form-grid-single { display: grid; grid-template-columns: 1fr; gap: 0.85rem; }
    .inline-pair { display: flex; gap: 0.5rem; }
    .unit-select { width: 120px; flex-shrink: 0; }
    .checkbox-label { display: inline-flex; align-items: center; gap: 0.5rem; font-size: 0.85rem; cursor: pointer; }
    .checkbox-label input[type="checkbox"] { width: auto; min-height: auto; }
    .filter-bar { display: flex; flex-wrap: wrap; gap: 0.75rem; align-items: center; }
    .search-input { flex: 1; min-width: 220px; }
    .filter-select { width: 190px; }
    .action-buttons { display: flex; flex-wrap: wrap; gap: 0.35rem; }
    .alert-banner { display: flex; justify-content: space-between; align-items: center; gap: 1rem; padding: 0.75rem 1rem; border-radius: 10px; background: var(--success-bg); color: var(--success); border: 1px solid rgb(18 133 107 / 0.25); }
    .alert-banner.alert-error { background: var(--danger-bg); color: var(--danger); border-color: rgb(196 72 92 / 0.25); }
    .key-display { display: flex; justify-content: space-between; align-items: center; gap: 0.75rem; padding: 0.85rem 1rem; border-radius: 8px; background: #f8fafc; border: 1px solid var(--border); font-size: 1.15rem; font-weight: 700; letter-spacing: 0.05em; }
    .card-actions { display: flex; gap: 0.5rem; flex-wrap: wrap; }
  `]
})
export class InactivityLockComponent implements OnInit {
  activeTab = signal<'devices' | 'history'>('devices');
  devices = signal<InactivityLockDeviceDto[]>([]);
  history = signal<DeviceUnlockKeyLogDto[]>([]);
  savingPolicy = signal<boolean>(false);
  feedbackMessage = signal<string | null>(null);
  feedbackIsError = signal<boolean>(false);
  overrideTarget = signal<InactivityLockDeviceDto | null>(null);
  generatedKey = signal<GeneratedUnlockKeyDto | null>(null);

  searchTerm = '';
  statusFilter: number | null = null;

  globalForm = {
    isEnabled: false,
    policyMode: 1 as 1 | 2,
    durationValue: 24,
    durationUnit: 'hours' as 'hours' | 'days',
    cutoffLocal: ''
  };

  overrideForm = {
    isEnabled: true,
    policyMode: 1 as 1 | 2,
    durationValue: 24,
    durationUnit: 'hours' as 'hours' | 'days',
    cutoffLocal: ''
  };

  canEdit = computed(() => {
    const role = this.auth.activeTenant()?.role;
    return role === 1 || role === 2;
  });

  summary = computed(() => {
    const list = this.devices();
    return {
      total: list.length,
      active: list.filter(d => d.status === 1).length,
      warning: list.filter(d => d.status === 2).length,
      overdueOrLocked: list.filter(d => d.status === 3 || d.status === 4).length
    };
  });

  constructor(private svc: InactivityLockService, public auth: AuthService) {}

  ngOnInit(): void {
    this.loadPolicy();
    this.loadDevices();
  }

  loadPolicy(): void {
    this.svc.getTenantPolicy().subscribe({
      next: p => {
        this.globalForm.isEnabled = p.isEnabled;
        this.globalForm.policyMode = p.policyMode;
        if (p.maxOfflineMinutes) {
          if (p.maxOfflineMinutes % 1440 === 0) {
            this.globalForm.durationUnit = 'days';
            this.globalForm.durationValue = p.maxOfflineMinutes / 1440;
          } else {
            this.globalForm.durationUnit = 'hours';
            this.globalForm.durationValue = Math.max(1, Math.round(p.maxOfflineMinutes / 60));
          }
        }
        if (p.cutoffAtUtc) {
          this.globalForm.cutoffLocal = p.cutoffAtUtc.slice(0, 16);
        }
      },
      error: err => this.showError(err?.error?.message || 'Failed to load inactivity lock policy.')
    });
  }

  loadDevices(): void {
    this.svc.getMonitoredDevices(this.searchTerm, this.statusFilter).subscribe({
      next: list => this.devices.set(list),
      error: err => this.showError(err?.error?.message || 'Failed to load monitored devices.')
    });
  }

  loadHistory(): void {
    this.svc.getHistory().subscribe({
      next: list => this.history.set(list),
      error: () => {}
    });
  }

  saveGlobalPolicy(): void {
    this.savingPolicy.set(true);
    const mins = this.globalForm.policyMode === 1
      ? Math.max(1, this.globalForm.durationValue) * (this.globalForm.durationUnit === 'days' ? 1440 : 60)
      : null;
    const cutoff = this.globalForm.policyMode === 2 && this.globalForm.cutoffLocal
      ? new Date(this.globalForm.cutoffLocal).toISOString()
      : null;

    this.svc.updateTenantPolicy({
      isEnabled: this.globalForm.isEnabled,
      policyMode: this.globalForm.policyMode,
      maxOfflineMinutes: mins,
      cutoffAtUtc: cutoff
    }).subscribe({
      next: () => {
        this.savingPolicy.set(false);
        this.showSuccess('Global inactivity lock policy saved.');
        this.loadDevices();
      },
      error: err => {
        this.savingPolicy.set(false);
        this.showError(err?.error?.message || 'Failed to save global policy.');
      }
    });
  }

  openOverrideModal(d: InactivityLockDeviceDto): void {
    this.overrideForm = {
      isEnabled: d.isEnabled,
      policyMode: d.policyMode,
      durationValue: d.effectiveMaxOfflineMinutes ? Math.max(1, Math.round(d.effectiveMaxOfflineMinutes / 60)) : 24,
      durationUnit: 'hours',
      cutoffLocal: d.effectiveCutoffAtUtc ? d.effectiveCutoffAtUtc.slice(0, 16) : ''
    };
    this.overrideTarget.set(d);
  }

  saveOverride(deviceId: string): void {
    const mins = this.overrideForm.policyMode === 1
      ? Math.max(1, this.overrideForm.durationValue) * (this.overrideForm.durationUnit === 'days' ? 1440 : 60)
      : null;
    const cutoff = this.overrideForm.policyMode === 2 && this.overrideForm.cutoffLocal
      ? new Date(this.overrideForm.cutoffLocal).toISOString()
      : null;

    this.svc.setDeviceOverride(deviceId, {
      isEnabled: this.overrideForm.isEnabled,
      policyMode: this.overrideForm.policyMode,
      maxOfflineMinutes: mins,
      cutoffAtUtc: cutoff
    }).subscribe({
      next: () => {
        this.overrideTarget.set(null);
        this.showSuccess('Device override saved.');
        this.loadDevices();
      },
      error: err => this.showError(err?.error?.message || 'Failed to save device override.')
    });
  }

  clearOverride(d: InactivityLockDeviceDto): void {
    this.svc.clearDeviceOverride(d.deviceId).subscribe({
      next: () => {
        this.showSuccess(`Cleared custom override for ${d.hostname}.`);
        this.loadDevices();
      },
      error: err => this.showError(err?.error?.message || 'Failed to clear override.')
    });
  }

  generateKey(d: InactivityLockDeviceDto): void {
    this.svc.generateUnlockKey(d.deviceId).subscribe({
      next: res => {
        this.generatedKey.set(res);
        this.loadHistory();
      },
      error: err => this.showError(err?.error?.message || 'Failed to generate offline unlock key.')
    });
  }

  copyKey(key: string): void {
    navigator.clipboard.writeText(key);
    this.showSuccess('Offline unlock key copied to clipboard.');
  }

  formatDuration(mins?: number | null): string {
    if (mins === null || mins === undefined) return '—';
    if (mins < 60) return `${mins}m`;
    const hrs = Math.floor(mins / 60);
    if (hrs < 24) return `${hrs}h ${mins % 60}m`;
    return `${Math.floor(hrs / 24)}d ${hrs % 24}h`;
  }

  formatEffectivePolicy(d: InactivityLockDeviceDto): string {
    if (!d.isEnabled) return 'Disabled';
    if (d.policyMode === 1 && d.effectiveMaxOfflineMinutes) {
      return d.effectiveMaxOfflineMinutes >= 1440 && d.effectiveMaxOfflineMinutes % 1440 === 0
        ? `${d.effectiveMaxOfflineMinutes / 1440}d offline`
        : `${Math.round(d.effectiveMaxOfflineMinutes / 60)}h offline`;
    }
    if (d.policyMode === 2 && d.effectiveCutoffAtUtc) {
      return `Cutoff ${new Date(d.effectiveCutoffAtUtc).toLocaleDateString()}`;
    }
    return 'Active';
  }

  getStatusLabel(status: number): string {
    return ({ 0: 'Disabled', 1: 'Active', 2: 'Warning', 3: 'Lock Due', 4: 'Locked' } as Record<number, string>)[status] || 'Unknown';
  }

  getStatusBadgeClass(status: number): string {
    if (status === 1) return 'badge-success';
    if (status === 2) return 'badge-warning';
    if (status === 3 || status === 4) return 'badge-danger';
    return 'badge-neutral';
  }

  private showSuccess(msg: string): void {
    this.feedbackIsError.set(false);
    this.feedbackMessage.set(msg);
  }

  private showError(msg: string): void {
    this.feedbackIsError.set(true);
    this.feedbackMessage.set(msg);
  }
}
