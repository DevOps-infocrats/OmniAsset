import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TenantService } from '../../services/api.services';
import { TenantSettingsDto } from '../../models/models';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="settings-page">
      <div class="page-header">
        <div>
          <h2>Organization & Monitoring Settings</h2>
          <p class="subtitle">Tenant-specific asset naming policies, heartbeat intervals, and geolocation controls</p>
        </div>
        <button class="btn btn-primary" (click)="saveSettings()" [disabled]="saving()">
          {{ saving() ? 'Saving Changes...' : 'Save Settings' }}
        </button>
      </div>

      @if (successMessage()) {
        <div class="alert alert-success">{{ successMessage() }}</div>
      }
      @if (errorMessage()) {
        <div class="alert alert-danger">{{ errorMessage() }}</div>
      }

      @if (loading()) {
        <div class="loading-spinner">Loading tenant configuration...</div>
      } @else if (settings()) {
        <div class="settings-grid">
          <!-- Asset ID & Hostname Policy -->
          <div class="card">
            <h3>Asset Tag & Hostname Configuration</h3>
            <p class="subtitle mb-3">Enforce uniform asset naming rules across company endpoints and physical stickers.</p>

            <div class="form-group">
              <label>Asset Tag Prefix</label>
              <input type="text" [(ngModel)]="settings()!.assetTagPrefix" placeholder="e.g. ASSET, TIPL, CORP" />
              <small class="hint">Default prefix assigned during automated asset creation</small>
            </div>

            <div class="form-group">
              <label>Asset ID Regex Validation</label>
              <input type="text" [(ngModel)]="settings()!.assetIdRegexPattern" placeholder="^[A-Za-z0-9/_-]+$" />
              <small class="hint">Regular expression pattern strictly validated on all incoming asset tags</small>
            </div>

            <div class="form-check mt-3">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="settings()!.enforceHostnameNormalization" />
                <span>Enforce Automatic Hostname Normalization</span>
              </label>
              <small class="hint">Automatically transforms slash-delimited tags (e.g. <code>CORP/A/100</code>) to valid DNS hostnames (e.g. <code>CORP-A-100</code>)</small>
            </div>
          </div>

          <!-- Endpoint Telemetry & Monitoring Polling -->
          <div class="card">
            <h3>Agent Telemetry & Polling Rates</h3>
            <p class="subtitle mb-3">Configure frequency of health heartbeats and location pings from Windows background agents.</p>

            <div class="form-group">
              <label>Heartbeat Interval (Seconds)</label>
              <input type="number" [(ngModel)]="settings()!.heartbeatIntervalSeconds" min="15" max="3600" />
              <small class="hint">Frequency in seconds for CPU, RAM, disk, and online health reports (default: 60s)</small>
            </div>

            <div class="form-group">
              <label>Location Polling Interval (Minutes)</label>
              <input type="number" [(ngModel)]="settings()!.locationPollingIntervalMinutes" min="5" max="1440" />
              <small class="hint">Frequency in minutes for acquiring device coordinates (default: 5 min; IP fallback is approximate)</small>
            </div>

            <div class="form-group">
              <label>Data Retention Period (Days)</label>
              <input type="number" [(ngModel)]="settings()!.dataRetentionDays" min="7" max="730" />
              <small class="hint">Number of days historical telemetry and locations are retained before pruning</small>
            </div>
          </div>

          <!-- Privacy, Geolocation Fallback & Notifications -->
          <div class="card">
            <h3>Privacy, Geolocation & Notifications</h3>
            <p class="subtitle mb-3">Configure fallbacks when GPS/WiFi triangulation is restricted by OS privacy policies.</p>

            <div class="form-check">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="settings()!.allowIpGeolocationFallback" />
                <span>Allow IP Geolocation Fallback</span>
              </label>
              <small class="hint">When Windows Location API is denied or unavailable, resolve coarse location from public network IP</small>
            </div>

            <div class="form-check mt-3">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="settings()!.notifyOnDeviceOffline" />
                <span>Send Alert when Endpoint is Stale/Offline</span>
              </label>
              <small class="hint">Trigger notification if an enrolled machine misses 3 consecutive heartbeat cycles</small>
            </div>

            <div class="form-group mt-3">
              <label>Primary IT Contact Email</label>
              <input type="email" [(ngModel)]="settings()!.primaryContactEmail" placeholder="it-alerts@company.com" />
              <small class="hint">Target address for operational escalation alerts and license reminders</small>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .settings-page { padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    .page-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 1.5rem; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .settings-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(360px, 1fr));
      gap: 1.5rem;
    }
    .form-group {
      margin-bottom: 1.1rem;
      display: flex;
      flex-direction: column;
      label { font-size: 0.85rem; font-weight: 600; margin-bottom: 0.35rem; }
      .hint { font-size: 0.75rem; color: var(--text-muted); margin-top: 0.25rem; }
    }
    .form-check {
      margin-bottom: 1rem;
      .checkbox-label {
        display: flex;
        align-items: center;
        gap: 0.5rem;
        font-weight: 600;
        font-size: 0.85rem;
        cursor: pointer;
      }
      .hint { font-size: 0.75rem; color: var(--text-muted); margin-top: 0.25rem; display: block; margin-left: 1.5rem; }
    }
    .alert {
      padding: 0.75rem 1rem;
      border-radius: var(--radius);
      font-size: 0.85rem;
      margin-bottom: 1.25rem;
    }
    .alert-success {
      background: var(--success-bg);
      color: var(--success);
      border: 1px solid #bbf7d0;
    }
    .alert-danger {
      background: var(--danger-bg);
      color: var(--danger);
      border: 1px solid #fecaca;
    }
    .loading-spinner {
      padding: 3rem;
      text-align: center;
      color: var(--text-muted);
    }
  `]
})
export class SettingsComponent implements OnInit {
  settings = signal<TenantSettingsDto | null>(null);
  loading = signal<boolean>(true);
  saving = signal<boolean>(false);
  successMessage = signal<string | null>(null);
  errorMessage = signal<string | null>(null);

  constructor(private tenantService: TenantService) {}

  ngOnInit(): void {
    this.loadSettings();
  }

  loadSettings(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    this.tenantService.getTenantSettings().subscribe({
      next: data => {
        this.settings.set(data);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.errorMessage.set(err.error?.message || 'Failed to load organization settings.');
      }
    });
  }

  saveSettings(): void {
    const s = this.settings();
    if (!s) return;

    this.saving.set(true);
    this.successMessage.set(null);
    this.errorMessage.set(null);

    this.tenantService.updateTenantSettings(s).subscribe({
      next: updated => {
        this.settings.set(updated);
        this.saving.set(false);
        this.successMessage.set('Settings successfully saved and applied to tenant agents.');
        setTimeout(() => this.successMessage.set(null), 4000);
      },
      error: err => {
        this.saving.set(false);
        this.errorMessage.set(err.error?.message || 'Failed to update organization settings.');
      }
    });
  }
}
