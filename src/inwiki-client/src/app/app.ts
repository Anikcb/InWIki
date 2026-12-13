import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { ChatStore } from './core/chat-store';
import { StatusService } from './core/status.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
})
export class App {
  protected readonly auth = inject(AuthService);
  private readonly status = inject(StatusService);
  /** "Ask" in the menu goes back to the chat you had open. */
  protected readonly chats = inject(ChatStore);
  private readonly url = signal('/');
  protected readonly onAskPage = computed(() => this.url() === '/' || this.url().startsWith('/chat/'));

  protected readonly initials = computed(() => {
    const words = (this.auth.user()?.name ?? '').split(/\s+/).filter(Boolean);
    return ((words[0]?.[0] ?? '') + (words.length > 1 ? words[words.length - 1][0] : '')).toUpperCase() || '?';
  });

  protected readonly accountLabel = computed(() => {
    const user = this.auth.user();
    return user ? `${user.name} (${user.jobTitle ? `${user.jobTitle}, ` : ''}${user.role})` : '';
  });

  constructor() {
    const router = inject(Router);
    router.events.subscribe((e) => {
      if (e instanceof NavigationEnd) this.url.set(e.urlAfterRedirects.split(/[?#]/)[0]);
    });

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
