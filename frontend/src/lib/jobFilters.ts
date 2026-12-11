import type { DashboardJob } from '../data/dashboardJobs';

/** Each menu filter is 'All' or one exact value. */
export interface JobFilters {
  search: string;
  category: string;
  city: string;
  workMode: string;
  experience: string;
}

export const NO_FILTERS: JobFilters = {
  search: '',
  category: 'All',
  city: 'All',
  workMode: 'All',
  experience: 'All',
};

/** Keeps jobs that match every filter. Search looks at the title, company, city and skills. */
export function filterJobs(jobs: DashboardJob[], filters: JobFilters): DashboardJob[] {
  const search = filters.search.trim().toLowerCase();
  return jobs.filter(
    (job) =>
      (filters.category === 'All' || job.category === filters.category) &&
      (filters.city === 'All' || job.city === filters.city) &&
      (filters.workMode === 'All' || job.workMode === filters.workMode) &&
      (filters.experience === 'All' || job.experience === filters.experience) &&
      `${job.title} ${job.company} ${job.city} ${job.skills?.join(' ') ?? ''}`
        .toLowerCase()
        .includes(search)
  );
}

export function hasActiveFilters(filters: JobFilters): boolean {
  return (
    filters.search.trim() !== '' ||
    filters.category !== 'All' ||
    filters.city !== 'All' ||
    filters.workMode !== 'All' ||
    filters.experience !== 'All'
  );
}
