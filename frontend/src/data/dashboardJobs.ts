import type { WorkMode } from '../components/JobPreferencesStep';
import type { ExperienceLevel } from './skillsAndCompanies';

/** A job as the dashboard shows it. The optional parts are only known for the sample jobs. */
export interface DashboardJob {
  id: string;
  monogram: string;
  title: string;
  company: string;
  city: string;
  /** Missing when the job board does not say. */
  workMode?: WorkMode;
  postedAgo: string;
  /** When it was posted. Sample jobs have none. */
  postedAt?: string;
  /** The domain whose logo the card shows. Without one the card shows the initials. */
  logoDomain?: string | null;
  category: string;
  experience?: ExperienceLevel;
  salary?: string;
  matchScore?: number;
  skills?: string[];
  summary: string;
  /** Page of the job at the company. Sample jobs have none. */
  applyUrl?: string;
  /** Found through Adzuna, whose terms ask to name it with a link. */
  fromAdzuna?: boolean;
  /** False for a job that does not match the preferences (any more). */
  isMatch: boolean;
  isOther?: boolean;
  isSaved: boolean;
  isApplied: boolean;
}

/** The order of the category filter. Other categories come after these. */
export const CATEGORY_ORDER = [
  'FAANG',
  'MANGO',
  'Product',
  'Product-based',
  'GCC',
  'Startups',
  'Startup',
  'Service-based',
  'Other',
];

type SampleJob = Omit<DashboardJob, 'isMatch' | 'isSaved' | 'isApplied'>;

const toDashboardJobs = (jobs: SampleJob[]): DashboardJob[] =>
  jobs.map((job) => ({ ...job, isMatch: true, isSaved: false, isApplied: false }));

/**
 * SAMPLE jobs from the design, not real openings. Only tests use them; the app shows real jobs.
 * Marked as pure, so that a production build can leave them out.
 */
