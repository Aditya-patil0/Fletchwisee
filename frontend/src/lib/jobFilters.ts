import type { DashboardJob } from '../data/dashboardJobs';

/** Each menu filter is 'All' or one exact value. */
export interface JobFilters {
  search: string;
  category: string;
  city: string;
  workMode: string;
  experience: string;
  /** How recent: 'All', '24h', '48h' or '7d'. */
  posted: string;
  /** 'match' keeps the matching order; 'newest' puts the latest first. */
  sort: 'match' | 'newest';
}

export const POSTED_HOURS: Record<string, number> = { '24h': 24, '48h': 48, '7d': 168 };

export const NO_FILTERS: JobFilters = {
  search: '',
  category: 'All',
  city: 'All',
  workMode: 'All',
  experience: 'All',
  posted: 'All',
  sort: 'match',
};

const postedTime = (job: DashboardJob) => (job.postedAt ? Date.parse(job.postedAt) : Number.NaN);

/** Keeps jobs that match every filter. Search looks at the title, company, city and skills. */
export function filterJobs(jobs: DashboardJob[], filters: JobFilters, now: number = Date.now()): DashboardJob[] {
  const search = filters.search.trim().toLowerCase();
  const hours = POSTED_HOURS[filters.posted];
  const kept = jobs.filter(
    (job) =>
      (filters.category === 'All' || job.category === filters.category) &&
      (filters.city === 'All' || job.city === filters.city) &&
      (filters.workMode === 'All' || job.workMode === filters.workMode) &&
      (filters.experience === 'All' || job.experience === filters.experience) &&
      (hours === undefined || now - postedTime(job) <= hours * 3_600_000) &&
      `${job.title} ${job.company} ${job.city} ${job.skills?.join(' ') ?? ''}`
        .toLowerCase()
        .includes(search)
  );
  if (filters.sort !== 'newest') return kept;
  return [...kept].sort((a, b) => (postedTime(b) || 0) - (postedTime(a) || 0));
}

export function hasActiveFilters(filters: JobFilters): boolean {
  return (
    filters.search.trim() !== '' ||
    filters.category !== 'All' ||
    filters.city !== 'All' ||
    filters.workMode !== 'All' ||
    filters.experience !== 'All' ||
    filters.posted !== 'All' ||
    filters.sort !== 'match'
  );
}
