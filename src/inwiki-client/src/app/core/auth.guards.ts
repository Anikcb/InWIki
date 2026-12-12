import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/** Pages for anyone signed in. Others go to the sign-in page and come back afterwards. */
export const signedInGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.signedIn() || inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** A page that needs a permission. People without it are sent to the Ask page. */
function permissionGuard(allowed: (auth: AuthService) => boolean): CanActivateFn {
  return (_route, state) => {
    const auth = inject(AuthService);
    const router = inject(Router);
    if (!auth.signedIn()) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    return allowed(auth) || router.createUrlTree(['/']);
  };
}

/** The Documents page: editors and admins. */
export const documentsGuard = permissionGuard((auth) => auth.canManageDocuments());

/** The Users page: admins. */
export const usersGuard = permissionGuard((auth) => auth.canManageUsers());

/** The sign-in page is only for people who aren't signed in yet. */
export const signedOutGuard: CanActivateFn = () => {
  return !inject(AuthService).signedIn() || inject(Router).createUrlTree(['/']);
};
