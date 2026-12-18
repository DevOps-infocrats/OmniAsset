import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DeviceService, AssetService } from '../../services/api.services';
import { EnrollmentInvitationDto, AssetDto, OrgEnrollmentKeyStatusDto } from '../../models/models';
import { environment } from '../../../environments/environment';

@Component({
  selector: 'app-enrollment',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="enrollment-page">
      <div class="page-header">
        <div>
          <h2>Device Enrollment & Provisioning</h2>
          <p class="subtitle">Secure, tenant-scoped onboarding for generic Windows background service agents</p>
        </div>
        <button class="btn btn-primary" (click)="showCreateModal.set(true)">
          + Generate Enrollment Token
        </button>
      </div>

      <!-- Quick Setup Instructions Box -->
      <div class="card mb-4 guide-card">
        <h3>Zero-Token Windows Agent Installation (Pre-Configured)</h3>
        <p class="guide-text">The <code>OmniAsset-Agent-win-x64.zip</code> package is pre-configured for your organization. No per-device token or CLI flags are required:</p>
        <ol class="guide-steps">
          <li>Download the pre-configured <strong>Windows Agent (.zip)</strong> for this organization.</li>
          <li>Extract all files to a folder on the target Windows PC.</li>
          <li>Right-click <code>install.bat</code> &rarr; <strong>Run as administrator</strong> (installs silently and enrolls automatically).</li>
        </ol>
        <div class="download-actions mt-3">
          <button type="button" class="btn btn-primary btn-sm" [disabled]="downloadingZip() || downloadingExe()" (click)="downloadPackage('zip')">
            {{ downloadingZip() ? 'Downloading...' : 'Download Windows Agent (.zip)' }}
          </button>
          <button type="button" class="btn btn-secondary btn-sm" [disabled]="downloadingZip() || downloadingExe()" (click)="downloadPackage('exe')">
            {{ downloadingExe() ? 'Downloading...' : 'Download OmniAsset.Agent.exe (64-bit)' }}
          </button>
        </div>
        @if (isLocalhostUrl()) {
          <p class="guide-text" style="margin-top: 0.65rem; margin-bottom: 0; color: #92400e;">
            Server URL is currently set to <code>localhost</code> — set <code>AgentPackaging:PublicServerUrl</code> to your LAN IP or HTTPS domain before installing on another PC.
          </p>
        }
        @if (orgKeyStatus(); as ks) {
          <div class="org-key-bar mt-3">
            <span>
              <strong>Org Key:</strong>
              <code>{{ ks.hasKey ? (ks.keyPrefix + '***') : 'Auto-generated on ZIP download' }}</code>
              <span class="badge" [class.badge-success]="ks.enabled" [class.badge-danger]="!ks.enabled" style="margin-left: 0.4rem;">
                {{ ks.enabled ? 'Enabled' : 'Disabled' }}
              </span>
            </span>
            <label class="checkbox-inline">
              <input type="checkbox" [checked]="ks.autoApprove" (change)="toggleAutoApprove($event)" />
              <span>Auto-Approve Devices</span>
            </label>
            <button type="button" class="btn btn-secondary btn-sm" (click)="toggleOrgKeyEnabled()">
              {{ ks.enabled ? 'Disable Key' : 'Enable Key' }}
            </button>
            <button type="button" class="btn btn-secondary btn-sm" (click)="rotateOrgKey()">
              Rotate Key
            </button>
          </div>
        }
        @if (downloadError()) {
          <p class="text-danger mt-2" style="font-size: 0.82rem;">{{ downloadError() }}</p>
        }
        <p class="guide-text mt-2" style="margin-top: 0.65rem; margin-bottom: 0;">
          Note: The direct <code>.exe</code> installs the core agent only; the <code>.zip</code> package includes <code>install.bat</code>, <code>OmniAsset.WallpaperHelper.exe</code>, and lifecycle scripts for Desktop Wallpaper management.
        </p>
      </div>

      <!-- Active Invitations List -->
      <div class="card">
        <h3 class="mb-3">Enrollment Invitations</h3>
        <div class="table-container">
          <table>
            <thead>
              <tr>
                <th>Enrollment Token</th>
                <th>Target Asset Tag</th>
                <th>Expires At</th>
                <th>Status</th>
                <th>CLI Command</th>
              </tr>
            </thead>
            <tbody>
              @for (inv of invitations(); track inv.id) {
                <tr>
                  <td><code>{{ inv.enrollmentToken }}</code></td>
                  <td>{{ inv.assetTag || '— Standalone Machine —' }}</td>
                  <td>{{ inv.expiresAtUtc | date:'medium' }}</td>
                  <td>
                    <span class="badge" [ngClass]="{
                      'badge-primary': inv.status === 1,
                      'badge-success': inv.status === 2,
                      'badge-danger': inv.status >= 3
                    }">
                      {{ inv.status === 1 ? 'Pending (Unused)' : inv.status === 2 ? 'Enrolled' : 'Expired / Revoked' }}
                    </span>
                  </td>
                  <td>
                    <div class="cli-copy-box">
                      <input type="text" readonly [value]="getEnrollCli(inv.enrollmentToken)" class="cli-input" />
                      <button class="btn btn-secondary btn-sm" (click)="copyCli(inv.enrollmentToken)">Copy</button>
                    </div>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5" class="text-center text-muted py-4">No enrollment tokens generated yet. Click "Generate Enrollment Token" above.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <!-- Generate Modal -->
      @if (showCreateModal()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Issue Single-Use Enrollment Token</h3>
            <p class="subtitle mb-3">Generates a cryptographically bound token that expires automatically.</p>

            <form (ngSubmit)="onCreateInvitation()">
              <div class="form-group">
                <label>Bind to Existing Asset Tag (Optional)</label>
                <select [(ngModel)]="selectedAssetId" name="assetId">
                  <option value="">-- Standalone (No Pre-linked Asset) --</option>
                  @for (a of unlinkedAssets(); track a.id) {
                    <option [value]="a.id">{{ a.assetId }} — {{ a.manufacturer }} {{ a.model }}</option>
                  }
                </select>
                <small class="hint">Linking binds the agent's collected hardware specifications directly to this asset record upon enrollment.</small>
              </div>

              <div class="form-group">
                <label>Token Expiration</label>
                <select [(ngModel)]="expirationHours" name="expirationHours">
                  <option [ngValue]="24">24 Hours</option>
                  <option [ngValue]="48">48 Hours (Standard)</option>
                  <option [ngValue]="72">72 Hours</option>
                  <option [ngValue]="168">7 Days</option>
                </select>
              </div>

              <div class="modal-actions">
                <button type="button" class="btn btn-secondary" (click)="showCreateModal.set(false)">Cancel</button>
                <button type="submit" class="btn btn-primary">Generate Token</button>
              </div>
            </form>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .enrollment-page { padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    .page-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 1.5rem; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .guide-card { background: #f0fdf4; border-color: #bbf7d0; }
    .guide-card h3 { color: #166534; font-size: 1.05rem; margin-bottom: 0.5rem; }
    .guide-text { font-size: 0.85rem; color: #14532d; margin-bottom: 0.5rem; }
    .guide-steps { margin-left: 1.25rem; font-size: 0.85rem; color: #14532d; display: flex; flex-direction: column; gap: 0.25rem; }
    .mb-4 { margin-bottom: 1.5rem; }
    .mb-3 { margin-bottom: 1rem; }
    .py-4 { padding: 1.5rem 0; }
    .text-muted { color: var(--text-muted); }
    .cli-copy-box { display: flex; gap: 0.35rem; align-items: center; }
    .cli-input { font-family: monospace; font-size: 0.75rem; width: 320px; background: #f8fafc; padding: 0.35rem 0.5rem; }
    .form-group { margin-bottom: 1rem; display: flex; flex-direction: column; }
    .form-group label { font-size: 0.85rem; font-weight: 600; margin-bottom: 0.25rem; }
    .hint { font-size: 0.75rem; color: var(--text-muted); margin-top: 0.2rem; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 1.5rem; }
    .download-actions { display: flex; flex-wrap: wrap; gap: 0.5rem; margin-top: 0.85rem; }
    .org-key-bar { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem; margin-top: 0.75rem; padding-top: 0.75rem; border-top: 1px solid #bbf7d0; font-size: 0.83rem; color: #14532d; }
    .checkbox-inline { display: inline-flex; align-items: center; gap: 0.35rem; cursor: pointer; }
    .checkbox-inline input[type="checkbox"] { width: auto; min-height: auto; }
    .text-danger { color: var(--danger); }
  `]
})
export class EnrollmentComponent implements OnInit {
  invitations = signal<EnrollmentInvitationDto[]>([]);
  unlinkedAssets = signal<AssetDto[]>([]);
  orgKeyStatus = signal<OrgEnrollmentKeyStatusDto | null>(null);
  showCreateModal = signal<boolean>(false);
  downloadError = signal<string | null>(null);
  downloadingZip = signal<boolean>(false);
  downloadingExe = signal<boolean>(false);
  selectedAssetId = '';
  expirationHours = 48;

  constructor(private deviceService: DeviceService, private assetService: AssetService) {}

  ngOnInit(): void {
    this.loadInvitations();
    this.loadOrgKeyStatus();
    this.assetService.getAssets().subscribe(res => {
      this.unlinkedAssets.set(res.data.filter(a => !a.deviceId));
    });
  }

  loadOrgKeyStatus(): void {
    this.deviceService.getOrgKeyStatus().subscribe({
      next: s => this.orgKeyStatus.set(s),
      error: () => {}
    });
  }

  rotateOrgKey(): void {
    this.deviceService.rotateOrgKey().subscribe({
      next: s => this.orgKeyStatus.set(s),
      error: err => this.downloadError.set(err?.error?.message || 'Failed to rotate organization key.')
    });
  }

  toggleOrgKeyEnabled(): void {
    const ks = this.orgKeyStatus();
    if (!ks) return;
    this.deviceService.updateOrgKeySettings({
      enabled: !ks.enabled,
      autoApprove: ks.autoApprove,
      expiresAtUtc: ks.expiresAtUtc,
      maxDevices: ks.maxDevices
    }).subscribe({
      next: s => this.orgKeyStatus.set(s),
      error: err => this.downloadError.set(err?.error?.message || 'Failed to update key status.')
    });
  }

  toggleAutoApprove(event: Event): void {
    const ks = this.orgKeyStatus();
    if (!ks) return;
    const checked = (event.target as HTMLInputElement).checked;
    this.deviceService.updateOrgKeySettings({
      enabled: ks.enabled,
      autoApprove: checked,
      expiresAtUtc: ks.expiresAtUtc,
      maxDevices: ks.maxDevices
    }).subscribe({
      next: s => this.orgKeyStatus.set(s),
      error: err => this.downloadError.set(err?.error?.message || 'Failed to update auto-approve setting.')
    });
  }

  isLocalhostUrl(): boolean {
    const url = environment.apiBaseUrl.startsWith('http')
      ? environment.apiBaseUrl
      : window.location.origin;
    return url.includes('localhost') || url.includes('127.0.0.1');
  }

  loadInvitations(): void {
    this.deviceService.getInvitations().subscribe(data => this.invitations.set(data));
  }

  getEnrollCli(token: string): string {
    const serverUrl = environment.apiBaseUrl.startsWith('http')
      ? environment.apiBaseUrl.replace(/\/api\/v1\/?$/, '')
      : window.location.origin;
    return `OmniAsset.Agent.exe enroll --server ${serverUrl} --token ${token}`;
  }

  copyCli(token: string): void {
    navigator.clipboard.writeText(this.getEnrollCli(token));
    alert('CLI enrollment command copied to clipboard!');
  }

  onCreateInvitation(): void {
    this.deviceService.createInvitation({
      assetId: this.selectedAssetId || undefined,
      expirationHours: this.expirationHours
    }).subscribe({
      next: () => {
        this.showCreateModal.set(false);
        this.selectedAssetId = '';
        this.loadInvitations();
      },
      error: err => alert(err.error?.message || 'Failed to issue enrollment token.')
    });
  }

  downloadPackage(kind: 'zip' | 'exe'): void {
    this.downloadError.set(null);
    if (kind === 'zip') this.downloadingZip.set(true);
    else this.downloadingExe.set(true);

    const obs = kind === 'zip'
      ? this.deviceService.downloadAgentPackageZip()
      : this.deviceService.downloadAgentExecutable();

    obs.subscribe({
      next: async resp => {
        if (kind === 'zip') this.downloadingZip.set(false);
        else this.downloadingExe.set(false);

        const blob = resp.body;
        if (resp.status !== 200 || !blob || blob.size === 0) {
          this.downloadError.set('Server returned an empty agent download response.');
          return;
        }

        if (blob.type.includes('application/json') || blob.type.includes('text/html')) {
          const text = await blob.text();
          try {
            const parsed = JSON.parse(text);
            this.downloadError.set(parsed?.message || 'Agent download failed.');
          } catch {
            this.downloadError.set('Unexpected server response instead of agent binary.');
          }
          return;
        }

        const defaultName = kind === 'zip' ? 'OmniAsset-Agent-win-x64.zip' : 'OmniAsset.Agent.exe';
        const fileName = this.parseFileName(resp.headers.get('Content-Disposition'), defaultName);

        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      },
      error: async err => {
        if (kind === 'zip') this.downloadingZip.set(false);
        else this.downloadingExe.set(false);

        if (err?.error instanceof Blob) {
          try {
            const parsed = JSON.parse(await err.error.text());
            this.downloadError.set(parsed?.message || `Download failed (HTTP ${err.status}).`);
            return;
          } catch { /* fall through */ }
        }
        this.downloadError.set(err?.error?.message || `Download failed (HTTP ${err?.status || 'network error'}).`);
      }
    });
  }

  private parseFileName(disposition: string | null, fallback: string): string {
    if (!disposition) return fallback;
    const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
    if (utf8Match?.[1]) return decodeURIComponent(utf8Match[1].trim());
    const asciiMatch = /filename="?([^";]+)"?/i.exec(disposition);
    return asciiMatch?.[1]?.trim() || fallback;
  }
}
