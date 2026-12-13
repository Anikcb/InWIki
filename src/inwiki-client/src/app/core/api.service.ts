import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AiStatus, DocumentAccess, InWikiDocument, Invitation, Person, UploadResult, User, UserRole } from './models';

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

  uploadDocuments(files: File[], access: DocumentAccess): Promise<UploadResult> {
    const form = new FormData();
    files.forEach((file) => form.append('files', file, file.name));
    form.append('visibility', access.visibility);
    if (access.personId) form.append('personId', access.personId);
    return firstValueFrom(this.http.post<UploadResult>('/api/documents', form));
  }

  changeDocumentAccess(id: string, access: DocumentAccess): Promise<void> {
    return firstValueFrom(this.http.put<void>(`/api/documents/${id}/access`, access));
  }

  getPeople(): Promise<Person[]> {
    return firstValueFrom(this.http.get<Person[]>('/api/documents/people'));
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
  async openFile(documentId: string, fileName: string, page?: number | null): Promise<void> {
    // Open the tab now, while the click still counts as a user action, so popup blockers allow it.
    const tab = window.open('', '_blank');
    try {
      const blob = await firstValueFrom(this.http.get(`/api/documents/${documentId}/file`, { responseType: 'blob' }));
      const url = URL.createObjectURL(blob);
      if (tab) {
        tab.location.href = url + (page ? `#page=${page}` : '');
      } else {
        // Popups are blocked: download the file instead of leaving the app.
        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
        link.click();
      }
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
    } catch (error) {
      tab?.close();
      throw error;
    }
  }

  // User accounts (admins only).

  getUsers(): Promise<User[]> {
    return firstValueFrom(this.http.get<User[]>('/api/users'));
  }

  createUser(user: { name: string; jobTitle: string; email: string; role: UserRole; password: string }): Promise<User> {
    return firstValueFrom(this.http.post<User>('/api/users', user));
  }

  /** Adds someone without a password and emails them a link to choose their own. */
  inviteUser(user: { name: string; jobTitle: string; email: string; role: UserRole }): Promise<Invitation> {
    return firstValueFrom(this.http.post<Invitation>('/api/users/invite', user));
  }

  resendInvitation(id: string): Promise<Invitation> {
    return firstValueFrom(this.http.post<Invitation>(`/api/users/${id}/invite`, {}));
  }

  updateUser(id: string, changes: { role: UserRole; jobTitle: string | null }): Promise<User> {
    return firstValueFrom(this.http.put<User>(`/api/users/${id}`, changes));
  }

  resetPassword(id: string, newPassword: string): Promise<void> {
    return firstValueFrom(this.http.post<void>(`/api/users/${id}/password`, { newPassword }));
  }

  deleteUser(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/users/${id}`));
  }
}
