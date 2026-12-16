/**
 * Colours for chart series. Blue and violet look alike to people with red-green colour blindness,
 * so never put those two next to each other.
 */
export const SERIES_COLORS = { blue: '#3B82F6', orange: '#EA6A12', violet: '#8B5CF6', teal: '#0D9488' };

/** Round, whole axis values from 0 to at least `max`, in at most five steps. */
export function getAxisTicks(max: number): number[] {
  if (max <= 0) return [0, 1];
  const magnitude = 10 ** Math.floor(Math.log10(max));
  // A step of 2 magnitudes always fits, because `max` is below 10 of them.
  const step =
    [0.2, 0.25, 0.5, 1]
      .map((multiple) => multiple * magnitude)
      .find((candidate) => Number.isInteger(candidate) && max / candidate <= 5) ?? 2 * magnitude;
  const count = Math.ceil(max / step);
  return Array.from({ length: count + 1 }, (_, index) => index * step);
}

export function formatInr(amount: number): string {
  return `₹${amount.toLocaleString('en-IN')}`;
}

/** Share as a percentage, for example "18.5%". */
export function formatPercent(part: number, whole: number): string {
  return whole === 0 ? '0%' : `${Number(((part / whole) * 100).toFixed(1))}%`;
}
