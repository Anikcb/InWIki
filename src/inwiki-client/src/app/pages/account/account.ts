import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService, errorMessage } from '../../core/auth.service';
import { roleLabel } from '../../core/models';

@Component({
  selector: 'app-account',
  imports: [FormsModule],
  templateUrl: './account.html',
  host: { class: 'page' },
})
export class Account {
  protected readonly auth = inject(AuthService);

  protected readonly role = computed(() => {
    const user = this.auth.user();
    return user ? roleLabel(user.role) : '';
  });

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly saved = signal(false);

  protected currentPassword = '';
  protected newPassword = '';
  protected confirm = '';

  protected async changePassword(): Promise<void> {
    this.saved.set(false);
    if (this.newPassword !== this.confirm) {
      this.error.set('The new passwords don’t match.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.changePassword(this.currentPassword, this.newPassword);
      this.saved.set(true);
      this.currentPassword = this.newPassword = this.confirm = '';
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
