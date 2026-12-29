import { Component, Input, ViewEncapsulation } from '@angular/core';

@Component({
  selector: 'app-cosmic-earth',
  standalone: true,
  encapsulation: ViewEncapsulation.None,
  template: `
    <div
      class="shield-stage"
      aria-hidden="true"
      [style.transform]="'translate3d(' + parallaxX * 10 + 'px,' + parallaxY * 8 + 'px,0)'">
      <div class="shield-halo" [class.hovered]="hovered"></div>
      <div class="hud-ring hud-outer" [class.hovered]="hovered">
        <span class="hud-node cyan"></span>
      </div>
      <div class="hud-ring hud-inner" [class.hovered]="hovered">
        <span class="hud-node violet"></span>
      </div>

      <div class="shield-core">
        <svg class="shield-svg" viewBox="0 0 200 220" fill="none">
          <defs>
            <linearGradient id="oaShieldFill" x1="25" y1="15" x2="175" y2="205" gradientUnits="userSpaceOnUse">
              <stop offset="0%" stop-color="#132957" stop-opacity="0.92" />
              <stop offset="55%" stop-color="#09152b" stop-opacity="0.96" />
              <stop offset="100%" stop-color="#050b1c" stop-opacity="0.98" />
            </linearGradient>
            <linearGradient id="oaShieldEdge" x1="20" y1="20" x2="180" y2="200" gradientUnits="userSpaceOnUse">
              <stop offset="0%" stop-color="#00d9ff" />
              <stop offset="50%" stop-color="#287bff" />
              <stop offset="100%" stop-color="#a99bff" />
            </linearGradient>
            <linearGradient id="oaScanBeam" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stop-color="#00d9ff" stop-opacity="0" />
              <stop offset="50%" stop-color="#00d9ff" stop-opacity="0.48" />
              <stop offset="100%" stop-color="#00d9ff" stop-opacity="0" />
            </linearGradient>
            <clipPath id="oaShieldClip">
              <path d="M100 18 L170 46 V106 C170 152 140 186 100 204 C60 186 30 152 30 106 V46 Z" />
            </clipPath>
          </defs>

          <!-- Outer neon shield frame -->
          <path
            d="M100 14 L174 44 V106 C174 155 142 191 100 210 C58 191 26 155 26 106 V44 Z"
            fill="url(#oaShieldFill)"
            stroke="url(#oaShieldEdge)"
            stroke-width="2.4" />

          <!-- Inner cyber perimeter -->
          <path
            d="M100 26 L162 52 V105 C162 146 135 177 100 194 C65 177 38 146 38 105 V52 Z"
            stroke="rgba(0, 217, 255, 0.35)"
            stroke-width="1.1"
            stroke-dasharray="5 4" />

          <!-- Clipped digital grid + scanning beam -->
          <g clip-path="url(#oaShieldClip)">
            <path d="M30 75 H170 M30 110 H170 M30 145 H170 M65 25 V195 M100 18 V204 M135 25 V195" stroke="rgba(0, 217, 255, 0.14)" stroke-width="0.9" />
            <rect class="scan-beam" x="26" y="18" width="148" height="36" fill="url(#oaScanBeam)" />
            <line class="scan-line" x1="26" y1="36" x2="174" y2="36" stroke="#00d9ff" stroke-width="1.8" />
          </g>

          <!-- Circuit traces & nodes -->
          <path d="M100 54 V74 M62 104 H76 M124 104 H138" stroke="#00d9ff" stroke-width="1.5" stroke-linecap="round" opacity="0.78" />
          <circle cx="100" cy="52" r="2.6" fill="#00d9ff" />
          <circle cx="60" cy="104" r="2.4" fill="#00d9ff" />
          <circle cx="140" cy="104" r="2.4" fill="#a99bff" />

          <!-- Central cyber lock emblem -->
          <rect x="82" y="96" width="36" height="28" rx="6" fill="rgba(0, 217, 255, 0.14)" stroke="#00d9ff" stroke-width="1.8" />
          <path d="M89 96 V87 C89 80 94 75 100 75 C106 75 111 80 111 87 V96" stroke="#00d9ff" stroke-width="2" stroke-linecap="round" />
          <circle cx="100" cy="108" r="3" fill="#00d9ff" />
          <path d="M100 111 V117" stroke="#00d9ff" stroke-width="2" stroke-linecap="round" />
        </svg>

        <div class="shield-badge">
          <span class="badge-dot"></span>
          <span>CYBER SHIELD ACTIVE</span>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .shield-stage{position:relative;display:grid;place-items:center;width:clamp(185px,25vh,250px);height:clamp(185px,25vh,250px);margin:0 auto;pointer-events:none;transition:transform .3s cubic-bezier(.22,1,.36,1)}
    .shield-halo{position:absolute;inset:-12%;border-radius:50%;background:radial-gradient(circle,rgba(0,217,255,.26),rgba(40,123,255,.12) 48%,transparent 72%);filter:blur(14px);transition:opacity .3s,transform .3s}
    .shield-halo.hovered{opacity:1;transform:scale(1.06)}
    .hud-ring{position:absolute;border-radius:50%;border:1px solid rgba(0,217,255,.28);transition:border-color .3s,box-shadow .3s}
    .hud-ring.hovered{border-color:rgba(0,217,255,.58);box-shadow:0 0 18px rgba(0,217,255,.24)}
    .hud-outer{width:112%;height:112%;border-style:dashed;animation:oaHudSpin 22s linear infinite}
    .hud-inner{width:94%;height:94%;border-color:rgba(169,155,255,.28);animation:oaHudSpin 16s linear infinite reverse}
    .hud-node{position:absolute;top:-3px;left:50%;width:6px;height:6px;border-radius:50%;transform:translateX(-50%)}
    .hud-node.cyan{background:#00d9ff;box-shadow:0 0 10px #00d9ff}
    .hud-node.violet{background:#a99bff;box-shadow:0 0 10px #a99bff}
    .shield-core{position:relative;z-index:2;display:flex;flex-direction:column;align-items:center;justify-content:center;width:82%;height:82%;animation:oaShieldFloat 5s ease-in-out infinite}
    .shield-svg{width:100%;height:100%;filter:drop-shadow(0 0 16px rgba(0,217,255,.28))}
    .scan-beam,.scan-line{animation:oaScanSweep 3.2s ease-in-out infinite}
    .shield-badge{position:absolute;bottom:2px;display:inline-flex;align-items:center;gap:5px;padding:2px 8px;border:1px solid rgba(0,217,255,.38);border-radius:999px;background:rgba(5,11,28,.88);color:#00d9ff;font-size:.52rem;font-weight:800;letter-spacing:.12em;box-shadow:0 0 12px rgba(0,217,255,.2)}
    .badge-dot{width:5px;height:5px;border-radius:50%;background:#28d6a0;box-shadow:0 0 6px #28d6a0}
    @keyframes oaHudSpin{to{transform:rotate(360deg)}}
    @keyframes oaShieldFloat{0%,100%{transform:translateY(0)}50%{transform:translateY(-4px)}}
    @keyframes oaScanSweep{0%{transform:translateY(0);opacity:.2}20%{opacity:1}80%{opacity:1}100%{transform:translateY(146px);opacity:.2}}
    @media(max-width:900px){.shield-stage{width:144px;height:144px}.shield-badge{display:none}}
    @media(prefers-reduced-motion:reduce){.hud-ring,.shield-core,.scan-beam,.scan-line,.shield-stage{animation:none!important;transition:none!important}}
  `]
})
export class CosmicEarthComponent {
  @Input() parallaxX = 0;
  @Input() parallaxY = 0;
  @Input() hovered = false;
}
