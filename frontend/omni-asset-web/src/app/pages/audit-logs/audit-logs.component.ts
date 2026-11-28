import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { DashboardService } from '../../services/api.services';
import { AuditLogDto } from '../../models/models';

@Component({
  selector: 'app-audit-logs',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="audit-page">
      <div class="page-header">
        <div>
          <h2>Tenant Audit Logs</h2>
          <p class="subtitle">Immutable compliance and operational activity trail for this organization</p>
        </div>
      </div>

      <div class="card">
        <div class="table-container">
          <table>
            <thead>
              <tr>
                <th>Timestamp (UTC)</th>
                <th>Action</th>
                <th>Entity</th>
                <th>Entity ID</th>
                <th>User / Actor</th>
                <th>IP Address</th>
                <th>Details</th>
              </tr>
            </thead>
            <tbody>
              @for (log of logs(); track log.id) {
                <tr>
                  <td>{{ log.timestampUtc | date:'medium' }}</td>
                  <td>
                    <span class="badge badge-primary">{{ log.action }}</span>
                  </td>
                  <td><strong>{{ log.entityName }}</strong></td>
                  <td><code>{{ log.entityId || '—' }}</code></td>
                  <td>{{ log.userEmail }}</td>
                  <td><small class="text-muted">{{ log.ipAddress || 'Internal' }}</small></td>
                  <td>
                    @if (log.oldValues || log.newValues) {
                      <button class="btn btn-secondary btn-sm" (click)="selectedLog.set(log)">View</button>
                    } @else {
                      <span class="text-muted">—</span>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="text-center text-muted py-4">No audit events logged yet.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <!-- Detail Modal -->
      @if (selectedLog(); as log) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <h3>Audit Log Details</h3>
            <p class="subtitle mb-3">{{ log.action }} on {{ log.entityName }} at {{ log.timestampUtc | date:'medium' }}</p>

            @if (log.oldValues) {
              <div class="mb-3">
                <label><strong>Previous State:</strong></label>
                <pre class="json-box">{{ formatJson(log.oldValues) }}</pre>
              </div>
            }

            @if (log.newValues) {
              <div class="mb-3">
                <label><strong>New State:</strong></label>
                <pre class="json-box">{{ formatJson(log.newValues) }}</pre>
              </div>
            }

            <div class="modal-actions">
              <button class="btn btn-secondary" (click)="selectedLog.set(null)">Close</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .audit-page { padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    .page-header { margin-bottom: 1.5rem; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .mb-3 { margin-bottom: 1rem; }
    .py-4 { padding: 1.5rem 0; }
    .text-muted { color: var(--text-muted); }
    .json-box { background: #f8fafc; padding: 0.75rem; border-radius: var(--radius); font-size: 0.8rem; overflow-x: auto; border: 1px solid var(--border); margin-top: 0.25rem; }
    .modal-actions { display: flex; justify-content: flex-end; }
  `]
})
export class AuditLogsComponent implements OnInit {
  logs = signal<AuditLogDto[]>([]);
  selectedLog = signal<AuditLogDto | null>(null);

  constructor(private dashService: DashboardService) {}

  ngOnInit(): void {
    this.dashService.getAuditLogs().subscribe(data => this.logs.set(data));
  }

  formatJson(val: string): string {
    try {
      return JSON.stringify(JSON.parse(val), null, 2);
    } catch {
      return val;
    }
  }
}
