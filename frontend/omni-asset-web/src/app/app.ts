import { Component, computed, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from './services/auth.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App {
  private readonly routerUrl = signal('');

  constructor(public auth: AuthService, private router: Router) {
    this.routerUrl.set(this.router.url);
    this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe(event => this.routerUrl.set(event.urlAfterRedirects));
  }

  isAuthPage = computed(() => {
    const url = this.routerUrl();
    return !this.auth.isAuthenticated() ||
      url === '/login' ||
      url.startsWith('/login?') ||
      url.startsWith('/asset-assignment') ||
      url.startsWith('/asset-return');
  });

  logout(): void {
    this.auth.logout();
  }
}
