import { AfterViewInit, Component, ElementRef, Input, NgZone, OnDestroy, ViewChild, ViewEncapsulation } from '@angular/core';

interface BgNode {
  x: number;
  y: number;
  vx: number;
  vy: number;
  r: number;
  color: string;
  phase: number;
}

@Component({
  selector: 'app-cosmic-background',
  standalone: true,
  encapsulation: ViewEncapsulation.None,
  template: `
    <div class="cosmic-bg" aria-hidden="true">
      <div class="cosmic-grid"></div>
      <div
        class="aurora aurora-blue"
        [style.transform]="'translate3d(' + parallaxX * -18 + 'px,' + parallaxY * -12 + 'px,0)'">
      </div>
      <div
        class="aurora aurora-cyan"
        [style.transform]="'translate3d(' + parallaxX * 22 + 'px,' + parallaxY * 14 + 'px,0)'">
      </div>
      <div
        class="aurora aurora-violet"
        [style.transform]="'translate3d(' + parallaxX * -14 + 'px,' + parallaxY * 18 + 'px,0)'">
      </div>
      <div class="bg-ring ring-tl"></div>
      <div class="bg-ring ring-br"></div>
      <canvas #bgCanvas class="bg-canvas"></canvas>
    </div>
  `,
  styles: [`
    .cosmic-bg{position:absolute;inset:0;overflow:hidden;pointer-events:none;z-index:0;background:radial-gradient(ellipse at 20% 20%,rgba(16,29,60,.96),#050b1c 72%)}
    .cosmic-grid{position:absolute;inset:0;background:linear-gradient(rgba(40,123,255,.05) 1px,transparent 1px) 0 0/44px 44px,linear-gradient(90deg,rgba(0,217,255,.045) 1px,transparent 1px) 0 0/44px 44px;mask-image:radial-gradient(circle at 50% 50%,#000 35%,transparent 92%)}
    .aurora{position:absolute;border-radius:50%;filter:blur(76px);opacity:.48;will-change:transform,opacity;transition:transform .4s cubic-bezier(.22,1,.36,1)}
    .aurora-blue{top:-18%;left:-8%;width:580px;height:460px;background:radial-gradient(circle,rgba(40,123,255,.68),transparent 70%);animation:oaAuroraA 16s ease-in-out infinite alternate}
    .aurora-cyan{top:18%;right:-10%;width:500px;height:400px;background:radial-gradient(circle,rgba(0,217,255,.45),transparent 72%);animation:oaAuroraB 20s ease-in-out infinite alternate}
    .aurora-violet{bottom:-22%;left:14%;width:560px;height:420px;background:radial-gradient(circle,rgba(118,91,255,.55),transparent 70%);animation:oaAuroraA 19s ease-in-out infinite alternate-reverse}
    .bg-ring{position:absolute;border-radius:50%;border:1px dashed rgba(0,217,255,.14);animation:oaBgSpin 36s linear infinite}
    .ring-tl{top:-160px;left:-140px;width:420px;height:420px}
    .ring-br{right:-150px;bottom:-170px;width:460px;height:460px;border-color:rgba(169,155,255,.14);animation-direction:reverse;animation-duration:44s}
    .bg-canvas{position:absolute;inset:0;width:100%;height:100%;display:block}
    @keyframes oaAuroraA{0%{opacity:.34;transform:scale(1) rotate(0deg)}50%{opacity:.56;transform:scale(1.09) rotate(6deg)}100%{opacity:.38;transform:scale(.96) rotate(-4deg)}}
    @keyframes oaAuroraB{0%{opacity:.3;transform:scale(1) translateY(0)}50%{opacity:.52;transform:scale(1.08) translateY(-18px)}100%{opacity:.34;transform:scale(.97) translateY(10px)}}
    @keyframes oaBgSpin{to{transform:rotate(360deg)}}
    @media(max-width:900px){.cosmic-bg{position:fixed}.bg-ring{display:none}}
    @media(prefers-reduced-motion:reduce){.aurora,.bg-ring{animation:none!important;transition:none!important}}
  `]
})
export class CosmicBackgroundComponent implements AfterViewInit, OnDestroy {
  @ViewChild('bgCanvas') canvasRef?: ElementRef<HTMLCanvasElement>;
  @Input() parallaxX = 0;
  @Input() parallaxY = 0;

