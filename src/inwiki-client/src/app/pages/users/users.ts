import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { AuthService, errorMessage } from '../../core/auth.service';
import { Invitation, roleDescription, ROLES, User, UserRole } from '../../core/models';

/** Admins invite or add people, set their role and job title, reset passwords and remove accounts. */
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
  protected readonly roleDescription = roleDescription;

  protected readonly users = signal<User[]>([]);
  protected readonly loaded = signal(false);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly emailEnabled = signal(false);
  /** An invitation link to pass on by hand, when it couldn't be emailed. */
  protected readonly shareLink = signal<{ name: string; link: string } | null>(null);
  protected readonly copied = signal(false);

  /** Invite by email (they choose their password), or set a password now and share it. */
  protected access: 'invite' | 'password' = 'invite';

  protected name = '';
  protected jobTitle = '';
  protected email = '';
  protected role: UserRole = 'Member';
  protected password = '';

  async ngOnInit(): Promise<void> {
    await Promise.all([this.load(), this.loadEmailStatus()]);
  }

  protected isMe(user: User): boolean {
    return user.id === this.auth.user()?.id;
  }

  protected async add(): Promise<void> {
    this.saving.set(true);
    this.formError.set(null);
    this.message.set(null);
    this.shareLink.set(null);
    try {
      const details = { name: this.name, jobTitle: this.jobTitle, email: this.email, role: this.role };
      if (this.access === 'invite') {
        this.showInvitation(await this.api.inviteUser(details), 'Invited');
      } else {
        const user = await this.api.createUser({ ...details, password: this.password });
        this.show(`Added ${user.name} as ${user.role}. Share the password with them so they can sign in.`);
      }
      this.name = this.jobTitle = this.email = this.password = '';
      this.role = 'Member';
      await this.load();
    } catch (err) {
      this.formError.set(errorMessage(err));
    } finally {
      this.saving.set(false);
    }
  }

  protected async changeRole(user: User, role: UserRole): Promise<void> {
    if (role === user.role) return;
    await this.save(user, { role, jobTitle: user.jobTitle }, `${user.name} is now ${role}.`);
  }

  protected async changeJobTitle(user: User, value: string): Promise<void> {
    const jobTitle = value.trim() || null;
    if (jobTitle === user.jobTitle) return;
    await this.save(user, { role: user.role, jobTitle }, `Saved ${user.name}'s job title.`);
    // If you changed your own job title, show it in the menu too.
    if (this.isMe(user)) await this.auth.refreshUser();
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

  protected async resendInvitation(user: User): Promise<void> {
    this.shareLink.set(null);
    try {
      this.showInvitation(await this.api.resendInvitation(user.id), 'Sent a new invitation to');
    } catch (err) {
      this.show(errorMessage(err), true);
    }
  }

  protected async copyLink(link: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(link);
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // Clipboard access can be blocked; the link is selectable on the page.
    }
  }

  private showInvitation(invitation: Invitation, verb: string): void {
    const { user } = invitation;
    if (invitation.emailSent) {
      this.show(`${verb} ${user.name} (${user.email}) as ${user.role}. They'll get an email to choose their password.`);
    } else {
      this.show(
        invitation.emailError
          ? `${user.name} was added, but ${invitation.emailError.charAt(0).toLowerCase()}${invitation.emailError.slice(1)} Send them this link instead.`
          : `Added ${user.name} as ${user.role}. Email isn't set up, so send them this link to choose their password.`,
        !!invitation.emailError,
      );
      if (invitation.link) this.shareLink.set({ name: user.name, link: invitation.link });
    }
  }

  private async loadEmailStatus(): Promise<void> {
    try {
      this.emailEnabled.set((await this.auth.getSetupStatus()).emailEnabled);
    } catch {
      // Keep the default: invitations still work, with a link to copy.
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

  private async save(user: User, changes: { role: UserRole; jobTitle: string | null }, success: string): Promise<void> {
    try {
      await this.api.updateUser(user.id, changes);
      this.show(success);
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
