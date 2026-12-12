import { parseEvent } from './chat.service';

describe('parseEvent', () => {
  it('reads the event type and JSON data', () => {
    expect(parseEvent('event: token\ndata: "Hello\\nworld"')).toEqual({ type: 'token', data: 'Hello\nworld' });
  });

  it('ignores blocks without data', () => {
    expect(parseEvent(': keep-alive')).toBeNull();
  });
});
