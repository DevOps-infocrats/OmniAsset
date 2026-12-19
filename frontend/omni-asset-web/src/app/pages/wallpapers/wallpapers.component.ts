import { Component, OnDestroy, OnInit, computed, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../services/auth.service';
import { DeviceService, SignalRService, WallpaperService } from '../../services/api.services';
import {
  DepartmentLookupDto,
  DeviceConfigurationRuleDto,
  DeviceDto,
  DevicePolicyStatusDto,
  ScreenLockTemplateDto,
  WallpaperStyleValue,
  WallpaperTemplateDto
} from '../../models/models';

@Component({
  selector: 'app-wallpapers',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="wallpapers-page">
      <div class="page-header">
        <div>
          <h2>Wallpapers &amp; Screen Lock</h2>
          <p class="subtitle">Manage corporate Windows desktop wallpapers, lock screens, and inactivity auto-lock policies</p>
        </div>
      </div>

      @if (feedbackMessage()) {
        <div class="alert-banner mb-3" [class.alert-error]="feedbackIsError()">
          <span>{{ feedbackMessage() }}</span>
          <button type="button" class="btn btn-secondary btn-sm" (click)="feedbackMessage.set(null)">Dismiss</button>
        </div>
      }

      <!-- Module Tabs -->
      <div class="tab-bar mb-3">
        <button type="button" class="tab-btn" [class.active]="activeTab() === 'wallpapers'" (click)="activeTab.set('wallpapers')">
          Wallpaper Templates ({{ wallpaperTemplates().length }})
        </button>
        <button type="button" class="tab-btn" [class.active]="activeTab() === 'screenlock'" (click)="activeTab.set('screenlock')">
          Screen Lock Time ({{ screenLockTemplates().length }})
        </button>
        <button type="button" class="tab-btn" [class.active]="activeTab() === 'status'" (click)="activeTab.set('status'); loadStatuses()">
          Active Rules &amp; Connected Devices ({{ deviceTotal() }})
        </button>
      </div>

      <!-- TAB 1: WALLPAPER TEMPLATES -->
      @if (activeTab() === 'wallpapers') {
        @if (canEdit()) {
          <div class="card mb-3">
            <h3 class="section-title mb-2">Upload Wallpaper Template</h3>
            <div class="form-grid">
              <div>
                <label class="field-label">Template Name *</label>
                <input type="text" [(ngModel)]="wpForm.name" placeholder="e.g. Corporate Brand 2026" />
              </div>
              <div>
                <label class="field-label">Wallpaper Fit Style</label>
                <select [(ngModel)]="wpForm.wallpaperStyle">
                  <option [ngValue]="1">Fill (Recommended)</option>
                  <option [ngValue]="2">Fit</option>
                  <option [ngValue]="3">Stretch</option>
                  <option [ngValue]="4">Center</option>
                  <option [ngValue]="5">Span</option>
                </select>
              </div>
              <div>
                <label class="field-label">Desktop Image (.jpg, .png, .bmp) *</label>
                <input type="file" accept=".jpg,.jpeg,.png,.bmp" (change)="onDesktopFileSelected($event)" />
              </div>
              <div>
                <label class="field-label">Optional Lock Screen Image</label>
                <input type="file" accept=".jpg,.jpeg,.png,.bmp" [disabled]="wpForm.useDesktopImageForLockScreen" (change)="onLockScreenFileSelected($event)" />
              </div>
              <div class="full-span">
                <label class="field-label">Description</label>
                <input type="text" [(ngModel)]="wpForm.description" placeholder="Optional notes for IT admins" />
              </div>
            </div>

            <div class="toggle-row mt-2">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="wpForm.useDesktopImageForLockScreen" />
                <span>Use desktop image for Lock Screen</span>
              </label>
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="wpForm.applyToAllDevices" />
                <span><strong>Set as Default for All Windows Devices</strong> (applies automatically to current &amp; future enrollments)</span>
              </label>
              <div>
                <label class="field-label-inline">Schedule UTC (optional):</label>
                <input type="datetime-local" [(ngModel)]="wpForm.scheduledLocal" class="inline-dt" />
              </div>
            </div>

            <div class="mt-2">
              <button type="button" class="btn btn-primary" [disabled]="savingWallpaper()" (click)="createWallpaperTemplate()">
                {{ savingWallpaper() ? 'Uploading...' : 'Upload Wallpaper Template' }}
              </button>
            </div>
          </div>
        }

        <div class="template-grid">
          @for (tpl of wallpaperTemplates(); track tpl.id) {
            <div class="card template-card">
              <div class="preview-box">
                @if (previewUrls()[tpl.id]; as url) {
                  <img [src]="url" [alt]="tpl.name" />
                } @else {
                  <div class="preview-placeholder">Loading preview...</div>
                }
                @if (tpl.isTenantDefault) {
                  <span class="badge badge-success overlay-badge">Active Default</span>
                }
              </div>

              <div class="template-meta mt-2">
                <div class="d-flex justify-content-between align-items-center">
                  <strong>{{ tpl.name }}</strong>
                  <span class="badge badge-primary">{{ getStyleLabel(tpl.wallpaperStyle) }}</span>
                </div>
                @if (tpl.description) {
                  <p class="text-muted small-copy">{{ tpl.description }}</p>
                }
                <div class="meta-chips">
                  <span>{{ tpl.desktopWidth }}×{{ tpl.desktopHeight }}</span>
                  <span>{{ formatBytes(tpl.desktopFileSizeBytes) }}</span>
                  <span>{{ tpl.activeRuleCount }} active rule(s)</span>
                </div>
                @if (tpl.useDesktopImageForLockScreen || tpl.lockScreenFileName) {
                  <div class="small-copy text-muted">
                    Lock Screen: {{ tpl.useDesktopImageForLockScreen ? 'Mirrors desktop image' : tpl.lockScreenFileName }}
                  </div>
                }
              </div>

              @if (canEdit()) {
                <div class="card-actions mt-2">
                  <button type="button" class="btn btn-primary btn-sm" (click)="openAssignModal('wallpaper', tpl.id, tpl.name)">
                    Assign / Override
                  </button>
                  <button type="button" class="btn btn-secondary btn-sm" (click)="openEditWallpaper(tpl)">
                    Edit
                  </button>
                  <button type="button" class="btn btn-danger btn-sm" (click)="deleteWallpaper(tpl)">
                    Delete
                  </button>
                </div>
              }
            </div>
          } @empty {
            <div class="card text-center text-muted py-4">
              No wallpaper templates uploaded yet.
            </div>
          }
        </div>
      }

      <!-- TAB 2: SCREEN LOCK TIME -->
      @if (activeTab() === 'screenlock') {
        @if (canEdit()) {
          <div class="card mb-3">
            <h3 class="section-title mb-2">Create Screen Lock Time Template</h3>
            <div class="form-grid">
              <div>
                <label class="field-label">Template Name *</label>
                <input type="text" [(ngModel)]="slForm.name" placeholder="e.g. Standard 5-Min Auto-Lock" />
              </div>
              <div>
                <label class="field-label">Auto-Lock Inactivity Timeout (0 = Disable, or 60–599940s)</label>
                <div class="inline-pair">
                  <input type="number" min="0" [(ngModel)]="slForm.inactivityValue" />
                  <select [(ngModel)]="slForm.unit" class="unit-select">
                    <option value="minutes">Minutes</option>
                    <option value="seconds">Seconds</option>
                  </select>
                </div>
              </div>
              <div>
                <label class="field-label">AC Display Off (Minutes, blank = unmanaged, 0 = never)</label>
                <input type="number" min="0" [(ngModel)]="slForm.monitorTimeoutAcMinutes" placeholder="e.g. 10" />
              </div>
              <div>
                <label class="field-label">Battery (DC) Display Off (Minutes, blank = unmanaged)</label>
                <input type="number" min="0" [(ngModel)]="slForm.monitorTimeoutDcMinutes" placeholder="e.g. 5" />
              </div>
              <div class="full-span">
                <label class="field-label">Description</label>
                <input type="text" [(ngModel)]="slForm.description" placeholder="Optional compliance description" />
              </div>
            </div>

            <div class="toggle-row mt-2">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="slForm.applyToAllDevices" />
                <span><strong>Set as Default for All Windows Devices</strong> (applies automatically to current &amp; future enrollments)</span>
              </label>
              <div>
                <label class="field-label-inline">Schedule UTC (optional):</label>
                <input type="datetime-local" [(ngModel)]="slForm.scheduledLocal" class="inline-dt" />
              </div>
            </div>

            <div class="mt-2">
              <button type="button" class="btn btn-primary" [disabled]="savingScreenLock()" (click)="createScreenLockTemplate()">
                {{ savingScreenLock() ? 'Saving...' : 'Create Screen Lock Template' }}
              </button>
            </div>
          </div>
        }

        <div class="card">
          <div class="table-container">
            <table>
              <thead>
                <tr>
                  <th>Template</th>
                  <th>Inactivity Auto-Lock</th>
                  <th>AC Display Off</th>
                  <th>DC Display Off</th>
                  <th>Scope</th>
                  @if (canEdit()) {
                    <th>Actions</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (sl of screenLockTemplates(); track sl.id) {
                  <tr>
                    <td>
                      <strong>{{ sl.name }}</strong>
                      @if (sl.description) {
                        <br /><small class="text-muted">{{ sl.description }}</small>
                      }
                    </td>
                    <td>{{ sl.inactivityTimeoutSecs === 0 ? 'Disabled (0s)' : sl.inactivityTimeoutSecs + 's (' + (sl.inactivityTimeoutSecs / 60 | number:'1.0-1') + 'm)' }}</td>
                    <td>{{ sl.monitorTimeoutAcMinutes === null || sl.monitorTimeoutAcMinutes === undefined ? 'Unmanaged' : (sl.monitorTimeoutAcMinutes === 0 ? 'Never' : sl.monitorTimeoutAcMinutes + ' min') }}</td>
                    <td>{{ sl.monitorTimeoutDcMinutes === null || sl.monitorTimeoutDcMinutes === undefined ? 'Unmanaged' : (sl.monitorTimeoutDcMinutes === 0 ? 'Never' : sl.monitorTimeoutDcMinutes + ' min') }}</td>
                    <td>
                      @if (sl.isTenantDefault) {
                        <span class="badge badge-success">Active Default</span>
                      } @else {
                        <span class="badge badge-neutral">{{ sl.activeRuleCount }} rule(s)</span>
                      }
                    </td>
                    @if (canEdit()) {
                      <td class="action-buttons">
                        <button type="button" class="btn btn-primary btn-sm" (click)="openAssignModal('screenlock', sl.id, sl.name)">Assign</button>
                        <button type="button" class="btn btn-secondary btn-sm" (click)="openEditScreenLock(sl)">Edit</button>
                        <button type="button" class="btn btn-danger btn-sm" (click)="deleteScreenLock(sl)">Delete</button>
                      </td>
                    }
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="6" class="text-center text-muted py-4">No screen lock templates created yet.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- TAB 3: ACTIVE RULES & CONNECTED DEVICES STATUS -->
      @if (activeTab() === 'status') {
        <!-- Global Defaults Summary Banner -->
        <div class="summary-grid mb-3">
          <div class="card">
            <div class="small-copy text-muted">Global Default Wallpaper</div>
            <div class="summary-val">
              {{ globalDefaultWallpaper()?.wallpaperTemplateName || 'Not Configured' }}
            </div>
          </div>
          <div class="card">
            <div class="small-copy text-muted">Global Default Screen Lock Time</div>
            <div class="summary-val">
              {{ globalDefaultScreenLock()?.screenLockTemplateName || 'Not Configured' }}
            </div>
          </div>
        </div>

        <!-- Active Override Rules -->
        <div class="card mb-3">
          <h3 class="section-title mb-2">Active Overrides &amp; Rules ({{ rules().length }})</h3>
          <div class="table-container">
            <table>
              <thead>
                <tr>
                  <th>Policy Type</th>
                  <th>Target</th>
                  <th>Assigned Template</th>
                  <th>Schedule</th>
                  @if (canEdit()) {
                    <th>Action</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (r of rules(); track r.id) {
                  <tr>
                    <td>
                      <span class="badge" [class.badge-primary]="r.ruleType === 1" [class.badge-neutral]="r.ruleType === 2">
                        {{ r.ruleType === 1 ? 'Wallpaper' : 'Screen Lock' }}
                      </span>
                    </td>
                    <td>
                      @if (r.targetType === 1) {
                        <strong>All Windows Devices (Tenant Default)</strong>
                      } @else if (r.targetType === 2) {
                        Department: <strong>{{ r.targetDepartmentName || r.targetDepartmentId }}</strong>
                      } @else {
                        Device: <strong>{{ r.targetDeviceHostname || r.targetDeviceId }}</strong>
                      }
                    </td>
                    <td>
                      @if (r.isResetRule) {
                        <span class="badge badge-warning">Reset to Windows Default</span>
                      } @else {
                        {{ r.ruleType === 1 ? r.wallpaperTemplateName : r.screenLockTemplateName }}
                      }
                    </td>
                    <td>{{ r.scheduledAtUtc ? (r.scheduledAtUtc | date:'short') : 'Immediate' }}</td>
                    @if (canEdit()) {
                      <td>
                        <button type="button" class="btn btn-outline-danger btn-sm" (click)="removeRule(r)">Remove</button>
                      </td>
                    }
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="5" class="text-center text-muted py-4">No active rules configured.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>

        <!-- Device Push Status & Diagnostics -->
        <div class="summary-counters mb-3">
          <div class="card counter-card">
            <div class="small-copy text-muted">Total Devices</div>
            <div class="summary-val">{{ statusCounts().total }}</div>
          </div>
          <div class="card counter-card">
            <div class="small-copy text-muted">Applied</div>
            <div class="summary-val text-success">{{ statusCounts().applied }}</div>
          </div>
          <div class="card counter-card">
            <div class="small-copy text-muted">Pending / Waiting</div>
            <div class="summary-val text-warning">{{ statusCounts().pending }}</div>
          </div>
          <div class="card counter-card">
            <div class="small-copy text-muted">Failed</div>
            <div class="summary-val text-danger">{{ statusCounts().failed }}</div>
          </div>
          <div class="card counter-card">
            <div class="small-copy text-muted">Conflict / Unsupported</div>
            <div class="summary-val text-warning">{{ statusCounts().conflictOrUnsupported }}</div>
          </div>
          <div class="card counter-card">
            <div class="small-copy text-muted">Out of Sync</div>
            <div class="summary-val text-danger">{{ statusCounts().outOfSync }}</div>
          </div>
        </div>

        <div class="card mb-3 filter-bar">
          <input type="text" [(ngModel)]="statusSearch" (ngModelChange)="loadStatuses()" placeholder="Search device hostname or OS..." class="search-input" />
          <select [(ngModel)]="statusDepartmentId" (ngModelChange)="loadStatuses()" class="filter-select">
            <option [ngValue]="''">All Departments</option>
            @for (dept of departments(); track dept.id) {
              <option [ngValue]="dept.id">{{ dept.name }}</option>
            }
          </select>
          <select [ngModel]="statusFilter()" (ngModelChange)="statusFilter.set($event)" class="filter-select">
            <option value="all">All Statuses</option>
            <option value="applied">Applied</option>
            <option value="pending">Pending</option>
            <option value="failed">Failed</option>
            <option value="conflict">Conflict</option>
            <option value="unsupported">Unsupported</option>
            <option value="outOfSync">Out of Sync</option>
            <option value="offline">Offline</option>
          </select>
          <button type="button" class="btn btn-secondary btn-sm" (click)="loadStatuses()">Refresh</button>
        </div>

        <div class="card">
          <div class="table-container">
            <table>
              <thead>
                <tr>
                  <th>Device</th>
                  <th>Assigned Rule / Template</th>
                  <th>Desktop</th>
                  <th>Lock Screen</th>
                  <th>Screen Lock Time</th>
                  <th>Last Checked / Applied</th>
                  <th>Reason / Error</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (d of filteredDeviceStatuses(); track d.deviceId) {
                  <tr>
                    <td>
                      <div class="device-cell">
                        <span class="status-dot" [class.dot-online]="d.isOnline" [title]="d.isOnline ? 'Online' : 'Offline'"></span>
                        <div>
                          <strong>{{ d.hostname }}</strong>
                          <div class="small-copy text-muted">{{ d.detectedOsEdition || d.operatingSystem }}</div>
                          @if (d.departmentName) {
                            <div class="small-copy text-muted">{{ d.departmentName }}</div>
                          }
                        </div>
                      </div>
                    </td>
                    <td>
                      <div>{{ d.effectiveWallpaperTemplateName || 'None' }}</div>
                      @if (d.effectiveRuleTargetType) {
                        <span class="badge badge-neutral">{{ getTargetTierLabel(d.effectiveRuleTargetType) }}</span>
                      }
                      @if (d.isOverriddenByResetRule) {
                        <span class="badge badge-warning">Reset Override</span>
                      }
                      @if (d.effectiveScreenLockTemplateName) {
                        <div class="small-copy text-muted">Lock: {{ d.effectiveScreenLockTemplateName }}</div>
                      }
                    </td>
                    <td>
                      <span class="badge" [ngClass]="getWallpaperBadgeClass(d.desktopStatus)" [title]="d.desktopReason || d.desktopErrorMessage || ''">
                        {{ getWallpaperStatusLabel(d.desktopStatus) }}
                      </span>
                    </td>
                    <td>
                      <span class="badge" [ngClass]="getWallpaperBadgeClass(d.lockScreenStatus)" [title]="d.lockScreenReason || d.lockScreenErrorMessage || ''">
                        {{ getWallpaperStatusLabel(d.lockScreenStatus) }}
                      </span>
                    </td>
                    <td>
                      <span class="badge" [ngClass]="getScreenLockBadgeClass(d.screenLockStatus)" [title]="d.screenLockReason || d.screenLockErrorMessage || ''">
                        {{ getScreenLockStatusLabel(d.screenLockStatus) }}
                      </span>
                    </td>
                    <td>
                      @if (d.lastAppliedAtUtc) {
                        <div>{{ d.lastAppliedAtUtc | date:'short' }}</div>
                      }
                      @if (d.lastCheckedAtUtc) {
                        <small class="text-muted">Checked {{ d.lastCheckedAtUtc | date:'shortTime' }}</small>
                      } @else if (!d.lastAppliedAtUtc) {
                        <span class="text-muted">Never checked in</span>
                      }
                    </td>
                    <td class="reason-cell">
                      @if (getPrimaryDiagnosticReason(d); as reason) {
                        <span class="small-copy" [class.text-danger]="d.desktopStatus === 4 || d.lockScreenStatus === 4 || d.screenLockStatus === 3" [class.text-warning]="d.policyConflictDetected || d.isOverriddenByResetRule">
                          {{ reason }}
                        </span>
                      } @else {
                        <span class="badge badge-success">Synced</span>
                      }
                    </td>
                    <td class="action-buttons">
                      <button type="button" class="btn btn-secondary btn-sm" (click)="detailTarget.set(d)">View Details</button>
                      @if (canEdit()) {
                        <button type="button" class="btn btn-primary btn-sm" [disabled]="repushingDeviceId() === d.deviceId" (click)="repushDevice(d)">
                          {{ repushingDeviceId() === d.deviceId ? 'Pushing...' : 'Re-push' }}
                        </button>
                        <button type="button" class="btn btn-secondary btn-sm" (click)="openResetModal(d)">Reset</button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="8" class="text-center text-muted py-4">No matching enrolled Windows devices found.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- ASSIGN / OVERRIDE MODAL -->
      @if (assignModal(); as modal) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3 class="mb-2">Assign: {{ modal.templateName }}</h3>
            <div class="form-grid-single">
              <div>
                <label class="field-label">Target Scope</label>
                <select [(ngModel)]="assignForm.targetType">
                  <option [ngValue]="1">All Windows Devices (Tenant Default)</option>
                  <option [ngValue]="2">Specific Department Override</option>
                  <option [ngValue]="3">Individual Device Override</option>
                </select>
              </div>
              @if (assignForm.targetType === 2) {
                <div>
                  <label class="field-label">Department</label>
                  <select [(ngModel)]="assignForm.targetDepartmentId">
                    <option [ngValue]="''">Select department...</option>
                    @for (dept of departments(); track dept.id) {
                      <option [ngValue]="dept.id">{{ dept.name }} ({{ dept.code }})</option>
                    }
                  </select>
                </div>
              }
              @if (assignForm.targetType === 3) {
                <div>
                  <label class="field-label">Device</label>
                  <select [(ngModel)]="assignForm.targetDeviceId">
                    <option [ngValue]="''">Select device...</option>
                    @for (dev of allDevices(); track dev.id) {
                      <option [ngValue]="dev.id">{{ dev.hostname }} ({{ dev.primaryIpAddress }})</option>
                    }
                  </select>
                </div>
              }
              <div>
                <label class="field-label">Schedule UTC (optional; leave blank for immediate)</label>
                <input type="datetime-local" [(ngModel)]="assignForm.scheduledLocal" />
              </div>
              @if (assignForm.targetType === 1 || assignForm.targetType === 2) {
                <label class="checkbox-label">
                  <input type="checkbox" [(ngModel)]="assignForm.replaceOverrides" />
                  <span>Replace existing device/department overrides so all target devices receive this policy immediately</span>
                </label>
              }
            </div>
            <div class="card-actions mt-3">
              <button type="button" class="btn btn-primary" (click)="submitAssignRule()">Apply Policy</button>
              <button type="button" class="btn btn-secondary" (click)="assignModal.set(null)">Cancel</button>
            </div>
          </div>
        </div>
      }

      <!-- EDIT WALLPAPER MODAL -->
      @if (editingWallpaper(); as ew) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3 class="mb-2">Edit Wallpaper Template</h3>
            <div class="form-grid-single">
              <div>
                <label class="field-label">Name *</label>
                <input type="text" [(ngModel)]="editWpForm.name" />
              </div>
              <div>
                <label class="field-label">Description</label>
                <input type="text" [(ngModel)]="editWpForm.description" />
              </div>
              <div>
                <label class="field-label">Wallpaper Style</label>
                <select [(ngModel)]="editWpForm.wallpaperStyle">
                  <option [ngValue]="1">Fill</option>
                  <option [ngValue]="2">Fit</option>
                  <option [ngValue]="3">Stretch</option>
                  <option [ngValue]="4">Center</option>
                  <option [ngValue]="5">Span</option>
                </select>
              </div>
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="editWpForm.useDesktopImageForLockScreen" />
                <span>Use desktop image for Lock Screen</span>
              </label>
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="editWpForm.isActive" />
                <span>Template Active</span>
              </label>
            </div>
            <div class="card-actions mt-3">
              <button type="button" class="btn btn-primary" (click)="saveEditWallpaper(ew.id)">Save Changes</button>
              <button type="button" class="btn btn-secondary" (click)="editingWallpaper.set(null)">Cancel</button>
            </div>
          </div>
        </div>
      }

      <!-- EDIT SCREEN LOCK MODAL -->
      @if (editingScreenLock(); as esl) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3 class="mb-2">Edit Screen Lock Template</h3>
            <div class="form-grid-single">
              <div>
                <label class="field-label">Name *</label>
                <input type="text" [(ngModel)]="editSlForm.name" />
              </div>
              <div>
                <label class="field-label">Description</label>
                <input type="text" [(ngModel)]="editSlForm.description" />
              </div>
              <div>
                <label class="field-label">Inactivity Timeout (seconds: 0 or 60–599940)</label>
                <input type="number" min="0" [(ngModel)]="editSlForm.inactivityTimeoutSecs" />
              </div>
              <div>
                <label class="field-label">AC Display Off (minutes, blank = unmanaged)</label>
                <input type="number" min="0" [(ngModel)]="editSlForm.monitorTimeoutAcMinutes" />
              </div>
              <div>
                <label class="field-label">DC Display Off (minutes, blank = unmanaged)</label>
                <input type="number" min="0" [(ngModel)]="editSlForm.monitorTimeoutDcMinutes" />
              </div>
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="editSlForm.isActive" />
                <span>Template Active</span>
              </label>
            </div>
            <div class="card-actions mt-3">
              <button type="button" class="btn btn-primary" (click)="saveEditScreenLock(esl.id)">Save Changes</button>
              <button type="button" class="btn btn-secondary" (click)="editingScreenLock.set(null)">Cancel</button>
            </div>
          </div>
        </div>
      }

      <!-- RESET DEVICE MODAL -->
      @if (resetTarget(); as rt) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3 class="mb-2">Reset Policy on {{ rt.hostname }}</h3>
            <p class="text-muted small-copy mb-2">
              Clears OmniAsset-managed policies and restores the saved pre-OmniAsset Windows baseline.
            </p>
            <div class="form-grid-single">
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="resetForm.resetDesktop" />
                <span>Reset Desktop Wallpaper</span>
              </label>
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="resetForm.resetLockScreen" />
                <span>Reset Lock Screen Image</span>
              </label>
              <label class="checkbox-label">
                <input type="checkbox" [(ngModel)]="resetForm.resetScreenLockTimeout" />
                <span>Reset Screen Auto-Lock Timeout</span>
              </label>
            </div>
            <div class="card-actions mt-3">
              <button type="button" class="btn btn-danger" (click)="submitResetDevice(rt.deviceId)">Confirm Reset</button>
              <button type="button" class="btn btn-secondary" (click)="resetTarget.set(null)">Cancel</button>
            </div>
          </div>
        </div>
      }

      <!-- PUSH DIAGNOSTICS DETAILS MODAL -->
      @if (detailTarget(); as dt) {
        <div class="modal-backdrop" (click)="detailTarget.set(null)">
          <div class="modal-card modal-wide" (click)="$event.stopPropagation()">
            <div class="d-flex justify-content-between align-items-center mb-2">
              <h3 class="section-title">Delivery Diagnostics — {{ dt.hostname }}</h3>
              <span class="badge" [class.badge-success]="dt.isOnline" [class.badge-neutral]="!dt.isOnline">
                {{ dt.isOnline ? 'Online' : 'Offline' }}
              </span>
            </div>

            @if (dt.isOverriddenByResetRule) {
              <div class="alert-banner alert-error mb-3">
                <span><strong>Reset Override Active:</strong> An active Reset rule on this device is blocking global/department templates.</span>
              </div>
            }

            <div class="diag-grid mb-3">
              <div class="diag-box">
                <div class="small-copy text-muted">Expected Policy</div>
                <div><strong>Wallpaper:</strong> {{ dt.effectiveWallpaperTemplateName || 'None' }}</div>
                <div><strong>Rule Tier:</strong> {{ dt.effectiveRuleTargetType ? getTargetTierLabel(dt.effectiveRuleTargetType) : 'None' }}</div>
                <div><strong>Expected Hash:</strong> <code>{{ dt.expectedVersionHash ? (dt.expectedVersionHash.slice(0, 12) + '...') : '—' }}</code></div>
                <div><strong>Screen Lock:</strong> {{ dt.effectiveScreenLockTemplateName || 'None' }}</div>
              </div>
              <div class="diag-box">
                <div class="small-copy text-muted">Device Applied State</div>
                <div><strong>OS Edition:</strong> {{ dt.detectedOsEdition || dt.operatingSystem }}</div>
                <div><strong>Applied Hash:</strong> <code>{{ dt.appliedVersionHash ? (dt.appliedVersionHash.slice(0, 12) + '...') : 'None' }}</code></div>
                <div><strong>Attempts:</strong> {{ dt.attemptCount }}</div>
                <div><strong>Last Checked:</strong> {{ dt.lastCheckedAtUtc ? (dt.lastCheckedAtUtc | date:'medium') : 'Never' }}</div>
                <div><strong>Last Applied:</strong> {{ dt.lastAppliedAtUtc ? (dt.lastAppliedAtUtc | date:'medium') : 'Never' }}</div>
              </div>
            </div>

            <div class="diag-reasons">
              <div class="diag-row">
                <strong>Desktop Wallpaper ({{ getWallpaperStatusLabel(dt.desktopStatus) }}):</strong>
                <span>{{ dt.desktopReason || dt.desktopErrorMessage || 'Applied cleanly' }}</span>
              </div>
              <div class="diag-row">
                <strong>Lock Screen ({{ getWallpaperStatusLabel(dt.lockScreenStatus) }}):</strong>
                <span>{{ dt.lockScreenReason || dt.lockScreenErrorMessage || 'Applied cleanly' }}</span>
              </div>
              <div class="diag-row">
                <strong>Screen Lock Time ({{ getScreenLockStatusLabel(dt.screenLockStatus) }}):</strong>
                <span>{{ dt.screenLockReason || dt.screenLockErrorMessage || 'Applied cleanly' }}</span>
              </div>
              @if (dt.policyConflictDetected || dt.conflictDetails) {
                <div class="diag-row text-danger">
                  <strong>Policy Conflict:</strong>
                  <span>{{ dt.conflictDetails || 'External GPO/MDM policy lock detected' }}</span>
                </div>
              }
            </div>

            <div class="card-actions mt-3">
              @if (canEdit()) {
                <button type="button" class="btn btn-primary" [disabled]="repushingDeviceId() === dt.deviceId" (click)="repushDevice(dt)">
                  {{ repushingDeviceId() === dt.deviceId ? 'Pushing...' : 'Re-push Policy' }}
                </button>
              }
              <button type="button" class="btn btn-secondary" (click)="detailTarget.set(null)">Close</button>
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

    .alert-banner {
      display: flex; justify-content: space-between; align-items: center; gap: 1rem;
      padding: 0.75rem 1rem; border-radius: 10px;
      background: var(--success-bg); color: var(--success); border: 1px solid rgb(18 133 107 / 0.25);
    }
    .alert-banner.alert-error {
      background: var(--danger-bg); color: var(--danger); border-color: rgb(196 72 92 / 0.25);
    }

    .tab-bar { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .tab-btn {
      padding: 0.55rem 1rem; border: 1px solid var(--border); background: #fff; color: #424d64;
      font-weight: 600; font-size: 0.86rem;
    }
    .tab-btn.active {
      background: var(--primary-light); color: var(--primary); border-color: #c8c9f5;
    }

    .section-title { font-size: 1rem; font-weight: 700; color: var(--text-main); }
    .field-label { display: block; font-size: 0.78rem; font-weight: 650; color: #4d5870; margin-bottom: 0.3rem; }
    .field-label-inline { font-size: 0.78rem; font-weight: 650; color: #4d5870; margin-right: 0.4rem; }
    .form-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 0.85rem; }
    .form-grid-single { display: grid; grid-template-columns: 1fr; gap: 0.85rem; }
    .full-span { grid-column: 1 / -1; }
    .summary-counters { display: grid; grid-template-columns: repeat(auto-fit, minmax(145px, 1fr)); gap: 0.75rem; }
    .counter-card { padding: 0.75rem 0.9rem; }
    .text-success { color: var(--success); }
    .text-warning { color: #b45309; }
    .text-danger { color: var(--danger); }
    .device-cell { display: flex; align-items: flex-start; gap: 0.5rem; }
    .status-dot { width: 9px; height: 9px; border-radius: 50%; margin-top: 0.35rem; flex-shrink: 0; background: #9ca3af; }
    .status-dot.dot-online { background: #16a34a; }
    .reason-cell { max-width: 240px; }
    .modal-wide { max-width: 720px; width: 95%; }
    .diag-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(250px, 1fr)); gap: 0.85rem; }
    .diag-box { padding: 0.75rem; border: 1px solid var(--border); border-radius: 8px; background: #f8fafc; font-size: 0.85rem; line-height: 1.5; }
    .diag-reasons { display: flex; flex-direction: column; gap: 0.45rem; font-size: 0.85rem; }
    .diag-row { padding: 0.5rem 0.75rem; border-radius: 6px; background: #f8fafc; border: 1px solid var(--border); }

    .toggle-row { display: flex; flex-wrap: wrap; align-items: center; gap: 1.25rem; }
    .checkbox-label { display: inline-flex; align-items: center; gap: 0.5rem; font-size: 0.85rem; cursor: pointer; }
    .checkbox-label input[type="checkbox"] { width: auto; min-height: auto; }
    .inline-dt { width: auto; min-height: 36px; padding: 0.3rem 0.6rem; }
    .inline-pair { display: flex; gap: 0.5rem; }
    .unit-select { width: 120px; flex-shrink: 0; }

    .template-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(290px, 1fr)); gap: 1rem; }
    .template-card { display: flex; flex-direction: column; justify-content: space-between; }
    .preview-box {
      position: relative; height: 156px; border-radius: 9px; overflow: hidden;
      background: #f1f3f8; border: 1px solid var(--border);
      display: flex; align-items: center; justify-content: center;
    }
    .preview-box img { width: 100%; height: 100%; object-fit: cover; }
    .preview-placeholder { font-size: 0.8rem; color: var(--text-muted); }
    .overlay-badge { position: absolute; top: 0.55rem; right: 0.55rem; }
    .meta-chips { display: flex; flex-wrap: wrap; gap: 0.5rem; margin-top: 0.4rem; font-size: 0.76rem; color: var(--text-muted); }
    .card-actions, .action-buttons { display: flex; flex-wrap: wrap; gap: 0.45rem; }

    .summary-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 1rem; }
    .summary-val { font-size: 1.05rem; font-weight: 700; margin-top: 0.25rem; color: var(--text-main); }

    .filter-bar { display: flex; flex-wrap: wrap; gap: 0.75rem; align-items: center; }
    .search-input { flex: 1 1 240px; }
    .filter-select { width: 220px; }
  `]
})
export class WallpapersComponent implements OnInit, OnDestroy {
  activeTab = signal<'wallpapers' | 'screenlock' | 'status'>('wallpapers');
  wallpaperTemplates = signal<WallpaperTemplateDto[]>([]);
  screenLockTemplates = signal<ScreenLockTemplateDto[]>([]);
  rules = signal<DeviceConfigurationRuleDto[]>([]);
  deviceStatuses = signal<DevicePolicyStatusDto[]>([]);
  deviceTotal = signal<number>(0);
  departments = signal<DepartmentLookupDto[]>([]);
  allDevices = signal<DeviceDto[]>([]);
  previewUrls = signal<Record<string, string>>({});

  savingWallpaper = signal<boolean>(false);
  savingScreenLock = signal<boolean>(false);
  feedbackMessage = signal<string | null>(null);
  feedbackIsError = signal<boolean>(false);

  assignModal = signal<{ kind: 'wallpaper' | 'screenlock'; templateId: string; templateName: string } | null>(null);
  editingWallpaper = signal<WallpaperTemplateDto | null>(null);
  editingScreenLock = signal<ScreenLockTemplateDto | null>(null);
  resetTarget = signal<DevicePolicyStatusDto | null>(null);
  detailTarget = signal<DevicePolicyStatusDto | null>(null);
  statusFilter = signal<string>('all');
  repushingDeviceId = signal<string | null>(null);

  statusCounts = computed(() => {
    const rows = this.deviceStatuses();
    return {
      total: rows.length,
      applied: rows.filter(d => d.desktopStatus === 3 && !d.isOutOfSync).length,
      pending: rows.filter(d => d.desktopStatus === 1 || d.desktopStatus === 2 || d.screenLockStatus === 1).length,
      failed: rows.filter(d => d.desktopStatus === 4 || d.lockScreenStatus === 4 || d.screenLockStatus === 3).length,
      conflictOrUnsupported: rows.filter(d => d.policyConflictDetected || d.desktopStatus === 6 || d.lockScreenStatus === 5 || d.lockScreenStatus === 6 || d.screenLockStatus === 4).length,
      outOfSync: rows.filter(d => d.isOutOfSync).length
    };
  });

  filteredDeviceStatuses = computed(() => {
    const filter = this.statusFilter();
    const rows = this.deviceStatuses();
    switch (filter) {
      case 'applied': return rows.filter(d => d.desktopStatus === 3 && !d.isOutOfSync);
      case 'pending': return rows.filter(d => d.desktopStatus === 1 || d.desktopStatus === 2 || d.screenLockStatus === 1);
      case 'failed': return rows.filter(d => d.desktopStatus === 4 || d.lockScreenStatus === 4 || d.screenLockStatus === 3);
      case 'conflict': return rows.filter(d => d.policyConflictDetected || d.desktopStatus === 6 || d.lockScreenStatus === 6 || d.screenLockStatus === 4);
      case 'unsupported': return rows.filter(d => d.desktopStatus === 5 || d.lockScreenStatus === 5);
      case 'outOfSync': return rows.filter(d => d.isOutOfSync);
      case 'offline': return rows.filter(d => !d.isOnline);
      default: return rows;
    }
  });

  canEdit = computed(() => {
    const role = this.auth.activeTenant()?.role;
    return role === 1 || role === 2;
  });

  globalDefaultWallpaper = computed(() =>
    this.rules().find(r => r.ruleType === 1 && r.targetType === 1 && !r.isResetRule) ?? null
  );
  globalDefaultScreenLock = computed(() =>
    this.rules().find(r => r.ruleType === 2 && r.targetType === 1 && !r.isResetRule) ?? null
  );

  statusSearch = '';
  statusDepartmentId = '';

  wpForm = {
    name: '',
    description: '',
    wallpaperStyle: 1 as WallpaperStyleValue,
    useDesktopImageForLockScreen: false,
    applyToAllDevices: true,
    scheduledLocal: '',
    desktopFile: null as File | null,
    lockScreenFile: null as File | null
  };

  slForm = {
    name: '',
    description: '',
    inactivityValue: 5,
    unit: 'minutes' as 'minutes' | 'seconds',
    monitorTimeoutAcMinutes: null as number | null,
    monitorTimeoutDcMinutes: null as number | null,
    applyToAllDevices: true,
    scheduledLocal: ''
  };

  assignForm = {
    targetType: 1 as 1 | 2 | 3,
    targetDepartmentId: '',
    targetDeviceId: '',
    scheduledLocal: '',
    replaceOverrides: true
  };

  editWpForm = {
    name: '',
    description: '',
    wallpaperStyle: 1 as WallpaperStyleValue,
    useDesktopImageForLockScreen: false,
    isActive: true
  };

  editSlForm = {
    name: '',
    description: '',
    inactivityTimeoutSecs: 300,
    monitorTimeoutAcMinutes: null as number | null,
    monitorTimeoutDcMinutes: null as number | null,
    isActive: true
  };

  resetForm = {
    resetDesktop: true,
    resetLockScreen: true,
    resetScreenLockTimeout: true
  };

  private subs = new Subscription();

  constructor(
    private wallpaperService: WallpaperService,
    private deviceService: DeviceService,
    private signalR: SignalRService,
    public auth: AuthService
  ) {}

  ngOnInit(): void {
    const token = this.auth.getToken();
    if (token) {
      this.signalR.startConnection(token);
    }

    this.subs.add(
      this.signalR.wallpaperStatusUpdates$.subscribe(update => {
        this.deviceStatuses.update(list =>
          list.map(row =>
            row.deviceId === update.deviceId
              ? {
                  ...row,
                  desktopStatus: update.desktopStatus,
                  lockScreenStatus: update.lockScreenStatus,
                  screenLockStatus: update.screenLockStatus,
                  detectedOsEdition: update.detectedOsEdition ?? row.detectedOsEdition,
                  policyConflictDetected: update.policyConflictDetected,
                  conflictDetails: update.conflictDetails,
                  lastCheckedAtUtc: update.lastCheckedAtUtc,
                  lastAppliedAtUtc: update.lastAppliedAtUtc
                }
              : row
          )
        );
      })
    );

    this.loadAll();
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
    Object.values(this.previewUrls()).forEach(url => URL.revokeObjectURL(url));
  }

  loadAll(): void {
    this.loadWallpaperTemplates();
    this.loadScreenLockTemplates();
    this.loadRules();
    this.loadStatuses();
    this.wallpaperService.getDepartments().subscribe({
      next: depts => this.departments.set(depts),
      error: () => {}
    });
    this.deviceService.getDevices(undefined, undefined, 1, 200).subscribe({
      next: res => this.allDevices.set(res.data || []),
      error: () => {}
    });
  }

  loadWallpaperTemplates(): void {
    this.wallpaperService.getWallpaperTemplates().subscribe({
      next: list => {
        this.wallpaperTemplates.set(list);
        list.forEach(tpl => this.fetchPreview(tpl.id));
      },
      error: err => this.showError(err?.error?.message || 'Failed to load wallpaper templates.')
    });
  }

  private fetchPreview(templateId: string): void {
    if (this.previewUrls()[templateId]) return;
    this.wallpaperService.getTemplatePreviewBlob(templateId, 'desktop').subscribe({
      next: blob => {
        const objectUrl = URL.createObjectURL(blob);
        this.previewUrls.update(map => ({ ...map, [templateId]: objectUrl }));
      },
      error: () => {}
    });
  }

  loadScreenLockTemplates(): void {
    this.wallpaperService.getScreenLockTemplates().subscribe({
      next: list => this.screenLockTemplates.set(list),
      error: err => this.showError(err?.error?.message || 'Failed to load screen lock templates.')
    });
  }

  loadRules(): void {
    this.wallpaperService.getRules().subscribe({
      next: list => this.rules.set(list),
      error: () => {}
    });
  }

  loadStatuses(): void {
    this.wallpaperService.getDeviceStatuses(this.statusSearch || undefined, this.statusDepartmentId || undefined, 1, 100).subscribe({
      next: res => {
        this.deviceStatuses.set(res.data);
        this.deviceTotal.set(res.total);
      },
      error: err => this.showError(err?.error?.message || 'Failed to load device statuses.')
    });
  }

  onDesktopFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.wpForm.desktopFile = input.files?.[0] ?? null;
  }

  onLockScreenFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.wpForm.lockScreenFile = input.files?.[0] ?? null;
  }

  createWallpaperTemplate(): void {
    if (!this.wpForm.name.trim() || !this.wpForm.desktopFile) {
      this.showError('Template name and desktop image file are required.');
      return;
    }

    const fd = new FormData();
    fd.append('name', this.wpForm.name.trim());
    if (this.wpForm.description.trim()) fd.append('description', this.wpForm.description.trim());
    fd.append('wallpaperStyle', String(this.wpForm.wallpaperStyle));
    fd.append('useDesktopImageForLockScreen', String(this.wpForm.useDesktopImageForLockScreen));
    fd.append('applyToAllDevices', String(this.wpForm.applyToAllDevices));
    if (this.wpForm.scheduledLocal) fd.append('scheduledAtUtc', new Date(this.wpForm.scheduledLocal).toISOString());
    fd.append('desktopImage', this.wpForm.desktopFile);
    if (!this.wpForm.useDesktopImageForLockScreen && this.wpForm.lockScreenFile) {
      fd.append('lockScreenImage', this.wpForm.lockScreenFile);
    }

    this.savingWallpaper.set(true);
    this.wallpaperService.createWallpaperTemplate(fd).subscribe({
      next: () => {
        this.savingWallpaper.set(false);
        this.wpForm = {
          name: '',
          description: '',
          wallpaperStyle: 1,
          useDesktopImageForLockScreen: false,
          applyToAllDevices: true,
          scheduledLocal: '',
          desktopFile: null,
          lockScreenFile: null
        };
        this.showSuccess('Wallpaper template uploaded successfully.');
        this.loadWallpaperTemplates();
        this.loadRules();
        this.loadStatuses();
      },
      error: err => {
        this.savingWallpaper.set(false);
        this.showError(err?.error?.message || 'Failed to upload wallpaper template.');
      }
    });
  }

  openEditWallpaper(tpl: WallpaperTemplateDto): void {
    this.editWpForm = {
      name: tpl.name,
      description: tpl.description || '',
      wallpaperStyle: tpl.wallpaperStyle,
      useDesktopImageForLockScreen: tpl.useDesktopImageForLockScreen,
      isActive: tpl.isActive
    };
    this.editingWallpaper.set(tpl);
  }

  saveEditWallpaper(id: string): void {
    const fd = new FormData();
    fd.append('name', this.editWpForm.name.trim());
    fd.append('description', this.editWpForm.description.trim());
    fd.append('wallpaperStyle', String(this.editWpForm.wallpaperStyle));
    fd.append('useDesktopImageForLockScreen', String(this.editWpForm.useDesktopImageForLockScreen));
    fd.append('isActive', String(this.editWpForm.isActive));
    fd.append('removeLockScreenImage', 'false');

    this.wallpaperService.updateWallpaperTemplate(id, fd).subscribe({
      next: () => {
        this.editingWallpaper.set(null);
        this.showSuccess('Wallpaper template updated.');
        this.loadWallpaperTemplates();
        this.loadRules();
      },
      error: err => this.showError(err?.error?.message || 'Failed to update wallpaper template.')
    });
  }

  deleteWallpaper(tpl: WallpaperTemplateDto): void {
    this.wallpaperService.deleteWallpaperTemplate(tpl.id).subscribe({
      next: () => {
        this.showSuccess(`Deleted '${tpl.name}'.`);
        this.loadWallpaperTemplates();
      },
      error: err => this.showError(err?.error?.message || 'Cannot delete template while referenced by active rules.')
    });
  }

  createScreenLockTemplate(): void {
    const secs = this.slForm.unit === 'minutes'
      ? Math.round((this.slForm.inactivityValue || 0) * 60)
      : Math.round(this.slForm.inactivityValue || 0);

    if (!this.slForm.name.trim()) {
      this.showError('Screen lock template name is required.');
      return;
    }

    this.savingScreenLock.set(true);
    this.wallpaperService.createScreenLockTemplate({
      name: this.slForm.name.trim(),
      description: this.slForm.description.trim() || null,
      inactivityTimeoutSecs: secs,
      monitorTimeoutAcMinutes: this.slForm.monitorTimeoutAcMinutes,
      monitorTimeoutDcMinutes: this.slForm.monitorTimeoutDcMinutes,
      applyToAllDevices: this.slForm.applyToAllDevices,
      scheduledAtUtc: this.slForm.scheduledLocal ? new Date(this.slForm.scheduledLocal).toISOString() : null
    }).subscribe({
      next: () => {
        this.savingScreenLock.set(false);
        this.slForm = {
          name: '',
          description: '',
          inactivityValue: 5,
          unit: 'minutes',
          monitorTimeoutAcMinutes: null,
          monitorTimeoutDcMinutes: null,
          applyToAllDevices: true,
          scheduledLocal: ''
        };
        this.showSuccess('Screen lock template created.');
        this.loadScreenLockTemplates();
        this.loadRules();
        this.loadStatuses();
      },
      error: err => {
        this.savingScreenLock.set(false);
        this.showError(err?.error?.message || 'Failed to create screen lock template.');
      }
    });
  }

  openEditScreenLock(sl: ScreenLockTemplateDto): void {
    this.editSlForm = {
      name: sl.name,
      description: sl.description || '',
      inactivityTimeoutSecs: sl.inactivityTimeoutSecs,
      monitorTimeoutAcMinutes: sl.monitorTimeoutAcMinutes ?? null,
      monitorTimeoutDcMinutes: sl.monitorTimeoutDcMinutes ?? null,
      isActive: sl.isActive
    };
    this.editingScreenLock.set(sl);
  }

  saveEditScreenLock(id: string): void {
    this.wallpaperService.updateScreenLockTemplate(id, {
      name: this.editSlForm.name.trim(),
      description: this.editSlForm.description.trim() || null,
      inactivityTimeoutSecs: this.editSlForm.inactivityTimeoutSecs,
      monitorTimeoutAcMinutes: this.editSlForm.monitorTimeoutAcMinutes,
      monitorTimeoutDcMinutes: this.editSlForm.monitorTimeoutDcMinutes,
      isActive: this.editSlForm.isActive
    }).subscribe({
      next: () => {
        this.editingScreenLock.set(null);
        this.showSuccess('Screen lock template updated.');
        this.loadScreenLockTemplates();
        this.loadRules();
        this.loadStatuses();
      },
      error: err => this.showError(err?.error?.message || 'Failed to update screen lock template.')
    });
  }

  deleteScreenLock(sl: ScreenLockTemplateDto): void {
    this.wallpaperService.deleteScreenLockTemplate(sl.id).subscribe({
      next: () => {
        this.showSuccess(`Deleted '${sl.name}'.`);
        this.loadScreenLockTemplates();
      },
      error: err => this.showError(err?.error?.message || 'Cannot delete template while referenced by active rules.')
    });
  }

  openAssignModal(kind: 'wallpaper' | 'screenlock', templateId: string, templateName: string): void {
    this.assignForm = { targetType: 1, targetDepartmentId: '', targetDeviceId: '', scheduledLocal: '', replaceOverrides: true };
    this.assignModal.set({ kind, templateId, templateName });
  }

  submitAssignRule(): void {
    const modal = this.assignModal();
    if (!modal) return;

    this.wallpaperService.applyRule({
      ruleType: modal.kind === 'wallpaper' ? 1 : 2,
      targetType: this.assignForm.targetType,
      targetDepartmentId: this.assignForm.targetType === 2 ? this.assignForm.targetDepartmentId || null : null,
      targetDeviceId: this.assignForm.targetType === 3 ? this.assignForm.targetDeviceId || null : null,
      wallpaperTemplateId: modal.kind === 'wallpaper' ? modal.templateId : null,
      screenLockTemplateId: modal.kind === 'screenlock' ? modal.templateId : null,
      scheduledAtUtc: this.assignForm.scheduledLocal ? new Date(this.assignForm.scheduledLocal).toISOString() : null,
      replaceOverrides: this.assignForm.targetType !== 3 ? this.assignForm.replaceOverrides : false
    }).subscribe({
      next: () => {
        this.assignModal.set(null);
        this.showSuccess('Policy assignment saved.');
        this.loadWallpaperTemplates();
        this.loadScreenLockTemplates();
        this.loadRules();
        this.loadStatuses();
      },
      error: err => this.showError(err?.error?.message || 'Failed to apply policy rule.')
    });
  }

  removeRule(rule: DeviceConfigurationRuleDto): void {
    this.wallpaperService.removeRule(rule.id).subscribe({
      next: () => {
        this.showSuccess('Rule removed; affected devices will fall back to tenant default.');
        this.loadWallpaperTemplates();
        this.loadScreenLockTemplates();
        this.loadRules();
        this.loadStatuses();
      },
      error: err => this.showError(err?.error?.message || 'Failed to remove rule.')
    });
  }

  openResetModal(device: DevicePolicyStatusDto): void {
    this.resetForm = { resetDesktop: true, resetLockScreen: true, resetScreenLockTimeout: true };
    this.resetTarget.set(device);
  }

  submitResetDevice(deviceId: string): void {
    this.wallpaperService.resetDevice(deviceId, this.resetForm).subscribe({
      next: () => {
        this.resetTarget.set(null);
        this.showSuccess('Reset directive queued for device.');
        this.loadRules();
        this.loadStatuses();
      },
      error: err => this.showError(err?.error?.message || 'Failed to queue reset.')
    });
  }

  repushDevice(device: DevicePolicyStatusDto): void {
    this.repushingDeviceId.set(device.deviceId);
    this.wallpaperService.repushDevice(device.deviceId).subscribe({
      next: () => {
        this.repushingDeviceId.set(null);
        this.detailTarget.set(null);
        this.showSuccess(`Re-push queued for ${device.hostname}. It will apply on next check-in.`);
        this.loadStatuses();
      },
      error: err => {
        this.repushingDeviceId.set(null);
        this.showError(err?.error?.message || 'Failed to queue re-push.');
      }
    });
  }

  getTargetTierLabel(tier: number): string {
    return ({ 1: 'All Devices', 2: 'Department', 3: 'Device Override' } as Record<number, string>)[tier] || 'Rule';
  }

  getPrimaryDiagnosticReason(d: DevicePolicyStatusDto): string | null {
    if (d.policyConflictDetected && d.conflictDetails) return d.conflictDetails;
    if (d.desktopReason) return d.desktopReason;
    if (d.lockScreenReason && d.lockScreenStatus !== 3) return d.lockScreenReason;
    if (d.screenLockReason) return d.screenLockReason;
    return null;
  }

  getStyleLabel(style: WallpaperStyleValue): string {
    return ({ 1: 'Fill', 2: 'Fit', 3: 'Stretch', 4: 'Center', 5: 'Span' } as Record<number, string>)[style] || 'Fill';
  }

  formatBytes(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
  }

  getWallpaperStatusLabel(status: number): string {
    return ({
      0: 'Not Configured',
      1: 'Pending',
      2: 'Downloaded',
      3: 'Applied',
      4: 'Failed',
      5: 'Unsupported',
      6: 'Conflict',
      7: 'Reset'
    } as Record<number, string>)[status] || 'Unknown';
  }

  getWallpaperBadgeClass(status: number): string {
    if (status === 3 || status === 7) return 'badge-success';
    if (status === 1 || status === 2 || status === 5 || status === 6) return 'badge-warning';
    if (status === 4) return 'badge-danger';
    return 'badge-neutral';
  }

  getScreenLockStatusLabel(status: number): string {
    return ({
      0: 'Not Configured',
      1: 'Pending',
      2: 'Applied',
      3: 'Failed',
      4: 'Conflict',
      5: 'Reset'
    } as Record<number, string>)[status] || 'Unknown';
  }

  getScreenLockBadgeClass(status: number): string {
    if (status === 2 || status === 5) return 'badge-success';
    if (status === 1 || status === 4) return 'badge-warning';
    if (status === 3) return 'badge-danger';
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
