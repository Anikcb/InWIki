import { Component, computed, input, model } from '@angular/core';
import { Person, Visibility } from '../core/models';

/** Describes who can get answers from a document, in words for the Documents page. */
export function describeAccess(visibility: Visibility, personName: string | null): string {
  switch (visibility) {
    case 'Everyone':
      return 'Everyone';
    case 'Managers':
      return 'Editors and Admins';
    case 'Person':
      return personName ? `Only ${personName}` : 'One person (account removed)';
  }
}

/**
 * Chooses who can get answers from a document: everyone, Editors and Admins, or one person.
 * Nothing is chosen at first, so sharing is always a decision.
 */
@Component({
  selector: 'app-access-picker',
  template: `
    <div class="access-picker">
      <select [id]="selectId()" [value]="visibility() ?? ''" (change)="chooseVisibility($any($event.target).value)"
              [attr.aria-label]="label()">
        <option value="" disabled>Choose who can use it…</option>
        <option value="Everyone">Everyone</option>
        <option value="Managers">Editors and Admins only</option>
        <option value="Person">One person only</option>
      </select>
      @if (visibility() === 'Person') {
        <select [value]="personId() ?? ''" (change)="personId.set($any($event.target).value || null)"
                aria-label="The person this document is for">
          <option value="" disabled>Choose the person…</option>
          @for (person of people(); track person.id) {
            <option [value]="person.id">{{ person.name }}{{ person.jobTitle ? ' · ' + person.jobTitle : '' }} ({{ person.email }})</option>
          }
        </select>
      }
    </div>
    @if (hint(); as text) {
      <p class="muted small access-hint">{{ text }}</p>
    }
  `,
})
export class AccessPicker {
  readonly visibility = model<Visibility | null>(null);
  readonly personId = model<string | null>(null);
  readonly people = input<Person[]>([]);
  readonly selectId = input<string>('access');
  readonly label = input('Who can get answers from it');
  readonly showHint = input(true);

  protected readonly hint = computed(() => {
    if (!this.showHint()) return null;
    switch (this.visibility()) {
      case 'Everyone':
        return 'For handbooks, policies and guides: every employee can get answers from it.';
      case 'Managers':
        return 'For salary sheets, staff lists and other private files: only Editors and Admins get answers from it.';
      case 'Person':
        return 'For a contract or salary letter: only that person gets answers from it. Not even Admins get answers from someone else’s file.';
      default:
        return null;
    }
  });

  protected chooseVisibility(value: string): void {
    this.visibility.set(value as Visibility);
    if (value !== 'Person') this.personId.set(null);
  }
}
