import { Component, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="login-wrapper">
      <div class="ambient ambient-one"></div>
      <div class="ambient ambient-two"></div>

      <div class="login-layout">
        <section class="brand-panel">
          <a class="brand-lockup" href="/" aria-label="OmniAsset home">
            <span class="logo-icon">OA</span>
            <span class="brand-name">OmniAsset</span>
          </a>

          <div class="brand-message">
            <div class="platform-tag"><span class="tag-spark">✦</span> ASSET + ENDPOINT INTELLIGENCE</div>
            <h1>See the whole<br>technology <span>picture.</span></h1>
            <p>A smarter operational view of your assets, people, and connected devices—all in one secure workspace.</p>

            <div class="feature-list">
              <div class="feature-item">
                <span class="feature-icon">01</span>
                <span><strong>Know what you own</strong><small>Lifecycle visibility across your inventory</small></span>
              </div>
              <div class="feature-item">
                <span class="feature-icon">02</span>
                <span><strong>See what’s connected</strong><small>Endpoint health and enrollment insights</small></span>
              </div>
            </div>
          </div>

          <div class="brand-footer"><span class="footer-line"></span> TECHNOLOGY, WITH CLARITY.</div>
        </section>

        <section class="access-panel">
          <div class="login-box">
            <div class="form-heading">
              <span class="form-kicker">SECURE PORTAL ACCESS</span>
              <h2>Welcome back</h2>
              <p>Sign in to continue to your workspace.</p>
            </div>

            <div class="tabs" role="tablist" aria-label="Choose account type">
              <button type="button" role="tab" [attr.aria-selected]="tab() === 'tenant'" [class.active]="tab() === 'tenant'" (click)="tab.set('tenant')">Organization</button>
              <button type="button" role="tab" [attr.aria-selected]="tab() === 'platform'" [class.active]="tab() === 'platform'" (click)="tab.set('platform')">Platform admin</button>
            </div>

            @if (error()) {
              <div class="alert alert-danger" role="alert">{{ error() }}</div>
            }

            @if (tab() === 'tenant') {
              <form (ngSubmit)="onTenantLogin()">
                <div class="form-group">
                  <label for="tenantKey">Organization key</label>
                  <input id="tenantKey" type="text" [(ngModel)]="tenantKey" name="tenantKey" placeholder="e.g. acme-corp" autocomplete="organization" required />
                  <small class="hint">Your organization’s unique workspace code</small>
                </div>

                <div class="form-group">
                  <label for="email">Work email</label>
                  <input id="email" type="email" [(ngModel)]="email" name="email" placeholder="you@company.com" autocomplete="username" required />
                </div>

                <div class="form-group">
                  <label for="password">Password</label>
                  <input id="password" type="password" [(ngModel)]="password" name="password" placeholder="Enter your password" autocomplete="current-password" required />
                </div>

                <button type="submit" class="btn btn-primary btn-block" [disabled]="loading()">
                  {{ loading() ? 'Signing in…' : 'Sign in to workspace' }}
                  <span aria-hidden="true">→</span>
                </button>
              </form>
            } @else {
              <form (ngSubmit)="onPlatformLogin()">
                <div class="form-group">
                  <label for="platformEmail">Platform operator email</label>
                  <input id="platformEmail" type="email" [(ngModel)]="email" name="email" placeholder="admin@your-platform.com" autocomplete="username" required />
                </div>

                <div class="form-group">
                  <label for="platformPassword">Master password</label>
                  <input id="platformPassword" type="password" [(ngModel)]="password" name="password" placeholder="Enter your password" autocomplete="current-password" required />
                </div>

                <button type="submit" class="btn btn-primary btn-block" [disabled]="loading()">
                  {{ loading() ? 'Verifying access…' : 'Continue as platform admin' }}
                  <span aria-hidden="true">→</span>
                </button>
              </form>
            }

            <div class="security-note">
              <span class="security-icon" aria-hidden="true">✓</span>
              <span>Protected sign-in with tenant-scoped access controls.</span>
            </div>
          </div>

          <p class="copyright-note">OMNIASSET · ENTERPRISE OPERATIONS</p>
        </section>
      </div>
    </div>
  `,
  styles: [`
    :host { display: block; min-height: 100vh; }
    .login-wrapper { position: relative; display: grid; min-height: 100vh; place-items: center; overflow: hidden; padding: 2rem; background: radial-gradient(ellipse at 18% 15%, rgb(91 92 226 / 0.21), transparent 34rem), radial-gradient(ellipse at 83% 86%, rgb(24 184 166 / 0.12), transparent 30rem), #101629; }
    .login-wrapper::before { position: absolute; inset: 0; background-image: linear-gradient(rgb(255 255 255 / 0.025) 1px, transparent 1px), linear-gradient(90deg, rgb(255 255 255 / 0.025) 1px, transparent 1px); background-size: 42px 42px; mask-image: linear-gradient(135deg, black, transparent 75%); content: ''; pointer-events: none; }
    .ambient { position: absolute; width: 340px; height: 340px; border: 1px solid rgb(139 141 255 / 0.12); border-radius: 50%; pointer-events: none; }
    .ambient-one { top: -190px; right: 12%; box-shadow: 0 0 0 35px rgb(139 141 255 / 0.025), 0 0 0 75px rgb(139 141 255 / 0.02); }
    .ambient-two { bottom: -240px; left: 18%; width: 430px; height: 430px; border-color: rgb(77 215 198 / 0.1); }
    .login-layout { position: relative; z-index: 1; display: grid; width: min(100%, 1120px); min-height: 660px; grid-template-columns: 1.05fr 0.95fr; overflow: hidden; border: 1px solid rgb(255 255 255 / 0.13); border-radius: 24px; background: #fff; box-shadow: 0 35px 100px rgb(0 0 0 / 0.36); }
    .brand-panel { position: relative; display: flex; flex-direction: column; justify-content: space-between; overflow: hidden; padding: 2.5rem 3rem; background: radial-gradient(circle at 90% 60%, rgb(101 103 220 / 0.22), transparent 22rem), linear-gradient(145deg, #1a2039, #20264a 72%, #222b4d); color: #fff; }
    .brand-panel::after { position: absolute; right: -110px; bottom: 60px; width: 330px; height: 330px; border: 1px solid rgb(177 179 255 / 0.15); border-radius: 50%; box-shadow: 0 0 0 30px rgb(177 179 255 / 0.025), 0 0 0 68px rgb(177 179 255 / 0.02); content: ''; }
    .brand-lockup { position: relative; z-index: 1; display: inline-flex; align-items: center; gap: 0.75rem; width: fit-content; color: #fff; text-decoration: none; }
    .logo-icon { display: grid; width: 42px; height: 42px; place-items: center; border: 1px solid rgb(204 205 255 / 0.38); border-radius: 14px; background: linear-gradient(145deg, #7779f0, #4a4cba); box-shadow: 0 8px 18px rgb(0 0 0 / 0.2); font-size: 0.86rem; font-weight: 850; letter-spacing: -0.05em; }
    .brand-name { font-size: 1.05rem; font-weight: 760; letter-spacing: -0.03em; }
    .brand-message { position: relative; z-index: 1; max-width: 470px; margin: 3rem 0; }
    .platform-tag { display: inline-flex; align-items: center; gap: 0.5rem; color: #babaff; font-size: 0.62rem; font-weight: 800; letter-spacing: 0.14em; }
    .tag-spark { display: grid; width: 23px; height: 23px; place-items: center; border: 1px solid rgb(185 186 255 / 0.3); border-radius: 8px; background: rgb(255 255 255 / 0.06); }
    .brand-message h1 { margin-top: 1.2rem; font-size: clamp(2.5rem, 4vw, 3.8rem); font-weight: 770; letter-spacing: -0.07em; line-height: 1.02; }
    .brand-message h1 span { color: #a7a9ff; }
    .brand-message > p { max-width: 410px; margin-top: 1.15rem; color: #b8c0d4; font-size: 0.91rem; line-height: 1.75; }
    .feature-list { display: grid; gap: 1.1rem; margin-top: 2.2rem; }
    .feature-item { display: flex; align-items: center; gap: 0.8rem; }
    .feature-icon { display: grid; width: 36px; height: 36px; flex: 0 0 36px; place-items: center; border: 1px solid rgb(172 176 255 / 0.22); border-radius: 11px; color: #aeb0ff; background: rgb(255 255 255 / 0.06); font-size: 0.66rem; font-weight: 800; }
    .feature-item > span:last-child { display: flex; flex-direction: column; gap: 0.1rem; }
    .feature-item strong { color: #f0f1fa; font-size: 0.77rem; font-weight: 680; }
    .feature-item small { color: #929db5; font-size: 0.68rem; }
    .brand-footer { position: relative; z-index: 1; display: flex; align-items: center; gap: 0.65rem; color: #909bb5; font-size: 0.58rem; font-weight: 760; letter-spacing: 0.15em; }
    .footer-line { width: 22px; height: 1px; background: #7d80ec; }
    .access-panel { display: flex; flex-direction: column; align-items: center; justify-content: center; padding: 3rem clamp(1.5rem, 4vw, 4rem); background: linear-gradient(145deg, #fff, #fbfcff); }
    .login-box { width: 100%; max-width: 390px; }
    .form-heading { margin-bottom: 1.7rem; }
    .form-kicker { color: #7375da; font-size: 0.61rem; font-weight: 800; letter-spacing: 0.14em; }
    .form-heading h2 { margin-top: 0.55rem; color: #1c2740; font-size: 2rem; font-weight: 760; letter-spacing: -0.06em; }
    .form-heading p { margin-top: 0.3rem; color: #8993a8; font-size: 0.82rem; }
    .tabs { display: grid; grid-template-columns: 1fr 1fr; gap: 0.3rem; margin-bottom: 1.55rem; padding: 0.28rem; border: 1px solid #eceef5; border-radius: 11px; background: #f5f6fa; }
    .tabs button { min-height: 38px; padding: 0.45rem 0.6rem; border: 1px solid transparent; border-radius: 8px; color: #818ba0; background: transparent; font-size: 0.72rem; font-weight: 680; }
    .tabs button.active { border-color: #e6e7f2; color: #494bc0; background: white; box-shadow: 0 2px 6px rgb(32 40 70 / 0.06); }
    .form-group { display: flex; flex-direction: column; margin-bottom: 1.05rem; }
    .form-group label { margin-bottom: 0.38rem; color: #414d64; font-size: 0.73rem; font-weight: 700; }
    .form-group input { min-height: 45px; border-color: #e4e8f0; border-radius: 9px; font-size: 0.8rem; }
    .form-group .hint { margin-top: 0.35rem; color: #9aa3b5; font-size: 0.66rem; }
    .btn-block { width: 100%; min-height: 46px; justify-content: space-between; margin-top: 0.35rem; padding: 0.7rem 0.9rem 0.7rem 1rem; font-size: 0.78rem; }
    .btn-block span { font-size: 1rem; }
    .alert { margin-bottom: 1.1rem; padding: 0.75rem 0.85rem; border: 1px solid #f1cbd1; border-radius: 9px; font-size: 0.76rem; }
    .alert-danger { color: var(--danger); background: var(--danger-bg); }
    .security-note { display: flex; align-items: center; gap: 0.55rem; margin-top: 1.3rem; padding-top: 1rem; border-top: 1px solid #edf0f5; color: #8993a8; font-size: 0.66rem; }
    .security-icon { display: grid; width: 20px; height: 20px; flex: 0 0 20px; place-items: center; border-radius: 7px; color: #13856b; background: #e3f7f1; font-size: 0.6rem; font-weight: 850; }
    .copyright-note { margin-top: 1.6rem; color: #a8afbe; font-size: 0.55rem; font-weight: 750; letter-spacing: 0.14em; }
    @media (max-width: 760px) { .login-wrapper { padding: 1rem; } .login-layout { max-width: 520px; min-height: 0; grid-template-columns: 1fr; border-radius: 19px; } .brand-panel { min-height: 275px; padding: 1.5rem 1.6rem; } .brand-message { margin: 1.7rem 0 0.8rem; } .brand-message h1 { font-size: 2.25rem; } .brand-message > p { max-width: 440px; margin-top: 0.7rem; font-size: 0.8rem; } .feature-list, .brand-footer { display: none; } .access-panel { padding: 2rem 1.6rem 1.3rem; } .form-heading h2 { font-size: 1.75rem; } .copyright-note { margin-top: 1.1rem; } }
    @media (max-width: 420px) { .login-wrapper { padding: 0.5rem; } .brand-panel { min-height: 245px; padding: 1.25rem; } .access-panel { padding: 1.6rem 1.2rem 1rem; } .brand-message h1 { font-size: 2rem; } .tabs button { font-size: 0.66rem; } }
  `]
})
export class LoginComponent {
  tab = signal<'tenant' | 'platform'>('tenant');
  tenantKey = '';
  email = '';
  password = '';
  loading = signal<boolean>(false);
  error = signal<string | null>(null);

  constructor(private auth: AuthService, private router: Router) {}

  onTenantLogin(): void {
    if (!this.email || !this.password) return;
    this.loading.set(true);
    this.error.set(null);

    this.auth.login({
      email: this.email,
      password: this.password,
      tenantKey: this.tenantKey || undefined
    }).subscribe({
      next: () => {
        this.loading.set(false);
        this.router.navigate(['/dashboard'], { replaceUrl: true });
      },
      error: err => {
        this.loading.set(false);
        this.error.set(
          err.status === 0
            ? 'Server unreachable. Please ensure the OmniAsset API is running.'
            : err.error?.message || 'Login failed. Please check your credentials and tenant key.'
        );
      }
    });
  }

  onPlatformLogin(): void {
    if (!this.email || !this.password) return;
    this.loading.set(true);
    this.error.set(null);

    this.auth.platformLogin({
      email: this.email,
      password: this.password
    }).subscribe({
      next: () => {
        this.loading.set(false);
        this.router.navigate(['/platform'], { replaceUrl: true });
      },
      error: err => {
        this.loading.set(false);
        this.error.set(
          err.status === 0
            ? 'Server unreachable. Please ensure the OmniAsset API is running.'
            : err.error?.message || 'Platform authentication failed.'
        );
      }
    });
  }
}
