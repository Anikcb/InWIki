import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { parseAnswer, Segment } from './answer-parser';
import { AuthService, errorMessage } from './auth.service';
import { ChatLimitError, ChatService } from './chat.service';
import { ConversationSummary, Source, StoredMessage } from './models';

export interface ChatMessage {
  key: number;
  fromUser: boolean;
  text: string;
  segments: Segment[];
  sources: Source[];
  cited: number[];
  pending: boolean;
  /** While waiting: searching the documents, or the search is done and the answer is being written. */
  stage?: 'searching' | 'writing';
  error?: string;
}

/** One open chat. A new chat has no id until the API saves its first question. */
/** Why the last question was refused by the chat limit, and when asking works again. */
export interface ChatCooldown {
  message: string;
  /** When asking works again (ms since epoch), or null for "wait until your other answer finishes". */
  until: number | null;
  limitPerMinute: number;
}

export interface ChatState {
  key: string;
  id: string | null;
  title: string;
  messages: ChatMessage[];
  busy: boolean;
  loading: boolean;
  loadError?: string;
}

/**
 * The user's chats, kept for the whole app session. The Ask page only shows them, so leaving it
 * (for Documents, say) doesn't lose a chat, and an answer keeps streaming in the meantime.
 * Everything is also saved by the API, so chats survive a reload and other devices see them.
 */
