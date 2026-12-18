import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return true;
  }
  return router.createUrlTree(['/login']);
};

export const platformGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated() && auth.isPlatformAdmin()) {
    return true;
  }
  return router.createUrlTree(['/login']);
};

export const tenantManagerGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const role = auth.activeTenant()?.role;

  if (auth.isAuthenticated() && !auth.isPlatformAdmin() && (role === 1 || role === 2)) {
    return true;
  }
  return router.createUrlTree(['/dashboard']);
};

export const wallpapersGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const role = auth.activeTenant()?.role;

  if (auth.isAuthenticated() && !auth.isPlatformAdmin() && (role === 1 || role === 2 || role === 7)) {
    return true;
  }
  return router.createUrlTree(['/dashboard']);
};
