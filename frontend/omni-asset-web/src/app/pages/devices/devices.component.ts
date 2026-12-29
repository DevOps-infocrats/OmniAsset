import { Component, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DeviceService, WallpaperService } from '../../services/api.services';
import { DeviceDto, DeviceDetailDto, DevicePolicyStatusDto } from '../../models/models';

@Component({
  selector: 'app-devices',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="devices-page">
      <div class="page-header">
        <div>
          <h2>Enrolled Endpoint Devices</h2>
          <p class="subtitle">Hardware telemetry, Windows OS specs, and online/offline health monitoring</p>
        </div>
      </div>

      <!-- Search & Filters -->
      <div class="card mb-3 filter-bar">
        <input type="text" [(ngModel)]="searchTerm" (ngModelChange)="loadDevices()" placeholder="Search hostname, IP, MAC, serial number..." class="search-input" />
        <select [(ngModel)]="statusFilter" (ngModelChange)="loadDevices()" class="filter-select">
          <option [ngValue]="null">All Statuses</option>
          <option [ngValue]="1">Online (&lt; 3m)</option>
          <option [ngValue]="2">Offline (3-10m)</option>
          <option [ngValue]="0">Never Seen / Stale (&gt; 10m)</option>
          <option [ngValue]="4">Revoked</option>
        </select>
      </div>

      <!-- Devices Table -->
      <div class="card">
        <div class="table-container">
          <table>
            <thead>
              <tr>
                <th>Hostname</th>
                <th>Operating System</th>
                <th>Processor</th>
                <th>RAM</th>
                <th>Disk Space</th>
                <th>IP / MAC Address</th>
                <th>Status</th>
                <th>Last Heartbeat</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (d of devices(); track d.id) {
                <tr>
                  <td>
                    <strong>{{ d.hostname }}</strong>
                    @if (d.assignedEmployeeName || d.department) {
                      <div class="device-user-sub">
                        {{ d.assignedEmployeeName || '' }}@if (d.assignedEmployeeName && d.department) { · }{{ d.department || '' }}
                      </div>
                    }
                  </td>
                  <td>{{ d.operatingSystem }} <small class="text-muted">(Build {{ d.osBuild }})</small></td>
                  <td>{{ d.cpuName }} <small class="text-muted">({{ d.cpuCores }} Cores)</small></td>
                  <td>{{ d.totalRamGb }} GB</td>
                  <td>{{ d.diskFreeSpaceGb }} GB free / {{ d.diskCapacityGb }} GB</td>
                  <td>
                    <code>{{ d.primaryIpAddress }}</code><br />
                    <small class="text-muted">{{ d.macAddress }}</small>
                  </td>
                  <td>
                    <span class="badge" [ngClass]="{
                      'badge-success': d.status === 1,
                      'badge-warning': d.status === 2,
                      'badge-danger': d.status === 0 || d.status === 4
                    }">
                      {{ getStatusLabel(d.status) }}
                    </span>
                  </td>
                  <td>
                    @if (d.lastHeartbeatUtc) {
                      <span>{{ d.lastHeartbeatUtc | date:'shortTime' }}</span><br />
                      <small class="text-muted">{{ d.lastHeartbeatUtc | date:'shortDate' }}</small>
                    } @else {
                      <span class="text-muted">Never Seen</span>
                    }
                  </td>
                  <td class="action-buttons">
                    <button class="btn btn-secondary btn-sm" (click)="viewDetails(d.id)">Details</button>
                    @if (!d.isRevoked) {
                      <button class="btn btn-danger btn-sm" (click)="revokeDevice(d)">Revoke</button>
                    } @else {
                      <button class="btn btn-primary btn-sm" (click)="reactivateDevice(d)">Reactivate</button>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="9" class="text-center text-muted py-4">No endpoint devices enrolled yet. Create an invitation under "Enrollment".</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <!-- Device Detail Modal -->
      @if (selectedDevice(); as dev) {
        <div class="modal-backdrop">
          <div class="modal-card" style="max-width: 650px;">
            <div class="d-flex justify-content-between align-items-center mb-3">
              <h3>Endpoint Details: {{ dev.hostname }}</h3>
              <span class="badge" [class.badge-success]="dev.status === 1" [class.badge-danger]="dev.status === 0 || dev.status === 4" [class.badge-warning]="dev.status === 2">
                {{ getStatusLabel(dev.status) }}
              </span>
            </div>

            <div class="specs-grid mb-3">
              <div class="spec-item">
                <span class="spec-label">Operating System</span>
                <span class="spec-val">{{ dev.operatingSystem }} (Build {{ dev.osBuild }}, {{ dev.architecture }})</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Processor</span>
                <span class="spec-val">{{ dev.cpuName }} ({{ dev.cpuCores }} Cores, {{ dev.logicalProcessors }} Logical)</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Memory</span>
                <span class="spec-val">{{ dev.totalRamGb }} GB Physical RAM</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Storage Capacity</span>
                <span class="spec-val">{{ dev.diskCapacityGb }} GB (Free: {{ dev.diskFreeSpaceGb }} GB)</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Serial Number</span>
                <span class="spec-val"><code>{{ dev.systemSerialNumber }}</code></span>
              </div>
              <div class="spec-item">
                <span class="spec-label">BIOS / Firmware</span>
                <span class="spec-val">{{ dev.biosVersion || 'N/A' }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Agent Version</span>
                <span class="spec-val">v{{ dev.agentVersion }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Bound Asset Tag</span>
                <span class="spec-val">{{ dev.assetTag || 'None' }}</span>
              </div>
              @if (selectedPolicyStatus(); as ps) {
                <div class="spec-item">
                  <span class="spec-label">Wallpaper Policy Status</span>
                  <span class="spec-val">
                    {{ ps.effectiveWallpaperTemplateName || 'Not Configured' }}
                    · Desktop: <span class="badge" [ngClass]="getPolicyBadgeClass(ps.desktopStatus)">{{ getWallpaperStatusLabel(ps.desktopStatus) }}</span>
                    · Lock: <span class="badge" [ngClass]="getPolicyBadgeClass(ps.lockScreenStatus)">{{ getWallpaperStatusLabel(ps.lockScreenStatus) }}</span>
                    @if (ps.policyConflictDetected) {
                      <span class="badge badge-warning" [title]="ps.conflictDetails || ''">Conflict</span>
                    }
                  </span>
                </div>
                <div class="spec-item">
                  <span class="spec-label">Screen Lock Time Status</span>
                  <span class="spec-val">
                    {{ ps.effectiveScreenLockTemplateName || 'Not Configured' }}
                    @if (ps.configuredInactivityTimeoutSecs !== null && ps.configuredInactivityTimeoutSecs !== undefined) {
                      ({{ ps.configuredInactivityTimeoutSecs === 0 ? 'Disabled' : (ps.configuredInactivityTimeoutSecs + 's') }})
                    }
                    · <span class="badge" [ngClass]="getScreenLockBadgeClass(ps.screenLockStatus)">{{ getScreenLockStatusLabel(ps.screenLockStatus) }}</span>
                  </span>
                </div>
              }
            </div>

            <h4 class="mb-2">Assignment / User Details</h4>
            <div class="specs-grid mb-3">
              <div class="spec-item">
                <span class="spec-label">Employee Name</span>
                <span class="spec-val">{{ dev.assignedEmployeeName || 'Not provided' }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Employee ID</span>
                <span class="spec-val">{{ dev.assignedEmployeeId || 'Not provided' }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Department</span>
                <span class="spec-val">{{ dev.department || 'Not provided' }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Office Location / Branch</span>
                <span class="spec-val">{{ dev.officeLocation || 'Not provided' }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Asset Tag</span>
                <span class="spec-val">{{ dev.assetTag || 'Not provided' }}</span>
              </div>
              <div class="spec-item">
                <span class="spec-label">Notes</span>
                <span class="spec-val">{{ dev.installNotes || 'Not provided' }}</span>
              </div>
              <div class="spec-item full-span-spec">
                <span class="spec-label">Email(s)</span>
                <span class="spec-val">
                  @if (getEmailList(dev).length > 0) {
                    <span class="email-chips">
                      @for (email of getEmailList(dev); track email) {
                        <a class="email-chip" [href]="'mailto:' + email">{{ email }}</a>
                      }
                    </span>
                  } @else {
                    <span>Not provided</span>
                  }
                </span>
              </div>
            </div>

            <h4 class="mb-2">Storage Drives</h4>
            <div class="table-container mb-3">
              <table>
                <thead>
                  <tr>
                    <th>Drive</th>
                    <th>File System</th>
                    <th>Total</th>
                    <th>Free</th>
                  </tr>
                </thead>
                <tbody>
                  @for (drive of dev.drives; track drive.driveLetter) {
                    <tr>
                      <td>{{ drive.driveLetter }}</td>
                      <td>{{ drive.fileSystem }}</td>
                      <td>{{ drive.totalBytes / 1073741824 | number:'1.1-1' }} GB</td>
                      <td>{{ drive.freeBytes / 1073741824 | number:'1.1-1' }} GB</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="4" class="text-center text-muted">No drive-level inventory reported.</td></tr>
                  }
                </tbody>
              </table>
            </div>

            <h4 class="mb-2">Memory Modules</h4>
            <div class="table-container mb-3">
              <table>
                <thead>
                  <tr>
                    <th>Slot</th>
                    <th>Capacity</th>
                    <th>Speed</th>
                    <th>Manufacturer / Part</th>
                  </tr>
                </thead>
                <tbody>
                  @for (module of dev.memoryModules; track $index) {
                    <tr>
                      <td>{{ module.deviceLocator || 'N/A' }}</td>
                      <td>{{ module.capacityBytes / 1073741824 | number:'1.1-1' }} GB</td>
                      <td>{{ module.speedMhz ? module.speedMhz + ' MHz' : 'N/A' }}</td>
                      <td>{{ module.manufacturer || 'N/A' }} / {{ module.partNumber || 'N/A' }}</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="4" class="text-center text-muted">Memory slot details are not available on this device.</td></tr>
                  }
                </tbody>
              </table>
            </div>

            <h4 class="mb-2">Recent Telemetry Samples</h4>
            <div class="table-container mb-3" style="max-height: 180px;">
              <table>
                <thead>
                  <tr>
                    <th>Timestamp</th>
                    <th>CPU %</th>
                    <th>RAM %</th>
                    <th>Disk %</th>
                    <th>Uptime</th>
                  </tr>
                </thead>
                <tbody>
                  @for (hb of dev.recentHeartbeats; track hb.timestampUtc) {
                    <tr>
                      <td>{{ hb.timestampUtc | date:'mediumTime' }}</td>
                      <td>{{ hb.cpuUsagePercent }}%</td>
                      <td>{{ hb.ramUsagePercent }}%</td>
                      <td>{{ hb.diskUsagePercent }}%</td>
                      <td>{{ (hb.uptimeSeconds / 3600) | number:'1.1-1' }} hrs</td>
                    </tr>
                  } @empty {
                    <tr>
                      <td colspan="5" class="text-center text-muted">No telemetry samples received yet.</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>

            <div class="modal-actions">
              <button class="btn btn-secondary" (click)="selectedDevice.set(null)">Close</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .devices-page { padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    .page-header { margin-bottom: 1.5rem; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .filter-bar { display: flex; gap: 1rem; align-items: center; }
    .search-input { flex: 1; }
    .filter-select { width: 180px; }
    .mb-3 { margin-bottom: 1rem; }
    .mb-2 { margin-bottom: 0.5rem; }
    .py-4 { padding: 1.5rem 0; }
    .text-muted { color: var(--text-muted); }
    .action-buttons { display: flex; gap: 0.35rem; }
    .specs-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; background: #f8fafc; padding: 1rem; border-radius: var(--radius); border: 1px solid var(--border); }
    .spec-item { display: flex; flex-direction: column; }
    .spec-label { font-size: 0.75rem; text-transform: uppercase; color: var(--text-muted); font-weight: 600; }
    .spec-val { font-size: 0.85rem; font-weight: 500; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 0.75rem; }
    .d-flex { display: flex; }
    .justify-content-between { justify-content: space-between; }
    .align-items-center { align-items: center; }
    .device-user-sub { font-size: 0.78rem; color: var(--text-muted); margin-top: 0.15rem; }
    .full-span-spec { grid-column: 1 / -1; }
    .email-chips { display: flex; flex-wrap: wrap; gap: 0.35rem; margin-top: 0.25rem; }
    .email-chip {
      display: inline-block; padding: 0.18rem 0.5rem; border-radius: 999px;
      background: var(--primary-light); color: var(--primary); font-size: 0.78rem;
      font-weight: 600; text-decoration: none; border: 1px solid #c8c9f5;
    }
    .email-chip:hover { text-decoration: underline; }
  `]
})
export class DevicesComponent implements OnInit, OnDestroy {
  devices = signal<DeviceDto[]>([]);
  selectedDevice = signal<DeviceDetailDto | null>(null);
  selectedPolicyStatus = signal<DevicePolicyStatusDto | null>(null);
  searchTerm = '';
  statusFilter: number | null = null;
  private refreshTimer?: ReturnType<typeof setInterval>;

  constructor(private deviceService: DeviceService, private wallpaperService: WallpaperService) {}

  ngOnInit(): void {
    this.loadDevices();
    this.refreshTimer = window.setInterval(() => {
      this.loadDevices();
      const selected = this.selectedDevice();
      if (selected)
        this.viewDetails(selected.id);
    }, 60 * 1000);
  }

  ngOnDestroy(): void {
    if (this.refreshTimer !== undefined)
      window.clearInterval(this.refreshTimer);
  }

  loadDevices(): void {
    this.deviceService.getDevices(this.searchTerm, this.statusFilter ?? undefined).subscribe(res => {
      this.devices.set(res.data);
    });
  }

  viewDetails(id: string): void {
    this.selectedPolicyStatus.set(null);
    this.deviceService.getDeviceById(id).subscribe(data => this.selectedDevice.set(data));
    this.wallpaperService.getDeviceStatuses(undefined, undefined, 1, 1, id).subscribe({
      next: res => this.selectedPolicyStatus.set(res.data?.[0] ?? null),
      error: () => {}
    });
  }

  getWallpaperStatusLabel(status: number): string {
    return ({ 0: 'Not Configured', 1: 'Pending', 2: 'Downloaded', 3: 'Applied', 4: 'Failed', 5: 'Unsupported', 6: 'Conflict', 7: 'Reset' } as Record<number, string>)[status] || 'Unknown';
  }

  getPolicyBadgeClass(status: number): string {
    if (status === 3 || status === 7) return 'badge-success';
    if (status === 1 || status === 2 || status === 5 || status === 6) return 'badge-warning';
    if (status === 4) return 'badge-danger';
    return 'badge-neutral';
  }

  getScreenLockStatusLabel(status: number): string {
    return ({ 0: 'Not Configured', 1: 'Pending', 2: 'Applied', 3: 'Failed', 4: 'Conflict', 5: 'Reset' } as Record<number, string>)[status] || 'Unknown';
  }

  getScreenLockBadgeClass(status: number): string {
    if (status === 2 || status === 5) return 'badge-success';
    if (status === 1 || status === 4) return 'badge-warning';
    if (status === 3) return 'badge-danger';
    return 'badge-neutral';
  }

  getStatusLabel(status: number): string {
    switch (status) {
      case 1: return 'Online';
      case 2: return 'Offline';
      case 3: return 'Enrollment Pending';
      case 4: return 'Revoked';
      default: return 'Never Seen / Stale';
    }
  }

  getEmailList(dev: DeviceDetailDto): string[] {
    if (dev.assignedEmployeeEmails && dev.assignedEmployeeEmails.length > 0) {
      return dev.assignedEmployeeEmails;
    }
    if (!dev.assignedEmployeeEmail) return [];
    return dev.assignedEmployeeEmail
      .split(',')
      .map(e => e.trim())
      .filter(e => e.length > 0);
  }

  revokeDevice(d: DeviceDto): void {
    if (!confirm(`Are you sure you want to revoke credentials for device "${d.hostname}"? The agent will immediately stop communicating.`)) return;
    this.deviceService.revokeDevice(d.id, 'Administrative revocation from web console').subscribe(() => {
      this.loadDevices();
    });
  }

  reactivateDevice(d: DeviceDto): void {
    this.deviceService.reactivateDevice(d.id).subscribe(() => {
      this.loadDevices();
    });
  }
}
