import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

const RETRIED_WITH_REFRESH = new HttpContextToken<boolean>(() => false);

const ANONYMOUS_AUTH_PATHS = [
  '/api/Auth/login',
  '/api/Auth/register',
  '/api/Auth/refresh',
  '/api/Auth/session',
  '/api/Auth/logout',
  '/api/Auth/forgot-password',
  '/api/Auth/reset-password'
];

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  const requestToSend = req.clone({
    withCredentials: true
  });

  return next(requestToSend).pipe(
    catchError((error: unknown) => {
      const isAnonymousAuthCall = ANONYMOUS_AUTH_PATHS.some(path => req.url.includes(path));

      if (
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        !isAnonymousAuthCall
      ) {
        if (!requestToSend.context.get(RETRIED_WITH_REFRESH) && authService.isAuthenticated()) {
          return authService.refreshSession().pipe(
            switchMap(refreshed => {
              if (refreshed) {
                const retryReq = requestToSend.clone({
                  context: requestToSend.context.set(RETRIED_WITH_REFRESH, true)
                });
                return next(retryReq);
              }

              authService.clearSession();
              if (router.url !== '/login') {
                router.navigate(['/login']);
              }
              return throwError(() => error);
            })
          );
        }

        authService.clearSession();
        if (router.url !== '/login') {
          router.navigate(['/login']);
        }
      }

      return throwError(() => error);
    })
  );
};
