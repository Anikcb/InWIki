import { DatePipe } from '@angular/common';
import { Component, computed, inject, OnDestroy, OnInit, signal } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { errorMessage } from '../../core/auth.service';
import { InWikiDocument, Person, Visibility } from '../../core/models';
import { StatusService } from '../../core/status.service';
import { AccessPicker, describeAccess } from '../../shared/access-picker';
import { StatusBanner } from '../../shared/status-banner';

@Component({
  selector: 'app-documents',
  imports: [AccessPicker, DatePipe, StatusBanner],
  templateUrl: './documents.html',
  host: {
    class: 'page',
    // A file dropped next to the upload box would make the browser open it and leave the page.
    '(window:dragover)': 'ignoreDrop($event)',
    '(window:drop)': 'ignoreDrop($event)',
  },
})
export class Documents implements OnInit, OnDestroy {
  private readonly api = inject(ApiService);
  private readonly statusService = inject(StatusService);
  private timer?: ReturnType<typeof setInterval>;

  protected readonly documents = signal<InWikiDocument[]>([]);
  protected readonly loaded = signal(false);
  protected readonly uploading = signal(false);
  protected readonly errors = signal<string[]>([]);
  protected readonly people = signal<Person[]>([]);

  /** Who can use the next upload. Nothing is chosen at first: sharing is always a decision. */
  protected readonly uploadVisibility = signal<Visibility | null>(null);
  protected readonly uploadPersonId = signal<string | null>(null);
  protected readonly uploadReady = computed(
    () => this.uploadVisibility() !== null && (this.uploadVisibility() !== 'Person' || this.uploadPersonId() !== null),
  );

  /** The document whose access is being changed, with the choice so far. */
  protected readonly editing = signal<{ id: string; visibility: Visibility | null; personId: string | null } | null>(null);
  protected readonly saving = signal(false);
  protected readonly describeAccess = describeAccess;
  private readonly hasWork = computed(() =>
    this.documents().some((d) => d.status === 'Queued' || d.status === 'Processing'),
  );

  async ngOnInit(): Promise<void> {
    this.api.getPeople().then((people) => this.people.set(people)).catch(() => undefined);
    await this.load();
    // Refresh every 2 seconds while documents are being processed in the background.
    this.timer = setInterval(() => {
      if (this.hasWork()) this.load();
    }, 2000);
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  /** True while files are dragged over the upload box. */
  protected readonly dragging = signal(false);

  protected async upload(input: HTMLInputElement): Promise<void> {
    const files = Array.from(input.files ?? []);
    input.value = '';
    await this.uploadFiles(files);
  }

  protected onDragOver(event: DragEvent): void {
    if (!event.dataTransfer?.types.includes('Files')) return;
    // Without this the browser opens the dropped file instead of handing it to the page.
    event.preventDefault();
    event.dataTransfer.dropEffect = this.uploadReady() && !this.uploading() ? 'copy' : 'none';
    this.dragging.set(true);
  }

  protected ignoreDrop(event: DragEvent): void {
    if (!event.dataTransfer?.types.includes('Files') || event.defaultPrevented) return;
    event.preventDefault();
    event.dataTransfer.dropEffect = 'none';
  }

  protected onDragLeave(event: DragEvent): void {
    // Moving over a child of the box fires dragleave too; only stop when the pointer leaves the box.
    const box = event.currentTarget as HTMLElement;
    if (!box.contains(event.relatedTarget as Node | null)) this.dragging.set(false);
  }

  protected async onDrop(event: DragEvent): Promise<void> {
    event.preventDefault();
    this.dragging.set(false);
    const files = Array.from(event.dataTransfer?.files ?? []);
    if (files.length === 0 || this.uploading()) return;
    if (!this.uploadReady()) {
      this.errors.set(['First choose who can get answers from these files (step 1), then drop them again.']);
      return;
    }
    await this.uploadFiles(files);
  }

  private async uploadFiles(files: File[]): Promise<void> {
    const visibility = this.uploadVisibility();
    if (files.length === 0 || !visibility || !this.uploadReady()) return;

    this.errors.set([]);
    this.uploading.set(true);
    try {
      const result = await this.api.uploadDocuments(files, { visibility, personId: this.uploadPersonId() });
      this.errors.set(result.errors);
    } catch (err) {
      this.errors.set([errorMessage(err, 'Upload failed. Check that the files are under 20 MB and try again.')]);
    } finally {
      this.uploading.set(false);
      await this.load();
    }
  }

  protected startEditing(doc: InWikiDocument): void {
    this.editing.set({ id: doc.id, visibility: doc.visibility, personId: doc.personId });
  }

  protected editReady(): boolean {
    const edit = this.editing();
    return !!edit?.visibility && (edit.visibility !== 'Person' || !!edit.personId);
  }

  protected async saveAccess(): Promise<void> {
    const edit = this.editing();
    if (!edit?.visibility || !this.editReady()) return;
    this.saving.set(true);
    try {
      await this.api.changeDocumentAccess(edit.id, { visibility: edit.visibility, personId: edit.personId });
      this.editing.set(null);
      this.errors.set([]);
    } catch (err) {
      this.errors.set([errorMessage(err, 'Couldn’t change who can use this document.')]);
    } finally {
      this.saving.set(false);
      await this.load();
    }
  }

  protected setEditVisibility(visibility: Visibility | null): void {
    this.editing.update((e) => (e ? { ...e, visibility } : e));
  }

  protected setEditPerson(personId: string | null): void {
    this.editing.update((e) => (e ? { ...e, personId } : e));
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
