import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { UserRole } from '../models';
import { AuthService } from './auth.service';

/**
 * Client-side routing guard - UX only (hides screens the user cannot use).
 * Security is enforced by the API's authorization policies, never by this guard.
 */
export const roleGuard = (role: UserRole): CanActivateFn => (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const user = auth.user();

  if (!auth.isLoggedIn() || !user) {
    // Keep the target (e.g. a deep link from a push notification) to return to it after login.
    return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  }
  return user.role === role ? true : router.createUrlTree([auth.homeRoute(user.role)]);
};
