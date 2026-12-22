import { describe, expect, it } from 'vitest';
import type { DashboardJob } from '../data/dashboardJobs';
import { filterJobs, hasActiveFilters, NO_FILTERS } from './jobFilters';

const now = Date.parse('2026-12-22T12:00:00Z');
const job = (id: number, hoursAgo: number, workMode = 'Remote'): DashboardJob =>
  ({
    id,
    title: `Job ${id}`,
    company: 'Acme',
    monogram: 'AC',
    city: 'Pune',
    workMode,
    category: 'Engineering',
    postedAgo: `${hoursAgo}h ago`,
    postedAt: new Date(now - hoursAgo * 3_600_000).toISOString(),
    isSaved: false,
    isApplied: false,
  }) as unknown as DashboardJob;

describe('filterJobs', () => {
  const jobs = [job(1, 30), job(2, 2, 'On-site'), job(3, 100), job(4, 400)];

  it('keeps jobs posted within the chosen time', () => {
    expect(filterJobs(jobs, { ...NO_FILTERS, posted: '24h' }, now).map((j) => j.id)).toEqual([2]);
    expect(filterJobs(jobs, { ...NO_FILTERS, posted: '48h' }, now).map((j) => j.id)).toEqual([1, 2]);
    expect(filterJobs(jobs, { ...NO_FILTERS, posted: '7d' }, now).map((j) => j.id)).toEqual([1, 2, 3]);
  });

  it('sorts newest first only when asked', () => {
    expect(filterJobs(jobs, NO_FILTERS, now).map((j) => j.id)).toEqual([1, 2, 3, 4]);
    expect(filterJobs(jobs, { ...NO_FILTERS, sort: 'newest' }, now).map((j) => j.id)).toEqual([2, 1, 3, 4]);
  });

  it('combines the work mode with the time', () => {
    expect(filterJobs(jobs, { ...NO_FILTERS, workMode: 'Remote', posted: '48h' }, now).map((j) => j.id)).toEqual([1]);
  });

  it('counts the time and the order as filters', () => {
    expect(hasActiveFilters(NO_FILTERS)).toBe(false);
    expect(hasActiveFilters({ ...NO_FILTERS, posted: '24h' })).toBe(true);
    expect(hasActiveFilters({ ...NO_FILTERS, sort: 'newest' })).toBe(true);
  });
});
