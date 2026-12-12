import { Component, computed, ElementRef, inject, OnDestroy, OnInit, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { parseAnswer, Segment } from '../../core/answer-parser';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { ChatService } from '../../core/chat.service';
import { ChatTurn, Source } from '../../core/models';
import { StatusService } from '../../core/status.service';
import { StatusBanner } from '../../shared/status-banner';

interface Message {
  id: number;
  fromUser: boolean;
  text: string;
  segments: Segment[];
  sources: Source[];
  cited: number[];
  pending: boolean;
  error?: string;
}

@Component({
  selector: 'app-ask',
  imports: [FormsModule, RouterLink, StatusBanner],
  templateUrl: './ask.html',
  host: { class: 'page' },
})
export class Ask implements OnInit, OnDestroy {
  private readonly chat = inject(ChatService);
  private readonly statusService = inject(StatusService);
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);
  private readonly messagesElement = viewChild<ElementRef<HTMLElement>>('messagesList');
  private abort = new AbortController();
  private nextId = 1;

  protected readonly examples = [
    'What is our leave policy?',
    'How do I submit an expense claim?',
    'Who do I contact for IT help?',
  ];

  protected readonly messages = signal<Message[]>([]);
  protected readonly busy = signal(false);
  protected readonly selected = signal<{ messageId: number; number: number } | null>(null);
  protected readonly readyDocuments = computed(() => this.statusService.status()?.readyDocuments ?? null);
  protected question = '';

  /** The answer whose sources are open in the side panel. */
  protected readonly selectedMessage = computed(() => {
    const sel = this.selected();
    return sel ? this.messages().find((m) => m.id === sel.messageId) ?? null : null;
  });

  /** Sources the answer cited; if it cited none, every source that was found. */
  protected readonly shownSources = computed(() => {
    const message = this.selectedMessage();
    if (!message) return [];
    return message.cited.length > 0
      ? message.sources.filter((s) => message.cited.includes(s.number))
      : message.sources;
  });

  protected readonly selectedSource = computed(
    () => this.shownSources().find((s) => s.number === this.selected()?.number) ?? null,
  );

  protected readonly position = computed(() => {
    const source = this.selectedSource();
    return source ? this.shownSources().indexOf(source) + 1 : 0;
  });

  ngOnInit(): void {
    this.statusService.refresh();
  }

  ngOnDestroy(): void {
    this.abort.abort();
  }

  async ask(text: string): Promise<void> {
    const question = text.trim();
    if (this.busy() || !question) return;

    const history: ChatTurn[] = this.messages()
      .filter((m) => !m.error)
      .map((m) => ({ fromUser: m.fromUser, text: m.text }));
    const answer: Message = this.newMessage(false, '');
    answer.pending = true;
    this.messages.update((list) => [...list, this.newMessage(true, question), answer]);
    this.question = '';
    this.busy.set(true);
    this.scrollToEnd();

    try {
      for await (const event of this.chat.ask(question, history, this.abort.signal)) {
        switch (event.type) {
          case 'sources':
            answer.sources = event.data;
            break;
          case 'token':
            answer.text += event.data;
            answer.segments = parseAnswer(answer.text, answer.sources.length);
            break;
          case 'done':
            answer.cited = event.data;
            break;
          case 'error':
            answer.error = event.data;
            break;
        }
        this.refresh(answer);
      }
    } catch (err) {
      if ((err as Error).name === 'AbortError' || !this.auth.signedIn()) return;
      answer.error = 'Sorry, InWiki couldn’t answer. Check that the API is running, then try again.';
    } finally {
      answer.pending = false;
      this.refresh(answer);
      this.busy.set(false);
    }

    const first = this.shownSourcesOf(answer)[0];
    if (first) this.select(answer, first.number);
  }

  protected select(message: Message, number: number): void {
    this.selected.set({ messageId: message.id, number });
  }

  protected isSelected(message: Message, number: number): boolean {
    const sel = this.selected();
    return sel?.messageId === message.id && sel.number === number;
  }

  protected location(source: Source): string {
    return source.page ? `Page ${source.page}` : `Part ${source.chunkIndex + 1}`;
  }

  protected step(offset: number): void {
    const message = this.selectedMessage();
    const target = this.shownSources()[this.position() - 1 + offset];
    if (message && target) this.select(message, target.number);
  }

  private shownSourcesOf(message: Message): Source[] {
    return message.cited.length > 0 ? message.sources.filter((s) => message.cited.includes(s.number)) : message.sources;
  }

  private newMessage(fromUser: boolean, text: string): Message {
    return { id: this.nextId++, fromUser, text, segments: [], sources: [], cited: [], pending: false };
  }

  /** Replaces the message with a copy so signals see the change. */
  private refresh(message: Message): void {
    this.messages.update((list) => list.map((m) => (m.id === message.id ? { ...message } : m)));
    this.scrollToEnd();
  }

  private scrollToEnd(): void {
    requestAnimationFrame(() => {
      const element = this.messagesElement()?.nativeElement;
      if (element) element.scrollTop = element.scrollHeight;
    });
  }

  /** Editors and admins can open the original file at the cited page. */
  protected async openSource(source: Source): Promise<void> {
    try {
      await this.api.openFile(source.documentId, source.fileName, source.page);
    } catch {
      // The tab is closed again; nothing else to do.
    }
  }
}
