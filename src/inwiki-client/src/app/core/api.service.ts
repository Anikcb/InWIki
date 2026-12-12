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

  fileUrl(documentId: string, page?: number | null): string {
    return `/api/documents/${documentId}/file` + (page ? `#page=${page}` : '');
  }
}
