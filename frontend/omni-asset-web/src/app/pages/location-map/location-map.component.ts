import { Component, OnInit, OnDestroy, signal, ElementRef, ViewChild, AfterViewInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import * as L from 'leaflet';
import { LocationService, DeviceService } from '../../services/api.services';
import { DeviceLocationDto, DeviceDto } from '../../models/models';

@Component({
  selector: 'app-location-map',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="location-page">
      <div class="page-header">
        <div>
          <h2>Endpoint Location Map</h2>
          <p class="subtitle">Windows Location API when available; otherwise approximate IP location. Refreshes every 5 minutes.</p>
        </div>
        <div class="privacy-badge">
          <span>🔒 Tenant-controlled location reporting</span>
        </div>
      </div>

      <div class="map-layout">
        <div class="card map-card">
          <div #mapContainer class="map-canvas"></div>
        </div>

        <div class="card device-locations-panel">
          <h3>Active Device Locations</h3>
          <p class="subtitle mb-3">Latest location report for enrolled endpoints in this tenant.</p>

          <div class="locations-list">
            @if (locationError()) {
              <p class="text-muted" role="status">{{ locationError() }}</p>
            }
            @for (loc of locations(); track loc.id) {
              <div class="location-item" (click)="focusDevice(loc)">
                <div class="loc-header">
                  <strong>Device: {{ getDeviceHostname(loc.deviceId) }}</strong>
                  <span class="badge" [class.badge-primary]="loc.provider === 1" [class.badge-neutral]="loc.provider === 2">
                    {{ loc.provider === 1 ? 'Windows Location' : 'Approximate IP' }}
                  </span>
                </div>
                @if (loc.city || loc.country) {
                  <div class="loc-meta">{{ loc.city }}{{ loc.city && loc.country ? ', ' : '' }}{{ loc.country }}</div>
                }
                <div class="loc-coords">
                  <code>{{ loc.latitude | number:'1.4-4' }}, {{ loc.longitude | number:'1.4-4' }}</code>
                  @if (loc.accuracyMeters) {
                    <span class="text-muted">(±{{ loc.accuracyMeters | number:'1.0-0' }}m)</span>
                  }
                </div>
                <div class="loc-meta">
                  <small class="text-muted">Reported: {{ loc.timestampUtc | date:'short' }}</small>
                </div>
              </div>
            } @empty {
              <p class="text-muted text-center py-4">No device geolocation reports received yet.</p>
            }
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .location-page { padding: 1.5rem; max-width: 1300px; margin: 0 auto; }
    .page-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 1.5rem; }
    .subtitle { color: var(--text-muted); font-size: 0.85rem; }
    .privacy-badge {
      display: inline-flex; align-items: center; padding: 0.4rem 0.8rem;
      border-radius: 9999px; background: #f0fdf4; border: 1px solid #bbf7d0;
      color: #166534; font-size: 0.8rem; font-weight: 600;
    }
    .map-layout { display: grid; grid-template-columns: 2fr 1fr; gap: 1.5rem; height: 650px; }
    .map-card { padding: 0; overflow: hidden; height: 100%; }
    .map-canvas { width: 100%; height: 100%; min-height: 500px; }
    .device-locations-panel { height: 100%; display: flex; flex-direction: column; overflow: hidden; }
    .mb-3 { margin-bottom: 1rem; }
    .py-4 { padding: 1.5rem 0; }
    .text-muted { color: var(--text-muted); }
    .locations-list { overflow-y: auto; display: flex; flex-direction: column; gap: 0.75rem; flex: 1; }
    .location-item {
      padding: 0.75rem; border: 1px solid var(--border); border-radius: var(--radius);
      cursor: pointer; transition: all 0.15s ease-in-out;
      &:hover { border-color: var(--primary); background: #f8fafc; }
    }
    .loc-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 0.25rem; }
    .loc-coords { font-size: 0.85rem; margin-bottom: 0.25rem; display: flex; gap: 0.5rem; align-items: center; }
    .loc-meta { font-size: 0.75rem; }
    @media (max-width: 900px) {
      .map-layout { grid-template-columns: 1fr; height: auto; }
      .map-card { height: 400px; }
    }
  `]
})
export class LocationMapComponent implements OnInit, AfterViewInit, OnDestroy {
  @ViewChild('mapContainer') mapContainer!: ElementRef;
  private map?: L.Map;
  private markersLayer = L.layerGroup();
  private refreshTimer?: ReturnType<typeof setInterval>;

  locations = signal<DeviceLocationDto[]>([]);
  devices = signal<Map<string, string>>(new Map());
  locationError = signal<string | null>(null);

  constructor(
    private locService: LocationService,
    private deviceService: DeviceService
  ) {}

  ngOnInit(): void {
    this.deviceService.getDevices().subscribe(res => {
      const map = new Map<string, string>();
      res.data.forEach(d => map.set(d.id, d.hostname));
      this.devices.set(map);
    });
  }

  ngAfterViewInit(): void {
    this.initMap();
    this.loadLocations();
    this.refreshTimer = window.setInterval(() => this.loadLocations(), 5 * 60 * 1000);
  }

  ngOnDestroy(): void {
    if (this.refreshTimer !== undefined)
      window.clearInterval(this.refreshTimer);
    this.map?.remove();
  }

  private initMap(): void {
    this.map = L.map(this.mapContainer.nativeElement).setView([20.5937, 78.9629], 4);

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '© OpenStreetMap contributors'
    }).addTo(this.map);

    this.markersLayer.addTo(this.map);
  }

  loadLocations(): void {
    this.locService.getLatestLocations().subscribe({
      next: locs => {
        this.locationError.set(null);
        this.locations.set(locs);
        this.renderMarkers(locs);
      },
      error: () => this.locationError.set('Could not refresh endpoint locations. Check your connection and try again.')
    });
  }

  private renderMarkers(locs: DeviceLocationDto[]): void {
    if (!this.map) return;
    this.markersLayer.clearLayers();

    const bounds = L.latLngBounds([]);

    locs.forEach(l => {
      const hostname = this.getDeviceHostname(l.deviceId);
      const providerLabel = l.provider === 1 ? 'Windows Location API' : 'Approximate IP geolocation';
      const marker = L.circleMarker([l.latitude, l.longitude], {
        radius: 8,
        fillColor: '#2563eb',
        color: '#ffffff',
        weight: 2,
        opacity: 1,
        fillOpacity: 0.9
      });

      marker.bindPopup(`
        <div style="font-family: inherit; font-size: 0.85rem;">
          <strong style="font-size: 0.95rem;">${this.escapeHtml(hostname)}</strong><br/>
          <span style="color: #64748b;">Provider: ${providerLabel}</span><br/>
          <span>${this.escapeHtml([l.city, l.country].filter(Boolean).join(', '))}</span><br/>
          <span>Coordinates: ${l.latitude.toFixed(4)}, ${l.longitude.toFixed(4)}</span><br/>
          <span>Accuracy: ±${l.accuracyMeters ? Math.round(l.accuracyMeters) + 'm' : 'N/A'}</span><br/>
          <small style="color: #64748b;">Reported: ${new Date(l.timestampUtc).toLocaleString()}</small>
        </div>
      `);

      this.markersLayer.addLayer(marker);
      bounds.extend([l.latitude, l.longitude]);
    });

    if (locs.length > 0) {
      this.map.fitBounds(bounds, { padding: [40, 40], maxZoom: 12 });
    }
  }

  getDeviceHostname(deviceId: string): string {
    return this.devices().get(deviceId) || deviceId.substring(0, 8);
  }

  private escapeHtml(value: string): string {
    const replacements: Record<string, string> = {
      '&': '&amp;',
      '<': '&lt;',
      '>': '&gt;',
      '"': '&quot;',
      "'": '&#39;'
    };
    return value.replace(/[&<>"']/g, character => replacements[character]);
  }

  focusDevice(loc: DeviceLocationDto): void {
    if (!this.map) return;
    this.map.setView([loc.latitude, loc.longitude], 12);
  }
}