  private rafId: number | null = null;
  private nodes: BgNode[] = [];
  private reducedMotion = false;
  private resizeHandler = () => this.initNodes();

  constructor(private ngZone: NgZone) {}

  ngAfterViewInit(): void {
    this.reducedMotion = typeof window !== 'undefined' && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
    const canvas = this.canvasRef?.nativeElement;
    if (!canvas || !canvas.getContext) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    this.initNodes();
    window.addEventListener('resize', this.resizeHandler, { passive: true });

    this.ngZone.runOutsideAngular(() => {
      let tick = 0;
      const render = () => {
        tick += 0.025;
        this.drawFrame(canvas, ctx, tick);
        if (!this.reducedMotion) {
          this.rafId = requestAnimationFrame(render);
        }
      };
      render();
    });
  }

  ngOnDestroy(): void {
    if (this.rafId !== null) {
      cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
    if (typeof window !== 'undefined') {
      window.removeEventListener('resize', this.resizeHandler);
    }
  }

  private initNodes(): void {
    const canvas = this.canvasRef?.nativeElement;
    if (!canvas) return;
    const w = canvas.clientWidth || window.innerWidth || 1280;
    const h = canvas.clientHeight || window.innerHeight || 720;
    const count = w <= 900 ? 22 : 48;
    const colors = ['#00d9ff', '#287bff', '#a99bff'];

    this.nodes = Array.from({ length: count }, (_, i) => ({
      x: ((i * 97 + 29) % w),
      y: ((i * 61 + 17) % h),
      vx: (((i % 5) - 2) * 0.14) || 0.12,
      vy: ((((i + 2) % 5) - 2) * 0.12) || -0.1,
      r: i % 5 === 0 ? 2.4 : i % 2 === 0 ? 1.7 : 1.2,
      color: colors[i % colors.length],
      phase: i * 0.65
    }));
  }

  private drawFrame(canvas: HTMLCanvasElement, ctx: CanvasRenderingContext2D, tick: number): void {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const w = canvas.clientWidth || window.innerWidth;
    const h = canvas.clientHeight || window.innerHeight;
    const tw = Math.round(w * dpr);
    const th = Math.round(h * dpr);
    if (canvas.width !== tw || canvas.height !== th) {
      canvas.width = tw;
      canvas.height = th;
    }

    ctx.save();
    ctx.scale(dpr, dpr);
    ctx.clearRect(0, 0, w, h);

    const px = this.parallaxX * 10;
    const py = this.parallaxY * 8;
    const maxDist = w <= 900 ? 110 : 155;

    for (const n of this.nodes) {
      if (!this.reducedMotion) {
        n.x += n.vx;
        n.y += n.vy;
        if (n.x < -20) n.x = w + 20;
        if (n.x > w + 20) n.x = -20;
        if (n.y < -20) n.y = h + 20;
        if (n.y > h + 20) n.y = -20;
      }
    }

    // Draw subtle constellation lines between nearby nodes
    ctx.lineWidth = 0.75;
    for (let i = 0; i < this.nodes.length; i++) {
      const a = this.nodes[i];
      const ax = a.x + px * (a.r * 0.4);
      const ay = a.y + py * (a.r * 0.4);

      for (let j = i + 1; j < this.nodes.length; j++) {
        const b = this.nodes[j];
        const bx = b.x + px * (b.r * 0.4);
        const by = b.y + py * (b.r * 0.4);
        const dx = ax - bx;
        const dy = ay - by;
        const dist = Math.hypot(dx, dy);
        if (dist < maxDist) {
          const alpha = (1 - dist / maxDist) * 0.24;
          ctx.strokeStyle = `rgba(0, 217, 255, ${alpha.toFixed(3)})`;
          ctx.beginPath();
          ctx.moveTo(ax, ay);
          ctx.lineTo(bx, by);
          ctx.stroke();
        }
      }

      // Draw glowing node
      const pulse = 0.55 + 0.45 * Math.sin(tick + a.phase);
      ctx.globalAlpha = pulse;
      ctx.fillStyle = a.color;
      ctx.beginPath();
      ctx.arc(ax, ay, a.r, 0, Math.PI * 2);
      ctx.fill();
    }

    ctx.restore();
  }
}