export const SAMPLE_JOBS = /* @__PURE__ */ toDashboardJobs([
  {
    id: 'job-tv-1',
    monogram: 'TV',
    title: 'Senior Full Stack Engineer',
    company: 'TechVantage Solutions',
    city: 'Bengaluru',
    workMode: 'Hybrid',
    postedAgo: '2h ago',
    category: 'Product',
    experience: '3–5 yrs',
    salary: '₹28–38 LPA',
    matchScore: 92,
    skills: ['React', 'Node.js', 'TypeScript', 'PostgreSQL', 'AWS'],
    summary:
      'Own end-to-end architecture for high-throughput SaaS analytics workflows alongside a product-first engineering squad.',
  },
  {
    id: 'job-cs-2',
    monogram: 'CS',
    title: 'Backend Developer',
    company: 'CloudScale Systems',
    city: 'Hyderabad',
    workMode: 'Remote',
    postedAgo: '2h ago',
    category: 'GCC',
    experience: '1–3 yrs',
    salary: '₹18–26 LPA',
    matchScore: 68,
    skills: ['Node.js', 'Go', 'PostgreSQL', 'Redis', 'Docker'],
    summary:
      'Design resilient microservices and low-latency ingestion APIs powering multi-region cloud orchestration.',
  },
  {
    id: 'job-ai-3',
    monogram: 'AI',
    title: 'Software Engineer - React/Node',
    company: 'Aura Innovations',
    city: 'Bengaluru',
    workMode: 'Hybrid',
    postedAgo: '3h ago',
    category: 'Startups',
    experience: '1–3 yrs',
    salary: '₹20–30 LPA',
    matchScore: 74,
    skills: ['React', 'TypeScript', 'Node.js', 'GraphQL', 'Tailwind CSS'],
    summary:
      'Ship fast, responsive web experiences and real-time collaboration modules at a Series B developer tools startup.',
  },
  {
    id: 'job-np-4',
    monogram: 'NP',
    title: 'DevOps Engineer',
    company: 'Nexus Platform',
    city: 'Hyderabad',
    workMode: 'Hybrid',
    postedAgo: '4h ago',
    category: 'Product',
    experience: '3–5 yrs',
    salary: '₹24–34 LPA',
    matchScore: 88,
    skills: ['Kubernetes', 'Docker', 'AWS', 'Terraform', 'CI/CD'],
    summary:
      'Automate zero-downtime deployments, observability pipelines, and cluster autoscaling across global production clusters.',
  },
  {
    id: 'job-zl-5',
    monogram: 'ZL',
    title: 'Full Stack Developer',
    company: 'ZetaLabs',
    city: 'Mumbai',
    workMode: 'Onsite',
    postedAgo: '5h ago',
    category: 'Startups',
    experience: '1–3 yrs',
    salary: '₹16–24 LPA',
    matchScore: 71,
    skills: ['Next.js', 'React', 'Node.js', 'MongoDB', 'Docker'],
    summary:
      'Build fintech merchant dashboards and instant settlement APIs with direct ownership from spec to production.',
  },
  {
    id: 'job-it-6',
    monogram: 'IT',
    title: 'Junior Software Engineer',
    company: 'InnoTech GCC',
    city: 'Bengaluru',
    workMode: 'Remote',
    postedAgo: '6h ago',
    category: 'GCC',
    experience: 'Fresher',
    salary: '₹10–15 LPA',
    matchScore: 95,
    skills: ['JavaScript', 'React', 'Java', 'SQL', 'Git'],
    summary:
      'Join the Bengaluru global capability center building internal developer platforms with structured mentorship.',
  },
  {
    id: 'job-gg-7',
    monogram: 'GO',
    title: 'Software Engineer II, Cloud',
    company: 'Google',
    city: 'Bengaluru',
    workMode: 'Hybrid',
    postedAgo: '3h ago',
    category: 'FAANG',
    experience: '1–3 yrs',
    salary: '₹35–52 LPA',
    matchScore: 86,
    skills: ['Go', 'TypeScript', 'Kubernetes', 'Distributed Systems', 'C++'],
    summary:
      'Build control-plane tooling and developer workflows for next-generation managed cloud infrastructure.',
  },
  {
    id: 'job-az-8',
    monogram: 'AM',
    title: 'SDE II - Distributed Payments',
    company: 'Amazon',
    city: 'Hyderabad',
    workMode: 'Hybrid',
    postedAgo: '5h ago',
    category: 'FAANG',
    experience: '3–5 yrs',
    salary: '₹36–54 LPA',
    matchScore: 73,
    skills: ['Java', 'AWS', 'Microservices', 'PostgreSQL', 'Kafka'],
    summary:
      'Architect high-availability checkout and ledger services handling millions of daily transactions.',
  },
  {
    id: 'job-ms-9',
    monogram: 'MS',
    title: 'Software Engineer - Full Stack',
    company: 'Microsoft',
    city: 'Hyderabad',
    workMode: 'Hybrid',
    postedAgo: '4h ago',
    category: 'MANGO',
    experience: '1–3 yrs',
    salary: '₹30–46 LPA',
    matchScore: 91,
    skills: ['TypeScript', 'React', 'C#', '.NET', 'Azure'],
    summary:
      'Craft collaborative productivity experiences and cloud APIs used by tens of millions of engineers worldwide.',
  },
  {
    id: 'job-nf-10',
    monogram: 'NF',
    title: 'Senior UI Engineer',
    company: 'Netflix',
    city: 'Mumbai',
    workMode: 'Remote',
    postedAgo: '7h ago',
    category: 'MANGO',
    experience: '5–8 yrs',
    salary: '₹55–75 LPA',
    matchScore: 69,
    skills: ['React', 'TypeScript', 'GraphQL', 'Node.js', 'Performance'],
    summary:
      'Lead studio tooling frontend architecture with an obsession for sub-50ms interaction responsiveness.',
  },
  {
    id: 'job-at-11',
    monogram: 'AT',
    title: 'Frontend Engineer - Design Systems',
    company: 'Atlassian',
    city: 'Bengaluru',
    workMode: 'Remote',
    postedAgo: '5h ago',
    category: 'Product',
    experience: '1–3 yrs',
    salary: '₹26–38 LPA',
    matchScore: 89,
    skills: ['React', 'TypeScript', 'Accessibility', 'CSS', 'Testing'],
    summary:
      'Build accessible, composable UI primitives and performance benchmarks shared across Jira and Confluence.',
  },
  {
    id: 'job-id-12',
    monogram: 'IN',
    title: 'Full Stack Consultant (Cloud)',
    company: 'Infosys Digital',
    city: 'Pune',
    workMode: 'Hybrid',
    postedAgo: '8h ago',
    category: 'Service-based',
    experience: 'Fresher',
    salary: '₹7–11 LPA',
    matchScore: 76,
    skills: ['React', 'Node.js', 'Java', 'SQL', 'AWS'],
    summary:
      'Modernize enterprise client portals into cloud-native React and Node.js applications across global accounts.',
  },
]);
