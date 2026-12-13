import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { LoginResponse, PasswordLink, SetupStatus, User } from './models';

interface Session {
  token: string;
  expiresAt: string;
  user: User;
}

const STORAGE_KEY = 'inwiki.session';

/** Who is signed in. Keeps the token in localStorage so a page reload keeps you signed in. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly session = signal<Session | null>(null);
  private expiryTimer?: ReturnType<typeof setTimeout>;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly signedIn = computed(() => this.session() !== null);
  readonly canManageDocuments = computed(() => this.user()?.canManageDocuments ?? false);
  readonly canManageUsers = computed(() => this.user()?.canManageUsers ?? false);
  readonly token = computed(() => this.session()?.token ?? null);

  constructor() {
    this.restore();
  }

  getSetupStatus(): Promise<SetupStatus> {
    return firstValueFrom(this.http.get<SetupStatus>('/api/auth/setup'));
  }

  /** Asks for a password reset email. The API answers the same whether or not the account exists. */
  requestPasswordReset(email: string): Promise<void> {
    return firstValueFrom(this.http.post<void>('/api/auth/forgot-password', { email }));
  }

  checkPasswordLink(token: string): Promise<PasswordLink> {
    return firstValueFrom(this.http.post<PasswordLink>('/api/auth/password-link', { token }));
  }

  /** Chooses a password from an invitation or reset link, and signs in. */
  async setPasswordWithLink(token: string, password: string): Promise<void> {
    this.start(await firstValueFrom(this.http.post<LoginResponse>('/api/auth/set-password', { token, password })));
  }

  async setUp(setupCode: string, name: string, jobTitle: string, email: string, password: string): Promise<void> {
    this.start(
      await firstValueFrom(this.http.post<LoginResponse>('/api/auth/setup', { setupCode, name, jobTitle, email, password })),
    );
  }

  async signIn(email: string, password: string): Promise<void> {
    this.start(await firstValueFrom(this.http.post<LoginResponse>('/api/auth/login', { email, password })));
  }

  /** Reloads the signed-in user, in case their name or role changed since they signed in. */
  async refreshUser(): Promise<void> {
    const session = this.session();
    if (!session) return;
    try {
      const user = await firstValueFrom(this.http.get<User>('/api/auth/me'));
      // Ignore the answer if the user signed out (or in as someone else) while it was loading.
      if (this.session()?.token === session.token) this.save({ ...session, user });
    } catch {
      // A 401 signs the user out in the interceptor; other errors keep the current session.
    }
  }

  /** Changes the password. Other sessions are signed out; this one gets a new token. */
  async changePassword(currentPassword: string, newPassword: string): Promise<void> {
    this.start(await firstValueFrom(this.http.post<LoginResponse>('/api/auth/password', { currentPassword, newPassword })));
  }

  signOut(redirect = true): void {
    clearTimeout(this.expiryTimer);
    localStorage.removeItem(STORAGE_KEY);
    this.session.set(null);
    if (redirect) this.router.navigateByUrl('/login');
  }

  private start(response: LoginResponse): void {
    this.save({ token: response.token, expiresAt: response.expiresAt, user: response.user });
  }

  private save(session: Session): void {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    this.session.set(session);
    this.scheduleExpiry(session);
  }

  private restore(): void {
    try {
      const session = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null') as Session | null;
      if (session && new Date(session.expiresAt).getTime() > Date.now()) {
        this.session.set(session);
        this.scheduleExpiry(session);
      } else {
        localStorage.removeItem(STORAGE_KEY);
      }
    } catch {
      localStorage.removeItem(STORAGE_KEY);
    }
  }

  /** Signs out when the token expires, instead of failing on the next request. */
  private scheduleExpiry(session: Session): void {
    clearTimeout(this.expiryTimer);
    const ms = new Date(session.expiresAt).getTime() - Date.now();
    // setTimeout can't wait longer than about 24 days; tokens last hours, so this is only a guard.
    if (ms < 2_000_000_000) this.expiryTimer = setTimeout(() => this.signOut(), Math.max(ms, 0));
  }
}

/** The message from an API error (ProblemDetails "detail"), or a fallback. */
/** An error whose message was written for the user (for example from the API's ProblemDetails). */
export class UserFacingError extends Error {}

export function errorMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (error instanceof UserFacingError) return error.message;
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) return 'Can’t reach the InWiki API.';
    if (error.status === 429) return 'Too many attempts. Please wait a minute and try again.';
    const detail = error.error?.detail;
    if (typeof detail === 'string' && detail.length > 0) return detail;
  }
  return fallback;
}
