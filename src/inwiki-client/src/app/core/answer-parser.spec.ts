import { parseAnswer } from './answer-parser';

describe('parseAnswer', () => {
  it('finds citations between text', () => {
    const segments = parseAnswer('You get 18 days [1]. Carry over 5 [2].', 2);
    expect(segments.map((s) => s.kind)).toEqual(['text', 'citation', 'text', 'citation', 'text']);
  });

  it('splits grouped citations and drops missing sources', () => {
    const segments = parseAnswer('Both [3, 1] and [7].', 3);
    const numbers = segments.flatMap((s) => (s.kind === 'citation' ? [s.number] : []));
    expect(numbers).toEqual([3, 1]);
  });

  it('renders bold text, bullets and line breaks', () => {
    const segments = parseAnswer('* **18 days** a year\n- second', 0);
    expect(segments[0]).toEqual({ kind: 'text', text: '• ' });
    expect(segments[1]).toEqual({ kind: 'bold', text: '18 days' });
    expect(segments).toContainEqual({ kind: 'break' });
    expect(segments).toContainEqual({ kind: 'text', text: '• second' });
  });
});
