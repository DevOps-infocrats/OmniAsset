import { Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { LoginResponse, PlatformLoginResponse, TenantSummaryDto, UserDto } from '../models/models';
import { environment } from '../../environments/environment';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly baseUrl = `${environment.apiBaseUrl}/auth`;

  currentUser = signal<UserDto | null>(null);
  activeTenant = signal<TenantSummaryDto | null>(null);
  isPlatformAdmin = signal<boolean>(false);
  isAuthenticated = signal<boolean>(false);

  constructor(private http: HttpClient, private router: Router) {
    this.loadFromStorage();
  }

  private loadFromStorage(): void {
    const token = localStorage.getItem('omni_token');
    const isPlatform = localStorage.getItem('omni_is_platform') === 'true';
    const userStr = localStorage.getItem('omni_user');
    const tenantStr = localStorage.getItem('omni_tenant');

    if (token) {
      this.isPlatformAdmin.set(isPlatform);
      if (userStr) this.currentUser.set(JSON.parse(userStr));
      if (tenantStr) this.activeTenant.set(JSON.parse(tenantStr));
      this.isAuthenticated.set(true);
    }
  }

  getToken(): string | null {
    return localStorage.getItem('omni_token');
  }

  login(credentials: { email: string; password: string; tenantKey?: string }): Observable<LoginResponse> {
    return this.http.post<LoginResponse>(`${this.baseUrl}/login`, credentials).pipe(
      tap(res => {
        localStorage.setItem('omni_token', res.accessToken);
        localStorage.setItem('omni_refresh_token', res.refreshToken);
        localStorage.setItem('omni_is_platform', 'false');
        localStorage.setItem('omni_user', JSON.stringify(res.user));
        if (res.activeTenant) {
          localStorage.setItem('omni_tenant', JSON.stringify(res.activeTenant));
          this.activeTenant.set(res.activeTenant);
        }
        this.currentUser.set(res.user);
        this.isPlatformAdmin.set(false);
        this.isAuthenticated.set(true);
      })
    );
  }

  platformLogin(credentials: { email: string; password: string }): Observable<PlatformLoginResponse> {
    return this.http.post<PlatformLoginResponse>(`${this.baseUrl}/platform-login`, credentials).pipe(
      tap(res => {
        localStorage.setItem('omni_token', res.accessToken);
        localStorage.setItem('omni_refresh_token', res.refreshToken);
        localStorage.setItem('omni_is_platform', 'true');
        const user: UserDto = { id: '', email: res.email, fullName: res.fullName };
        localStorage.setItem('omni_user', JSON.stringify(user));
        localStorage.removeItem('omni_tenant');
        this.currentUser.set(user);
        this.activeTenant.set(null);
        this.isPlatformAdmin.set(true);
        this.isAuthenticated.set(true);
      })
    );
  }

  clearSession(): void {
    localStorage.removeItem('omni_token');
    localStorage.removeItem('omni_refresh_token');
    localStorage.removeItem('omni_is_platform');
    localStorage.removeItem('omni_user');
    localStorage.removeItem('omni_tenant');
    this.currentUser.set(null);
    this.activeTenant.set(null);
    this.isPlatformAdmin.set(false);
    this.isAuthenticated.set(false);
  }

  logout(): void {
    this.clearSession();
    this.router.navigate(['/login'], { replaceUrl: true });
  }
}
