import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, RouterStateSnapshot, UrlTree } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ownerGuard, signedInGuard } from './auth.guards';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { LoginResponse, UserRole } from './models';

// Signing out navigates to /login, so the test router needs that route.
const testRoutes = [{ path: 'login', children: [] }];

function signInAs(role: UserRole): void {
  const response: LoginResponse = {
    token: 'test-token',
    expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
    user: { id: '1', name: 'Test User', email: 't@example.test', role, isOwner: role !== 'Employee', createdAt: '' },
  };
  localStorage.setItem('inwiki.session', JSON.stringify(response));
}

function runGuard(guard: typeof ownerGuard, url: string): boolean | UrlTree {
  return TestBed.runInInjectionContext(() =>
    guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
  ) as boolean | UrlTree;
}

describe('auth', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter(testRoutes), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
  });

  afterEach(() => localStorage.clear());

  it('sends the token with API calls', async () => {
    signInAs('Employee');
    const http = TestBed.inject(HttpClient);
    const testing = TestBed.inject(HttpTestingController);

    const request = firstValueFrom(http.get('/api/status'));
    const sent = testing.expectOne('/api/status');
    expect(sent.request.headers.get('Authorization')).toBe('Bearer test-token');
    sent.flush({});
    await request;
  });

  it('signs out when the API answers 401', async () => {
    signInAs('Hr');
    const auth = TestBed.inject(AuthService);
    const http = TestBed.inject(HttpClient);
    const testing = TestBed.inject(HttpTestingController);

    const request = firstValueFrom(http.get('/api/documents')).catch(() => null);
    testing.expectOne('/api/documents').flush(null, { status: 401, statusText: 'Unauthorized' });
    await request;

    expect(auth.signedIn()).toBe(false);
    expect(localStorage.getItem('inwiki.session')).toBeNull();
  });

  it('forgets an expired session', () => {
    signInAs('Ceo');
    const session = JSON.parse(localStorage.getItem('inwiki.session')!);
    session.expiresAt = new Date(Date.now() - 1000).toISOString();
    localStorage.setItem('inwiki.session', JSON.stringify(session));

    expect(TestBed.inject(AuthService).signedIn()).toBe(false);
  });

  it('sends signed-out visitors to the sign-in page', () => {
    const result = runGuard(signedInGuard, '/');
    expect(result instanceof UrlTree && result.toString()).toBe('/login?returnUrl=%2F');
  });

  it('keeps employees out of owner pages', () => {
    signInAs('Employee');
    const result = runGuard(ownerGuard, '/documents');
    expect(result instanceof UrlTree && result.toString()).toBe('/');
  });

  it('lets CEO, CTO and HR into owner pages', () => {
    for (const role of ['Ceo', 'Cto', 'Hr'] as UserRole[]) {
      signInAs(role);
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient()] });
      expect(runGuard(ownerGuard, '/documents')).toBe(true);
    }
  });
});
