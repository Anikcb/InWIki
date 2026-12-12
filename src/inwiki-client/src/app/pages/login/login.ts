import { Component, inject, input, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService, errorMessage } from '../../core/auth.service';

type Mode = 'loading' | 'setup' | 'signin' | 'forgot' | 'forgot-sent';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  templateUrl: './login.html',
  host: { class: 'auth-page' },
})
export class Login implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Where to go after signing in (from ?returnUrl=). */
  readonly returnUrl = input<string>();

  protected readonly mode = signal<Mode>('loading');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly emailEnabled = signal(false);

  protected setupCode = '';
  protected name = '';
  protected jobTitle = '';
  protected email = '';
  protected password = '';
  protected confirm = '';

  async ngOnInit(): Promise<void> {
    try {
      const status = await this.auth.getSetupStatus();
      this.emailEnabled.set(status.emailEnabled);
      this.mode.set(status.setupRequired ? 'setup' : 'signin');
    } catch (err) {
      this.mode.set('signin');
      this.error.set(errorMessage(err));
    }
  }

  protected show(mode: Mode): void {
    this.error.set(null);
    this.password = this.confirm = '';
    this.mode.set(mode);
  }

  protected async sendReset(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.requestPasswordReset(this.email);
      this.mode.set('forgot-sent');
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }

  protected async submit(): Promise<void> {
    if (this.mode() === 'setup' && this.password !== this.confirm) {
      this.error.set('The passwords don’t match.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    try {
      if (this.mode() === 'setup') await this.auth.setUp(this.setupCode, this.name, this.jobTitle, this.email, this.password);
      else await this.auth.signIn(this.email, this.password);
      await this.router.navigateByUrl(this.safeReturnUrl());
    } catch (err) {
      this.error.set(errorMessage(err));
      this.password = '';
      this.confirm = '';
    } finally {
      this.busy.set(false);
    }
  }

  /** Only follow links inside this app, never to another site. */
  private safeReturnUrl(): string {
    const url = this.returnUrl();
    return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/login') ? url : '/';
  }
}
