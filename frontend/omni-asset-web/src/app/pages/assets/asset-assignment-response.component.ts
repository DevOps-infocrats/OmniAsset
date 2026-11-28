import { Component, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AssetService } from '../../services/api.services';

@Component({
  selector: 'app-asset-assignment-response',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <main class="workflow-card">
      <div class="brand">OmniAsset</div>
      <h1>Asset assignment confirmation</h1>
      @if (loading()) {
        <p>Submitting your response...</p>
      } @else if (error()) {
        <p class="error">{{ error() }}</p>
      } @else if (confirmed()) {
        <p>{{ message() }}</p>
      } @else {
        <p>{{ message() }}</p>
        <button type="button" (click)="submitResponse()">
          Confirm {{ decision() ? 'acceptance' : 'decline' }}
        </button>
      }
      <a routerLink="/login">Close this page</a>
    </main>
  `,
  styles: [`
    :host { min-height: 100vh; display: grid; place-items: center; padding: 1.5rem; background: #f1f5f9; }
    .workflow-card { width: min(100%, 520px); padding: 2rem; background: white; border: 1px solid #e2e8f0; border-radius: 12px; box-shadow: 0 16px 40px #0f172a18; }
    .brand { color: #2563eb; font-weight: 700; margin-bottom: 1rem; }
    h1 { font-size: 1.4rem; }
    .error { color: #b91c1c; }
    a { color: #2563eb; }
  `]
})
export class AssetAssignmentResponseComponent implements OnInit {
  loading = signal(true);
  error = signal('');
  message = signal('');
  decision = signal<boolean | null>(null);
  confirmed = signal(false);

  constructor(private route: ActivatedRoute, private assets: AssetService) {}

  ngOnInit(): void {
    const token = this.route.snapshot.queryParamMap.get('token');
    const decisionValue = this.route.snapshot.queryParamMap.get('decision');
    if (!token || (decisionValue !== 'accepted' && decisionValue !== 'declined')) {
      this.error.set('This assignment link is invalid. Please use the link from the latest assignment email.');
      this.loading.set(false);
      return;
    }

    this.decision.set(decisionValue === 'accepted');
    this.message.set(
      decisionValue === 'accepted'
        ? 'Please confirm that you accept this asset assignment.'
        : 'Please confirm that you decline this asset assignment.'
    );
    this.loading.set(false);
  }

  submitResponse(): void {
    const token = this.route.snapshot.queryParamMap.get('token');
    const accepted = this.decision();
    if (!token || accepted === null || this.loading() || this.confirmed()) {
      return;
    }

    this.loading.set(true);
    this.assets.confirmAssetAssignment(token, accepted).subscribe({
      next: result => {
        this.message.set(result.message);
        this.confirmed.set(true);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(err.error?.message || 'Could not confirm this assignment. Contact your IT administrator.');
        this.loading.set(false);
      }
    });
  }
}
