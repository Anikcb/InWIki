import { Component, computed, inject } from '@angular/core';
import { StatusService } from '../core/status.service';

@Component({
  selector: 'app-status-banner',
  template: `
    @if (message(); as text) {
      <div class="banner" role="status">
        <span class="spinner" aria-hidden="true"></span>
        {{ text }}
      </div>
    }
  `,
})
export class StatusBanner {
  private readonly statusService = inject(StatusService);

  protected readonly message = computed(() => {
    if (this.statusService.unreachable()) return 'Can’t reach the InWiki API. Retrying…';
    const status = this.statusService.status();
    return status && !status.ready ? status.message : null;
  });
}
