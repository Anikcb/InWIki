import { DatePipe } from '@angular/common';
import { Component, computed, effect, ElementRef, inject, input, OnInit, signal, untracked, viewChild } from '@angular/core';
import { FormsModule, NgModel } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { AuthService, errorMessage } from '../../core/auth.service';
import { ChatMessage, ChatStore } from '../../core/chat-store';
import { ConversationSummary, Source } from '../../core/models';
import { StatusService } from '../../core/status.service';
import { StatusBanner } from '../../shared/status-banner';

@Component({
  selector: 'app-ask',
  imports: [DatePipe, FormsModule, RouterLink, StatusBanner],
  templateUrl: './ask.html',
  host: { class: 'page' },
})
export class Ask implements OnInit {
  protected readonly store = inject(ChatStore);
  private readonly router = inject(Router);
  private readonly statusService = inject(StatusService);
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);
  private readonly messagesElement = viewChild<ElementRef<HTMLElement>>('messagesList');
  private readonly questionInput = viewChild('questionModel', { read: NgModel });

  /** The saved chat to show (/chat/:id). Without it, a new chat. */
  readonly id = input<string>();

  protected readonly examples = [
    'What is our leave policy?',
    'How do I submit an expense claim?',
    'Who do I contact for IT help?',
  ];

  protected readonly chat = this.store.active;
  protected readonly messages = computed(() => this.chat()?.messages ?? []);
  protected readonly busy = computed(() => this.chat()?.busy ?? false);
  protected readonly selected = signal<{ messageKey: number; number: number } | null>(null);
  protected readonly listMessage = signal<string | null>(null);
  protected readonly readyDocuments = computed(() => this.statusService.status()?.readyDocuments ?? null);
  protected question = '';

  /** The answer whose sources are open in the side panel. */
  protected readonly selectedMessage = computed(() => {
    const sel = this.selected();
    return sel ? this.messages().find((m) => m.key === sel.messageKey) ?? null : null;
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

  constructor() {
    // Open the chat in the address, or a new one. A different chat starts with no source open.
    effect(() => {
      const id = this.id();
      untracked(() => {
        this.selected.set(null);
        if (id) this.store.open(id);
        else this.store.startNew();
      });
    });

    // Follow new messages as they stream in.
    effect(() => {
      this.messages();
      untracked(() => this.scrollToEnd());
    });
  }

  ngOnInit(): void {
    this.statusService.refresh();
    if (!this.store.listLoaded()) this.store.loadList();
  }

  async ask(text: string): Promise<void> {
    if (this.busy() || !text.trim() || this.store.waitSeconds() > 0) return;
    // Clear the box through its form control. Setting only the field can be missed when Enter
    // comes before the screen has caught up with the typing.
    this.question = '';
    this.questionInput()?.control.setValue('');
    const answer = await this.store.ask(text);

    // Refused by the chat limit: nothing was asked, so give the question back to edit or send later.
    if (!answer && this.store.cooldown() && !this.question) {
      this.question = text;
      this.questionInput()?.control.setValue(text);
    }

    // Show the first source, if this chat is still on screen.
    const first = answer ? this.shownSourcesOf(answer)[0] : undefined;
    if (answer && first && this.messages().some((m) => m.key === answer.key)) this.select(answer, first.number);
  }

  /** "You have 2 questions left this minute", shown only when few are left. */
  protected readonly lowOnQuestions = computed(() => {
    const limit = this.store.questionsLeft();
    return limit && limit.perMinute > 0 && limit.left <= Math.min(3, limit.perMinute - 1) ? limit : null;
  });

  protected newChat(): void {
    this.router.navigateByUrl('/');
    this.store.startNew();
  }

  protected isActive(conversation: ConversationSummary): boolean {
    return this.chat()?.id === conversation.id;
  }

  protected async rename(conversation: ConversationSummary): Promise<void> {
    const title = prompt('Rename this chat:', conversation.title);
    if (title === null || !title.trim() || title.trim() === conversation.title) return;
    try {
      await this.store.rename(conversation.id, title);
      this.listMessage.set(null);
    } catch (err) {
      this.listMessage.set(errorMessage(err));
    }
  }

  protected async remove(conversation: ConversationSummary): Promise<void> {
    if (!confirm(`Delete the chat “${conversation.title}”? This can’t be undone.`)) return;
    const wasOpen = this.isActive(conversation);
    try {
      await this.store.delete(conversation.id);
      this.listMessage.set(null);
      if (wasOpen) this.newChat();
    } catch (err) {
      this.listMessage.set(errorMessage(err));
    }
  }

  protected select(message: ChatMessage, number: number): void {
    this.selected.set({ messageKey: message.key, number });
  }

  protected isSelected(message: ChatMessage, number: number): boolean {
    const sel = this.selected();
    return sel?.messageKey === message.key && sel.number === number;
  }

  protected location(source: Source): string {
    return source.page ? `Page ${source.page}` : `Part ${source.chunkIndex + 1}`;
  }

  protected step(offset: number): void {
    const message = this.selectedMessage();
    const target = this.shownSources()[this.position() - 1 + offset];
    if (message && target) this.select(message, target.number);
  }

  private shownSourcesOf(message: ChatMessage): Source[] {
    return message.cited.length > 0 ? message.sources.filter((s) => message.cited.includes(s.number)) : message.sources;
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
