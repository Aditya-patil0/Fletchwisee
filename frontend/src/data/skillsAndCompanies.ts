export const POPULAR_SKILLS: string[] = [
  'React',
  'TypeScript',
  'JavaScript',
  'Node.js',
  'Next.js',
  'Python',
  'Java',
  'Spring Boot',
  'C#',
  '.NET',
  'Go',
  'Rust',
  'C++',
  'SQL',
  'PostgreSQL',
  'MySQL',
  'MongoDB',
  'Redis',
  'GraphQL',
  'REST APIs',
  'Docker',
  'Kubernetes',
  'AWS',
  'Azure',
  'Google Cloud',
  'Terraform',
  'CI/CD',
  'Linux',
  'Tailwind CSS',
  'Angular',
  'Vue.js',
  'Flutter',
  'React Native',
  'Swift',
  'Kotlin',
  'FastAPI',
  'Django',
  'Express.js',
  'Microservices',
  'Apache Kafka',
  'System Design',
  'PyTorch',
  'TensorFlow',
  'Machine Learning',
  'LangChain',
  'Power BI',
  'Tableau',
  'Apache Spark',
  'Selenium',
  'Playwright',
  'Cypress',
  'Git',
];

export const EXPERIENCE_LEVELS = [
  'Fresher',
  '1–3 yrs',
  '3–5 yrs',
  '5–8 yrs',
] as const;

export type PresetExperienceLevel = (typeof EXPERIENCE_LEVELS)[number];
export type ExperienceLevel = PresetExperienceLevel | (string & {});

export function isPresetExperience(value: string): value is PresetExperienceLevel {
  return (EXPERIENCE_LEVELS as readonly string[]).includes(value);
}

export function extractCustomExperienceNumber(value: string): string {
  if (!value || isPresetExperience(value)) return '';
  const match = value.match(/(\d+(?:\.\d+)?)/);
  return match ? match[1] : '';
}

/** Keeps digits and one decimal place, and caps the value at 50 years. */
export function sanitizeExperienceNumberInput(raw: string): string {
  let cleaned = raw.replace(/[^0-9.]/g, '');
  const dotIdx = cleaned.indexOf('.');
  if (dotIdx !== -1) {
    cleaned =
      cleaned.slice(0, dotIdx + 1) +
      cleaned.slice(dotIdx + 1).replace(/\./g, '').slice(0, 1);
  }
  if (cleaned.startsWith('.')) {
    cleaned = `0${cleaned}`;
  }
  const num = parseFloat(cleaned);
  if (!Number.isNaN(num) && num > 50) {
    return '50';
  }
  return cleaned;
}

/** Turns typed years into the saved label, for example "4.5" into "4.5 yrs". */
export function formatCustomExperience(rawNumber: string): string {
  const cleaned = rawNumber.replace(/\.$/, '').trim();
  if (!cleaned) return '';
  const num = parseFloat(cleaned);
  if (Number.isNaN(num)) return '';
  return num === 1 ? '1 yr' : `${cleaned} yrs`;
}

export type CompanyTypeId = 'startup' | 'gcc' | 'product' | 'service';

export interface CompanyTypeOption {
  id: CompanyTypeId;
  label: string;
}

// What a user can choose. The API also knows "other", for companies whose type nobody has set yet.
export const COMPANY_TYPES: CompanyTypeOption[] = [
  { id: 'startup', label: 'Startup' },
  { id: 'gcc', label: 'GCC' },
  { id: 'product', label: 'Product-based' },
  { id: 'service', label: 'Service-based' },
];

export const POPULAR_COMPANIES: string[] = [
  'Google',
  'Microsoft',
  'Amazon',
  'Atlassian',
  'Uber',
  'Meta',
  'Apple',
  'Netflix',
  'Stripe',
  'NVIDIA',
  'Adobe',
  'Salesforce',
  'Intuit',
  'Oracle',
  'Cisco',
  'SAP',
  'Walmart Global Tech',
  'Goldman Sachs',
  'JPMorgan Chase',
  'Morgan Stanley',
  'PayPal',
  'Visa',
  'Mastercard',
  'Flipkart',
  'Razorpay',
  'Zerodha',
  'Swiggy',
  'Zomato',
  'PhonePe',
  'CRED',
  'Postman',
  'BrowserStack',
  'Freshworks',
  'Zoho',
  'Meesho',
  'Groww',
  'Zepto',
  'Ola',
  'LinkedIn',
  'Databricks',
  'Snowflake',
  'Cloudflare',
  'Spotify',
  'Airbnb',
  'TCS',
  'Infosys',
  'Accenture',
  'Deloitte',
  'Capgemini',
  'Cognizant',
];

export const QUALIFICATIONS: string[] = [
  'B.Tech / B.E.',
  'M.Tech / M.E.',
  'MCA',
  'BCA',
  'B.Sc (Computer Science / IT)',
  'M.Sc (Computer Science / IT)',
  'MBA / PGDM',
  'Ph.D.',
  'Diploma in Engineering',
  'Self-taught / Coding Bootcamp',
  'Other',
];
