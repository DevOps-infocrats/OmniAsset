import { Component, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { DashboardService, SignalRService } from '../../services/api.services';
import { AuthService } from '../../services/auth.service';
import { DashboardStatsDto } from '../../models/models';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="dashboard-page">
      <section class="dashboard-hero">
        <div class="hero-copy">
          <span class="eyebrow"><span class="eyebrow-mark">✦</span> INTELLIGENT ASSET OPERATIONS</span>
          <h1>Good decisions<br><span>start with visibility.</span></h1>
          <p>One clear view of your organization’s assets, endpoints, and operational health.</p>
        </div>
        <div class="hero-orbit" aria-hidden="true">
          <div class="orbit orbit-one"></div>
          <div class="orbit orbit-two"></div>
          <div class="orbit-core"><span>OA</span></div>
          <span class="orbit-node node-one"></span>
          <span class="orbit-node node-two"></span>
          <span class="orbit-node node-three"></span>
        </div>
        <div class="hero-caption"><span class="pulse-dot"></span> Connected operations workspace</div>
      </section>

      @if (stats(); as s) {
        <div class="section-heading">
          <div>
            <span class="section-kicker">ASSET LIFECYCLE</span>
            <h2>Hardware overview</h2>
          </div>
          <span class="section-note">Organization inventory</span>
        </div>
        <div class="metrics-grid asset-metrics">
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-violet">▦</span><span class="metric-trend">INVENTORY</span></div>
            <span class="label">Total assets</span>
            <span class="value">{{ s.totalAssets }}</span>
            <span class="subtext">Tracked in your catalog</span>
          </div>
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-blue">↗</span><span class="metric-trend">DEPLOYED</span></div>
            <span class="label">Assigned</span>
            <span class="value text-primary">{{ s.assignedAssets }}</span>
            <span class="subtext">With employee custodians</span>
          </div>
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-green">✓</span><span class="metric-trend">AVAILABLE</span></div>
            <span class="label">In stock</span>
            <span class="value text-success">{{ s.inStockAssets }}</span>
            <span class="subtext">Ready for assignment</span>
          </div>
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-amber">⌁</span><span class="metric-trend">ATTENTION</span></div>
            <span class="label">Maintenance</span>
            <span class="value text-warning">{{ s.maintenanceAssets }}</span>
            <span class="subtext">Repair or calibration</span>
          </div>
        </div>

        <div class="section-heading endpoints-heading">
          <div>
            <span class="section-kicker">ENDPOINT INTELLIGENCE</span>
            <h2>Device health</h2>
          </div>
          <span class="section-note">Heartbeat-based status</span>
        </div>
        <div class="metrics-grid endpoint-metrics">
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-slate">⌘</span><span class="metric-trend">ENROLLED</span></div>
            <span class="label">Total endpoints</span>
            <span class="value">{{ s.totalDevices }}</span>
            <span class="subtext">Managed devices</span>
          </div>
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-green">●</span><span class="metric-trend">HEALTHY</span></div>
            <span class="label">Online</span>
            <span class="value text-success">{{ s.onlineDevices }}</span>
            <span class="subtext">Recent heartbeat received</span>
          </div>
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-amber">◷</span><span class="metric-trend">CHECK</span></div>
            <span class="label">Offline</span>
            <span class="value text-warning">{{ s.offlineDevices }}</span>
            <span class="subtext">Heartbeat is delayed</span>
          </div>
          <div class="card metric-card">
            <div class="metric-topline"><span class="metric-icon icon-red">!</span><span class="metric-trend">REVOKED</span></div>
            <span class="label">Revoked</span>
            <span class="value text-danger">{{ s.revokedDevices }}</span>
            <span class="subtext">Access credentials disabled</span>
          </div>
        </div>

        <section class="card activity-card">
          <div class="activity-heading">
            <div>
              <span class="section-kicker">AUDIT TRAIL</span>
              <h2>Recent activity</h2>
            </div>
            <span class="activity-shield" aria-hidden="true">✓</span>
          </div>
          <div class="activity-list">
            @for (act of s.recentActivities; track act.id) {
              <div class="activity-item">
                <span class="activity-dot"></span>
                <div class="activity-details">
                  <div class="activity-title-row">
                    <p class="activity-desc">{{ act.description }}</p>
                    <span class="activity-badge badge badge-neutral">{{ act.action }}</span>
                  </div>
                  <small class="activity-meta">{{ act.userEmail }} • {{ act.timestampUtc | date:'short' }}</small>
                </div>
              </div>
            } @empty {
              <p class="empty-activity">No recent activity to display.</p>
            }
          </div>
        </section>
      }
    </div>
  `,
  styles: [`
    .dashboard-page { width: min(100%, 1440px); margin: 0 auto; padding: 1.6rem clamp(1rem, 2.4vw, 2.25rem) 2.5rem; }
    .dashboard-hero { position: relative; display: flex; min-height: 238px; align-items: center; justify-content: space-between; overflow: hidden; margin-bottom: 1.9rem; padding: 2rem 2.25rem; border: 1px solid #262c51; border-radius: 18px; color: white; background: radial-gradient(ellipse at 82% 50%, rgb(101 103 220 / 0.28), transparent 34%), linear-gradient(112deg, #171d35, #20264a 65%, #23264b); box-shadow: 0 14px 34px rgb(23 29 53 / 0.16); }
    .dashboard-hero::after { position: absolute; inset: 0; background-image: linear-gradient(rgb(255 255 255 / 0.025) 1px, transparent 1px), linear-gradient(90deg, rgb(255 255 255 / 0.025) 1px, transparent 1px); background-size: 34px 34px; mask-image: linear-gradient(90deg, transparent, black); content: ''; pointer-events: none; }
    .hero-copy { position: relative; z-index: 1; max-width: 570px; }
    .eyebrow, .section-kicker { display: inline-flex; align-items: center; gap: 0.45rem; color: #8589f3; font-size: 0.64rem; font-weight: 800; letter-spacing: 0.15em; }
    .eyebrow { color: #a7a9ff; }
    .eyebrow-mark { display: grid; width: 21px; height: 21px; place-items: center; border: 1px solid rgb(177 179 255 / 0.28); border-radius: 7px; color: #c2c3ff; font-size: 0.75rem; }
    .hero-copy h1 { margin-top: 0.8rem; font-size: clamp(1.7rem, 3vw, 2.45rem); font-weight: 760; letter-spacing: -0.055em; line-height: 1.13; }
    .hero-copy h1 span { color: #aeb0ff; }
    .hero-copy p { max-width: 430px; margin-top: 0.75rem; color: #b7bfd3; font-size: 0.87rem; }
    .hero-orbit { position: absolute; top: 50%; right: 12%; width: 190px; height: 190px; transform: translateY(-50%); }
    .orbit { position: absolute; inset: 12px; border: 1px solid rgb(167 170 255 / 0.2); border-radius: 50%; transform: rotate(-24deg) scaleY(0.44); }
    .orbit-two { inset: 26px 0; border-color: rgb(100 221 207 / 0.2); transform: rotate(36deg) scaleY(0.55); }
    .orbit-core { position: absolute; top: 50%; left: 50%; display: grid; width: 62px; height: 62px; place-items: center; border: 1px solid rgb(194 195 255 / 0.54); border-radius: 20px; background: linear-gradient(145deg, #7779f0, #484ab7); box-shadow: 0 0 42px rgb(108 111 244 / 0.45); color: #fff; font-size: 0.95rem; font-weight: 850; transform: translate(-50%, -50%) rotate(-8deg); }
    .orbit-node { position: absolute; width: 11px; height: 11px; border: 2px solid #262b50; border-radius: 50%; background: #6de0d0; box-shadow: 0 0 15px rgb(109 224 208 / 0.7); }
    .node-one { top: 22px; left: 52px; }
    .node-two { right: 8px; bottom: 56px; background: #a8a9ff; box-shadow: 0 0 15px rgb(168 169 255 / 0.7); }
    .node-three { bottom: 19px; left: 53px; width: 7px; height: 7px; }
    .hero-caption { position: absolute; right: 1.4rem; bottom: 1rem; z-index: 1; display: inline-flex; align-items: center; gap: 0.5rem; color: #c5c9da; font-size: 0.67rem; }
    .pulse-dot { width: 7px; height: 7px; border-radius: 50%; background: #4cd4b7; box-shadow: 0 0 0 4px rgb(76 212 183 / 0.12); }
    .section-heading, .activity-heading { display: flex; align-items: flex-end; justify-content: space-between; gap: 1rem; margin-bottom: 0.9rem; }
    .section-heading h2, .activity-heading h2 { margin-top: 0.15rem; color: #202b42; font-size: 1.05rem; font-weight: 750; letter-spacing: -0.025em; }
    .section-note { padding-bottom: 0.2rem; color: #929cb0; font-size: 0.72rem; }
    .endpoints-heading { margin-top: 1.8rem; }
    .metrics-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 0.9rem; }
    .metric-card { position: relative; display: flex; min-height: 158px; flex-direction: column; padding: 1rem 1.1rem; overflow: hidden; transition: transform 0.2s ease, box-shadow 0.2s ease, border-color 0.2s ease; }
    .metric-card:hover { transform: translateY(-3px); border-color: #d8dcf3; box-shadow: 0 12px 25px rgb(30 41 70 / 0.08); }
    .metric-topline { display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.95rem; }
    .metric-icon { display: grid; width: 34px; height: 34px; place-items: center; border-radius: 11px; font-size: 1.05rem; font-weight: 800; }
    .icon-violet { color: #5758ce; background: #efefff; }
    .icon-blue { color: #3b72c7; background: #eaf3ff; }
    .icon-green { color: #13856c; background: #e5f7f1; }
    .icon-amber { color: #a87619; background: #fff4dc; }
    .icon-slate { color: #57677f; background: #edf1f7; }
    .icon-red { color: #c4485c; background: #fff0f1; }
    .metric-trend { color: #9ba4b5; font-size: 0.57rem; font-weight: 800; letter-spacing: 0.1em; }
    .label { color: #778198; font-size: 0.74rem; font-weight: 650; }
    .value { margin: 0.05rem 0 0.12rem; color: #1b2740; font-size: 1.85rem; font-weight: 780; letter-spacing: -0.06em; line-height: 1.2; }
    .subtext { color: #9aa3b5; font-size: 0.69rem; }
    .text-primary { color: var(--primary); }
    .text-success { color: var(--success); }
    .text-warning { color: var(--warning); }
    .text-danger { color: var(--danger); }
    .activity-card { margin-top: 1.8rem; padding: 1.25rem 1.4rem; }
    .activity-heading { align-items: center; margin-bottom: 0.85rem; }
    .activity-shield { display: grid; width: 32px; height: 32px; place-items: center; border-radius: 10px; color: #18866f; background: #e7f8f3; font-size: 0.8rem; font-weight: 800; }
    .activity-list { display: flex; flex-direction: column; }
    .activity-item { display: flex; align-items: flex-start; gap: 0.85rem; padding: 0.9rem 0.15rem; border-bottom: 1px solid #edf0f5; }
    .activity-item:last-child { border-bottom: none; }
    .activity-dot { width: 8px; height: 8px; flex: 0 0 8px; margin-top: 0.42rem; border: 2px solid #b4b5f2; border-radius: 50%; box-shadow: 0 0 0 3px #f1f1ff; }
    .activity-details { min-width: 0; flex: 1; }
    .activity-title-row { display: flex; align-items: center; justify-content: space-between; gap: 1rem; }
    .activity-desc { color: #3c4860; font-size: 0.8rem; font-weight: 620; }
    .activity-badge { flex: 0 0 auto; font-size: 0.58rem; }
    .activity-meta { display: block; margin-top: 0.22rem; color: #9aa3b5; font-size: 0.67rem; }
    .empty-activity { padding: 1.25rem 0; color: #929cb0; font-size: 0.8rem; text-align: center; }
    @media (max-width: 1000px) { .metrics-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); } .hero-orbit { right: 6%; opacity: 0.75; } }
    @media (max-width: 650px) { .dashboard-page { padding: 1rem 0.85rem 2rem; } .dashboard-hero { min-height: 250px; align-items: flex-start; padding: 1.4rem; } .hero-copy { max-width: 90%; } .hero-copy p { max-width: 300px; } .hero-orbit { top: auto; right: -25px; bottom: 8px; width: 125px; height: 125px; opacity: 0.4; transform: none; } .orbit-core { width: 46px; height: 46px; border-radius: 15px; } .hero-caption { right: 1rem; bottom: 0.8rem; font-size: 0.58rem; } .metrics-grid { gap: 0.65rem; } .metric-card { min-height: 145px; padding: 0.85rem; } .metric-topline { margin-bottom: 0.7rem; } .section-note { display: none; } .activity-card { padding: 1rem; } .activity-title-row { align-items: flex-start; flex-direction: column; gap: 0.35rem; } }
  `]
})
export class DashboardComponent implements OnInit, OnDestroy {
  stats = signal<DashboardStatsDto | null>(null);
  private signalSub?: Subscription;

  constructor(
    private dashService: DashboardService,
    private signalR: SignalRService,
    private auth: AuthService
  ) {}

  ngOnInit(): void {
    this.loadStats();

    const token = this.auth.getToken();
    if (token) {
      this.signalR.startConnection(token);
      this.signalSub = this.signalR.deviceUpdates$.subscribe(() => {
        this.loadStats();
      });
    }
  }

  ngOnDestroy(): void {
    this.signalSub?.unsubscribe();
  }

  loadStats(): void {
    this.dashService.getTenantDashboardStats().subscribe(data => this.stats.set(data));
  }
}
