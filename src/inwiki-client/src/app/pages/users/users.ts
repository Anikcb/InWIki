import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { AuthService, errorMessage } from '../../core/auth.service';
import { roleLabel, ROLES, User, UserRole } from '../../core/models';

/** Owners (CEO, CTO, HR) add people, change their role, reset passwords and remove accounts. */
@Component({
  selector: 'app-users',
  imports: [DatePipe, FormsModule],
  templateUrl: './users.html',
  host: { class: 'page' },
})
export class Users implements OnInit {
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);

  protected readonly roles = ROLES;
  protected readonly roleLabel = roleLabel;

  protected readonly users = signal<User[]>([]);
  protected readonly loaded = signal(false);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);

  protected name = '';
  protected email = '';
  protected role: UserRole = 'Employee';
  protected password = '';

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  protected isMe(user: User): boolean {
    return user.id === this.auth.user()?.id;
  }

  protected async add(): Promise<void> {
    this.saving.set(true);
    this.formError.set(null);
    this.message.set(null);
    try {
      const user = await this.api.createUser({ name: this.name, email: this.email, role: this.role, password: this.password });
      this.show(`Added ${user.name} as ${roleLabel(user.role)}. Share the password with them so they can sign in.`);
      this.name = this.email = this.password = '';
      this.role = 'Employee';
      await this.load();
    } catch (err) {
      this.formError.set(errorMessage(err));
    } finally {
      this.saving.set(false);
    }
  }

  protected async changeRole(user: User, role: UserRole): Promise<void> {
    if (role === user.role) return;
    try {
      await this.api.changeRole(user.id, role);
      this.show(`${user.name} is now ${roleLabel(role)}.`);
    } catch (err) {
      this.show(errorMessage(err), true);
    }
    await this.load();
  }

  protected async resetPassword(user: User): Promise<void> {
    const password = prompt(`New password for ${user.name} (at least 8 characters):`);
    if (password === null) return;
    try {
      await this.api.resetPassword(user.id, password);
      this.show(`${user.name}'s password was changed. Share the new password with them.`);
    } catch (err) {
      this.show(errorMessage(err), true);
    }
  }

  protected async remove(user: User): Promise<void> {
    if (!confirm(`Remove ${user.name}? They won't be able to sign in any more.`)) return;
    try {
      await this.api.deleteUser(user.id);
      this.show(`${user.name} was removed.`);
    } catch (err) {
      this.show(errorMessage(err), true);
    }
    await this.load();
  }

  private async load(): Promise<void> {
    try {
      this.users.set(await this.api.getUsers());
    } catch (err) {
      this.show(errorMessage(err, 'Couldn’t load users.'), true);
    } finally {
      this.loaded.set(true);
    }
  }

  private show(text: string, error = false): void {
    this.message.set({ text, error });
  }
}
