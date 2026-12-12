import { DatePipe } from '@angular/common';
import { Component, computed, inject, OnDestroy, OnInit, signal } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { InWikiDocument } from '../../core/models';
import { StatusService } from '../../core/status.service';
import { StatusBanner } from '../../shared/status-banner';

@Component({
  selector: 'app-documents',
  imports: [DatePipe, StatusBanner],
  templateUrl: './documents.html',
  host: { class: 'page' },
})
export class Documents implements OnInit, OnDestroy {
  private readonly api = inject(ApiService);
  private readonly statusService = inject(StatusService);
  private timer?: ReturnType<typeof setInterval>;

  protected readonly documents = signal<InWikiDocument[]>([]);
  protected readonly loaded = signal(false);
  protected readonly uploading = signal(false);
  protected readonly errors = signal<string[]>([]);
  private readonly hasWork = computed(() =>
    this.documents().some((d) => d.status === 'Queued' || d.status === 'Processing'),
  );

  async ngOnInit(): Promise<void> {
    await this.load();
    // Refresh every 2 seconds while documents are being processed in the background.
    this.timer = setInterval(() => {
      if (this.hasWork()) this.load();
    }, 2000);
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  protected async upload(input: HTMLInputElement): Promise<void> {
    const files = Array.from(input.files ?? []);
    input.value = '';
    if (files.length === 0) return;

    this.errors.set([]);
    this.uploading.set(true);
    try {
      const result = await this.api.uploadDocuments(files);
      this.errors.set(result.errors);
    } catch {
      this.errors.set(['Upload failed. Check that the files are under 20 MB and try again.']);
    } finally {
      this.uploading.set(false);
      await this.load();
    }
  }

  protected async retry(id: string): Promise<void> {
    await this.api.retryDocument(id);
    await this.load();
  }

  protected async remove(id: string): Promise<void> {
    await this.api.deleteDocument(id);
    await this.load();
  }

  protected formatSize(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
    return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
  }

  private async load(): Promise<void> {
    try {
      this.documents.set(await this.api.getDocuments());
      this.loaded.set(true);
      this.statusService.refresh();
    } catch {
      // The status banner already says when the API can't be reached.
    }
  }

  protected async open(doc: InWikiDocument): Promise<void> {
    try {
      await this.api.openFile(doc.id, doc.fileName);
    } catch {
      this.errors.set([`Couldn’t open ${doc.fileName}.`]);
    }
  }
}
