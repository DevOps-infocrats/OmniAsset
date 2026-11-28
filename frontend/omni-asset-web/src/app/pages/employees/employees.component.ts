import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { EmployeeService } from '../../services/api.services';
import { EmployeeDto, CreateEmployeeDto, UpdateEmployeeDto, EmployeeCsvImportResult } from '../../models/models';

@Component({
  selector: 'app-employees',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="employees-page">
      <div class="page-header">
        <div>
          <h2>Employee Directory</h2>
          <p class="subtitle">Employee profile, organization and employment information</p>
        </div>
        <div class="header-actions">
          <button class="btn btn-secondary" (click)="downloadCsvTemplate()">Download Template</button>
          <button class="btn btn-secondary" (click)="exportCsv()">↓ Export CSV</button>
          <button class="btn btn-secondary" (click)="showImportModal.set(true)">↑ Import CSV</button>
          <button class="btn btn-primary" (click)="showCreateModal.set(true)">+ Add Employee</button>
        </div>
      </div>

      <div class="card mb-3">
        <input type="text" [(ngModel)]="searchTerm" (ngModelChange)="loadEmployees()" placeholder="Search employee code, name, or work email..." class="search-input" />
      </div>

      <div class="card">
        <div class="table-container">
          <table>
            <thead>
              <tr>
                <th>Emp Code</th>
                <th>Full Name</th>
                <th>Work Email</th>
                <th>Designation</th>
                <th>Department</th>
                <th>Assigned Hardware</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (e of employees(); track e.id) {
                <tr>
                  <td><code>{{ e.employeeCode }}</code></td>
                  <td><strong>{{ e.fullName }}</strong></td>
                  <td>{{ e.officialEmail }}</td>
                  <td>{{ e.designation || '—' }}</td>
                  <td>{{ e.departmentName || '—' }}</td>
                  <td>
                    <span class="badge" [class.badge-primary]="e.assignedAssetsCount > 0" [class.badge-neutral]="e.assignedAssetsCount === 0">
                      {{ e.assignedAssetsCount }} {{ e.assignedAssetsCount === 1 ? 'Asset' : 'Assets' }}
                    </span>
                  </td>
                  <td>
                    <span class="badge" [class.badge-success]="e.status === 1" [class.badge-neutral]="e.status !== 1">
                      {{ e.employmentStatusText || (e.status === 1 ? 'Active' : 'Inactive') }}
                    </span>
                  </td>
                  <td>
                    <a class="btn btn-secondary btn-sm view-button" [routerLink]="['/employees', e.id]" [attr.aria-label]="'View details for ' + e.fullName" title="View employee details">
                      <span aria-hidden="true">👁</span>
                    </a>
                    <button class="btn btn-secondary btn-sm" type="button" (click)="openEditEmployee(e)">Edit</button>
                    <button class="btn btn-outline-danger btn-sm" type="button" (click)="requestDeleteEmployee(e)">Delete</button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="8" class="text-center text-muted py-4">No employees registered yet.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      @if (showCreateModal()) {
        <div class="modal-backdrop">
          <div class="modal-card employee-modal">
            <h3>{{ editingEmployee ? 'Request Employee Edit' : 'Add New Employee' }}</h3>
            <p class="subtitle mb-3">
              {{ editingEmployee ? 'Your proposed changes will be sent to the Platform Admin for approval.' : 'Enter employee information. Employee Code, First name and Work email are required.' }}
            </p>

            <form (ngSubmit)="onCreateEmployee()">
              <section class="form-section">
                <h4>Identity</h4>
                <div class="grid-2">
                  @if (editingEmployee) {
                    <div class="form-group">
                      <label>Full name</label>
                      <input type="text" [(ngModel)]="newEmp.fullName" name="editFullName" required />
                    </div>
                  }
                  <div class="form-group">
                    <label>Prefix</label>
                    <input type="text" [(ngModel)]="newEmp.prefix" name="prefix" />
                  </div>
                  <div class="form-group">
                    <label>Employee Code</label>
                    <input type="text" [(ngModel)]="newEmp.employeeCode" name="employeeCode" required />
                  </div>
                  <div class="form-group">
                    <label>First name</label>
                    <input type="text" [(ngModel)]="newEmp.firstName" name="firstName" required />
                  </div>
                  <div class="form-group">
                    <label>Middle name</label>
                    <input type="text" [(ngModel)]="newEmp.middleName" name="middleName" />
                  </div>
                  <div class="form-group">
                    <label>Last name</label>
                    <input type="text" [(ngModel)]="newEmp.lastName" name="lastName" />
                  </div>
                  <div class="form-group">
                    <label>Biometric Id</label>
                    <input type="text" [(ngModel)]="newEmp.biometricId" name="biometricId" />
                  </div>
                </div>
              </section>

              <section class="form-section">
                <h4>Personal and contact information</h4>
                <div class="grid-2">
                  <div class="form-group">
                    <label>Date of birth</label>
                    <input type="date" [(ngModel)]="newEmp.dateOfBirth" name="dateOfBirth" />
                  </div>
                  <div class="form-group">
                    <label>Gender</label>
                    <input type="text" [(ngModel)]="newEmp.gender" name="gender" />
                  </div>
                  <div class="form-group">
                    <label>Blood group</label>
                    <input type="text" [(ngModel)]="newEmp.bloodGroup" name="bloodGroup" />
                  </div>
                  <div class="form-group">
                    <label>Nationality</label>
                    <input type="text" [(ngModel)]="newEmp.nationality" name="nationality" />
                  </div>
                  <div class="form-group">
                    <label>Work email</label>
                    <input type="email" [(ngModel)]="newEmp.officialEmail" name="officialEmail" required
                      [readonly]="editingEmployee && editingEmployee.officialEmail.includes('*')" />
                  </div>
                  <div class="form-group">
                    <label>ISDcode</label>
                    <input type="text" [(ngModel)]="newEmp.isdCode" name="isdCode" placeholder="+91" />
                  </div>
                  <div class="form-group">
                    <label>Mobile number</label>
                    <input type="tel" [(ngModel)]="newEmp.phoneNumber" name="phoneNumber" />
                  </div>
                </div>
              </section>

              <section class="form-section">
                <h4>Organization and role</h4>
                <div class="grid-2">
                  <div class="form-group"><label>Company</label><input type="text" [(ngModel)]="newEmp.company" name="company" /></div>
                  <div class="form-group"><label>Business Unit</label><input type="text" [(ngModel)]="newEmp.businessUnit" name="businessUnit" /></div>
                  <div class="form-group"><label>Department</label><input type="text" [(ngModel)]="newEmp.departmentName" name="departmentName" /></div>
                  <div class="form-group"><label>Sub department</label><input type="text" [(ngModel)]="newEmp.subDepartment" name="subDepartment" /></div>
                  <div class="form-group"><label>Designation</label><input type="text" [(ngModel)]="newEmp.designation" name="designation" /></div>
                  <div class="form-group"><label>Region</label><input type="text" [(ngModel)]="newEmp.region" name="region" /></div>
                  <div class="form-group"><label>Branch</label><input type="text" [(ngModel)]="newEmp.branch" name="branch" /></div>
                  <div class="form-group"><label>Sub branch</label><input type="text" [(ngModel)]="newEmp.subBranch" name="subBranch" /></div>
                  <div class="form-group"><label>Job Role</label><input type="text" [(ngModel)]="newEmp.jobRole" name="jobRole" /></div>
                  <div class="form-group"><label>Level</label><input type="text" [(ngModel)]="newEmp.level" name="level" /></div>
                  <div class="form-group"><label>Skill Type</label><input type="text" [(ngModel)]="newEmp.skillType" name="skillType" /></div>
                  <div class="form-group"><label>Reporting manager</label><input type="text" [(ngModel)]="newEmp.reportingManagerName" name="reportingManagerName" /></div>
                  <div class="form-group"><label>Functional manager</label><input type="text" [(ngModel)]="newEmp.functionalManagerName" name="functionalManagerName" /></div>
                </div>
              </section>

              <section class="form-section">
                <h4>Employment and dates</h4>
                <div class="grid-2">
                  <div class="form-group"><label>Date of joining</label><input type="date" [(ngModel)]="newEmp.dateOfJoining" name="dateOfJoining" /></div>
                  <div class="form-group"><label>Employment type</label><input type="text" [(ngModel)]="newEmp.employmentType" name="employmentType" /></div>
                  <div class="form-group"><label>Employment status</label><input type="text" [(ngModel)]="newEmp.employmentStatusText" name="employmentStatusText" /></div>
                  <div class="form-group"><label>Date of Leaving</label><input type="date" [(ngModel)]="newEmp.dateOfLeaving" name="dateOfLeaving" /></div>
                  <div class="form-group"><label>Date of Resignation</label><input type="date" [(ngModel)]="newEmp.dateOfResignation" name="dateOfResignation" /></div>
                  <div class="form-group"><label>Date of settlement</label><input type="date" [(ngModel)]="newEmp.dateOfSettlement" name="dateOfSettlement" /></div>
                  <div class="form-group"><label>Date of Confirmation</label><input type="date" [(ngModel)]="newEmp.dateOfConfirmation" name="dateOfConfirmation" /></div>
                </div>
              </section>

              <section class="form-section">
                <h4>Other status and separation</h4>
                <div class="grid-2">
                  <div class="form-group"><label>Employee Other Status Id</label><input type="text" [(ngModel)]="newEmp.employeeOtherStatusId" name="employeeOtherStatusId" /></div>
                  <div class="form-group"><label>Other Status Date</label><input type="date" [(ngModel)]="newEmp.otherStatusDate" name="otherStatusDate" /></div>
                  <div class="form-group full-width"><label>Other Status Remarks</label><textarea [(ngModel)]="newEmp.otherStatusRemarks" name="otherStatusRemarks" rows="2"></textarea></div>
                  <div class="form-group"><label>Employee separation reason</label><input type="text" [(ngModel)]="newEmp.employeeSeparationReason" name="employeeSeparationReason" /></div>
                  <div class="form-group"><label>Organization separation reason</label><input type="text" [(ngModel)]="newEmp.organizationSeparationReason" name="organizationSeparationReason" /></div>
                  <div class="form-group"><label>Settlement separation reason</label><input type="text" [(ngModel)]="newEmp.settlementSeparationReason" name="settlementSeparationReason" /></div>
                </div>
              </section>

              <section class="form-section">
                <h4>Position and blacklist information</h4>
                <div class="grid-2">
                  <div class="form-group"><label>Unique position code</label><input type="text" [(ngModel)]="newEmp.uniquePositionCode" name="uniquePositionCode" /></div>
                  <div class="form-group"><label>Original unique position code</label><input type="text" [(ngModel)]="newEmp.originalUniquePositionCode" name="originalUniquePositionCode" /></div>
                  <div class="form-group">
                    <label>Considered for future opening</label>
                    <select [(ngModel)]="newEmp.consideredForFutureOpening" name="consideredForFutureOpening">
                      <option [ngValue]="null">Not specified</option>
                      <option [ngValue]="true">Yes</option>
                      <option [ngValue]="false">No</option>
                    </select>
                  </div>
                  <div class="form-group"><label>Blacklist reason</label><input type="text" [(ngModel)]="newEmp.blacklistReason" name="blacklistReason" /></div>
                  <div class="form-group full-width"><label>Blacklist comments</label><textarea [(ngModel)]="newEmp.blacklistComments" name="blacklistComments" rows="2"></textarea></div>
                </div>
              </section>

              <div class="modal-actions">
                <button type="button" class="btn btn-secondary" (click)="closeEmployeeForm()">Cancel</button>
                <button type="submit" class="btn btn-primary">{{ editingEmployee ? 'Send Edit Request' : 'Save Employee' }}</button>
              </div>
            </form>
          </div>
        </div>
      }

      @if (showImportModal()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Import Employees via CSV</h3>
            <p class="subtitle mb-3">Download the template for all 44 HR fields, plus the app's Project and Office Location fields. Use YYYY-MM-DD for dates; quoted CSV values may contain commas.</p>
            <button type="button" class="btn btn-secondary mb-3" (click)="downloadCsvTemplate()">Download CSV Template</button>
            <input type="file" (change)="onFileSelected($event)" accept=".csv" class="mb-3" />

            @if (importResult(); as res) {
              <div class="card bg-light p-3 mb-3">
                <p><strong>Processed:</strong> {{ res.totalProcessed }}</p>
                <p class="text-success"><strong>Imported:</strong> {{ res.successCount }}</p>
                @if (res.failureCount > 0) {
                  <p class="text-danger"><strong>Errors ({{ res.failureCount }}):</strong></p>
                  <ul class="error-list">
                    @for (err of res.errors; track err) {
                      <li>{{ err }}</li>
                    }
                  </ul>
                }
              </div>
            }

            <div class="modal-actions">
              <button class="btn btn-secondary" (click)="showImportModal.set(false)">Close</button>
              <button class="btn btn-primary" (click)="uploadCsv()" [disabled]="!selectedFile || uploading()">
                {{ uploading() ? 'Uploading...' : 'Process Import' }}
              </button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .employees-page { padding: 1.5rem; max-width: 1400px; margin: 0 auto; }
    .page-header { display: flex; justify-content: space-between; align-items: center; gap: 1rem; margin-bottom: 1.5rem; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .header-actions { display: flex; gap: 0.5rem; flex-wrap: wrap; }
    .search-input { width: 100%; }
    .mb-3 { margin-bottom: 1rem; }
    .py-4 { padding: 1.5rem 0; }
    .text-muted { color: var(--text-muted); }
    .text-success { color: var(--success); }
    .text-danger { color: var(--danger); }
    .form-group { margin-bottom: 1rem; display: flex; flex-direction: column; min-width: 0; }
    .form-group label { font-size: 0.85rem; font-weight: 600; margin-bottom: 0.25rem; }
    .grid-2 { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0 1rem; }
    .form-section { border-top: 1px solid var(--border-color); margin-top: 1.25rem; padding-top: 1rem; }
    .form-section h4 { margin: 0 0 0.75rem; }
    .full-width { grid-column: 1 / -1; }
    .employee-modal { width: min(950px, calc(100vw - 2rem)); max-height: 90vh; overflow-y: auto; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 1.5rem; }
    .error-list { font-size: 0.8rem; color: var(--danger); margin-left: 1.25rem; max-height: 120px; overflow-y: auto; }
    .view-button { display: inline-flex; align-items: center; justify-content: center; text-decoration: none; }
    @media (max-width: 760px) {
      .page-header { align-items: flex-start; flex-direction: column; }
      .grid-2 { grid-template-columns: 1fr; }
      .full-width { grid-column: auto; }
    }
  `]
})
export class EmployeesComponent implements OnInit {
  employees = signal<EmployeeDto[]>([]);
  searchTerm = '';
  showCreateModal = signal<boolean>(false);
  showImportModal = signal<boolean>(false);
  selectedFile: File | null = null;
  uploading = signal<boolean>(false);
  importResult = signal<EmployeeCsvImportResult | null>(null);

  newEmp: CreateEmployeeDto = this.createEmptyEmployee();
  editingEmployee: EmployeeDto | null = null;

  constructor(private empService: EmployeeService) {}

  ngOnInit(): void {
    this.loadEmployees();
  }

  loadEmployees(): void {
    this.empService.getEmployees(this.searchTerm).subscribe({
      next: res => this.employees.set(res.data),
      error: err => alert(err.error?.message || 'Failed to load employees.')
    });
  }

  onCreateEmployee(): void {
    if (!this.newEmp.employeeCode.trim() || !this.newEmp.officialEmail.trim()) return;
    if (!this.editingEmployee && !this.newEmp.firstName?.trim()) return;

    const fullName = [
      this.newEmp.prefix,
      this.newEmp.firstName,
      this.newEmp.middleName,
      this.newEmp.lastName
    ].filter(value => !!value?.trim()).map(value => value!.trim()).join(' ');
    const employeeNameChanged = !!this.editingEmployee && (
      this.newEmp.prefix !== this.editingEmployee.prefix
      || this.newEmp.firstName !== this.editingEmployee.firstName
      || this.newEmp.middleName !== this.editingEmployee.middleName
      || this.newEmp.lastName !== this.editingEmployee.lastName
    );
    const resolvedFullName = this.editingEmployee
      ? (employeeNameChanged && fullName ? fullName : this.newEmp.fullName.trim() || fullName)
      : fullName;

    const officeLocation = [this.newEmp.branch, this.newEmp.subBranch]
      .filter(value => !!value?.trim()).map(value => value!.trim()).join(' / ') || 'HQ';

    if (this.editingEmployee) {
      const emailIsMasked = this.editingEmployee.officialEmail.includes('*');
      const phoneIsMasked = !!this.editingEmployee.phoneNumber?.includes('*');
      const payload: UpdateEmployeeDto = {
        ...this.newEmp,
        fullName: resolvedFullName,
        officialEmail: emailIsMasked ? undefined : this.newEmp.officialEmail,
        phoneNumber: phoneIsMasked ? undefined : this.newEmp.phoneNumber?.trim() || '',
        departmentId: this.newEmp.departmentId ?? null,
        projectId: this.newEmp.projectId ?? null,
        officeLocation,
        status: this.getEmploymentStatus(this.newEmp.employmentStatusText, this.editingEmployee.status),
        dateOfBirth: this.newEmp.dateOfBirth || undefined,
        dateOfJoining: this.newEmp.dateOfJoining || undefined,
        dateOfLeaving: this.newEmp.dateOfLeaving || undefined,
        dateOfResignation: this.newEmp.dateOfResignation || undefined,
        dateOfSettlement: this.newEmp.dateOfSettlement || undefined,
        dateOfConfirmation: this.newEmp.dateOfConfirmation || undefined,
        otherStatusDate: this.newEmp.otherStatusDate || undefined
      };
      this.empService.updateEmployee(this.editingEmployee.id, payload).subscribe({
        next: result => {
          this.closeEmployeeForm();
          this.loadEmployees();
          alert(result.message);
        },
        error: err => alert(err.error?.message || 'Could not submit employee edit request.')
      });
      return;
    }

    const payload: CreateEmployeeDto = {
      ...this.newEmp,
      fullName: resolvedFullName,
      officeLocation,
      phoneNumber: this.newEmp.phoneNumber?.trim() || null,
      dateOfBirth: this.newEmp.dateOfBirth || null,
      dateOfJoining: this.newEmp.dateOfJoining || null,
      dateOfLeaving: this.newEmp.dateOfLeaving || null,
      dateOfResignation: this.newEmp.dateOfResignation || null,
      dateOfSettlement: this.newEmp.dateOfSettlement || null,
      dateOfConfirmation: this.newEmp.dateOfConfirmation || null,
      otherStatusDate: this.newEmp.otherStatusDate || null
    };

    this.empService.createEmployee(payload).subscribe({
      next: () => {
        this.showCreateModal.set(false);
        this.newEmp = this.createEmptyEmployee();
        this.loadEmployees();
      },
      error: err => alert(err.error?.message || 'Failed to create employee.')
    });
  }

  openEditEmployee(employee: EmployeeDto): void {
    this.editingEmployee = employee;
    this.newEmp = {
      employeeCode: employee.employeeCode,
      fullName: employee.fullName,
      officialEmail: employee.officialEmail,
      designation: employee.designation,
      departmentId: employee.departmentId,
      projectId: employee.projectId,
      officeLocation: employee.officeLocation,
      phoneNumber: employee.phoneNumber?.includes('*') ? undefined : employee.phoneNumber,
      prefix: employee.prefix ?? undefined,
      firstName: employee.firstName ?? undefined,
      middleName: employee.middleName ?? undefined,
      lastName: employee.lastName ?? undefined,
      biometricId: employee.biometricId ?? undefined,
      dateOfBirth: employee.dateOfBirth?.slice(0, 10) ?? undefined,
      gender: employee.gender ?? undefined,
      bloodGroup: employee.bloodGroup ?? undefined,
      nationality: employee.nationality ?? undefined,
      dateOfJoining: employee.dateOfJoining?.slice(0, 10) ?? undefined,
      employmentType: employee.employmentType ?? undefined,
      employmentStatusText: employee.employmentStatusText ?? 'Active',
      company: employee.company ?? undefined,
      businessUnit: employee.businessUnit ?? undefined,
      departmentName: employee.departmentName ?? undefined,
      subDepartment: employee.subDepartment ?? undefined,
      region: employee.region ?? undefined,
      branch: employee.branch ?? undefined,
      subBranch: employee.subBranch ?? undefined,
      jobRole: employee.jobRole ?? undefined,
      level: employee.level ?? undefined,
      skillType: employee.skillType ?? undefined,
      reportingManagerName: employee.reportingManagerName ?? undefined,
      functionalManagerName: employee.functionalManagerName ?? undefined,
      dateOfLeaving: employee.dateOfLeaving?.slice(0, 10) ?? undefined,
      dateOfResignation: employee.dateOfResignation?.slice(0, 10) ?? undefined,
      dateOfSettlement: employee.dateOfSettlement?.slice(0, 10) ?? undefined,
      dateOfConfirmation: employee.dateOfConfirmation?.slice(0, 10) ?? undefined,
      employeeOtherStatusId: employee.employeeOtherStatusId ?? undefined,
      otherStatusDate: employee.otherStatusDate?.slice(0, 10) ?? undefined,
      otherStatusRemarks: employee.otherStatusRemarks ?? undefined,
      isdCode: employee.isdCode ?? undefined,
      employeeSeparationReason: employee.employeeSeparationReason ?? undefined,
      organizationSeparationReason: employee.organizationSeparationReason ?? undefined,
      settlementSeparationReason: employee.settlementSeparationReason ?? undefined,
      uniquePositionCode: employee.uniquePositionCode ?? undefined,
      originalUniquePositionCode: employee.originalUniquePositionCode ?? undefined,
      consideredForFutureOpening: employee.consideredForFutureOpening,
      blacklistReason: employee.blacklistReason ?? undefined,
      blacklistComments: employee.blacklistComments ?? undefined
    };
    this.showCreateModal.set(true);
  }

  requestDeleteEmployee(employee: EmployeeDto): void {
    if (!confirm(`Send a delete request for ${employee.fullName} to the Platform Admin?`)) return;
    this.empService.deleteEmployee(employee.id).subscribe({
      next: result => alert(result.message),
      error: err => alert(err.error?.message || 'Could not submit employee delete request.')
    });
  }

  closeEmployeeForm(): void {
    this.showCreateModal.set(false);
    this.editingEmployee = null;
    this.newEmp = this.createEmptyEmployee();
  }

  private getEmploymentStatus(statusText?: string, fallback = 1): number {
    const normalized = statusText?.trim().toLowerCase();
    const statuses: Record<string, number> = {
      active: 1,
      'on leave': 2,
      onleave: 2,
      resigned: 3,
      terminated: 4
    };
    return normalized && statuses[normalized] ? statuses[normalized] : fallback;
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedFile = input.files?.[0] ?? null;
    this.importResult.set(null);
  }

  uploadCsv(): void {
    if (!this.selectedFile) return;
    this.uploading.set(true);
    this.empService.importCsv(this.selectedFile).subscribe({
      next: result => {
        this.uploading.set(false);
        this.importResult.set(result);
        this.loadEmployees();
      },
      error: err => {
        this.uploading.set(false);
        alert(err.error?.message || 'CSV upload failed.');
      }
    });
  }

  exportCsv(): void {
    this.empService.exportCsv().subscribe({
      next: blob => this.saveFile(blob, 'employees.csv'),
      error: err => alert(err.error?.message || 'Employee CSV export failed.')
    });
  }

  downloadCsvTemplate(): void {
    this.empService.downloadCsvTemplate().subscribe({
      next: blob => this.saveFile(blob, 'employee_import_template.csv'),
      error: err => alert(err.error?.message || 'Employee CSV template download failed.')
    });
  }

  private saveFile(blob: Blob, fileName: string): void {
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    link.click();
    URL.revokeObjectURL(url);
  }

  private createEmptyEmployee(): CreateEmployeeDto {
    return {
      employeeCode: '',
      fullName: '',
      officialEmail: '',
      designation: '',
      officeLocation: 'HQ',
      prefix: '',
      firstName: '',
      middleName: '',
      lastName: '',
      biometricId: '',
      dateOfBirth: '',
      gender: '',
      bloodGroup: '',
      nationality: '',
      dateOfJoining: '',
      employmentType: '',
      employmentStatusText: 'Active',
      company: '',
      businessUnit: '',
      departmentName: '',
      subDepartment: '',
      region: '',
      branch: '',
      subBranch: '',
      jobRole: '',
      level: '',
      skillType: '',
      reportingManagerName: '',
      functionalManagerName: '',
      dateOfLeaving: '',
      dateOfResignation: '',
      dateOfSettlement: '',
      dateOfConfirmation: '',
      employeeOtherStatusId: '',
      otherStatusDate: '',
      otherStatusRemarks: '',
      isdCode: '',
      employeeSeparationReason: '',
      organizationSeparationReason: '',
      settlementSeparationReason: '',
      uniquePositionCode: '',
      originalUniquePositionCode: '',
      consideredForFutureOpening: null,
      blacklistReason: '',
      blacklistComments: ''
    };
  }
}
