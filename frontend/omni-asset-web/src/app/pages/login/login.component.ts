import { Component, ViewEncapsulation, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../services/auth.service';
import { DeviceService } from '../../services/api.services';
import { CosmicBackgroundComponent } from './cosmic-background.component';
import { CosmicEarthComponent } from './cosmic-earth.component';

@Component({
  selector: 'app-login',
  standalone: true,
  encapsulation: ViewEncapsulation.None,
  imports: [CommonModule, FormsModule, CosmicBackgroundComponent, CosmicEarthComponent],
  template: `
    <div
      class="login-wrapper"
      (mousemove)="onParallaxMove($event)"
      (mouseleave)="resetParallax()">
      <app-cosmic-background [parallaxX]="parallaxX()" [parallaxY]="parallaxY()" />

      <div class="login-layout">
        <section
          class="brand-panel"
          (mouseenter)="earthHovered.set(true)"
          (mouseleave)="earthHovered.set(false)">
          <a class="brand-lockup" href="/" aria-label="OmniAsset home">
            <span class="logo-icon">OA</span>
            <span class="brand-name">OmniAsset</span>
          </a>

          <div class="brand-hero">
            <div class="brand-copy">
              <div class="platform-tag"><span class="tag-spark">✦</span> ASSET + ENDPOINT INTELLIGENCE</div>
              <h1>See the whole<br>technology <span>picture.</span></h1>
              <p class="hero-sub">Smarter. Faster. More Insightful.</p>
            </div>

            <app-cosmic-earth
              [parallaxX]="parallaxX()"
              [parallaxY]="parallaxY()"
              [hovered]="earthHovered()" />
          </div>

          <div class="preview-mock" aria-label="Platform capabilities preview">
            <div class="preview-mock-head">
              <span class="preview-label">WORKSPACE PREVIEW</span>
              <span class="preview-pill"><i class="live-dot"></i>Live Policy Sync</span>
            </div>
            <div class="preview-metrics">
              <div class="preview-metric">
                <small>Endpoints Online</small>
                <strong>99.4%</strong>
                <span class="metric-tag">Active Fleet</span>
              </div>
              <div class="preview-metric">
                <small>Health Score</small>
                <strong>A+</strong>
                <span class="metric-tag info">Compliant</span>
              </div>
              <div class="preview-metric">
                <small>Auto-Enrollment</small>
                <strong>Zero-Touch</strong>
                <span class="metric-tag">Win x64</span>
              </div>
            </div>
          </div>

          <div class="feature-list">
            <div class="feature-item">
              <span class="feature-icon">01</span>
              <span><strong>Know what you own</strong><small>Lifecycle visibility across your inventory.</small></span>
            </div>
            <div class="feature-item">
              <span class="feature-icon">02</span>
              <span><strong>See what's connected</strong><small>Endpoint health and enrollment insights.</small></span>
            </div>
            <div class="feature-item">
              <span class="feature-icon">03</span>
              <span><strong>Stay compliant &amp; secure</strong><small>Endpoint policy and offline lock protection.</small></span>
            </div>
          </div>

          <div class="brand-footer">TECHNOLOGY, WITH CLARITY.</div>
        </section>

        <section class="access-panel">
          <div class="login-box">
            <div class="form-heading">
              <span class="form-kicker">SECURE PORTAL ACCESS</span>
              <h2>Welcome back</h2>
              <p>Sign in to continue to your workspace.</p>
            </div>

            @if (error()) {
              <div class="alert" role="alert">{{ error() }}</div>
            }

            <form (ngSubmit)="onTenantLogin()">
              <div class="form-group">
                <label for="tenantKey">Organization key</label>
                <input id="tenantKey" type="text" [(ngModel)]="tenantKey" name="tenantKey" placeholder="e.g. acme-corp" autocomplete="organization" required />
              </div>

              <div class="form-group">
                <label for="email">Work email</label>
                <input id="email" type="email" [(ngModel)]="email" name="email" placeholder="you@company.com" autocomplete="username" required />
              </div>

              <div class="form-group">
                <label for="password">Password</label>
                <div class="password-field">
                  <input id="password" [type]="showPassword() ? 'text' : 'password'" [(ngModel)]="password" name="password" placeholder="Enter your password" autocomplete="current-password" required />
                  <button type="button" class="toggle-password" (click)="showPassword.set(!showPassword())" [attr.aria-label]="showPassword() ? 'Hide password' : 'Show password'">
                    @if (showPassword()) {
                      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94"/><path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19"/><line x1="1" y1="1" x2="23" y2="23"/></svg>
                    } @else {
                      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"/><circle cx="12" cy="12" r="3"/></svg>
                    }
                  </button>
                </div>
              </div>

              <button type="submit" class="btn btn-primary btn-block cosmic-cta" [disabled]="loading()">
                <span>{{ loading() ? 'Signing in…' : 'Sign in to workspace' }}</span>
                <span aria-hidden="true">→</span>
              </button>
            </form>

            <div class="section-divider"><span>DEPLOY AN ENDPOINT</span></div>

            <div class="deploy-card">
              <div class="deploy-header">
                <div>
                  <strong>Windows Endpoint Agent</strong>
                  <p>Download the pre-configured agent installer directly (no login required).</p>
                </div>
                <button type="button" class="hint-toggle" (click)="showInstallHint.set(!showInstallHint())" [attr.aria-expanded]="showInstallHint()" title="Installation steps">?</button>
              </div>

              @if (showInstallHint()) {
                <div class="deploy-tooltip">Extract all files → Right-click <code>install.bat</code> → Run as administrator.</div>
              }

              @if (downloadError()) {
                <div class="alert" role="alert">{{ downloadError() }}</div>
              }

              <button type="button" class="btn btn-primary btn-block deploy-btn" [disabled]="downloadingAgent()" (click)="onDownloadAgentZip()">
                <span class="deploy-btn-content">
                  @if (downloadingAgent()) {
                    <span class="btn-spinner" aria-hidden="true"></span>
                    <span>Preparing installer…</span>
                  } @else {
                    <svg class="download-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>
                    <span>Download Windows Agent (.zip)</span>
                  }
                </span>
                <span aria-hidden="true">↓</span>
              </button>
            </div>

            <div class="security-note">
              <span class="security-icon" aria-hidden="true">✓</span>
              <span>Protected sign-in with tenant-scoped access controls · OMNIASSET</span>
            </div>
          </div>
        </section>
      </div>
    </div>
  `,
  styles: [`
    .login-wrapper{position:relative;display:flex;align-items:center;justify-content:center;height:100dvh;max-height:100dvh;overflow:hidden;padding:clamp(10px,1.8vh,22px);box-sizing:border-box;background:#050b1c}
    .login-layout{position:relative;z-index:1;display:grid;width:min(1140px,100%);max-height:calc(100dvh - clamp(20px,3.6vh,44px));grid-template-columns:1.22fr 1fr;overflow:hidden;border:1px solid rgba(0,217,255,.18);border-radius:22px;background:rgba(9,21,43,.86);backdrop-filter:blur(16px);box-shadow:0 30px 90px rgba(0,0,0,.55);animation:oaFade .45s ease-out}
    @keyframes oaFade{from{opacity:0;transform:translateY(8px)}to{opacity:1;transform:none}}
    .brand-panel{position:relative;display:flex;flex-direction:column;justify-content:space-between;gap:clamp(8px,1.2vh,14px);overflow:hidden;padding:clamp(18px,2.5vh,30px) clamp(22px,2.8vw,34px);background:linear-gradient(155deg,rgba(16,29,60,.88),rgba(5,11,28,.94));color:#f7faff}
    .brand-lockup{display:inline-flex;align-items:center;gap:10px;color:#f7faff;text-decoration:none;width:fit-content}
    .logo-icon,.tag-spark,.feature-icon,.security-icon,.hint-toggle,.toggle-password{display:grid;place-items:center}
    .logo-icon{width:34px;height:34px;border:1px solid rgba(0,217,255,.4);border-radius:10px;background:linear-gradient(135deg,#287bff,#765bff);font-size:.78rem;font-weight:850}
    .brand-name{font-size:1rem;font-weight:760}
    .brand-hero{display:grid;grid-template-columns:1.1fr .9fr;align-items:center;gap:12px}
    .platform-tag{display:inline-flex;align-items:center;gap:6px;color:#00d9ff;font-size:.58rem;font-weight:800;letter-spacing:.14em}
    .tag-spark{width:19px;height:19px;border-radius:6px;background:rgba(0,217,255,.12)}
    .brand-copy h1{margin:8px 0 6px;font-size:clamp(24px,3.2vh,38px);font-weight:780;line-height:1.06;color:#f7faff}
    .brand-copy h1 span{background:linear-gradient(90deg,#287bff,#00d9ff,#a99bff);-webkit-background-clip:text;background-clip:text;color:transparent}
    .hero-sub{margin:0;color:#a5b4ca;font-size:clamp(.76rem,1.3vh,.86rem);font-weight:600}
    .preview-mock,.feature-item{border:1px solid rgba(40,123,255,.22);border-radius:11px;background:rgba(9,21,43,.65);transition:transform .2s,border-color .2s}
    .preview-mock{padding:8px 11px}
    .preview-mock-head,.deploy-header{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-bottom:6px}
    .preview-label{color:#a5b4ca;font-size:.54rem;font-weight:750;letter-spacing:.12em}
    .preview-pill{display:inline-flex;align-items:center;gap:5px;padding:2px 8px;border-radius:99px;color:#28d6a0;background:rgba(40,214,160,.12);font-size:.56rem;font-weight:700}
    .live-dot{width:6px;height:6px;border-radius:50%;background:#28d6a0}
    .preview-metrics{display:grid;grid-template-columns:repeat(3,1fr);gap:8px}
    .preview-metric{padding:6px 8px;border:1px solid rgba(255,255,255,.08);border-radius:8px;background:rgba(5,11,28,.55)}
    .preview-metric small,.feature-item small{display:block;color:#a5b4ca;font-size:.58rem}
    .preview-metric strong,.feature-item strong{display:block;color:#f7faff;font-size:.76rem;font-weight:740}
    .metric-tag{display:inline-block;font-size:.54rem;font-weight:700;color:#00d9ff}
    .metric-tag.info{color:#28d6a0}
    .feature-list{display:grid;gap:5px}
    .feature-item{display:flex;align-items:center;gap:10px;padding:6px 10px}
    .feature-item:hover{transform:translateY(-1px);border-color:rgba(0,217,255,.45)}
    .feature-icon{width:26px;height:26px;flex:0 0 26px;border:1px solid rgba(169,155,255,.35);border-radius:7px;color:#a99bff;background:rgba(118,91,255,.14);font-size:.58rem;font-weight:800}
    .feature-item strong{font-size:.71rem}
    .brand-footer{color:#a5b4ca;font-size:.55rem;letter-spacing:.14em;opacity:.8}
    .access-panel{display:flex;flex-direction:column;align-items:center;justify-content:center;padding:clamp(16px,2.4vh,28px) clamp(22px,2.8vw,34px);background:#fff}
    .login-box{width:100%;max-width:385px}
    .form-heading{margin-bottom:clamp(8px,1.3vh,14px)}
    .form-kicker{color:#287bff;font-size:.58rem;font-weight:800;letter-spacing:.14em}
    .form-heading h2{margin:2px 0;color:#09152b;font-size:clamp(1.4rem,2.4vh,1.7rem);font-weight:780}
    .form-heading p,.security-note{color:#5e6e87;font-size:.72rem}
    .form-group{display:flex;flex-direction:column;margin-bottom:clamp(7px,1vh,11px)}
    .form-group label{margin-bottom:3px;color:#101d3c;font-size:.71rem;font-weight:700}
    .form-group input{height:38px;min-height:36px;border-color:#d8e1ef;border-radius:9px;font-size:.78rem}
    .password-field{position:relative;display:flex;align-items:center}
    .password-field input{width:100%;padding-right:2.4rem}
    .toggle-password{position:absolute;right:6px;width:28px;height:28px;border:none;border-radius:7px;background:transparent;color:#5e6e87;cursor:pointer}
    .toggle-password svg,.download-icon{width:15px;height:15px}
    .btn-block{width:100%;height:40px;min-height:36px;justify-content:space-between;padding:0 14px;font-size:.76rem;border:none}
    .cosmic-cta{background:linear-gradient(90deg,#287bff,#765bff);box-shadow:0 8px 20px rgba(40,123,255,.28)}
    .cosmic-cta:not(:disabled):hover{filter:brightness(1.06)}
    .alert{margin-bottom:8px;padding:7px 10px;border:1px solid #f1cbd1;border-radius:8px;font-size:.71rem;color:var(--danger);background:var(--danger-bg)}
    .section-divider{position:relative;display:flex;align-items:center;justify-content:center;margin:clamp(9px,1.2vh,14px) 0 8px}
    .section-divider::before{position:absolute;inset:50% 0 auto;height:1px;background:#e3eaf4;content:''}
    .section-divider span{position:relative;padding:0 8px;background:#fff;color:#6c7d96;font-size:.56rem;font-weight:800;letter-spacing:.13em}
    .deploy-card{padding:10px 12px;border:1px solid rgba(0,217,255,.35);border-radius:11px;background:linear-gradient(145deg,#f4f9ff,#f8f6ff)}
    .deploy-header strong{display:block;color:#09152b;font-size:.74rem;font-weight:740}
    .deploy-header p{margin:2px 0 0;color:#5e6e87;font-size:.63rem}
    .hint-toggle{width:20px;height:20px;flex:0 0 20px;border:1px solid #cbd7ea;border-radius:50%;background:#fff;color:#287bff;font-size:.65rem;font-weight:800;cursor:pointer}
    .deploy-tooltip{margin-bottom:6px;padding:6px 8px;border:1px solid #d7e3f5;border-radius:7px;background:#fff;color:#101d3c;font-size:.63rem}
    .deploy-btn{height:38px;background:linear-gradient(90deg,#101d3c,#287bff)}
    .deploy-btn-content{display:inline-flex;align-items:center;gap:7px}
    .btn-spinner{width:13px;height:13px;border:2px solid rgba(255,255,255,.35);border-top-color:#fff;border-radius:50%;animation:oaSpinBtn .7s linear infinite}
    @keyframes oaSpinBtn{to{transform:rotate(360deg)}}
    .security-note{display:flex;align-items:center;gap:7px;margin-top:9px;padding-top:8px;border-top:1px solid #e7edf6;font-size:11px}
    .security-icon{width:18px;height:18px;flex:0 0 18px;border-radius:6px;color:#0f8c66;background:rgba(40,214,160,.18);font-size:.58rem;font-weight:850}
    @media(max-height:760px){.feature-item{padding:4px 9px}.preview-mock{padding:6px 9px}.form-group input,.btn-block{height:35px}}
    @media(max-width:900px){.login-wrapper{height:auto;max-height:none;min-height:100dvh;overflow-y:auto}.login-layout{grid-template-columns:1fr;max-width:540px;max-height:none}.brand-panel{padding:18px}.brand-hero{grid-template-columns:1fr;text-align:center}.brand-lockup,.platform-tag{margin:0 auto}.access-panel{padding:20px}}
    @media(prefers-reduced-motion:reduce){.login-wrapper *{animation:none!important;transition:none!important}}
  `]
})
export class LoginComponent {
  tenantKey = '';
  email = '';
  password = '';
  showPassword = signal<boolean>(false);
  showInstallHint = signal<boolean>(false);
  loading = signal<boolean>(false);
  downloadingAgent = signal<boolean>(false);
  error = signal<string | null>(null);
  downloadError = signal<string | null>(null);
  parallaxX = signal<number>(0);
  parallaxY = signal<number>(0);
  earthHovered = signal<boolean>(false);

  constructor(
    private auth: AuthService,
    private deviceService: DeviceService,
    private router: Router
  ) {}

  onParallaxMove(event: MouseEvent): void {
    if (typeof window === 'undefined' || window.innerWidth <= 900) return;
    if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;
    const x = (event.clientX / window.innerWidth - 0.5) * 2;
    const y = (event.clientY / window.innerHeight - 0.5) * 2;
    this.parallaxX.set(x);
    this.parallaxY.set(y);
  }

  resetParallax(): void {
    this.parallaxX.set(0);
    this.parallaxY.set(0);
  }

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

  onDownloadAgentZip(): void {
    const trimmedKey = this.tenantKey.trim() || undefined;
    this.downloadingAgent.set(true);
    this.downloadError.set(null);

    this.deviceService.downloadPublicAgentPackageZip(trimmedKey).subscribe({
      next: res => {
        this.downloadingAgent.set(false);
        const blob = res.body;
        if (!blob || blob.size === 0) {
          this.downloadError.set('Downloaded installer was empty. Please try again.');
          return;
        }
        const fileName = this.parseFileName(res.headers.get('Content-Disposition')) || 'OmniAsset-Agent-win-x64.zip';
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = fileName;
        document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
      },
      error: err => {
        this.downloadingAgent.set(false);
        if (err.status === 0) {
          this.downloadError.set('Server unreachable. Please ensure the OmniAsset API is running.');
          return;
        }
        if (err.error instanceof Blob) {
          err.error.text().then((text: string) => {
            try {
              const parsed = JSON.parse(text);
              this.downloadError.set(parsed?.message || 'Unable to download agent package.');
            } catch {
              this.downloadError.set('Unable to download agent package.');
            }
          });
          return;
        }
        this.downloadError.set(err.error?.message || 'Unable to download agent package.');
      }
    });
  }

  private parseFileName(contentDisposition: string | null): string | null {
    if (!contentDisposition) return null;
    const match = /filename\*?=(?:UTF-8'')?["']?([^"';]+)["']?/i.exec(contentDisposition);
    return match ? decodeURIComponent(match[1].trim()) : null;
  }
}
