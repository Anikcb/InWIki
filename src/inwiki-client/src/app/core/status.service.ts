import { HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { ApiService } from './api.service';
import { AiStatus } from './models';

/** Polls /api/status until the AI models are ready, so pages can show a banner meanwhile. */
@Injectable({ providedIn: 'root' })
export class StatusService {
  private readonly api = inject(ApiService);
  private timer?: ReturnType<typeof setTimeout>;

  readonly status = signal<AiStatus | null>(null);
  readonly unreachable = signal(false);

  /** Stops polling, for example after signing out. */
  stop(): void {
    clearTimeout(this.timer);
    this.status.set(null);
    this.unreachable.set(false);
  }

  async refresh(): Promise<void> {
    clearTimeout(this.timer);
    try {
      const status = await this.api.getStatus();
      this.status.set(status);
      this.unreachable.set(false);
      if (status.ready) return;
    } catch (error) {
      // 401 means signed out (the interceptor handles it): stop instead of retrying.
      if (error instanceof HttpErrorResponse && error.status === 401) return;
      this.unreachable.set(true);
    }
    this.timer = setTimeout(() => this.refresh(), 3000);
  }
}
