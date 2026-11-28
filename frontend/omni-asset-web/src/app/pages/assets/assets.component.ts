import { Component, OnDestroy, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AssetService, EmployeeService, AssetImportPreview, SignalRService } from '../../services/api.services';
import { AuthService } from '../../services/auth.service';
import { AssetDto, CreateAssetDto, AssetAssignmentHistoryDto, EmployeeDto } from '../../models/models';

@Component({
  selector: 'app-assets',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="assets-page">
      <div class="page-header">
        <div>
          <h2>IT Assets Catalog</h2>
          <p class="subtitle">Hardware lifecycle management with exact asset tagging and normalized OS hostnames</p>
        </div>
        <div class="header-actions">
          <button class="btn btn-secondary" (click)="downloadImportTemplate()">Download Template</button>
          <button class="btn btn-secondary" (click)="openImportModal()">Bulk Import</button>
          <button class="btn btn-secondary" (click)="exportAssets()">Bulk Export</button>
          <button class="btn btn-primary" (click)="openCreateModal()">+ Add New Asset</button>
        </div>
      </div>

      <!-- Filters -->
      <div class="card mb-3 filter-bar">
        <input type="text" [(ngModel)]="searchTerm" (ngModelChange)="loadAssets()" placeholder="Search by tag, hostname, serial, model..." class="search-input" />
        <select [(ngModel)]="statusFilter" (ngModelChange)="loadAssets()" class="filter-select">
          <option [ngValue]="null">All Statuses</option>
          <option [ngValue]="1">In Stock</option>
          <option [ngValue]="2">Assigned</option>
          <option [ngValue]="3">In Maintenance</option>
          <option [ngValue]="4">Retired</option>
          <option [ngValue]="5">Lost</option>
          <option [ngValue]="6">Disposed</option>
        </select>
      </div>

      <!-- Assets Table -->
      <div class="card">
        <div class="table-container">
          <table>
            <thead>
              <tr>
                <th>Asset Tag</th>
                <th>Normalized Hostname</th>
                <th>Type / Model</th>
                <th>Serial Number</th>
                <th>Status</th>
                <th>Custodian</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (a of assets(); track a.id) {
                <tr>
                  <td><strong>{{ a.assetId }}</strong></td>
                  <td><code>{{ a.normalizedHostname }}</code></td>
                  <td>{{ a.manufacturer }} {{ a.model }} <small class="text-muted">({{ a.assetType }})</small></td>
                  <td><code>{{ a.serialNumber }}</code></td>
                  <td>
                    <span class="badge" [ngClass]="{
                      'badge-success': a.status === 1,
                      'badge-primary': a.status === 2,
                      'badge-warning': a.status === 3,
                      'badge-danger': a.status >= 4
                    }">
                      {{ getStatusLabel(a.status) }}
                    </span>
                  </td>
                  <td>
                    @if (a.employeeName) {
                      <span>{{ a.employeeName }}</span>
                    } @else {
                      <span class="text-muted">— Unassigned —</span>
                    }
                  </td>
                  <td class="action-buttons">
                    <a class="btn btn-secondary btn-sm view-button" [routerLink]="['/assets', a.id]" [attr.aria-label]="'View details for ' + a.assetId" title="View asset details">
                      <span aria-hidden="true">👁</span>
                    </a>
                    <button class="btn btn-secondary btn-sm" type="button" (click)="openEditModal(a)">Edit</button>
                    <button class="btn btn-outline-danger btn-sm" type="button" [disabled]="a.status === 2"
                      [title]="a.status === 2 ? 'Return the asset before requesting deletion' : 'Request asset deletion'"
                      (click)="requestDeleteAsset(a)">Delete</button>
                    @if (a.status === 1) {
                      @if (a.assignmentPending) {
                        <span class="badge badge-warning">Awaiting employee confirmation</span>
                      } @else {
                        <button class="btn btn-primary btn-sm" (click)="openAssignModal(a)">Assign</button>
                      }
                    } @else if (a.status === 2) {
                      @if (a.returnReported) {
                        <button class="btn btn-secondary btn-sm" (click)="openReturnModal(a)">Review Return</button>
                      } @else {
                        <button class="btn btn-secondary btn-sm" (click)="requestReturnReport(a)">Email Return Form</button>
                      }
                    }
                    <button class="btn btn-secondary btn-sm" (click)="viewHistory(a)">History</button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="text-center text-muted py-4">No assets found matching filters.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <!-- Create Asset Modal -->
      @if (showCreateModal()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>{{ editingAsset() ? 'Request Asset Edit' : 'Add New IT Asset' }}</h3>
            <p class="subtitle mb-3">
              {{ editingAsset() ? 'Your proposed changes will be sent to the Platform Admin for approval.' : 'Enterprise Asset IDs are preserved exactly as labeled on hardware tags.' }}
            </p>

            <form (ngSubmit)="onCreateAsset()">
              <div class="form-group">
                <label>Exact Enterprise Asset Tag</label>
                <input type="text" [(ngModel)]="newAsset.assetId" name="assetId" (ngModelChange)="onTagInput()" placeholder="e.g. TIPL/BN3/13399 or ASSET-0012" required
                  [readonly]="editingAsset() !== null" />
                <small class="hint">Calculated Hostname Preview: <code>{{ previewHostname() }}</code></small>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Asset Type</label>
                  <select [(ngModel)]="newAsset.assetType" name="assetType">
                    <option value="Laptop">Laptop</option>
                    <option value="Desktop">Desktop</option>
                    <option value="Workstation">Workstation</option>
                    <option value="Server">Server</option>
                    <option value="Tablet">Tablet</option>
                    <option value="Router">Router</option>
                    <option value="Switch">Switch</option>
                    <option value="Firewall">Firewall</option>
                    <option value="Base Station">Base Station</option>
                    <option value="MAG Machine">MAG Machine</option>
                    <option value="Radio Equipment">Radio Equipment</option>
                    <option value="Transmission Equipment">Transmission Equipment</option>
                    <option value="Power Equipment">Power Equipment</option>
                    <option value="Network Appliance">Network Appliance</option>
                    <option value="Other">Other</option>
                  </select>
                </div>
                <div class="form-group">
                  <label>Manufacturer</label>
                  <input type="text" [(ngModel)]="newAsset.manufacturer" name="manufacturer" placeholder="Lenovo, Dell, Apple" required />
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Model</label>
                  <input type="text" [(ngModel)]="newAsset.model" name="model" placeholder="ThinkPad T14s, Latitude 7420" required />
                </div>
                <div class="form-group">
                  <label>Serial Number</label>
                  <input type="text" [(ngModel)]="newAsset.serialNumber" name="serialNumber" placeholder="SN12345678" />
                </div>
              </div>
              <div class="grid-2">
                <div class="form-group">
                  <label>Condition</label>
                  <select [(ngModel)]="newAsset.condition" name="condition">
                    <option [ngValue]="1">New</option>
                    <option [ngValue]="2">Good</option>
                    <option [ngValue]="3">Fair</option>
                    <option [ngValue]="4">Poor</option>
                    <option [ngValue]="5">Damaged</option>
                  </select>
                </div>
                <div class="form-group">
                  <label>Status</label>
                  <select [(ngModel)]="newAsset.status" name="status">
                    <option [ngValue]="1">In Stock</option>
                    <option [ngValue]="2">Assigned</option>
                    <option [ngValue]="3">In Maintenance</option>
                    <option [ngValue]="4">Retired</option>
                    <option [ngValue]="5">Lost</option>
                    <option [ngValue]="6">Disposed</option>
                  </select>
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Asset Sub-Type</label>
                  <input type="text" [(ngModel)]="newAsset.assetSubType" name="assetSubType" placeholder="Core Router, 4G Baseband, Access Switch" />
                </div>
                <div class="form-group">
                  <label>Location / Rack / Slot</label>
                  <input type="text" [(ngModel)]="newAsset.location" name="location" placeholder="Delhi Core / Rack A3 / Slot 4" />
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>MAC Address</label>
                  <input type="text" [(ngModel)]="newAsset.macAddress" name="macAddress" placeholder="AA:BB:CC:DD:EE:FF" />
                </div>
                <div class="form-group">
                  <label>IP Address</label>
                  <input type="text" [(ngModel)]="newAsset.ipAddress" name="ipAddress" placeholder="10.10.10.25" />
                </div>
              </div>

              <div class="form-group">
                <label>Configuration Specification</label>
                <textarea [(ngModel)]="newAsset.configurationSpecification" name="configurationSpecification" rows="3" placeholder="Ports, interface cards, capacity, bands, software and hardware configuration"></textarea>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Firmware / Software Version</label>
                  <input type="text" [(ngModel)]="newAsset.firmwareVersion" name="firmwareVersion" placeholder="Firmware: 7.4.2" />
                </div>
                <div class="form-group">
                  <label>Capacity / Power Rating</label>
                  <input type="text" [(ngModel)]="newAsset.capacity" name="capacity" placeholder="24 ports / 500W / 10 Gbps" />
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Part Number</label>
                  <input type="text" [(ngModel)]="newAsset.partNumber" name="partNumber" />
                </div>
                <div class="form-group">
                  <label>Vendor</label>
                  <input type="text" [(ngModel)]="newAsset.vendor" name="vendor" placeholder="Cisco, Nokia, Huawei, Ericsson" />
                </div>
              </div>

              <div class="grid-2">
                <div class="form-group">
                  <label>Purchase Date</label>
                  <input type="date" [(ngModel)]="newAsset.purchaseDate" name="purchaseDate" />
                </div>
                <div class="form-group">
                  <label>Warranty Expiry</label>
                  <input type="date" [(ngModel)]="newAsset.warrantyExpiry" name="warrantyExpiry" />
                </div>
              </div>
              <div class="grid-2">
                <div class="form-group">
                  <label>Purchase Cost</label>
                  <input type="number" min="0" step="0.01" [(ngModel)]="newAsset.purchaseCost" name="purchaseCost" />
                </div>
                <div class="form-group">
                  <label>Currency</label>
                  <input type="text" [(ngModel)]="newAsset.currency" name="currency" maxlength="10" />
                </div>
                <div class="form-group">
                  <label>Purchase Order Number</label>
                  <input type="text" [(ngModel)]="newAsset.purchaseOrderNumber" name="purchaseOrderNumber" />
                </div>
                <div class="form-group">
                  <label>Software Version</label>
                  <input type="text" [(ngModel)]="newAsset.softwareVersion" name="softwareVersion" />
                </div>
              </div>
              <div class="form-group">
                <label>Remarks</label>
                <textarea [(ngModel)]="newAsset.remarks" name="remarks" rows="2"></textarea>
              </div>

              <div class="modal-actions">
                <button type="button" class="btn btn-secondary" (click)="closeAssetForm()">Cancel</button>
                <button type="submit" class="btn btn-primary">{{ editingAsset() ? 'Send Edit Request' : 'Save Asset' }}</button>
              </div>
            </form>
          </div>
        </div>
      }

      <!-- Assign Modal -->
      @if (selectedAssetForAssign()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Assign Asset: {{ selectedAssetForAssign()!.assetId }}</h3>
            <p class="subtitle mb-3">Select employee custodian from current tenant directory.</p>

            <div class="form-group">
              <label>Assign To Employee</label>
              <select [(ngModel)]="selectedEmployeeId">
                <option value="">-- Choose Employee --</option>
                @for (e of employees(); track e.id) {
                  <option [value]="e.id">{{ e.fullName }} ({{ e.employeeCode }}) — {{ e.designation }}</option>
                }
              </select>
            </div>

            <div class="form-group">
              <label>Assignment Remarks</label>
              <input type="text" [(ngModel)]="assignmentRemarks" placeholder="Deployment reason or ticket ID" />
            </div>

            <div class="modal-actions">
              <button class="btn btn-secondary" (click)="selectedAssetForAssign.set(null)">Cancel</button>
              <button class="btn btn-primary" (click)="confirmAssign()" [disabled]="!selectedEmployeeId">Confirm Assignment</button>
            </div>
          </div>
        </div>
      }

      <!-- Return Modal -->
      @if (selectedAssetForReturn()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Review Employee Return</h3>
            <p class="subtitle mb-3">{{ selectedAssetForReturn()!.employeeName }} reported returning {{ selectedAssetForReturn()!.assetId }}.</p>

            <div class="return-report">
              <strong>Employee-reported condition:</strong>
              <span>{{ getConditionLabel(selectedAssetForReturn()!.returnCondition) }}</span>
              <strong>Employee notes:</strong>
              <p>{{ selectedAssetForReturn()!.returnRemarks || 'No additional notes.' }}</p>
            </div>

            <div class="form-group">
              <label>IT inspection notes (optional)</label>
              <input type="text" [(ngModel)]="returnRemarks" placeholder="Inspection result, missing accessories, damage..." />
            </div>

            <div class="modal-actions">
              <button class="btn btn-secondary" (click)="selectedAssetForReturn.set(null)">Cancel</button>
              <button class="btn btn-primary" (click)="confirmReturn()">Confirm Return</button>
            </div>
          </div>
        </div>
      }

      <!-- History Modal -->
      @if (historyAsset()) {
        <div class="modal-backdrop">
          <div class="modal-card" style="max-width: 650px;">
            <h3>Assignment & Transfer Trail</h3>
            <p class="subtitle mb-3">Asset: {{ historyAsset()!.assetId }} ({{ historyAsset()!.manufacturer }} {{ historyAsset()!.model }})</p>

            <div class="history-list">
              @for (h of histories(); track h.id) {
                <div class="history-item">
                  <div class="history-header">
                    <strong>{{ h.employeeName }}</strong> ({{ h.employeeCode }})
                    <span class="badge"
                      [class.badge-success]="h.assignmentAcceptedAtUtc && !h.returnedAtUtc"
                      [class.badge-warning]="!h.assignmentAcceptedAtUtc && !h.assignmentDeclinedAtUtc"
                      [class.badge-neutral]="h.returnedAtUtc || h.assignmentDeclinedAtUtc">
                      {{ h.returnedAtUtc ? 'Returned' : h.assignmentDeclinedAtUtc ? 'Declined' : h.assignmentAcceptedAtUtc ? 'Currently Active' : 'Pending Confirmation' }}
                    </span>
                  </div>
                  <small class="text-muted">
                    Assigned: {{ h.assignedAtUtc | date:'medium' }}
                    @if (h.returnedAtUtc) {
                      • Returned: {{ h.returnedAtUtc | date:'medium' }}
                    }
                  </small>
                  @if (h.assignmentDeclinedAtUtc) {
                    <p class="history-remarks mt-1">Employee declined assignment.</p>
                  } @else if (h.assignmentAcceptedAtUtc) {
                    <p class="history-remarks mt-1">Employee accepted: {{ h.assignmentAcceptedAtUtc | date:'medium' }}</p>
                  } @else {
                    <p class="history-remarks mt-1">Awaiting employee confirmation.</p>
                  }
                  @if (h.returnReportedAtUtc) {
                    <p class="history-remarks mt-1">
                      Return reported ({{ h.returnCondition ? getConditionLabel(h.returnCondition) : 'Condition not specified' }}):
                      {{ h.returnRemarks || 'No employee notes.' }}
                    </p>
                  }
                  @if (h.remarks) {
                    <p class="history-remarks mt-1"><em>Note:</em> {{ h.remarks }}</p>
                  }
                </div>
              } @empty {
                <p class="text-muted text-center py-3">No previous assignment records.</p>
              }
            </div>

            <div class="modal-actions">
              <button class="btn btn-secondary" (click)="historyAsset.set(null)">Close</button>
            </div>
          </div>
        </div>
      }

      <!-- Bulk Import Modal -->
      @if (showImportModal()) {
        <div class="modal-backdrop">
          <div class="modal-card import-modal">
            <h3>Bulk Import Assets</h3>
            <p class="subtitle mb-3">Upload the completed CSV template. Preview validates every row before anything is imported.</p>

            <div class="form-group">
              <label for="assetCsvFile">CSV File</label>
              <input id="assetCsvFile" type="file" accept=".csv,text/csv" (change)="onImportFileSelected($event)" />
              @if (selectedImportFile) {
                <small class="hint">Selected: {{ selectedImportFile.name }} ({{ formatFileSize(selectedImportFile.size) }})</small>
              }
            </div>

            @if (importError()) {
              <div class="import-error">{{ importError() }}</div>
            }
            @if (importSuccess()) {
              <div class="import-success">{{ importSuccess() }}</div>
            }

            @if (importPreview()) {
              <div class="import-summary">
                <div><strong>{{ importPreview()!.totalRows }}</strong><span>Total rows</span></div>
                <div><strong class="valid-text">{{ importPreview()!.validRows }}</strong><span>Valid</span></div>
                <div><strong class="invalid-text">{{ importPreview()!.invalidRows }}</strong><span>Invalid</span></div>
              </div>
              <div class="import-table-wrap">
                <table class="import-table">
                  <thead><tr><th>Row</th><th>Asset ID</th><th>Serial Number</th><th>Validation</th><th>Errors</th></tr></thead>
                  <tbody>
                    @for (row of importPreview()!.rows; track row.rowNumber) {
                      <tr>
                        <td>{{ row.rowNumber }}</td>
                        <td>{{ row.assetId }}</td>
                        <td>{{ row.serialNumber }}</td>
                        <td><span [class.valid-text]="row.isValid" [class.invalid-text]="!row.isValid">{{ row.isValid ? 'Valid' : 'Invalid' }}</span></td>
                        <td>{{ row.errors.join('; ') || '—' }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              @if (importPreview()!.invalidRows > 0) {
                <p class="hint invalid-text">Import is blocked until every row is valid. Correct the CSV and preview it again.</p>
              }
            }

            <div class="modal-actions">
              <button type="button" class="btn btn-secondary" (click)="closeImportModal()">Cancel</button>
              <button type="button" class="btn btn-secondary" (click)="previewImport()" [disabled]="!selectedImportFile || isPreviewing() || isImporting()">
                {{ isPreviewing() ? 'Checking...' : 'Preview CSV' }}
              </button>
              <button type="button" class="btn btn-primary" (click)="confirmImport()" [disabled]="!canConfirmImport() || isImporting() || isPreviewing()">
                {{ isImporting() ? 'Importing...' : 'Confirm Import' }}
              </button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .assets-page { padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    .page-header { display: flex; justify-content: space-between; align-items: center; gap: 1rem; margin-bottom: 1.5rem; }
    .header-actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .import-modal { width: min(950px, 95vw); max-height: 90vh; overflow-y: auto; }
    .import-summary { display: grid; grid-template-columns: repeat(3, 1fr); gap: 0.75rem; margin: 1rem 0; }
    .import-summary > div { display: flex; flex-direction: column; padding: 0.75rem; border: 1px solid var(--border); border-radius: var(--radius); }
    .import-summary strong { font-size: 1.25rem; }
    .import-summary span { color: var(--text-muted); font-size: 0.8rem; }
    .import-table-wrap { max-height: 320px; overflow: auto; border: 1px solid var(--border); border-radius: var(--radius); }
    .import-table { width: 100%; border-collapse: collapse; font-size: 0.82rem; }
    .import-table th, .import-table td { padding: 0.55rem; text-align: left; border-bottom: 1px solid var(--border); }
    .import-table th { position: sticky; top: 0; background: var(--surface, #fff); }
    .valid-text { color: #15803d; }
    .invalid-text { color: #b91c1c; }
    .import-error { padding: 0.7rem; margin: 0.75rem 0; border-radius: var(--radius); background: #fee2e2; color: #991b1b; }
    .import-success { padding: 0.7rem; margin: 0.75rem 0; border-radius: var(--radius); background: #dcfce7; color: #166534; }
    @media (max-width: 700px) { .page-header { align-items: flex-start; flex-direction: column; } .filter-bar { flex-direction: column; align-items: stretch; } .filter-select { width: 100%; } }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .filter-bar { display: flex; gap: 1rem; align-items: center; }
    .search-input { flex: 1; }
    .filter-select { width: 180px; }
    .mb-3 { margin-bottom: 1rem; }
    .mt-1 { margin-top: 0.25rem; }
    .py-4 { padding: 1.5rem 0; }
    .text-muted { color: var(--text-muted); }
    .action-buttons { display: flex; gap: 0.35rem; }
    .view-button { display: inline-flex; align-items: center; justify-content: center; min-width: 2rem; text-decoration: none; }
    .return-report { display: grid; gap: 0.4rem; margin: 1rem 0; padding: 1rem; background: #f8fafc; border-radius: var(--radius); }
    .return-report p { margin: 0; white-space: pre-wrap; }
    .form-group { margin-bottom: 1rem; display: flex; flex-direction: column; }
    .form-group label { font-size: 0.85rem; font-weight: 600; margin-bottom: 0.25rem; }
    .hint { font-size: 0.75rem; color: var(--text-muted); margin-top: 0.2rem; }
    .grid-2 { display: grid; grid-template-columns: 1fr 1fr; gap: 1rem; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 1.5rem; }
    .history-list { display: flex; flex-direction: column; gap: 0.75rem; max-height: 400px; overflow-y: auto; }
    .history-item { padding: 0.75rem; border: 1px solid var(--border); border-radius: var(--radius); }
    .history-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 0.25rem; }
    .history-remarks { font-size: 0.85rem; color: #475569; }
  `]
})
export class AssetsComponent implements OnDestroy, OnInit {
  assets = signal<AssetDto[]>([]);
  employees = signal<EmployeeDto[]>([]);
  searchTerm = '';
  statusFilter: number | null = null;

  showImportModal = signal<boolean>(false);
  importPreview = signal<AssetImportPreview | null>(null);
  importError = signal<string>('');
  importSuccess = signal<string>('');
  isPreviewing = signal<boolean>(false);
  isImporting = signal<boolean>(false);
  selectedImportFile: File | null = null;

  showCreateModal = signal<boolean>(false);
  previewHostname = signal<string>('ASSET-NODE');
  selectedAssetForAssign = signal<AssetDto | null>(null);
  selectedAssetForReturn = signal<AssetDto | null>(null);
  historyAsset = signal<AssetDto | null>(null);
  histories = signal<AssetAssignmentHistoryDto[]>([]);
  editingAsset = signal<AssetDto | null>(null);

  selectedEmployeeId = '';
  assignmentRemarks = '';
  returnRemarks = '';
  private assetUpdatesSubscription?: Subscription;

  newAsset: CreateAssetDto = {
    assetId: '',
    assetType: 'Laptop',
    manufacturer: '',
    model: '',
    serialNumber: '',
    condition: 1,
    status: 1
  };

  constructor(
    private assetService: AssetService,
    private empService: EmployeeService,
    private signalR: SignalRService,
    private auth: AuthService
  ) {}

  ngOnInit(): void {
    this.loadAssets();
    this.empService.getEmployees().subscribe(res => this.employees.set(res.data));
    this.assetUpdatesSubscription = this.signalR.assetUpdates$.subscribe(() => this.loadAssets());

    const token = this.auth.getToken();
    if (token) {
      this.signalR.startConnection(token);
    }
  }

  ngOnDestroy(): void {
    this.assetUpdatesSubscription?.unsubscribe();
  }

  loadAssets(): void {
    this.assetService.getAssets(this.searchTerm, this.statusFilter ?? undefined).subscribe(res => {
      this.assets.set(res.data);
    });
  }


  getStatusLabel(status: number): string {
    const labels: Record<number, string> = {
      1: 'In Stock', 2: 'Assigned', 3: 'Maintenance',
      4: 'Retired', 5: 'Lost', 6: 'Disposed'
    };
    return labels[status] ?? 'Unknown';
  }

  getConditionLabel(condition?: number): string {
    const labels: Record<number, string> = { 1: 'New', 2: 'Good', 3: 'Fair', 4: 'Poor', 5: 'Damaged' };
    return condition == null ? 'Not specified' : labels[condition] ?? 'Unknown';
  }

  openImportModal(): void {
    this.selectedImportFile = null;
    this.importPreview.set(null);
    this.importError.set('');
    this.importSuccess.set('');
    this.showImportModal.set(true);
  }

  closeImportModal(): void {
    if (this.isImporting()) return;
    this.showImportModal.set(false);
    this.selectedImportFile = null;
    this.importPreview.set(null);
    this.importError.set('');
    this.importSuccess.set('');
  }

  onImportFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    this.selectedImportFile = file;
    this.importPreview.set(null);
    this.importError.set('');
    this.importSuccess.set('');

    if (file && !file.name.toLowerCase().endsWith('.csv')) {
      this.selectedImportFile = null;
      this.importError.set('Please select a .csv file.');
      input.value = '';
    } else if (file && file.size > 5 * 1024 * 1024) {
      this.selectedImportFile = null;
      this.importError.set('File exceeds the 5 MB upload limit.');
      input.value = '';
    }
  }

  downloadImportTemplate(): void {
    this.assetService.downloadImportTemplate().subscribe({
      next: blob => this.saveBlob(blob, 'asset-import-template.csv'),
      error: err => alert(err.error?.message || 'Could not download the CSV template.')
    });
  }

  exportAssets(): void {
    this.assetService.exportAssets(this.searchTerm, this.statusFilter ?? undefined).subscribe({
      next: blob => {
        const stamp = new Date().toISOString().replace(/[:.]/g, '-');
        this.saveBlob(blob, `assets-export-${stamp}.csv`);
      },
      error: err => alert(err.error?.message || 'Asset export failed.')
    });
  }

  previewImport(): void {
    if (!this.selectedImportFile) return;
    this.isPreviewing.set(true);
    this.importError.set('');
    this.importSuccess.set('');
    this.assetService.previewAssetImport(this.selectedImportFile).subscribe({
      next: result => {
        this.importPreview.set(result);
        this.isPreviewing.set(false);
      },
      error: err => {
        this.isPreviewing.set(false);
        this.importPreview.set(null);
        this.importError.set(err.error?.message || 'CSV preview failed. Check the file and try again.');
      }
    });
  }

  canConfirmImport(): boolean {
    const preview = this.importPreview();
    return !!this.selectedImportFile && !!preview && preview.totalRows > 0 && preview.invalidRows === 0 && preview.validRows > 0;
  }

  confirmImport(): void {
    if (!this.selectedImportFile || !this.canConfirmImport()) return;
    this.isImporting.set(true);
    this.importError.set('');
    this.assetService.confirmAssetImport(this.selectedImportFile).subscribe({
      next: result => {
        this.isImporting.set(false);
        this.importSuccess.set(`${result.importedCount} asset(s) imported successfully.`);
        this.loadAssets();
        setTimeout(() => this.closeImportModal(), 1200);
      },
      error: err => {
        this.isImporting.set(false);
        this.importError.set(err.error?.message || 'Import failed. Preview the CSV again and check for duplicate assets.');
      }
    });
  }

  private saveBlob(blob: Blob, filename: string): void {
    const url = window.URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = filename;
    anchor.click();
    window.URL.revokeObjectURL(url);
  }

  formatFileSize(bytes: number): string {
    return bytes < 1024 * 1024
      ? `${(bytes / 1024).toFixed(1)} KB`
      : `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
  }

  openCreateModal(): void {
    this.editingAsset.set(null);
    this.newAsset = {
      assetId: '',
      assetType: 'Laptop',
      manufacturer: '',
      model: '',
      serialNumber: '',
      condition: 1,
      status: 1
    };
    this.previewHostname.set('ASSET-NODE');
    this.showCreateModal.set(true);
  }

  openEditModal(asset: AssetDto): void {
    this.editingAsset.set(asset);
    this.newAsset = {
      assetId: asset.assetId,
      assetType: asset.assetType,
      manufacturer: asset.manufacturer,
      model: asset.model,
      serialNumber: asset.serialNumber,
      condition: asset.condition,
      status: asset.status,
      purchaseDate: asset.purchaseDate?.slice(0, 10),
      warrantyExpiry: asset.warrantyExpiry?.slice(0, 10),
      remarks: asset.remarks,
      assetSubType: asset.assetSubType,
      configurationSpecification: asset.configurationSpecification,
      location: asset.location,
      rackPosition: asset.rackPosition,
      macAddress: asset.macAddress,
      ipAddress: asset.ipAddress,
      firmwareVersion: asset.firmwareVersion,
      softwareVersion: asset.softwareVersion,
      capacity: asset.capacity,
      powerRating: asset.powerRating,
      partNumber: asset.partNumber,
      vendor: asset.vendor,
      purchaseOrderNumber: asset.purchaseOrderNumber,
      purchaseCost: asset.purchaseCost,
      currency: asset.currency
    };
    this.onTagInput();
    this.showCreateModal.set(true);
  }

  closeAssetForm(): void {
    this.showCreateModal.set(false);
    this.editingAsset.set(null);
  }

  onTagInput(): void {
    const raw = this.newAsset.assetId;
    if (!raw) {
      this.previewHostname.set('ASSET-NODE');
      return;
    }
    const normalized = raw.replace(/[/\\_\s\.]+/g, '-').replace(/[^A-Za-z0-9\-]/g, '').replace(/^-+|-+$/g, '').toUpperCase();
    this.previewHostname.set(normalized || 'ASSET-NODE');
  }

  onCreateAsset(): void {
    if (!this.newAsset.assetId || !this.newAsset.manufacturer) return;
    const editing = this.editingAsset();
    if (editing) {
      const { assetId: _assetId, employeeId: _employeeId, projectId: _projectId, ...update } = this.newAsset;
      this.assetService.updateAsset(editing.id, update).subscribe({
        next: result => {
          this.closeAssetForm();
          alert(result.message);
          this.loadAssets();
        },
        error: err => alert(err.error?.message || 'Could not submit asset edit request.')
      });
      return;
    }

    this.assetService.createAsset(this.newAsset).subscribe({
      next: () => {
        this.showCreateModal.set(false);
        this.loadAssets();
      },
      error: err => alert(err.error?.message || 'Failed to create asset.')
    });
  }

  requestDeleteAsset(asset: AssetDto): void {
    if (!confirm(`Send a delete request for asset ${asset.assetId} to the Platform Admin?`)) return;
    this.assetService.deleteAsset(asset.id).subscribe({
      next: result => alert(result.message),
      error: err => alert(err.error?.message || 'Could not submit asset delete request.')
    });
  }

  openAssignModal(a: AssetDto): void {
    this.selectedAssetForAssign.set(a);
    this.selectedEmployeeId = '';
    this.assignmentRemarks = '';
  }

  confirmAssign(): void {
    const a = this.selectedAssetForAssign();
    if (!a || !this.selectedEmployeeId) return;

    this.assetService.assignAsset(a.id, this.selectedEmployeeId, this.assignmentRemarks).subscribe({
      next: () => {
        this.selectedAssetForAssign.set(null);
        this.loadAssets();
      },
      error: err => alert(err.error?.message || 'Assignment failed.')
    });
  }

  openReturnModal(a: AssetDto): void {
    this.selectedAssetForReturn.set(a);
    this.returnRemarks = '';
  }

  confirmReturn(): void {
    const a = this.selectedAssetForReturn();
    if (!a) return;

    this.assetService.returnAsset(a.id, this.returnRemarks).subscribe({
      next: () => {
        this.selectedAssetForReturn.set(null);
        this.loadAssets();
      },
      error: err => alert(err.error?.message || 'Return failed.')
    });
  }

  requestReturnReport(a: AssetDto): void {
    this.assetService.requestAssetReturnReport(a.id).subscribe({
      next: result => alert(result.message),
      error: err => alert(err.error?.message || 'Could not email the return report form.')
    });
  }

  viewHistory(a: AssetDto): void {
    this.historyAsset.set(a);
    this.assetService.getAssetHistory(a.id).subscribe(data => this.histories.set(data));
  }
}
