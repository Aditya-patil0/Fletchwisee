import { describe, expect, it } from 'vitest';
import { DAILY_QUOTE_COUNT, getDailyQuote, partOfDay } from './dailyThought';

describe('getDailyQuote', () => {
  it('stays the same through a part of the day and changes for the next part', () => {
    const morning = getDailyQuote(new Date(2026, 11, 22, 7, 0));
    expect(getDailyQuote(new Date(2026, 11, 22, 11, 59))).toEqual(morning);
    const afternoon = getDailyQuote(new Date(2026, 11, 22, 14, 0));
    const evening = getDailyQuote(new Date(2026, 11, 22, 20, 0));
    expect(new Set([morning.text, afternoon.text, evening.text]).size).toBe(3);
  });

  it('changes the next day, and has an author for every quote', () => {
    const today = getDailyQuote(new Date(2026, 11, 22, 7, 0));
    expect(getDailyQuote(new Date(2026, 11, 23, 7, 0))).not.toEqual(today);
    const all = Array.from({ length: DAILY_QUOTE_COUNT }, (_, i) =>
      getDailyQuote(new Date(2027, 0, 1 + Math.floor(i / 3), [8, 14, 20][i % 3]))
    );
    expect(new Set(all.map((q) => q.text)).size).toBe(DAILY_QUOTE_COUNT);
    expect(all.every((q) => q.author.length > 0)).toBe(true);
  });

  it('splits the day at 12 and 5 pm', () => {
    expect(partOfDay(new Date(2026, 0, 1, 11, 59))).toBe('morning');
    expect(partOfDay(new Date(2026, 0, 1, 12, 0))).toBe('afternoon');
    expect(partOfDay(new Date(2026, 0, 1, 17, 0))).toBe('evening');
  });
});
