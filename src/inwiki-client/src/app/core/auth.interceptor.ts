import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/** Sends the sign-in token with every API call, and signs out when the API says it is no longer valid. */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const token = auth.token();
  if (token && request.url.startsWith('/api/')) {
    request = request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
  }

  return next(request).pipe(
    catchError((error: unknown) => {
      // A wrong password on the sign-in form is also a 401, but must not sign anyone out.
      if (error instanceof HttpErrorResponse && error.status === 401 && token && !request.url.startsWith('/api/auth/login')) {
        auth.signOut();
      }
      return throwError(() => error);
    }),
  );
};
