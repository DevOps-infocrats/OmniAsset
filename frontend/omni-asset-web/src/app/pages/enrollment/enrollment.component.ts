import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DeviceService, AssetService } from '../../services/api.services';
import { EnrollmentInvitationDto, AssetDto } from '../../models/models';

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
        <h3>Universal OmniAsset Agent Installation Guide</h3>
        <p class="guide-text">The <code>OmniAsset.Agent</code> is a universal, zero-config binary that does not have hardcoded company secrets or tenant IDs. To enroll any Windows endpoint into this tenant:</p>
        <ol class="guide-steps">
          <li>Deploy the standard <code>OmniAsset.Agent.exe</code> package to the target Windows machine.</li>
          <li>Run the single-use enrollment token command generated below in an elevated command prompt or PowerShell.</li>
          <li>The agent generates hardware secrets, securely locks them in <strong>Windows DPAPI</strong> storage, and begins recurring heartbeats.</li>
        </ol>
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
  `]
})
export class EnrollmentComponent implements OnInit {
  invitations = signal<EnrollmentInvitationDto[]>([]);
  unlinkedAssets = signal<AssetDto[]>([]);
  showCreateModal = signal<boolean>(false);
  selectedAssetId = '';
  expirationHours = 48;

  constructor(private deviceService: DeviceService, private assetService: AssetService) {}

  ngOnInit(): void {
    this.loadInvitations();
    this.assetService.getAssets().subscribe(res => {
      this.unlinkedAssets.set(res.data.filter(a => !a.deviceId));
    });
  }

  loadInvitations(): void {
    this.deviceService.getInvitations().subscribe(data => this.invitations.set(data));
  }

  getEnrollCli(token: string): string {
    return `OmniAsset.Agent.exe enroll --server http://127.0.0.1:5117 --token ${token}`;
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
}
