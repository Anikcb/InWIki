import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService, errorMessage } from '../../core/auth.service';
import { PasswordLink } from '../../core/models';

/**
 * Opened from an invitation or password reset email: /set-password#token=…
 * The secret is in the fragment (after #), which the browser never sends to a server.
 */
@Component({
  selector: 'app-set-password',
  imports: [FormsModule, RouterLink],
  templateUrl: './set-password.html',
  host: { class: 'auth-page' },
})
export class SetPassword implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly link = signal<PasswordLink | null>(null);
  protected readonly loading = signal(true);
  protected readonly linkError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected password = '';
  protected confirm = '';
  private token = '';

  async ngOnInit(): Promise<void> {
    this.token = new URLSearchParams(location.hash.slice(1)).get('token') ?? '';
    // Take the secret out of the address bar and browser history.
    history.replaceState(history.state, '', location.pathname);

    if (!this.token) {
      this.linkError.set('This link is incomplete. Open it again from the email, or ask for a new one.');
      this.loading.set(false);
      return;
    }
    try {
      this.link.set(await this.auth.checkPasswordLink(this.token));
    } catch (err) {
      this.linkError.set(errorMessage(err));
    } finally {
      this.loading.set(false);
    }
  }

  protected async submit(): Promise<void> {
    if (this.password !== this.confirm) {
      this.error.set('The passwords don’t match.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.setPasswordWithLink(this.token, this.password);
      await this.router.navigateByUrl('/');
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