@Injectable({ providedIn: 'root' })
export class ChatStore {
  private readonly api = inject(ChatService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  private readonly chats = signal<ReadonlyMap<string, ChatState>>(new Map());
  private readonly activeKey = signal<string | null>(null);
  private readonly aborts = new Set<AbortController>();
  private nextMessage = 1;
  private nextDraft = 1;
  private owner: string | null = null;

  /** Set while the chat limit refuses questions. Shared by every chat: the limit is per person. */
  readonly cooldown = signal<ChatCooldown | null>(null);
  /** Seconds until asking works again, counted down every second. 0 when not waiting on a clock. */
  readonly waitSeconds = signal(0);
  /** How many questions are left this minute, after the last one. Shown when it gets low. */
  readonly questionsLeft = signal<{ left: number; perMinute: number } | null>(null);
  private cooldownTimer: ReturnType<typeof setInterval> | undefined;
  private questionsLeftTimer: ReturnType<typeof setTimeout> | undefined;

  readonly conversations = signal<ConversationSummary[]>([]);
  readonly listLoaded = signal(false);
  readonly listError = signal<string | null>(null);

  /** The chat on screen. */
  readonly active = computed(() => {
    const key = this.activeKey();
    return key ? this.chats().get(key) ?? null : null;
  });

  /** Where "Ask" in the menu goes: back to the open chat, or a new one. */
  readonly activeLink = computed(() => {
    const id = this.active()?.id;
    return id ? ['/chat', id] : ['/'];
  });

  constructor() {
    // A different user (or none) must never see the previous user's chats. Signing out clears
    // everything; the first sign-in has nothing to clear (and must not wipe the chat the Ask page
    // just opened).
    effect(() => {
      const userId = this.auth.user()?.id ?? null;
      untracked(() => {
        if (userId === this.owner) return;
        if (this.owner !== null) this.reset();
        this.owner = userId;
      });
    });
  }

  async loadList(): Promise<void> {
    try {
      this.conversations.set(await this.api.list());
      this.listError.set(null);
    } catch (err) {
      this.listError.set(errorMessage(err, 'Couldn’t load your chats.'));
    } finally {
      this.listLoaded.set(true);
    }
  }

  /** Shows an empty new chat, reusing one that is already empty. */
  startNew(): void {
    const current = this.active();
    if (current && current.id === null && current.messages.length === 0) return;
    const key = `draft-${this.nextDraft++}`;
    this.put({ key, id: null, title: 'New chat', messages: [], busy: false, loading: false });
    this.activeKey.set(key);
  }

  /** Shows a saved chat, loading it from the API the first time. */
  async open(id: string): Promise<void> {
    this.activeKey.set(id);
    const known = this.chats().get(id);
    if (known && !known.loadError) return;

    const title = this.conversations().find((c) => c.id === id)?.title ?? 'Chat';
    this.put({ key: id, id, title, messages: [], busy: false, loading: true });
    try {
      const conversation = await this.api.get(id);
      this.update(id, (c) => ({ ...c, title: conversation.title, loading: false, messages: conversation.messages.map((m) => this.fromStored(m)) }));
    } catch (err) {
      this.update(id, (c) => ({ ...c, loading: false, loadError: errorMessage(err, 'Couldn’t load this chat.') }));
    }
  }

  /**
   * Asks in the chat on screen. Returns the finished answer, or null if nothing was asked; when the
   * chat limit refused the question, {@link cooldown} says why.
   */
  async ask(text: string): Promise<ChatMessage | null> {
    const question = text.trim();
    if (!question || this.waitSeconds() > 0) return null;
    this.clearCooldown();
    if (!this.active()) this.startNew();
    const chat = this.active()!;
    if (chat.busy || chat.loading || chat.loadError) return null;

    let key = chat.key;
    const asked = this.newMessage(true, question);
    const answer: ChatMessage = { ...this.newMessage(false, ''), pending: true, stage: 'searching' };
    this.update(key, (c) => ({ ...c, busy: true, messages: [...c.messages, asked, answer] }));

    const abort = new AbortController();
    this.aborts.add(abort);
    const setAnswer = (change: Partial<ChatMessage>) => {
      Object.assign(answer, change);
      this.update(key, (c) => ({ ...c, messages: c.messages.map((m) => (m.key === answer.key ? { ...answer } : m)) }));
    };

    try {
      for await (const event of this.api.ask(question, chat.id, abort.signal)) {
        switch (event.type) {
          case 'conversation':
            key = this.saved(key, event.data.id, event.data.title);
            break;
          case 'sources':
            setAnswer({ sources: event.data, stage: 'writing' });
            break;
          case 'token':
            setAnswer({ text: answer.text + event.data, segments: parseAnswer(answer.text + event.data, answer.sources.length) });
            break;
          case 'done':
            setAnswer({ cited: event.data });
            break;
          case 'error':
            setAnswer({ error: event.data });
            break;
          case 'limit':
            this.showQuestionsLeft(event.data);
            break;
        }
      }
    } catch (err) {
      if ((err as Error).name === 'AbortError' || !this.auth.signedIn()) return null;
      if (err instanceof ChatLimitError) {
        // Nothing was saved, so take the question back off the screen: the page puts it back in the box.
        this.update(key, (c) => ({ ...c, busy: false, messages: c.messages.filter((m) => m !== asked && m.key !== answer.key) }));
        this.startCooldown(err);
        return null;
      }
      setAnswer({ error: errorMessage(err, 'Sorry, InWiki couldn’t answer. Check that the API is running, then try again.') });
    } finally {
      this.aborts.delete(abort);
      if (this.chats().has(key)) {
        setAnswer({ pending: false });
        this.update(key, (c) => ({ ...c, busy: false }));
      }
    }
    this.touch(key);
    return answer;
  }

  async rename(id: string, title: string): Promise<void> {
    const saved = await this.api.rename(id, title);
    this.conversations.update((list) => list.map((c) => (c.id === id ? { ...c, title: saved.title } : c)));
    if (this.chats().has(id)) this.update(id, (c) => ({ ...c, title: saved.title }));
  }

  async delete(id: string): Promise<void> {
    await this.api.delete(id);
    this.conversations.update((list) => list.filter((c) => c.id !== id));
    const chats = new Map(this.chats());
    chats.delete(id);
    this.chats.set(chats);
  }

  /** The API saved the first question: the draft becomes a saved chat with an id. */
  private saved(key: string, id: string, title: string): string {
    if (key === id) return key;
    const chats = new Map(this.chats());
    const state = chats.get(key);
    chats.delete(key);
    if (state) chats.set(id, { ...state, key: id, id, title });
    this.chats.set(chats);
    this.conversations.update((list) => [{ id, title, updatedAt: new Date().toISOString() }, ...list.filter((c) => c.id !== id)]);

    // If the user is still looking at this chat, give it its own address (/chat/:id).
    if (this.activeKey() === key) {
      this.activeKey.set(id);
      if (this.router.url === '/') this.router.navigate(['/chat', id], { replaceUrl: true });
    }
    return id;
  }

  /** Moves a chat to the top of the list after a new message. */
  private touch(key: string): void {
    const id = this.chats().get(key)?.id;
    if (!id) return;
    this.conversations.update((list) => {
      const item = list.find((c) => c.id === id);
      return item ? [{ ...item, updatedAt: new Date().toISOString() }, ...list.filter((c) => c.id !== id)] : list;
    });
  }

  private startCooldown(err: ChatLimitError): void {
    this.clearCooldown();
    this.questionsLeft.set(null);
    const until = err.retryAfterSeconds !== null ? Date.now() + err.retryAfterSeconds * 1000 : null;
    this.cooldown.set({ message: err.message, until, limitPerMinute: err.limitPerMinute });
    if (until === null) return;

    const tick = () => {
      const seconds = Math.ceil((until - Date.now()) / 1000);
      if (seconds > 0) this.waitSeconds.set(seconds);
      else this.clearCooldown();
    };
    tick();
    this.cooldownTimer = setInterval(tick, 250);
  }

  /** Clears the refusal notice. */
  clearCooldown(): void {
    clearInterval(this.cooldownTimer);
    this.cooldownTimer = undefined;
    this.cooldown.set(null);
    this.waitSeconds.set(0);
  }

  private showQuestionsLeft(limit: { left: number; perMinute: number }): void {
    this.questionsLeft.set(limit);
    // A minute after the last question, the full limit is back.
    clearTimeout(this.questionsLeftTimer);
    this.questionsLeftTimer = setTimeout(() => this.questionsLeft.set(null), 60_000);
  }

  private reset(): void {
    this.clearCooldown();
    clearTimeout(this.questionsLeftTimer);
    this.questionsLeft.set(null);
    this.aborts.forEach((a) => a.abort());
    this.aborts.clear();
    this.chats.set(new Map());
    this.activeKey.set(null);
    this.conversations.set([]);
    this.listLoaded.set(false);
    this.listError.set(null);
  }

  private put(state: ChatState): void {
    this.chats.set(new Map(this.chats()).set(state.key, state));
  }

  private update(key: string, change: (state: ChatState) => ChatState): void {
    const state = this.chats().get(key);
    if (state) this.put(change(state));
  }

  private newMessage(fromUser: boolean, text: string): ChatMessage {
    return { key: this.nextMessage++, fromUser, text, segments: [], sources: [], cited: [], pending: false };
  }

  private fromStored(m: StoredMessage): ChatMessage {
    return {
      key: this.nextMessage++,
      fromUser: m.fromUser,
      text: m.text,
      segments: m.fromUser ? [] : parseAnswer(m.text, m.sources.length),
      sources: m.sources,
      cited: m.cited,
      pending: false,
      error: m.error ?? undefined,
    };
  }
}
