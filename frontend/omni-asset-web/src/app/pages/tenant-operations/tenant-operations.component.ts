import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  TenantWorkspaceService
} from '../../services/api.services';
import {
  AddTenantTeamMemberRequest,
  ChangeApprovalRequestDto,
  TenantUserDto
} from '../../models/models';

@Component({
  selector: 'app-tenant-operations',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="team-page">
      <header class="page-heading">
        <div>
          <span class="page-kicker">ORGANIZATION ADMINISTRATION</span>
          <h1>Team & approvals</h1>
          <p>Manage your IT team and review changes requested by Executive and Helpdesk users.</p>
        </div>
        <div class="manager-badge"><span aria-hidden="true">✓</span> IT Manager workspace</div>
      </header>

      @if (successMessage()) {
        <div class="notice notice-success" role="status">{{ successMessage() }}</div>
      }
      @if (errorMessage()) {
        <div class="notice notice-error" role="alert">{{ errorMessage() }}</div>
      }

      <div class="summary-row">
        <div class="summary-card">
          <span class="summary-icon team-icon">◎</span>
          <div><small>Active team members</small><strong>{{ members().length }}</strong></div>
        </div>
        <div class="summary-card">
          <span class="summary-icon approval-icon">⌛</span>
          <div><small>Awaiting your review</small><strong>{{ pendingRequests().length }}</strong></div>
        </div>
        <div class="summary-tip">
          <span class="tip-mark">i</span>
          <span>Executive and Helpdesk changes are only applied after your approval.</span>
        </div>
      </div>

      <div class="workspace-card">
        <div class="workspace-tabs" role="tablist" aria-label="Team administration">
          <button type="button" role="tab" [attr.aria-selected]="activeTab() === 'team'" [class.active]="activeTab() === 'team'" (click)="activeTab.set('team')">
            Team members <span class="tab-count">{{ members().length }}</span>
          </button>
          <button type="button" role="tab" [attr.aria-selected]="activeTab() === 'approvals'" [class.active]="activeTab() === 'approvals'" (click)="activeTab.set('approvals')">
            Change approvals <span class="tab-count" [class.count-pending]="pendingRequests().length > 0">{{ pendingRequests().length }}</span>
          </button>
        </div>

        @if (activeTab() === 'team') {
          <section class="team-content">
            <div class="content-heading">
              <div>
                <h2>Add an IT team member</h2>
                <p>Create an organization login for an IT Executive or Helpdesk user.</p>
              </div>
            </div>

            <form class="invite-form" (ngSubmit)="addMember()">
              <div class="form-field">
                <label for="memberName">Full name</label>
                <input id="memberName" type="text" [(ngModel)]="newMember.fullName" name="fullName" placeholder="e.g. Ananya Sharma" autocomplete="name" required />
              </div>
              <div class="form-field">
                <label for="memberEmail">Work email</label>
                <input id="memberEmail" type="email" [(ngModel)]="newMember.email" name="email" placeholder="name@company.com" autocomplete="email" required />
              </div>
              <div class="form-field">
                <label for="memberRole">Team role</label>
                <select id="memberRole" [(ngModel)]="newMember.role" name="role">
                  <option [ngValue]="8">IT Executive</option>
                  <option [ngValue]="3">Helpdesk</option>
                </select>
              </div>
              <div class="form-field">
                <label for="memberPassword">Initial password</label>
                <input id="memberPassword" type="password" [(ngModel)]="newMember.password" name="password" placeholder="Set a secure password" autocomplete="new-password" required />
              </div>
              <div class="form-actions">
                <button class="btn btn-primary" type="submit" [disabled]="saving()">
                  {{ saving() ? 'Adding member…' : 'Add team member' }}
                  <span aria-hidden="true">→</span>
                </button>
              </div>
            </form>

            <div class="list-heading">
              <div><h2>Organization team</h2><p>Accounts and assigned roles in this organization.</p></div>
              <button type="button" class="btn btn-secondary btn-sm" (click)="loadTeam()">Refresh list</button>
            </div>
            <div class="table-container">
              <table>
                <thead><tr><th>Team member</th><th>Role</th><th>Status</th><th>Joined</th></tr></thead>
                <tbody>
                  @for (member of members(); track member.id) {
                    <tr>
                      <td><div class="member-cell"><span class="member-avatar">{{ member.fullName.charAt(0).toUpperCase() }}</span><span><strong>{{ member.fullName }}</strong><small>{{ member.email }}</small></span></div></td>
                      <td><span class="role-pill" [class.role-manager]="member.role === 1 || member.role === 2">{{ roleLabel(member.role) }}</span></td>
                      <td><span class="status-pill" [class.status-active]="member.isActive">{{ member.isActive ? 'Active' : 'Inactive' }}</span></td>
                      <td>{{ member.joinedAtUtc | date:'mediumDate' }}</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="4" class="empty-row">No organization users found.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </section>
        } @else {
          <section class="approval-content">
            <div class="content-heading">
              <div>
                <h2>Requests awaiting your decision</h2>
                <p>Approving an edit or delete applies it immediately to the organization record.</p>
              </div>
              <button type="button" class="btn btn-secondary btn-sm" (click)="loadPendingRequests()">Refresh requests</button>
            </div>

            @for (request of pendingRequests(); track request.id) {
              <article class="request-card">
                <div class="request-main">
                  <div class="request-icon" [class.delete-request]="request.action === 'Delete'">{{ request.action === 'Delete' ? '−' : '✎' }}</div>
                  <div class="request-copy">
                    <div class="request-title">
                      <h3>{{ request.entityDisplayName }}</h3>
                      <span class="request-type">{{ request.action }} {{ request.entityType }}</span>
                    </div>
                    <p>Requested by <strong>{{ request.requestedByEmail }}</strong> · {{ request.requestedAtUtc | date:'medium' }}</p>
                    @if (request.action === 'Edit') {
                      <details>
                        <summary>Review proposed changes</summary>
                        <pre>{{ request.proposedChangesJson }}</pre>
                      </details>
                    }
                  </div>
                </div>
                <div class="request-actions">
                  <button type="button" class="btn btn-secondary btn-sm" [disabled]="reviewingId() === request.id" (click)="review(request, false)">Reject</button>
                  <button type="button" class="btn btn-primary btn-sm" [disabled]="reviewingId() === request.id" (click)="review(request, true)">
                    {{ reviewingId() === request.id ? 'Applying…' : 'Approve & apply' }}
                  </button>
                </div>
              </article>
            } @empty {
              <div class="empty-state">
                <span class="empty-icon">✓</span>
                <h3>You’re all caught up</h3>
                <p>New Executive and Helpdesk requests will appear here for your review.</p>
              </div>
            }
          </section>
        }
      </div>
    </div>
  `,
  styles: [`
    .team-page { width: min(100%, 1380px); margin: 0 auto; padding: 1.65rem clamp(1rem, 2.4vw, 2.25rem) 2.5rem; }
    .page-heading { display: flex; align-items: flex-end; justify-content: space-between; gap: 1rem; margin-bottom: 1.35rem; }
    .page-kicker { color: #7779dd; font-size: 0.62rem; font-weight: 800; letter-spacing: 0.14em; }
    .page-heading h1 { margin-top: 0.2rem; color: #1c2740; font-size: 1.75rem; font-weight: 760; letter-spacing: -0.055em; }
    .page-heading p, .content-heading p, .list-heading p { margin-top: 0.25rem; color: #8792a7; font-size: 0.78rem; }
    .manager-badge { display: inline-flex; align-items: center; gap: 0.45rem; padding: 0.48rem 0.72rem; border: 1px solid #e5e6fb; border-radius: 999px; color: #5a5cc8; background: #f5f5ff; font-size: 0.69rem; font-weight: 700; white-space: nowrap; }
    .summary-row { display: grid; grid-template-columns: minmax(150px, 0.75fr) minmax(150px, 0.75fr) minmax(260px, 1.5fr); gap: 0.75rem; margin-bottom: 1.25rem; }
    .summary-card, .summary-tip { display: flex; align-items: center; gap: 0.75rem; min-height: 76px; padding: 0.9rem 1rem; border: 1px solid var(--border); border-radius: 12px; background: white; box-shadow: var(--shadow-sm); }
    .summary-icon, .tip-mark { display: grid; width: 36px; height: 36px; flex: 0 0 36px; place-items: center; border-radius: 11px; color: #5b5ce2; background: #efefff; font-size: 1rem; font-weight: 750; }
    .approval-icon { color: #af7718; background: #fff4dc; }
    .summary-card div { display: flex; flex-direction: column; }
    .summary-card small { color: #8490a5; font-size: 0.66rem; }
    .summary-card strong { color: #202b42; font-size: 1.2rem; line-height: 1.25; }
    .summary-tip { color: #6d7890; background: linear-gradient(110deg, #fff, #f8f8ff); font-size: 0.72rem; line-height: 1.5; }
    .tip-mark { width: 24px; height: 24px; flex-basis: 24px; border-radius: 50%; color: #5c5ecb; font-size: 0.68rem; }
    .workspace-card { overflow: hidden; border: 1px solid var(--border); border-radius: 14px; background: white; box-shadow: var(--shadow-sm); }
    .workspace-tabs { display: flex; gap: 1.5rem; padding: 0 1.3rem; border-bottom: 1px solid #edf0f5; }
    .workspace-tabs button { position: relative; display: inline-flex; align-items: center; gap: 0.48rem; min-height: 54px; border: 0; color: #8490a5; background: transparent; font-size: 0.76rem; font-weight: 680; }
    .workspace-tabs button.active { color: #5052c5; }
    .workspace-tabs button.active::after { position: absolute; right: 0; bottom: -1px; left: 0; height: 2px; border-radius: 2px; background: #5b5ce2; content: ''; }
    .tab-count { min-width: 20px; padding: 0.1rem 0.35rem; border-radius: 999px; color: #758097; background: #f0f2f7; font-size: 0.62rem; text-align: center; }
    .tab-count.count-pending { color: #9c6915; background: #fff1d2; }
    .team-content, .approval-content { padding: 1.35rem; }
    .content-heading, .list-heading { display: flex; align-items: center; justify-content: space-between; gap: 1rem; margin-bottom: 1rem; }
    .content-heading h2, .list-heading h2 { color: #29354d; font-size: 0.93rem; font-weight: 720; }
    .content-heading p, .list-heading p { font-size: 0.7rem; }
    .invite-form { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 0.8rem; align-items: end; padding: 1rem; border: 1px solid #eceef5; border-radius: 11px; background: #fafbfe; }
    .form-field { display: flex; min-width: 0; flex-direction: column; gap: 0.35rem; }
    .form-field label { color: #566178; font-size: 0.68rem; font-weight: 680; }
    .form-field input, .form-field select { min-height: 39px; font-size: 0.74rem; }
    .form-actions { grid-column: 1 / -1; display: flex; justify-content: flex-end; }
    .form-actions .btn { min-height: 36px; font-size: 0.73rem; }
    .list-heading { margin: 1.6rem 0 0.75rem; }
    .member-cell { display: flex; align-items: center; gap: 0.65rem; }
    .member-avatar { display: grid; width: 30px; height: 30px; flex: 0 0 30px; place-items: center; border-radius: 10px; color: #5859c7; background: #efefff; font-size: 0.68rem; font-weight: 750; }
    .member-cell > span:last-child { display: flex; min-width: 0; flex-direction: column; }
    .member-cell strong { color: #3c4760; font-size: 0.76rem; }
    .member-cell small { color: #929cb0; font-size: 0.67rem; }
    .role-pill, .status-pill, .request-type { display: inline-flex; width: fit-content; padding: 0.25rem 0.55rem; border-radius: 999px; color: #657187; background: #f1f3f8; font-size: 0.64rem; font-weight: 680; }
    .role-manager { color: #5557c8; background: #efefff; }
    .status-active { color: #18866f; background: #e5f7f1; }
    .empty-row { padding: 1.5rem !important; color: #929cb0 !important; text-align: center; }
    .request-card { display: flex; align-items: center; justify-content: space-between; gap: 1rem; margin-top: 0.75rem; padding: 1rem; border: 1px solid #e9ecf3; border-radius: 11px; background: #fff; transition: border-color 0.16s ease, box-shadow 0.16s ease; }
    .request-card:hover { border-color: #d7d9f6; box-shadow: 0 6px 18px rgb(34 43 70 / 0.05); }
    .request-main { display: flex; min-width: 0; align-items: flex-start; gap: 0.75rem; }
    .request-icon { display: grid; width: 34px; height: 34px; flex: 0 0 34px; place-items: center; border-radius: 10px; color: #5557c8; background: #efefff; font-size: 0.95rem; font-weight: 750; }
    .request-icon.delete-request { color: #bb4557; background: #fff0f1; }
    .request-copy { min-width: 0; }
    .request-title { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; }
    .request-title h3 { color: #303b52; font-size: 0.8rem; font-weight: 720; }
    .request-type { color: #7c879a; font-size: 0.59rem; }
    .request-copy p { margin-top: 0.3rem; color: #8792a7; font-size: 0.68rem; }
    .request-copy p strong { color: #536078; font-weight: 650; }
    details { margin-top: 0.5rem; }
    summary { color: #5d60ce; cursor: pointer; font-size: 0.67rem; font-weight: 650; }
    pre { max-width: 650px; max-height: 180px; overflow: auto; margin-top: 0.5rem; padding: 0.7rem; border-radius: 8px; color: #58647c; background: #f6f7fb; font-size: 0.65rem; white-space: pre-wrap; }
    .request-actions { display: flex; flex: 0 0 auto; gap: 0.5rem; }
    .empty-state { display: grid; justify-items: center; padding: 3.5rem 1rem; text-align: center; }
    .empty-icon { display: grid; width: 44px; height: 44px; place-items: center; border-radius: 15px; color: #17866e; background: #e5f7f1; font-size: 1.1rem; font-weight: 800; }
    .empty-state h3 { margin-top: 0.8rem; color: #38445c; font-size: 0.9rem; }
    .empty-state p { margin-top: 0.25rem; color: #929cb0; font-size: 0.72rem; }
    .notice { margin-bottom: 0.8rem; padding: 0.7rem 0.9rem; border-radius: 9px; font-size: 0.75rem; }
    .notice-success { color: #11765f; background: #e5f7f1; }
    .notice-error { color: #b83d51; background: #fff0f1; }
    @media (max-width: 920px) { .summary-row { grid-template-columns: 1fr 1fr; } .summary-tip { grid-column: 1 / -1; } .invite-form { grid-template-columns: 1fr 1fr; } }
    @media (max-width: 620px) { .team-page { padding: 1rem 0.8rem 2rem; } .page-heading { align-items: flex-start; flex-direction: column; } .page-heading h1 { font-size: 1.45rem; } .summary-row { grid-template-columns: 1fr 1fr; gap: 0.55rem; } .summary-card { min-height: 68px; padding: 0.7rem; } .summary-tip { grid-column: 1 / -1; min-height: 58px; } .workspace-tabs { gap: 1rem; padding: 0 0.9rem; } .team-content, .approval-content { padding: 0.9rem; } .invite-form { grid-template-columns: 1fr; } .form-actions { grid-column: auto; } .request-card { align-items: flex-start; flex-direction: column; } .request-actions { align-self: flex-end; } .list-heading { align-items: flex-start; } }
  `]
})
export class TenantOperationsComponent implements OnInit {
  activeTab = signal<'team' | 'approvals'>('team');
  members = signal<TenantUserDto[]>([]);
  pendingRequests = signal<ChangeApprovalRequestDto[]>([]);
  saving = signal(false);
  reviewingId = signal<string | null>(null);
  successMessage = signal('');
  errorMessage = signal('');

  newMember: AddTenantTeamMemberRequest = {
    fullName: '',
    email: '',
    password: '',
    role: 8
  };

  constructor(private tenantWorkspace: TenantWorkspaceService) {}

  ngOnInit(): void {
    this.loadTeam();
    this.loadPendingRequests();
  }

  loadTeam(): void {
    this.tenantWorkspace.getTeam().subscribe({
      next: users => this.members.set(users),
      error: error => this.errorMessage.set(error.error?.message || 'Could not load organization team.')
    });
  }

  loadPendingRequests(): void {
    this.tenantWorkspace.getPendingChangeRequests().subscribe({
      next: requests => this.pendingRequests.set(requests),
      error: error => this.errorMessage.set(error.error?.message || 'Could not load approval requests.')
    });
  }

  addMember(): void {
    this.saving.set(true);
    this.errorMessage.set('');
    this.successMessage.set('');
    this.tenantWorkspace.addTeamMember(this.newMember).subscribe({
      next: member => {
        this.saving.set(false);
        this.members.update(users => [...users, member]);
        this.newMember = { fullName: '', email: '', password: '', role: 8 };
        this.successMessage.set(`${member.fullName} was added as ${this.roleLabel(member.role)}.`);
      },
      error: error => {
        this.saving.set(false);
        this.errorMessage.set(error.error?.message || 'Could not add this team member.');
      }
    });
  }

  review(request: ChangeApprovalRequestDto, approve: boolean): void {
    if (approve && request.action === 'Delete' &&
        !confirm(`Approve deletion of ${request.entityType.toLowerCase()} "${request.entityDisplayName}"?`)) {
      return;
    }

    this.reviewingId.set(request.id);
    this.errorMessage.set('');
    this.successMessage.set('');
    this.tenantWorkspace.reviewChangeRequest(request.id, { approve }).subscribe({
      next: result => {
        this.reviewingId.set(null);
        this.successMessage.set(`${result.entityType} ${result.action.toLowerCase()} request ${result.status.toLowerCase()}.`);
        this.loadPendingRequests();
      },
      error: error => {
        this.reviewingId.set(null);
        this.errorMessage.set(error.error?.message || 'Could not review this request.');
      }
    });
  }

  roleLabel(role: number): string {
    const labels: Record<number, string> = {
      1: 'IT Manager',
      2: 'IT Manager',
      3: 'Helpdesk',
      8: 'IT Executive'
    };
    return labels[role] ?? 'Organization user';
  }
}
