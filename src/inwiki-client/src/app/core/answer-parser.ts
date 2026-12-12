export type Segment =
  | { kind: 'text'; text: string }
  | { kind: 'bold'; text: string }
  | { kind: 'citation'; number: number }
  | { kind: 'break' };

const TOKEN = /\*\*([^*]+)\*\*|\[(\d+(?:\s*,\s*\d+)*)\]/g;
const LIST_MARKER = /^\s*[*-]\s+/;

/**
 * Splits a model answer into pieces the UI can render: text, **bold**,
 * citations like [2] (or [1, 3]) and line breaks. "* item" lines become bullets.
 * Citations to sources that don't exist (small models sometimes write [7] of 5) are dropped.
 */
export function parseAnswer(answer: string, sourceCount: number): Segment[] {
  const segments: Segment[] = [];
  answer
    .replace(/\r\n/g, '\n')
    .split('\n')
    .forEach((rawLine, index) => {
      if (index > 0) segments.push({ kind: 'break' });
      const line = rawLine.replace(LIST_MARKER, '• ');
      let position = 0;
      for (const match of line.matchAll(TOKEN)) {
        if (match.index > position) segments.push({ kind: 'text', text: line.slice(position, match.index) });
        if (match[1] !== undefined) {
          segments.push({ kind: 'bold', text: match[1] });
        } else {
          for (const n of match[2].split(',').map((s) => Number(s.trim()))) {
            if (n >= 1 && n <= sourceCount) segments.push({ kind: 'citation', number: n });
          }
        }
        position = match.index + match[0].length;
      }
      if (position < line.length) segments.push({ kind: 'text', text: line.slice(position) });
    });
  return segments;
}
