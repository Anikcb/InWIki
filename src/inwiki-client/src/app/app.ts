import { Component, computed, effect, inject, untracked } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { roleLabel } from './core/models';
import { StatusService } from './core/status.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
})
export class App {
  protected readonly auth = inject(AuthService);
  private readonly status = inject(StatusService);

  protected readonly initials = computed(() => {
    const words = (this.auth.user()?.name ?? '').split(/\s+/).filter(Boolean);
    return ((words[0]?.[0] ?? '') + (words.length > 1 ? words[words.length - 1][0] : '')).toUpperCase() || '?';
  });

  protected readonly accountLabel = computed(() => {
    const user = this.auth.user();
    return user ? `${user.name} (${roleLabel(user.role)})` : '';
  });

  constructor() {
    // Check the AI status and the user's current role whenever someone signs in; stop when they sign out.
    // Only signedIn() is tracked: the calls run untracked so they can't re-trigger this effect.
    effect(() => {
      const signedIn = this.auth.signedIn();
      untracked(() => {
        if (signedIn) {
          this.status.refresh();
          this.auth.refreshUser();
        } else {
          this.status.stop();
        }
      });
    });
  }
}
