import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AssetService } from '../../services/api.services';

@Component({
  selector: 'app-asset-return-report',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <main class="workflow-card">
      <div class="brand">OmniAsset</div>
      <h1>Report an asset return</h1>
      @if (tokenMissing()) {
        <p class="error">This return link is invalid. Please use the link from your assignment email.</p>
      } @else if (submitted()) {
        <p class="success">{{ message() }}</p>
      } @else {
        <p>Tell IT the condition of the asset you are returning. IT will inspect it and confirm the return.</p>
        @if (error()) {
          <p class="error">{{ error() }}</p>
        }
        <form (ngSubmit)="submit()">
          <label for="condition">Condition at return</label>
          <select id="condition" [(ngModel)]="condition" name="condition" required>
            <option [ngValue]="1">New</option>
            <option [ngValue]="2">Good</option>
            <option [ngValue]="3">Fair</option>
            <option [ngValue]="4">Poor</option>
            <option [ngValue]="5">Damaged</option>
          </select>

          <label for="remarks">Notes for IT</label>
          <textarea id="remarks" [(ngModel)]="remarks" name="remarks" rows="4" maxlength="2000" placeholder="Mention missing accessories, visible damage, or other return details"></textarea>

          <button type="submit" [disabled]="loading()">
            {{ loading() ? 'Submitting...' : 'Submit return report' }}
          </button>
        </form>
      }
      <a routerLink="/login">Close this page</a>
    </main>
  `,
  styles: [`
    :host { min-height: 100vh; display: grid; place-items: center; padding: 1.5rem; background: #f1f5f9; }
    .workflow-card { width: min(100%, 560px); padding: 2rem; background: white; border: 1px solid #e2e8f0; border-radius: 12px; box-shadow: 0 16px 40px #0f172a18; }
    .brand { color: #2563eb; font-weight: 700; margin-bottom: 1rem; }
    h1 { font-size: 1.4rem; }
    form { display: flex; flex-direction: column; gap: 0.6rem; margin: 1.25rem 0; }
    label { font-weight: 600; font-size: 0.9rem; }
    select, textarea { padding: 0.7rem; border: 1px solid #cbd5e1; border-radius: 6px; font: inherit; margin-bottom: 0.5rem; }
    button { padding: 0.75rem; border: 0; border-radius: 6px; color: white; background: #2563eb; font: inherit; font-weight: 600; cursor: pointer; }
    button:disabled { opacity: 0.6; cursor: wait; }
    .error { color: #b91c1c; }
    .success { color: #166534; }
    a { color: #2563eb; }
  `]
})
export class AssetReturnReportComponent implements OnInit {
  token = '';
  condition = 2;
  remarks = '';
  loading = signal(false);
  submitted = signal(false);
  tokenMissing = signal(false);
  error = signal('');
  message = signal('');

  constructor(private route: ActivatedRoute, private assets: AssetService) {}

  ngOnInit(): void {
    this.token = this.route.snapshot.queryParamMap.get('token') || '';
    this.tokenMissing.set(!this.token);
  }

  submit(): void {
    if (!this.token || this.loading()) return;

    this.loading.set(true);
    this.error.set('');
    this.assets.submitAssetReturnReport(this.token, this.condition, this.remarks).subscribe({
      next: result => {
        this.message.set(result.message);
        this.submitted.set(true);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(err.error?.message || 'Could not submit the return report. Contact your IT administrator.');
        this.loading.set(false);
      }
    });
  }
}
