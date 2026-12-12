import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AiStatus, InWikiDocument, UploadResult } from './models';

/** Calls the InWiki Web API. In development /api is proxied to the .NET app (proxy.conf.json). */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  getStatus(): Promise<AiStatus> {
    return firstValueFrom(this.http.get<AiStatus>('/api/status'));
  }

  getDocuments(): Promise<InWikiDocument[]> {
    return firstValueFrom(this.http.get<InWikiDocument[]>('/api/documents'));
  }

  uploadDocuments(files: File[]): Promise<UploadResult> {
    const form = new FormData();
    files.forEach((file) => form.append('files', file, file.name));
    return firstValueFrom(this.http.post<UploadResult>('/api/documents', form));
  }

  retryDocument(id: string): Promise<void> {
    return firstValueFrom(this.http.post<void>(`/api/documents/${id}/retry`, null));
  }

  deleteDocument(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/documents/${id}`));
  }

  /**
   * Opens the original file in a new tab. A plain link can't send the sign-in token,
   * so the file is downloaded with it and shown from a temporary blob URL.
   */
  async openFile(documentId: string, page?: number | null): Promise<void> {
    // Open the tab now, while the click still counts as a user action, so popup blockers allow it.
    const tab = window.open('', '_blank');
    try {
      const blob = await firstValueFrom(this.http.get(`/api/documents/${documentId}/file`, { responseType: 'blob' }));
      const url = URL.createObjectURL(blob);
      if (tab) tab.location.href = url + (page ? `#page=${page}` : '');
      else window.location.href = url;
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
    } catch (error) {
      tab?.close();
      throw error;
    }
  }
}
