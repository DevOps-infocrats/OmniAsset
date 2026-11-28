import { Component, OnDestroy, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ChangeApprovalService, TenantService, DashboardService } from '../../services/api.services';
import {
  TenantDetailDto,
  CreateTenantRequest,
  UpdateTenantRequest,
  AssignTenantAdminRequest,
  TenantUserDto,
  FeatureSettingsDto,
  ChangeApprovalRequestDto,
  DeletedRecordDto
} from '../../models/models';

@Component({
  selector: 'app-platform-admin',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="platform-container">
      <div class="page-header">
        <div>
          <h2>Customer Companies & Tenant Management</h2>
          <p class="subtitle">Platform Control Plane — Onboard Organizations, Configure Modules, Assign Administrators, and Manage Lifecycles</p>
        </div>
        <div class="header-actions">
          <button class="btn btn-secondary btn-sm" (click)="onSeedDevCompanies()" [disabled]="seeding()" title="Seeds deduplicated candidate companies (excluding XYZ technologies ltd)">
            {{ seeding() ? 'Seeding...' : '⚡ Seed Example Directory (Dev)' }}
          </button>
          <button class="btn btn-primary" (click)="openCreateModal()">
            + Onboard New Company
          </button>
        </div>
      </div>

      <!-- Notifications -->
      @if (successMessage()) {
        <div class="alert alert-success">{{ successMessage() }}</div>
      }
      @if (errorMessage()) {
        <div class="alert alert-danger">{{ errorMessage() }}</div>
      }

      <section class="card approval-panel">
        <div class="approval-heading">
          <div>
            <h3>Asset & Employee Change Requests</h3>
            <p class="subtitle">Tenant edits and deletes are applied only after approval.</p>
          </div>
          <button class="btn btn-secondary btn-sm" type="button" (click)="loadChangeRequests()">Refresh</button>
        </div>
        <span class="badge" [class.badge-warning]="pendingRequests().length > 0" [class.badge-neutral]="pendingRequests().length === 0">
          {{ pendingRequests().length }} pending
        </span>
        <div class="table-container mt-3">
          <table>
            <thead>
              <tr>
                <th>Tenant</th>
                <th>Request</th>
                <th>Record</th>
                <th>Requested by</th>
                <th>Submitted</th>
                <th>Review details</th>
                <th>Decision</th>
              </tr>
            </thead>
            <tbody>
              @for (request of pendingRequests(); track request.id) {
                <tr>
                  <td>{{ request.tenantName }}</td>
                  <td>{{ request.action }} {{ request.entityType }}</td>
                  <td>{{ request.entityDisplayName }}</td>
                  <td>{{ request.requestedByEmail }}</td>
                  <td>{{ request.requestedAtUtc | date:'short' }}</td>
                  <td>
                    <details>
                      <summary>Current record</summary>
                      <pre class="proposal-json">{{ request.currentDataJson }}</pre>
                    </details>
                    @if (request.proposedChangesJson) {
                      <details>
                        <summary>Proposed changes</summary>
                        <pre class="proposal-json">{{ request.proposedChangesJson }}</pre>
                      </details>
                    } @else {
                      —
                    }
                  </td>
                  <td class="action-buttons">
                    <button class="btn btn-success btn-xs" type="button" (click)="reviewChangeRequest(request, true)">Approve</button>
                    <button class="btn btn-outline-danger btn-xs" type="button" (click)="reviewChangeRequest(request, false)">Reject</button>
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="7" class="text-center text-muted py-4">No pending asset or employee requests.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <section class="card approval-panel">
        <div class="approval-heading">
          <div>
            <h3>Recover Deleted Records</h3>
            <p class="subtitle">Soft-deleted assets and employees can be restored here.</p>
          </div>
          <button class="btn btn-secondary btn-sm" type="button" (click)="loadDeletedRecords()">Refresh</button>
        </div>
        <div class="table-container mt-3">
          <table>
            <thead>
              <tr><th>Tenant</th><th>Type</th><th>Record</th><th>Deleted</th><th>Action</th></tr>
            </thead>
            <tbody>
              @for (record of deletedRecords(); track record.entityType + record.id) {
                <tr>
                  <td>{{ record.tenantName }}</td>
                  <td>{{ record.entityType }}</td>
                  <td>{{ record.displayName }}</td>
                  <td>{{ record.deletedAtUtc | date:'short' }}</td>
                  <td><button class="btn btn-secondary btn-xs" type="button" (click)="restoreRecord(record)">Restore</button></td>
                </tr>
              } @empty {
                <tr><td colspan="5" class="text-center text-muted py-4">No deleted records to restore.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <!-- Overview Stats -->
      @if (stats(); as s) {
        <div class="stats-grid">
          <div class="card stat-card">
            <span class="stat-label">Total Organizations</span>
            <span class="stat-value">{{ s.totalTenants }}</span>
          </div>
          <div class="card stat-card">
            <span class="stat-label">Active Companies</span>
            <span class="stat-value text-success">{{ s.activeTenants }}</span>
          </div>
          <div class="card stat-card">
            <span class="stat-label">Suspended / Dormant</span>
            <span class="stat-value text-warning">{{ s.suspendedTenants }}</span>
          </div>
          <div class="card stat-card">
            <span class="stat-label">Platform Endpoints</span>
            <span class="stat-value text-primary">{{ s.totalDevices }}</span>
          </div>
        </div>
      }

      <!-- Companies Filter & Search Bar -->
      <div class="card mt-4 filter-bar">
        <div class="filter-inputs">
          <input
            type="text"
            [(ngModel)]="searchTerm"
            (ngModelChange)="onSearchChanged()"
            placeholder="Search by legal name, display name, tenant key, or domain..."
            class="search-input"
          />
          <select [(ngModel)]="statusFilter" (ngModelChange)="loadTenants()" class="filter-select">
            <option [ngValue]="null">All Statuses</option>
            <option [ngValue]="1">Active</option>
            <option [ngValue]="2">Suspended</option>
            <option [ngValue]="3">Deactivated</option>
          </select>
          <select [(ngModel)]="sortBy" (ngModelChange)="loadTenants()" class="filter-select">
            <option value="createdAt">Sort: Created Date</option>
            <option value="name">Sort: Legal Name</option>
            <option value="displayName">Sort: Display Name</option>
            <option value="tenantKey">Sort: Tenant Key</option>
            <option value="status">Sort: Status</option>
          </select>
        </div>
        <div class="filter-meta">
          <span class="total-text">{{ totalCount() }} companies found</span>
        </div>
      </div>

      <!-- Companies Table -->
      <div class="card mt-3">
        <div class="table-container">
          <table>
            <thead>
              <tr>
                <th>Tenant Key</th>
                <th>Legal Company Name</th>
                <th>Display Name</th>
                <th>Inventory Scope</th>
                <th>Enabled Modules</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (t of tenants(); track t.id) {
                <tr>
                  <td><code>{{ t.tenantKey }}</code></td>
                  <td><strong>{{ t.name }}</strong></td>
                  <td>{{ t.displayName }}</td>
                  <td>
                    <div class="scope-badges">
                      <span class="scope-pill" title="Enrolled Endpoints">🖥️ {{ t.totalDevices }}</span>
                      <span class="scope-pill" title="IT Assets in Catalog">💻 {{ t.totalAssets }}</span>
                      <span class="scope-pill" title="Active Employees">👥 {{ t.totalEmployees }}</span>
                    </div>
                  </td>
                  <td>
                    <div class="modules-list">
                      <span class="mod-icon" [class.enabled]="t.features.enableEndpointMonitoring" title="Endpoint Monitoring">🖥️</span>
                      <span class="mod-icon" [class.enabled]="t.features.enableLocationTracking" title="Location Tracking">🗺️</span>
                      <span class="mod-icon" [class.enabled]="t.features.enableEmployeeDirectory" title="Employee Directory">👥</span>
                      <span class="mod-icon" [class.enabled]="t.features.enableCsvExport" title="CSV Reports">📁</span>
                      <span class="mod-icon" [class.enabled]="t.features.enableSignalRLiveUpdates" title="SignalR Live Stream">⚡</span>
                    </div>
                  </td>
                  <td>
                    <span class="badge" [ngClass]="{
                      'badge-success': t.status === 1,
                      'badge-warning': t.status === 2,
                      'badge-danger': t.status >= 3
                    }">
                      {{ t.status === 1 ? 'Active' : t.status === 2 ? 'Suspended' : 'Deactivated' }}
                    </span>
                  </td>
                  <td>
                    <div class="action-buttons">
                      <button class="btn btn-secondary btn-xs" (click)="openEditModal(t)" title="Edit Company Details & Modules">
                        Edit
                      </button>
                      <button class="btn btn-secondary btn-xs" (click)="openAdminsModal(t)" title="Manage Company Administrators">
                        Admins
                      </button>
                      @if (t.status === 1) {
                        <button class="btn btn-warning btn-xs" (click)="toggleStatus(t, 2)" title="Suspend Ordinary Access">
                          Suspend
                        </button>
                      } @else {
                        <button class="btn btn-success btn-xs" (click)="toggleStatus(t, 1)" title="Activate Access">
                          Activate
                        </button>
                      }
                    </div>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="text-center text-muted py-4">
                    No client companies matched your search. Click "Onboard New Company" or "Seed Example Directory (Dev)".
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>

        <!-- Pagination Bar -->
        @if (totalPages() > 1) {
          <div class="pagination-bar">
            <button class="btn btn-secondary btn-xs" [disabled]="currentPage() <= 1" (click)="changePage(currentPage() - 1)">
              Previous
            </button>
            <span class="page-indicator">Page {{ currentPage() }} of {{ totalPages() }}</span>
            <button class="btn btn-secondary btn-xs" [disabled]="currentPage() >= totalPages()" (click)="changePage(currentPage() + 1)">
              Next
            </button>
          </div>
        }
      </div>

      <!-- Add Company Modal -->
      @if (showCreateModal()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Onboard New Customer Company</h3>
            <p class="subtitle mb-3">Persists company record in SQL Server and provisions initial Tenant Administrator.</p>

            <form (ngSubmit)="onCreateTenant()">
              <div class="form-group">
                <label>Legal Company Name *</label>
                <input
                  type="text"
                  [(ngModel)]="newTenant.name"
                  (ngModelChange)="onLegalNameChanged()"
                  name="name"
                  placeholder="e.g. Beckhaul Digital Technologies Private Limited"
                  required
                />
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Display Name *</label>
                  <input type="text" [(ngModel)]="newTenant.displayName" name="displayName" placeholder="e.g. Beckhaul" required />
                </div>
                <div class="form-group">
                  <label>Tenant Key (Machine Slug) *</label>
                  <input type="text" [(ngModel)]="newTenant.tenantKey" name="tenantKey" placeholder="e.g. beckhaul-digital" required />
                  <small class="hint">Unique URL and tenant scoping key.</small>
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Initial Administrator Full Name *</label>
                  <input type="text" [(ngModel)]="newTenant.adminFullName" name="adminFullName" placeholder="Jane Doe" required />
                </div>
                <div class="form-group">
                  <label>Initial Administrator Email *</label>
                  <input type="email" [(ngModel)]="newTenant.adminEmail" name="adminEmail" placeholder="admin@company.com" required />
                </div>
              </div>

              <div class="form-group">
                <label>Initial Administrator Password *</label>
                <input type="password" [(ngModel)]="newTenant.adminPassword" name="adminPassword" placeholder="••••••••••••" required />
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Asset Tag Prefix</label>
                  <input type="text" [(ngModel)]="newTenant.assetTagPrefix" name="assetTagPrefix" placeholder="e.g. BCK, ASSET" />
                </div>
                <div class="form-group">
                  <label>Heartbeat (Seconds)</label>
                  <input type="number" [(ngModel)]="newTenant.heartbeatIntervalSeconds" name="heartbeatIntervalSeconds" min="15" max="300" />
                </div>
              </div>

              <div class="modal-actions">
                <button type="button" class="btn btn-secondary" (click)="showCreateModal.set(false)">Cancel</button>
                <button type="submit" class="btn btn-primary" [disabled]="saving()">
                  {{ saving() ? 'Onboarding Company...' : 'Onboard Company' }}
                </button>
              </div>
            </form>
          </div>
        </div>
      }

      <!-- Edit Company & Modules Modal -->
      @if (showEditModal() && editingTenant) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Edit Company: {{ editingTenant.displayName }}</h3>
            <p class="subtitle mb-3">Update legal entity details, primary domain, and permitted feature modules.</p>

            <form (ngSubmit)="onUpdateTenant()">
              <div class="form-group">
                <label>Legal Company Name *</label>
                <input type="text" [(ngModel)]="editForm.name" name="editName" required />
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Display Name *</label>
                  <input type="text" [(ngModel)]="editForm.displayName" name="editDisplayName" required />
                </div>
                <div class="form-group">
                  <label>Primary Domain</label>
                  <input type="text" [(ngModel)]="editForm.primaryDomain" name="editDomain" placeholder="company.com" />
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Time Zone</label>
                  <input type="text" [(ngModel)]="editForm.timeZone" name="editTimeZone" placeholder="UTC" />
                </div>
                <div class="form-group">
                  <label>Lifecycle Status</label>
                  <select [(ngModel)]="editForm.status" name="editStatus">
                    <option [ngValue]="1">Active</option>
                    <option [ngValue]="2">Suspended</option>
                    <option [ngValue]="3">Deactivated</option>
                  </select>
                </div>
              </div>

              <h4 class="mt-3 mb-2">Permitted Modules & Features</h4>
              <div class="modules-toggle-grid">
                <label class="checkbox-label">
                  <input type="checkbox" [(ngModel)]="editFeatures.enableEndpointMonitoring" name="modMonitoring" />
                  <span>🖥️ Endpoint Health Monitoring</span>
                </label>
                <label class="checkbox-label">
                  <input type="checkbox" [(ngModel)]="editFeatures.enableLocationTracking" name="modLocation" />
                  <span>🗺️ Location Auditing & Maps</span>
                </label>
                <label class="checkbox-label">
                  <input type="checkbox" [(ngModel)]="editFeatures.enableEmployeeDirectory" name="modDirectory" />
                  <span>👥 Employee Custodian Directory</span>
                </label>
                <label class="checkbox-label">
                  <input type="checkbox" [(ngModel)]="editFeatures.enableCsvExport" name="modCsv" />
                  <span>📁 CSV Data Export</span>
                </label>
                <label class="checkbox-label">
                  <input type="checkbox" [(ngModel)]="editFeatures.enableSignalRLiveUpdates" name="modSignalR" />
                  <span>⚡ SignalR Live Telemetry Stream</span>
                </label>
              </div>

              <div class="modal-actions">
                <button type="button" class="btn btn-secondary" (click)="showEditModal.set(false)">Cancel</button>
                <button type="submit" class="btn btn-primary" [disabled]="saving()">
                  {{ saving() ? 'Saving...' : 'Save Company Details' }}
                </button>
              </div>
            </form>
          </div>
        </div>
      }

      <!-- Manage Administrators Modal -->
      @if (showAdminsModal() && selectedTenantForAdmins) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Administrators: {{ selectedTenantForAdmins.displayName }}</h3>
            <p class="subtitle mb-3">View and assign authorized administrators for this customer organization.</p>

            <!-- Existing Admins List -->
            <div class="mb-4">
              <h4 class="mb-2">Current Organization Users</h4>
              <div class="table-container">
                <table>
                  <thead>
                    <tr>
                      <th>Full Name</th>
                      <th>Email</th>
                      <th>Role</th>
                      <th>Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (u of tenantUsers(); track u.id) {
                      <tr>
                        <td><strong>{{ u.fullName }}</strong></td>
                        <td>{{ u.email }}</td>
                        <td><span class="badge badge-primary">{{ tenantRoleLabel(u.role) }}</span></td>
                        <td><span class="badge" [class.badge-success]="u.isActive" [class.badge-danger]="!u.isActive">{{ u.isActive ? 'Active' : 'Inactive' }}</span></td>
                      </tr>
                    } @empty {
                      <tr>
                        <td colspan="4" class="text-center text-muted">No users found for this organization.</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            </div>

            <!-- Assign New Tenant Team Member Form -->
            <form (ngSubmit)="onAssignAdmin()">
              <h4 class="mb-2">Add organization team member</h4>
              <div class="grid-2">
                <div class="form-group">
                  <label>Full Name *</label>
                  <input type="text" [(ngModel)]="newAdmin.fullName" name="adminName" placeholder="Admin Name" required />
                </div>
                <div class="form-group">
                  <label>Email Address *</label>
                  <input type="email" [(ngModel)]="newAdmin.email" name="adminEmail" placeholder="admin@company.com" required />
                </div>
              </div>
              <div class="grid-2">
                <div class="form-group">
                  <label>Initial Password *</label>
                  <input type="password" [(ngModel)]="newAdmin.password" name="adminPass" placeholder="••••••••••••" required />
                </div>
                <div class="form-group">
                  <label>Role</label>
                  <select [(ngModel)]="newAdmin.role" name="adminRole">
                    <option [ngValue]="2">IT Manager</option>
                    <option [ngValue]="1">IT Manager (legacy Tenant Admin)</option>
                    <option [ngValue]="8">IT Executive</option>
                    <option [ngValue]="3">Helpdesk</option>
                    <option [ngValue]="4">Director</option>
                    <option [ngValue]="5">HR</option>
                    <option [ngValue]="6">Auditor</option>
                    <option [ngValue]="7">Viewer</option>
                  </select>
                </div>
              </div>

              <div class="modal-actions">
                <button type="button" class="btn btn-secondary" (click)="showAdminsModal.set(false)">Close</button>
                <button type="submit" class="btn btn-primary" [disabled]="saving()">
                  {{ saving() ? 'Adding member...' : 'Add team member' }}
                </button>
              </div>
            </form>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .platform-container { padding: 1.5rem; max-width: 1300px; margin: 0 auto; }
    .page-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 1.5rem; }
    .header-actions { display: flex; gap: 0.75rem; align-items: center; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .stats-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 1rem; }
    .stat-card { display: flex; flex-direction: column; }
    .stat-label { font-size: 0.8rem; color: var(--text-muted); text-transform: uppercase; font-weight: 600; }
    .stat-value { font-size: 1.75rem; font-weight: 700; margin-top: 0.25rem; }
    .text-success { color: var(--success); }
    .text-warning { color: var(--warning); }
    .text-primary { color: var(--primary); }
    .mt-3 { margin-top: 1rem; }
    .mt-4 { margin-top: 1.5rem; }
    .mb-2 { margin-bottom: 0.5rem; }
    .mb-3 { margin-bottom: 1rem; }
    .mb-4 { margin-bottom: 1.5rem; }

    .filter-bar {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      flex-wrap: wrap;
    }
    .filter-inputs {
      display: flex;
      gap: 0.75rem;
      align-items: center;
      flex: 1;
      flex-wrap: wrap;
    }
    .search-input { min-width: 320px; flex: 1; }
    .filter-select { min-width: 160px; }
    .filter-meta { font-size: 0.85rem; color: var(--text-muted); font-weight: 500; }

    .scope-badges { display: flex; gap: 0.4rem; }
    .scope-pill {
      background: #f1f5f9;
      border: 1px solid var(--border);
      padding: 0.15rem 0.45rem;
      border-radius: 4px;
      font-size: 0.75rem;
      font-weight: 600;
      color: #334155;
    }

    .modules-list { display: flex; gap: 0.35rem; }
    .mod-icon {
      font-size: 0.95rem;
      opacity: 0.25;
      filter: grayscale(100%);
      &.enabled { opacity: 1; filter: none; }
    }

    .action-buttons { display: flex; gap: 0.35rem; }
    .btn-xs { padding: 0.25rem 0.5rem; font-size: 0.75rem; border-radius: 4px; }

    .pagination-bar {
      display: flex;
      justify-content: flex-end;
      align-items: center;
      gap: 1rem;
      padding: 1rem 0 0.5rem;
    }
    .page-indicator { font-size: 0.85rem; color: var(--text-muted); }

    .modal-backdrop {
      position: fixed;
      top: 0; left: 0; width: 100%; height: 100%;
      background: rgba(15, 23, 42, 0.6);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1000;
      padding: 1rem;
    }
    .modal-card {
      background: #fff;
      padding: 2rem;
      border-radius: var(--radius);
      max-width: 620px;
      width: 100%;
      max-height: 90vh;
      overflow-y: auto;
      box-shadow: var(--shadow-lg);
    }
    .form-group { margin-bottom: 1rem; display: flex; flex-direction: column; }
    .form-group label { font-size: 0.85rem; font-weight: 600; margin-bottom: 0.25rem; }
    .hint { font-size: 0.75rem; color: var(--text-muted); margin-top: 0.2rem; }
    .grid-2 { display: grid; grid-template-columns: 1fr 1fr; gap: 1rem; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 1.5rem; }

    .modules-toggle-grid {
      display: flex;
      flex-direction: column;
      gap: 0.6rem;
      background: #f8fafc;
      padding: 0.85rem;
      border-radius: var(--radius);
      border: 1px solid var(--border);
    }
    .checkbox-label {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      font-size: 0.85rem;
      font-weight: 500;
      cursor: pointer;
    }

    .alert { padding: 0.75rem 1rem; border-radius: var(--radius); font-size: 0.85rem; margin-bottom: 1.25rem; }
    .alert-success { background: var(--success-bg); color: var(--success); border: 1px solid #bbf7d0; }
    .alert-danger { background: var(--danger-bg); color: var(--danger); border: 1px solid #fecaca; }
    .approval-panel { padding: 1.25rem; margin-top: 1rem; }
    .approval-heading { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; }
    .approval-heading h3 { margin: 0 0 0.25rem; }
    .proposal-json { max-width: 360px; max-height: 220px; overflow: auto; white-space: pre-wrap; font-size: 0.72rem; }
  `]
})
export class PlatformAdminComponent implements OnInit, OnDestroy {
  tenants = signal<TenantDetailDto[]>([]);
  stats = signal<any>(null);
  totalCount = signal<number>(0);
  totalPages = signal<number>(1);
  currentPage = signal<number>(1);
  pageSize = 50;

  searchTerm = '';
  statusFilter: number | null = null;
  sortBy = 'createdAt';

  showCreateModal = signal<boolean>(false);
  showEditModal = signal<boolean>(false);
  showAdminsModal = signal<boolean>(false);
  saving = signal<boolean>(false);
  seeding = signal<boolean>(false);
  successMessage = signal<string | null>(null);
  errorMessage = signal<string | null>(null);

  editingTenant: TenantDetailDto | null = null;
  selectedTenantForAdmins: TenantDetailDto | null = null;
  tenantUsers = signal<TenantUserDto[]>([]);
  pendingRequests = signal<ChangeApprovalRequestDto[]>([]);
  deletedRecords = signal<DeletedRecordDto[]>([]);
  private refreshTimer?: ReturnType<typeof setInterval>;

  newTenant: CreateTenantRequest = {
    tenantKey: '',
    name: '',
    displayName: '',
    adminEmail: '',
    adminFullName: '',
    adminPassword: '',
    assetTagPrefix: 'ASSET',
    heartbeatIntervalSeconds: 60
  };

  editForm: UpdateTenantRequest = {
    name: '',
    displayName: '',
    primaryDomain: '',
    timeZone: 'UTC',
    locale: 'en-US',
    status: 1
  };

  editFeatures: FeatureSettingsDto = {
    enableEndpointMonitoring: true,
    enableLocationTracking: true,
    enableEmployeeDirectory: true,
    enableCsvExport: true,
    enableSignalRLiveUpdates: true
  };

  newAdmin: AssignTenantAdminRequest = {
    email: '',
    fullName: '',
    password: '',
    role: 2
  };

  constructor(
    private tenantService: TenantService,
    private dashService: DashboardService,
    private changeApprovalService: ChangeApprovalService
  ) {}

  ngOnInit(): void {
    this.loadTenants();
    this.loadStats();
    this.loadChangeRequests();
    this.loadDeletedRecords();
    this.refreshTimer = setInterval(() => this.loadChangeRequests(), 30000);
  }

  ngOnDestroy(): void {
    if (this.refreshTimer) clearInterval(this.refreshTimer);
  }

  loadChangeRequests(): void {
    this.changeApprovalService.getPendingRequests().subscribe({
      next: requests => this.pendingRequests.set(requests),
      error: err => this.errorMessage.set(err.error?.message || 'Failed to load pending change requests.')
    });
  }

  loadDeletedRecords(): void {
    this.changeApprovalService.getDeletedRecords().subscribe({
      next: records => this.deletedRecords.set(records),
      error: err => this.errorMessage.set(err.error?.message || 'Failed to load deleted records.')
    });
  }

  reviewChangeRequest(request: ChangeApprovalRequestDto, approve: boolean): void {
    const decision = approve ? 'approve' : 'reject';
    if (!confirm(`Are you sure you want to ${decision} this ${request.entityType.toLowerCase()} ${request.action.toLowerCase()} request?`)) {
      return;
    }

    this.changeApprovalService.reviewRequest(request.id, { approve }).subscribe({
      next: () => {
        this.successMessage.set(`Request ${decision}d successfully.`);
        this.loadChangeRequests();
        this.loadDeletedRecords();
        setTimeout(() => this.successMessage.set(null), 4000);
      },
      error: err => this.errorMessage.set(err.error?.message || `Failed to ${decision} request.`)
    });
  }

  restoreRecord(record: DeletedRecordDto): void {
    if (!confirm(`Restore ${record.entityType.toLowerCase()} '${record.displayName}' for ${record.tenantName}?`)) {
      return;
    }

    this.changeApprovalService.restoreDeletedRecord(record.entityType, record.id).subscribe({
      next: () => {
        this.successMessage.set(`${record.entityType} restored successfully.`);
        this.loadDeletedRecords();
        setTimeout(() => this.successMessage.set(null), 4000);
      },
      error: err => this.errorMessage.set(err.error?.message || 'Failed to restore record.')
    });
  }

  loadStats(): void {
    this.dashService.getPlatformDashboardStats().subscribe({
      next: data => this.stats.set(data),
      error: () => {}
    });
  }

  loadTenants(): void {
    this.tenantService.getTenants(
      this.searchTerm,
      this.statusFilter !== null ? this.statusFilter : undefined,
      this.currentPage(),
      this.pageSize,
      this.sortBy,
      this.sortBy === 'createdAt'
    ).subscribe({
      next: paged => {
        this.tenants.set(paged.items);
        this.totalCount.set(paged.totalCount);
        this.totalPages.set(paged.totalPages);
      },
      error: err => {
        this.errorMessage.set(err.error?.message || 'Failed to load company records.');
      }
    });
  }

  onSearchChanged(): void {
    this.currentPage.set(1);
    this.loadTenants();
  }

  changePage(page: number): void {
    this.currentPage.set(page);
    this.loadTenants();
  }

  openCreateModal(): void {
    this.newTenant = {
      tenantKey: '',
      name: '',
      displayName: '',
      adminEmail: '',
      adminFullName: '',
      adminPassword: '',
      assetTagPrefix: 'ASSET',
      heartbeatIntervalSeconds: 60
    };
    this.showCreateModal.set(true);
  }

  onLegalNameChanged(): void {
    if (!this.newTenant.name) return;
    const cleaned = this.newTenant.name
      .replace(/Private Limited/gi, '')
      .replace(/Pvt Ltd/gi, '')
      .replace(/Pvt\. Ltd\./gi, '')
      .replace(/Ltd\./gi, '')
      .replace(/Ltd/gi, '')
      .trim();

    if (!this.newTenant.displayName) {
      this.newTenant.displayName = cleaned;
    }
    if (!this.newTenant.tenantKey) {
      const slug = cleaned.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
      this.newTenant.tenantKey = slug;
    }
  }

  onCreateTenant(): void {
    if (!this.newTenant.tenantKey || !this.newTenant.name || !this.newTenant.adminEmail) return;
    this.saving.set(true);
    this.errorMessage.set(null);
    this.tenantService.createTenant(this.newTenant).subscribe({
      next: created => {
        this.saving.set(false);
        this.showCreateModal.set(false);
        this.successMessage.set(`Organization '${created.displayName}' (${created.tenantKey}) successfully provisioned!`);
        setTimeout(() => this.successMessage.set(null), 4000);
        this.loadTenants();
        this.loadStats();
      },
      error: err => {
        this.saving.set(false);
        this.errorMessage.set(err.error?.message || 'Company provisioning failed.');
      }
    });
  }

  openEditModal(tenant: TenantDetailDto): void {
    this.editingTenant = tenant;
    this.editForm = {
      name: tenant.name,
      displayName: tenant.displayName,
      primaryDomain: tenant.primaryDomain || '',
      timeZone: tenant.timeZone,
      locale: tenant.locale,
      status: tenant.status
    };
    this.editFeatures = { ...tenant.features };
    this.showEditModal.set(true);
  }

  onUpdateTenant(): void {
    if (!this.editingTenant) return;
    this.saving.set(true);
    this.errorMessage.set(null);

    const updatePayload: UpdateTenantRequest = {
      ...this.editForm,
      features: this.editFeatures
    };

    this.tenantService.updateTenant(this.editingTenant.id, updatePayload).subscribe({
      next: updated => {
        this.saving.set(false);
        this.showEditModal.set(false);
        this.successMessage.set(`Company '${updated.displayName}' details & module access updated.`);
        setTimeout(() => this.successMessage.set(null), 4000);
        this.loadTenants();
      },
      error: err => {
        this.saving.set(false);
        this.errorMessage.set(err.error?.message || 'Failed to update company.');
      }
    });
  }

  toggleStatus(tenant: TenantDetailDto, newStatus: number): void {
    this.tenantService.setTenantStatus(tenant.id, newStatus).subscribe({
      next: () => {
        this.successMessage.set(`Status for '${tenant.displayName}' updated.`);
        setTimeout(() => this.successMessage.set(null), 3000);
        this.loadTenants();
        this.loadStats();
      },
      error: err => {
        this.errorMessage.set(err.error?.message || 'Failed to change company status.');
      }
    });
  }

  openAdminsModal(tenant: TenantDetailDto): void {
    this.selectedTenantForAdmins = tenant;
    this.newAdmin = {
      email: '',
      fullName: '',
      password: '',
      role: 2
    };
    this.showAdminsModal.set(true);
    this.loadTenantUsers(tenant.id);
  }

  loadTenantUsers(tenantId: string): void {
    this.tenantService.getTenantUsers(tenantId).subscribe({
      next: users => this.tenantUsers.set(users),
      error: () => this.tenantUsers.set([])
    });
  }

  tenantRoleLabel(role: number): string {
    const labels: Record<number, string> = {
      1: 'IT Manager',
      2: 'IT Manager',
      3: 'Helpdesk',
      4: 'Director',
      5: 'HR',
      6: 'Auditor',
      7: 'Viewer',
      8: 'IT Executive'
    };
    return labels[role] ?? 'Unknown';
  }

  onAssignAdmin(): void {
    if (!this.selectedTenantForAdmins || !this.newAdmin.email || !this.newAdmin.password) return;
    this.saving.set(true);
    this.errorMessage.set(null);
    this.tenantService.assignTenantAdmin(this.selectedTenantForAdmins.id, this.newAdmin).subscribe({
      next: () => {
        this.saving.set(false);
        this.newAdmin = { email: '', fullName: '', password: '', role: 2 };
        this.successMessage.set('Organization team member added successfully.');
        setTimeout(() => this.successMessage.set(null), 3000);
        this.loadTenantUsers(this.selectedTenantForAdmins!.id);
      },
      error: err => {
        this.saving.set(false);
        this.errorMessage.set(err.error?.message || 'Failed to assign administrator.');
      }
    });
  }

  onSeedDevCompanies(): void {
    if (!confirm('Seed candidate customer companies for development/testing? (Deduplicates names and explicitly excludes XYZ technologies ltd).')) {
      return;
    }
    this.seeding.set(true);
    this.errorMessage.set(null);
    this.tenantService.seedDevelopmentCompanies().subscribe({
      next: seeded => {
        this.seeding.set(false);
        this.successMessage.set(`Successfully initialized ${seeded.length} example customer organizations!`);
        setTimeout(() => this.successMessage.set(null), 5000);
        this.loadTenants();
        this.loadStats();
      },
      error: err => {
        this.seeding.set(false);
        this.errorMessage.set(err.error?.message || 'Failed to seed development organizations.');
      }
    });
  }
}
