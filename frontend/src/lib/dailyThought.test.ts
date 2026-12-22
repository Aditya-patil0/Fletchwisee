import { describe, expect, it } from 'vitest';
import { DAILY_THOUGHT_COUNT, getDailyThought } from './dailyThought';

describe('getDailyThought', () => {
  it('is the same all day and changes the next day', () => {
    const morning = getDailyThought(new Date(2026, 11, 22, 7, 0));
    expect(getDailyThought(new Date(2026, 11, 22, 23, 30))).toBe(morning);
    expect(getDailyThought(new Date(2026, 11, 23, 7, 0))).not.toBe(morning);
  });

  it('goes through every thought before one comes again', () => {
    const seen = new Set(
      Array.from({ length: DAILY_THOUGHT_COUNT }, (_, i) => getDailyThought(new Date(2027, 0, 1 + i)))
    );
    expect(seen.size).toBe(DAILY_THOUGHT_COUNT);
  });
});
