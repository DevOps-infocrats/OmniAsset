import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AssetService } from '../../services/api.services';
import { AssetDto } from '../../models/models';

@Component({
  selector: 'app-asset-detail',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <div class="asset-detail-page">
      <a routerLink="/assets" class="back-link">← Back to assets</a>

      @if (loading()) {
        <div class="card state-card">Loading asset details...</div>
      } @else if (error()) {
        <div class="card state-card error">{{ error() }}</div>
      } @else if (asset(); as item) {
        <header class="detail-header">
          <div>
            <p class="eyebrow">{{ item.assetType }}{{ item.assetSubType ? ' · ' + item.assetSubType : '' }}</p>
            <h1>{{ item.assetId }}</h1>
            <p class="subtitle">{{ item.manufacturer }} {{ item.model }}</p>
          </div>
          <span class="badge" [ngClass]="{
            'badge-success': item.status === 1,
            'badge-primary': item.status === 2,
            'badge-warning': item.status === 3,
            'badge-danger': item.status >= 4
          }">{{ getStatusLabel(item.status) }}</span>
        </header>

        <section class="detail-section card">
          <h2>Identification</h2>
          <div class="detail-grid">
            <div class="detail-field"><span>Asset Tag</span><strong>{{ item.assetId }}</strong></div>
            <div class="detail-field"><span>Normalized Hostname</span><strong>{{ item.normalizedHostname || '—' }}</strong></div>
            <div class="detail-field"><span>Asset Type</span><strong>{{ item.assetType || '—' }}</strong></div>
            <div class="detail-field"><span>Sub-Type</span><strong>{{ item.assetSubType || '—' }}</strong></div>
            <div class="detail-field"><span>Manufacturer</span><strong>{{ item.manufacturer || '—' }}</strong></div>
            <div class="detail-field"><span>Model</span><strong>{{ item.model || '—' }}</strong></div>
            <div class="detail-field"><span>Serial Number</span><strong>{{ item.serialNumber || '—' }}</strong></div>
            <div class="detail-field"><span>Part Number</span><strong>{{ item.partNumber || '—' }}</strong></div>
          </div>
        </section>

        <section class="detail-section card">
          <h2>Configuration & Network</h2>
          <div class="detail-grid">
            <div class="detail-field wide"><span>Configuration Specification</span><p>{{ item.configurationSpecification || '—' }}</p></div>
            <div class="detail-field"><span>Capacity</span><strong>{{ item.capacity || '—' }}</strong></div>
            <div class="detail-field"><span>Power Rating</span><strong>{{ item.powerRating || '—' }}</strong></div>
            <div class="detail-field"><span>MAC Address</span><strong>{{ item.macAddress || '—' }}</strong></div>
            <div class="detail-field"><span>IP Address</span><strong>{{ item.ipAddress || '—' }}</strong></div>
            <div class="detail-field"><span>Firmware Version</span><strong>{{ item.firmwareVersion || '—' }}</strong></div>
            <div class="detail-field"><span>Software Version</span><strong>{{ item.softwareVersion || '—' }}</strong></div>
          </div>
        </section>

        <section class="detail-section card">
          <h2>Location & Assignment</h2>
          <div class="detail-grid">
            <div class="detail-field"><span>Location</span><strong>{{ item.location || '—' }}</strong></div>
            <div class="detail-field"><span>Rack / Position</span><strong>{{ item.rackPosition || '—' }}</strong></div>
            <div class="detail-field"><span>Custodian</span><strong>{{ item.employeeName || 'Unassigned' }}</strong></div>
            <div class="detail-field"><span>Employee Code</span><strong>{{ item.employeeCode || '—' }}</strong></div>
            <div class="detail-field"><span>Project</span><strong>{{ item.projectName || '—' }}</strong></div>
            <div class="detail-field"><span>Condition</span><strong>{{ getConditionLabel(item.condition) }}</strong></div>
            <div class="detail-field"><span>Assignment confirmation</span><strong>{{ item.assignmentPending ? 'Awaiting employee confirmation' : item.employeeId ? 'Confirmed' : 'Not assigned' }}</strong></div>
            @if (item.returnReported) {
              <div class="detail-field"><span>Employee-reported return condition</span><strong>{{ item.returnCondition != null ? getConditionLabel(item.returnCondition) : 'Not specified' }}</strong></div>
              <div class="detail-field wide"><span>Employee return notes</span><p>{{ item.returnRemarks || 'No additional notes.' }}</p></div>
              <div class="detail-field"><span>Return report submitted</span><strong>{{ item.returnReportedAtUtc ? (item.returnReportedAtUtc | date:'medium') : '—' }}</strong></div>
            }
          </div>
        </section>

        <section class="detail-section card">
          <h2>Procurement & Lifecycle</h2>
          <div class="detail-grid">
            <div class="detail-field"><span>Vendor</span><strong>{{ item.vendor || '—' }}</strong></div>
            <div class="detail-field"><span>Purchase Order Number</span><strong>{{ item.purchaseOrderNumber || '—' }}</strong></div>
            <div class="detail-field"><span>Purchase Cost</span><strong>{{ item.purchaseCost != null ? (item.currency || '') + ' ' + item.purchaseCost : '—' }}</strong></div>
            <div class="detail-field"><span>Purchase Date</span><strong>{{ item.purchaseDate ? (item.purchaseDate | date:'mediumDate') : '—' }}</strong></div>
            <div class="detail-field"><span>Warranty Expiry</span><strong>{{ item.warrantyExpiry ? (item.warrantyExpiry | date:'mediumDate') : '—' }}</strong></div>
            <div class="detail-field wide"><span>Remarks</span><p>{{ item.remarks || '—' }}</p></div>
          </div>
        </section>

        <section class="detail-section card">
          <h2>Endpoint Link</h2>
          <div class="detail-grid">
            <div class="detail-field"><span>Linked Device Hostname</span><strong>{{ item.deviceHostname || '—' }}</strong></div>
            <div class="detail-field"><span>Device Status</span><strong>{{ item.deviceStatus != null ? getDeviceStatusLabel(item.deviceStatus) : 'Not linked' }}</strong></div>
          </div>
        </section>
      }
    </div>
  `,
  styles: [`
    .asset-detail-page { max-width: 1100px; margin: 0 auto; padding: 1.5rem; }
    .back-link { display: inline-block; margin-bottom: 1rem; color: var(--primary); text-decoration: none; font-weight: 600; }
    .detail-header { display: flex; align-items: center; justify-content: space-between; gap: 1rem; margin-bottom: 1.25rem; }
    h1 { margin: 0.2rem 0; font-size: 1.8rem; }
    h2 { margin: 0 0 1rem; font-size: 1.05rem; }
    .eyebrow { color: var(--primary); font-weight: 700; margin: 0; }
    .subtitle { color: var(--text-muted); margin: 0; }
    .detail-section { padding: 1.25rem; margin-bottom: 1rem; }
    .detail-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 1rem; }
    .detail-field { min-width: 0; display: flex; flex-direction: column; gap: 0.25rem; }
    .detail-field span { color: var(--text-muted); font-size: 0.78rem; }
    .detail-field strong, .detail-field p { margin: 0; overflow-wrap: anywhere; white-space: pre-wrap; }
    .wide { grid-column: 1 / -1; }
    .state-card { padding: 1.5rem; }
    .error { color: var(--danger); }
    @media (max-width: 640px) {
      .asset-detail-page { padding: 1rem; }
      .detail-grid { grid-template-columns: 1fr; }
      .detail-header { align-items: flex-start; }
      .wide { grid-column: auto; }
    }
  `]
})
export class AssetDetailComponent implements OnInit {
  asset = signal<AssetDto | null>(null);
  loading = signal(true);
  error = signal('');

  constructor(private route: ActivatedRoute, private assetService: AssetService) {}

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      this.error.set('Asset ID is missing.');
      this.loading.set(false);
      return;
    }

    this.assetService.getAssetById(id).subscribe({
      next: item => {
        this.asset.set(item);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(err.error?.message || 'Could not load asset details.');
        this.loading.set(false);
      }
    });
  }

  getStatusLabel(status: number): string {
    const labels: Record<number, string> = {
      1: 'In Stock', 2: 'Assigned', 3: 'In Maintenance',
      4: 'Retired', 5: 'Lost', 6: 'Disposed'
    };
    return labels[status] ?? 'Unknown';
  }

  getConditionLabel(condition: number): string {
    const labels: Record<number, string> = {
      1: 'New', 2: 'Good', 3: 'Fair', 4: 'Poor', 5: 'Damaged'
    };
    return labels[condition] ?? 'Unknown';
  }

  getDeviceStatusLabel(status: number): string {
    const labels: Record<number, string> = {
      1: 'Online', 2: 'Offline', 3: 'Never Seen', 4: 'Revoked'
    };
    return labels[status] ?? 'Unknown';
  }
}
