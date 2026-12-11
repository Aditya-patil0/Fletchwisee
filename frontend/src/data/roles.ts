export interface SoftwareRoleOption {
  id: string;
  label: string;
  category: string;
}

// Design placeholder list. It does not match the seeded `roles` table yet; see docs/frontend.md.
export const SOFTWARE_ROLES: SoftwareRoleOption[] = [
  { id: 'fullstack', label: 'Full Stack Developer', category: 'Core Engineering' },
  { id: 'frontend', label: 'Frontend Developer', category: 'Core Engineering' },
  { id: 'backend', label: 'Backend Developer', category: 'Core Engineering' },
  { id: 'sde', label: 'Software Development Engineer (SDE)', category: 'Core Engineering' },
  { id: 'web-eng', label: 'Web Application Engineer', category: 'Core Engineering' },
  { id: 'mobile', label: 'Mobile App Developer (iOS / Android)', category: 'Mobile & Cross-Platform' },
  { id: 'react-native', label: 'React Native / Flutter Developer', category: 'Mobile & Cross-Platform' },
  { id: 'data-analyst', label: 'Data Analyst', category: 'Data & AI' },
  { id: 'business-analyst', label: 'Business / Product Analyst', category: 'Data & AI' },
  { id: 'data-engineer', label: 'Data Engineer', category: 'Data & AI' },
  { id: 'data-scientist', label: 'Data Scientist', category: 'Data & AI' },
  { id: 'ml-engineer', label: 'Machine Learning / AI Engineer', category: 'Data & AI' },
  { id: 'devops', label: 'DevOps Engineer', category: 'Cloud & Infrastructure' },
  { id: 'sre', label: 'Site Reliability Engineer (SRE)', category: 'Cloud & Infrastructure' },
  { id: 'cloud-engineer', label: 'Cloud Engineer (AWS / GCP / Azure)', category: 'Cloud & Infrastructure' },
  { id: 'platform-eng', label: 'Platform Engineer', category: 'Cloud & Infrastructure' },
  { id: 'qa-sdet', label: 'QA / Automation Engineer (SDET)', category: 'Quality & Security' },
  { id: 'security-eng', label: 'Cybersecurity / AppSec Engineer', category: 'Quality & Security' },
  { id: 'systems-eng', label: 'Systems / Embedded Engineer', category: 'Systems & Architecture' },
  { id: 'solutions-arch', label: 'Solutions Architect', category: 'Systems & Architecture' },
  { id: 'ui-eng', label: 'Design Systems / UI Engineer', category: 'Core Engineering' },
  { id: 'db-eng', label: 'Database / Performance Engineer', category: 'Systems & Architecture' },
  { id: 'tech-lead', label: 'Tech Lead / Staff Engineer', category: 'Leadership' },
  { id: 'eng-manager', label: 'Engineering Manager', category: 'Leadership' },
];
