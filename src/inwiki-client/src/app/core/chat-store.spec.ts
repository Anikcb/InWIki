import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from './auth.service';
import { ChatStore } from './chat-store';
import { ChatLimitError, ChatService } from './chat.service';
import { Conversation, LoginResponse } from './models';

function signInAs(id: string): void {
  const response: LoginResponse = {
    token: `token-${id}`,
    expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
    user: {
      id, name: 'Test', email: 't@example.test', jobTitle: null, role: 'Member',
      canManageDocuments: false, canManageUsers: false, passwordSet: true, createdAt: '',
    },
  };
  localStorage.setItem('inwiki.session', JSON.stringify(response));
}

describe('ChatStore', () => {
  beforeEach(() => {
    localStorage.clear();
    signInAs('user-1');
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: 'login', children: [] }]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  afterEach(() => localStorage.clear());

  it('forgets every chat when the user signs out', () => {
    const store = TestBed.inject(ChatStore);
    TestBed.tick();
    store.conversations.set([{ id: 'c1', title: 'Salaries', updatedAt: '' }]);
    store.startNew();

    TestBed.inject(AuthService).signOut(false);
    TestBed.tick();

    expect(store.conversations()).toEqual([]);
    expect(store.active()).toBeNull();
  });

  it('keeps the open chat when the first user signs in', () => {
    localStorage.clear();
    const store = TestBed.inject(ChatStore);
    TestBed.tick();
    store.startNew();
    const opened = store.active();

    signInAs('user-1');
    // The service reads the session at startup, so sign in through it as the login page does.
    (TestBed.inject(AuthService) as unknown as { restore(): void }).restore();
    TestBed.tick();

    expect(store.active()).toBe(opened);
  });

  it('reuses an empty new chat instead of making another', () => {
    const store = TestBed.inject(ChatStore);
    store.startNew();
    const first = store.active();

    store.startNew();

    expect(store.active()).toBe(first);
    expect(store.activeLink()).toEqual(['/']);
  });

  it('opens a saved chat with its answers and sources', async () => {
    const store = TestBed.inject(ChatStore);
    const http = TestBed.inject(HttpTestingController);
    const saved: Conversation = {
      id: 'c1',
      title: 'Sick days',
      updatedAt: '',
      messages: [
        { id: 1, fromUser: true, text: 'How many sick days?', sources: [], cited: [], error: null, createdAt: '' },
        {
          id: 2, fromUser: false, text: 'Ten [1].', cited: [1], error: null, createdAt: '',
          sources: [{ number: 1, documentId: 'd1', fileName: 'handbook.pdf', page: 3, chunkIndex: 0, text: 'Ten days.', score: 0.9 }],
        },
      ],
    };

    const opening = store.open('c1');
    expect(store.active()?.loading).toBe(true);
    http.expectOne('/api/conversations/c1').flush(saved);
    await opening;

    const chat = store.active()!;
    expect(chat.title).toBe('Sick days');
    expect(chat.messages.map((m) => m.text)).toEqual(['How many sick days?', 'Ten [1].']);
    expect(chat.messages[1].segments.some((s) => s.kind === 'citation')).toBe(true);
    expect(store.activeLink()).toEqual(['/chat', 'c1']);
  });

  it('shows an error for a chat that is gone', async () => {
    const store = TestBed.inject(ChatStore);
    const http = TestBed.inject(HttpTestingController);

    const opening = store.open('missing');
    http.expectOne('/api/conversations/missing').flush({ detail: 'Chat not found.' }, { status: 404, statusText: 'Not Found' });
    await opening;

    expect(store.active()?.loadError).toBe('Chat not found.');
  });

  it('takes a refused question off the screen and counts down', async () => {
    const store = TestBed.inject(ChatStore);
    const api = TestBed.inject(ChatService);
    // eslint-disable-next-line require-yield
    api.ask = async function* () {
      throw new ChatLimitError('You can ask up to 10 questions a minute.', 5, 10);
    };
    store.startNew();

    const answer = await store.ask('Where do I park?');

    expect(answer).toBeNull();
    expect(store.active()!.messages).toEqual([]);
    expect(store.active()!.busy).toBe(false);
    expect(store.cooldown()?.limitPerMinute).toBe(10);
    expect(store.waitSeconds()).toBe(5);
    expect(await store.ask('Again?')).toBeNull(); // refused on the page, without asking the API

    store.clearCooldown();
    expect(store.waitSeconds()).toBe(0);
  });

  it('remembers how many questions are left', async () => {
    const store = TestBed.inject(ChatStore);
    const api = TestBed.inject(ChatService);
    api.ask = async function* () {
      yield { type: 'limit' as const, data: { left: 2, perMinute: 10 } };
      yield { type: 'done' as const, data: [] };
    };
    store.startNew();

    await store.ask('Where do I park?');

    expect(store.questionsLeft()).toEqual({ left: 2, perMinute: 10 });
    store.clearCooldown();
  });
});
