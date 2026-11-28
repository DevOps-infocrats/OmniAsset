import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EmployeeService } from '../../services/api.services';
import { EmployeeDto } from '../../models/models';

interface EmployeeDetailField {
  label: string;
  value: string;
}

interface EmployeeDetailSection {
  title: string;
  fields: EmployeeDetailField[];
}

@Component({
  selector: 'app-employee-detail',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <div class="employee-detail-page">
      <a routerLink="/employees" class="back-link">← Back to employees</a>

      @if (loading()) {
        <div class="card state-card">Loading employee details...</div>
      } @else if (error()) {
        <div class="card state-card error">{{ error() }}</div>
      } @else if (employee(); as item) {
        <header class="detail-header">
          <div>
            <p class="eyebrow">Employee profile</p>
            <h1>{{ item.fullName }}</h1>
            <p class="subtitle">{{ item.employeeCode }} · {{ item.designation || 'No designation' }}</p>
          </div>
          <span class="badge" [class.badge-success]="item.status === 1" [class.badge-neutral]="item.status !== 1">
            {{ item.employmentStatusText || getStatusLabel(item.status) }}
          </span>
        </header>

        @for (section of sections(); track section.title) {
          <section class="detail-section card">
            <h2>{{ section.title }}</h2>
            <div class="detail-grid">
              @for (field of section.fields; track field.label) {
                <div class="detail-field">
                  <span>{{ field.label }}</span>
                  <strong>{{ field.value }}</strong>
                </div>
              }
            </div>
          </section>
        }

        <section class="detail-section card">
          <h2>Asset assignments</h2>
          <div class="detail-grid">
            <div class="detail-field">
              <span>Assigned hardware</span>
              <strong>{{ item.assignedAssetsCount }}</strong>
            </div>
          </div>
        </section>
      }
    </div>
  `,
  styles: [`
    .employee-detail-page { max-width: 1100px; margin: 0 auto; padding: 1.5rem; }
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
    .detail-field strong { overflow-wrap: anywhere; white-space: pre-wrap; }
    .state-card { padding: 1.5rem; }
    .error { color: var(--danger); }
    @media (max-width: 640px) {
      .employee-detail-page { padding: 1rem; }
      .detail-grid { grid-template-columns: 1fr; }
      .detail-header { align-items: flex-start; }
    }
  `]
})
export class EmployeeDetailComponent implements OnInit {
  employee = signal<EmployeeDto | null>(null);
  sections = signal<EmployeeDetailSection[]>([]);
  loading = signal(true);
  error = signal('');

  constructor(private route: ActivatedRoute, private employeeService: EmployeeService) {}

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      this.error.set('Employee ID is missing.');
      this.loading.set(false);
      return;
    }

    this.employeeService.getEmployeeById(id).subscribe({
      next: item => {
        this.employee.set(item);
        this.sections.set(this.buildSections(item));
        this.loading.set(false);
      },
      error: err => {
        this.error.set(err.error?.message || 'Could not load employee details.');
        this.loading.set(false);
      }
    });
  }

  getStatusLabel(status: number): string {
    const labels: Record<number, string> = {
      1: 'Active',
      2: 'On Leave',
      3: 'Resigned',
      4: 'Terminated'
    };
    return labels[status] ?? 'Unknown';
  }

  private buildSections(employee: EmployeeDto): EmployeeDetailSection[] {
    const formatDate = (value?: string | null): string =>
      value ? value.slice(0, 10) : '—';
    const value = (item: string | number | boolean | null | undefined): string => {
      if (item === true) return 'Yes';
      if (item === false) return 'No';
      return item === null || item === undefined || item === '' ? '—' : String(item);
    };

    return [
      {
        title: 'Identity',
        fields: [
          { label: 'Prefix', value: value(employee.prefix) },
          { label: 'First name', value: value(employee.firstName) },
          { label: 'Middle name', value: value(employee.middleName) },
          { label: 'Last name', value: value(employee.lastName) },
          { label: 'Employee Code', value: value(employee.employeeCode) },
          { label: 'Biometric Id', value: value(employee.biometricId) }
        ]
      },
      {
        title: 'Personal and contact information',
        fields: [
          { label: 'Date of birth', value: formatDate(employee.dateOfBirth) },
          { label: 'Gender', value: value(employee.gender) },
          { label: 'Blood group', value: value(employee.bloodGroup) },
          { label: 'Nationality', value: value(employee.nationality) },
          { label: 'Work email', value: value(employee.officialEmail) },
          { label: 'ISDcode', value: value(employee.isdCode) },
          { label: 'Mobile number', value: value(employee.phoneNumber) }
        ]
      },
      {
        title: 'Organization and role',
        fields: [
          { label: 'Company', value: value(employee.company) },
          { label: 'Business Unit', value: value(employee.businessUnit) },
          { label: 'Department', value: value(employee.departmentName) },
          { label: 'Sub department', value: value(employee.subDepartment) },
          { label: 'Project', value: value(employee.projectName) },
          { label: 'Designation', value: value(employee.designation) },
          { label: 'Region', value: value(employee.region) },
          { label: 'Branch', value: value(employee.branch) },
          { label: 'Sub branch', value: value(employee.subBranch) },
          { label: 'Office Location', value: value(employee.officeLocation) },
          { label: 'Job Role', value: value(employee.jobRole) },
          { label: 'Level', value: value(employee.level) },
          { label: 'Skill Type', value: value(employee.skillType) },
          { label: 'Reporting manager', value: value(employee.reportingManagerName) },
          { label: 'Functional manager', value: value(employee.functionalManagerName) }
        ]
      },
      {
        title: 'Employment',
        fields: [
          { label: 'Date of joining', value: formatDate(employee.dateOfJoining) },
          { label: 'Employment type', value: value(employee.employmentType) },
          { label: 'Employment status', value: value(employee.employmentStatusText || this.getStatusLabel(employee.status)) },
          { label: 'Date of Leaving', value: formatDate(employee.dateOfLeaving) },
          { label: 'Date of Resignation', value: formatDate(employee.dateOfResignation) },
          { label: 'Date of settlement', value: formatDate(employee.dateOfSettlement) },
          { label: 'Date of Confirmation', value: formatDate(employee.dateOfConfirmation) }
        ]
      },
      {
        title: 'Other status and separation',
        fields: [
          { label: 'Employee Other Status Id', value: value(employee.employeeOtherStatusId) },
          { label: 'Other Status Date', value: formatDate(employee.otherStatusDate) },
          { label: 'Other Status Remarks', value: value(employee.otherStatusRemarks) },
          { label: 'Employee separation reason', value: value(employee.employeeSeparationReason) },
          { label: 'Organization separation reason', value: value(employee.organizationSeparationReason) },
          { label: 'Settlement separation reason', value: value(employee.settlementSeparationReason) }
        ]
      },
      {
        title: 'Position and future opening',
        fields: [
          { label: 'Unique position code', value: value(employee.uniquePositionCode) },
          { label: 'Original unique position code', value: value(employee.originalUniquePositionCode) },
          { label: 'Considered for future opening', value: value(employee.consideredForFutureOpening) }
        ]
      },
      {
        title: 'Blacklist',
        fields: [
          { label: 'Blacklist reason', value: value(employee.blacklistReason) },
          { label: 'Blacklist comments', value: value(employee.blacklistComments) }
        ]
      }
    ];
  }
}
