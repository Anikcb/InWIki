import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/** Pages for anyone signed in. Others go to the sign-in page and come back afterwards. */
export const signedInGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.signedIn() || inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** Pages only for owners (CEO, CTO, HR). Employees are sent to the Ask page. */
export const ownerGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.signedIn()) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  return auth.isOwner() || router.createUrlTree(['/']);
};

/** The sign-in page is only for people who aren't signed in yet. */
export const signedOutGuard: CanActivateFn = () => {
  return !inject(AuthService).signedIn() || inject(Router).createUrlTree(['/']);
};
