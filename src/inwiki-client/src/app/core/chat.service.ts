import { inject, Injectable } from '@angular/core';
import { AuthService } from './auth.service';
import { ChatEvent, ChatTurn } from './models';

/**
 * Asks a question and streams the answer.
 * The API answers with Server-Sent Events. EventSource only supports GET,
 * so this reads the POST response stream with fetch and parses the events itself.
 */
@Injectable({ providedIn: 'root' })
export class ChatService {
  private readonly auth = inject(AuthService);

  async *ask(question: string, history: ChatTurn[], signal?: AbortSignal): AsyncGenerator<ChatEvent> {
    const response = await fetch('/api/chat', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${this.auth.token()}` },
      body: JSON.stringify({ question, history }),
      signal,
    });
    if (response.status === 401) {
      this.auth.signOut();
      throw new Error('Your sign-in has expired. Please sign in again.');
    }
    if (!response.ok || !response.body) {
      throw new Error(`Chat request failed with status ${response.status}`);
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
