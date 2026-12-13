import { inject, Injectable } from '@angular/core';
import { AuthService, UserFacingError } from './auth.service';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { ChatEvent, Conversation, ConversationSummary } from './models';

/**
 * Asks a question and streams the answer, and reads the user's saved chats.
 * Without a conversation id, the question starts a new chat.
 * The API answers with Server-Sent Events. EventSource only supports GET,
 * so this reads the POST response stream with fetch and parses the events itself.
 */
@Injectable({ providedIn: 'root' })
export class ChatService {
  private readonly auth = inject(AuthService);
  private readonly http = inject(HttpClient);

  list(): Promise<ConversationSummary[]> {
    return firstValueFrom(this.http.get<ConversationSummary[]>('/api/conversations'));
  }

  get(id: string): Promise<Conversation> {
    return firstValueFrom(this.http.get<Conversation>(`/api/conversations/${id}`));
  }

  rename(id: string, title: string): Promise<ConversationSummary> {
    return firstValueFrom(this.http.put<ConversationSummary>(`/api/conversations/${id}`, { title }));
  }

  delete(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/conversations/${id}`));
  }

  async *ask(question: string, conversationId: string | null, signal?: AbortSignal): AsyncGenerator<ChatEvent> {
    const response = await fetch('/api/chat', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${this.auth.token()}` },
      body: JSON.stringify({ question, conversationId }),
      signal,
    });
    if (response.status === 401) {
      this.auth.signOut();
      throw new Error('Your sign-in has expired. Please sign in again.');
    }
    if (!response.ok || !response.body) {
      // The API explains refusals (too many questions, a question that's too long) in ProblemDetails.
      const problem = await response.json().catch(() => null);
      const detail = typeof problem?.detail === 'string' ? problem.detail : null;
      if (response.status === 429) {
        throw new ChatLimitError(
          detail ?? 'You’re asking very quickly. Please wait a moment and try again.',
          typeof problem?.retryAfterSeconds === 'number' ? problem.retryAfterSeconds : null,
          typeof problem?.limitPerMinute === 'number' ? problem.limitPerMinute : 0,
        );
      }
      if (detail) throw new UserFacingError(detail);
      throw new Error(`Chat request failed with status ${response.status}`);
    }

    const left = response.headers.get('X-Questions-Left');
    const perMinute = response.headers.get('X-Questions-Per-Minute');
    if (left !== null && perMinute !== null) {
      yield { type: 'limit', data: { left: Number(left), perMinute: Number(perMinute) } };
    }

    const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
    let buffer = '';
    while (true) {
      const { done, value } = await reader.read();
      if (done) break;
      buffer += value.replace(/\r\n/g, '\n');

      // Events are separated by a blank line.
      let end: number;
      while ((end = buffer.indexOf('\n\n')) >= 0) {
        const event = parseEvent(buffer.slice(0, end));
        buffer = buffer.slice(end + 2);
        if (event) yield event;
      }
    }
  }
}

export function parseEvent(block: string): ChatEvent | null {
  let type = 'message';
  const data: string[] = [];
  for (const line of block.split('\n')) {
    if (line.startsWith('event:')) type = line.slice(6).trim();
    else if (line.startsWith('data:')) data.push(line.slice(5).replace(/^ /, ''));
  }
  if (data.length === 0) return null;
  return { type, data: JSON.parse(data.join('\n')) } as ChatEvent;
}

/**
 * The API refused the question because of the chat limit. Nothing was saved.
 * retryAfterSeconds is null when the refusal is "one answer at a time", which has no fixed wait.
 */
export class ChatLimitError extends UserFacingError {
  constructor(message: string, readonly retryAfterSeconds: number | null, readonly limitPerMinute: number) {
    super(message);
  }
}
