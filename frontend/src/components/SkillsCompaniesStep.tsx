import React, { useEffect, useRef, useState } from 'react';
import {
  ArrowRight,
  Box,
  Check,
  ChevronDown,
  FileText,
  Globe,
  Handshake,
  Plus,
  Rocket,
  Search,
  Trash2,
  Upload,
  X,
} from 'lucide-react';
import {
  COMPANY_TYPES,
  EXPERIENCE_LEVELS,
  POPULAR_COMPANIES,
  POPULAR_SKILLS,
  QUALIFICATIONS,
  extractCustomExperienceNumber,
  formatCustomExperience,
  isPresetExperience,
  sanitizeExperienceNumberInput,
  type CompanyTypeId,
  type ExperienceLevel,
} from '../data/skillsAndCompanies';
import { useProfileLimits } from '../data/limits';
import { isResumeEnabled } from '../lib/features';
import { formatFileSize, readResumeFile } from '../lib/resume';

/** Details of the chosen resume. MOCK: the file itself is not kept or uploaded anywhere yet. */
export interface ResumeFileData {
  name: string;
  sizeBytes: number;
  uploadedAt: string;
  mimeType: string;
}

export interface SkillsCompaniesData {
  skills: string[];
  experience: ExperienceLevel;
  companyTypes: CompanyTypeId[];
  dreamCompanies: string[];
  qualification: string;
  resume?: ResumeFileData | null;
}

interface SkillsCompaniesStepProps {
  /** True when editing saved answers in the dashboard: shows Cancel and Save, not Back and Next. */
  editing?: boolean;
  data: SkillsCompaniesData;
  onChange: (updater: (prev: SkillsCompaniesData) => SkillsCompaniesData) => void;
  onBack: () => void;
  onNext: (data: SkillsCompaniesData) => void;
}

const COMPANY_ICONS: Record<CompanyTypeId, React.ComponentType<{ className?: string }>> = {
  startup: Rocket,
  gcc: Globe,
  product: Box,
  service: Handshake,
};

/** The list with what is still in its text field, so an entry typed without Enter is not lost. */
function withTyped(entries: string[], typed: string, max: number): string[] {
  const next = [...entries];
  for (const entry of typed.split(',').map((text) => text.trim())) {
    const isNew = !next.some((e) => e.toLowerCase() === entry.toLowerCase());
    if (entry && isNew && next.length < max) next.push(entry);
  }
  return next;
}

/**
 * Onboarding step 3: top skills, experience, company types (at least 2), dream companies, highest
 * qualification, and an optional resume. How many skills and dream companies are allowed comes from the limits the
 * admins set (`useProfileLimits`).
 */
export function SkillsCompaniesStep({
  editing = false,
  data,
  onChange,
  onBack,
  onNext,
}: SkillsCompaniesStepProps) {
  const limits = useProfileLimits();
  const skillsRange =
    limits.skillsMin === limits.skillsMax
      ? `${limits.skillsMax}`
      : `${limits.skillsMin}–${limits.skillsMax}`;
  const [skillQuery, setSkillQuery] = useState('');
  const [skillOpen, setSkillOpen] = useState(false);

  const [companyQuery, setCompanyQuery] = useState('');
  const [companyOpen, setCompanyOpen] = useState(false);

  const [qualOpen, setQualOpen] = useState(false);
  const [resumeDragOver, setResumeDragOver] = useState(false);
  const [customYears, setCustomYears] = useState(() =>
    extractCustomExperienceNumber(data.experience)
  );
  const [customExpFocused, setCustomExpFocused] = useState(false);

  const [errors, setErrors] = useState<{
    skills?: string;
    experience?: string;
    companyTypes?: string;
    qualification?: string;
    resume?: string;
  }>({});

  const skillBoxRef = useRef<HTMLDivElement>(null);
  const skillInputRef = useRef<HTMLInputElement>(null);
  const customExpInputRef = useRef<HTMLInputElement>(null);
  const companyBoxRef = useRef<HTMLDivElement>(null);
  const companyInputRef = useRef<HTMLInputElement>(null);
  const qualRef = useRef<HTMLDivElement>(null);
  const resumeInputRef = useRef<HTMLInputElement>(null);

  // Follow changes to the saved experience (adjusted during render, not in an effect).
  const [lastExperience, setLastExperience] = useState(data.experience);
  if (data.experience !== lastExperience) {
    setLastExperience(data.experience);
    if (isPresetExperience(data.experience)) {
      setCustomYears('');
    } else if (data.experience) {
      const parsed = extractCustomExperienceNumber(data.experience);
      if (parsed && parsed !== customYears.replace(/\.$/, '')) {
        setCustomYears(parsed);
      }
    }
  }

  const handleResumeFile = (file: File | null | undefined) => {
    if (!file) return;
    const result = readResumeFile(file);
    if ('error' in result) {
      setErrors((prev) => ({ ...prev, resume: result.error }));
      return;
    }
    setErrors((prev) => ({ ...prev, resume: undefined }));
    onChange((prev) => ({ ...prev, resume: result.resume }));
  };

  useEffect(() => {
    const handleOutside = (e: MouseEvent) => {
      if (skillBoxRef.current && !skillBoxRef.current.contains(e.target as Node)) {
        setSkillOpen(false);
      }
      if (companyBoxRef.current && !companyBoxRef.current.contains(e.target as Node)) {
        setCompanyOpen(false);
      }
      if (qualRef.current && !qualRef.current.contains(e.target as Node)) {
        setQualOpen(false);
      }
    };
    document.addEventListener('mousedown', handleOutside);
    return () => document.removeEventListener('mousedown', handleOutside);
  }, []);

  // Skills helpers
  const addSkill = (raw: string) => {
    const clean = raw.trim();
    if (!clean || data.skills.length >= limits.skillsMax) return;
    if (data.skills.some((s) => s.toLowerCase() === clean.toLowerCase())) {
      setSkillQuery('');
      return;
    }
    onChange((prev) => ({ ...prev, skills: [...prev.skills, clean] }));
    setSkillQuery('');
    if (errors.skills) setErrors((prev) => ({ ...prev, skills: undefined }));
  };

  const removeSkill = (skill: string) => {
    onChange((prev) => ({ ...prev, skills: prev.skills.filter((s) => s !== skill) }));
  };

  const filteredSkills = POPULAR_SKILLS.filter(
    (s) =>
      !data.skills.some((picked) => picked.toLowerCase() === s.toLowerCase()) &&
      (!skillQuery.trim() || s.toLowerCase().includes(skillQuery.trim().toLowerCase()))
  ).slice(0, 10);

  // Dream companies helpers
  const addDreamCompany = (raw: string) => {
    const clean = raw.trim();
    if (!clean || data.dreamCompanies.length >= limits.dreamCompaniesMax) return;
    if (data.dreamCompanies.some((c) => c.toLowerCase() === clean.toLowerCase())) {
      setCompanyQuery('');
      return;
    }
    onChange((prev) => ({ ...prev, dreamCompanies: [...prev.dreamCompanies, clean] }));
    setCompanyQuery('');
  };

  const removeDreamCompany = (company: string) => {
    onChange((prev) => ({
      ...prev,
      dreamCompanies: prev.dreamCompanies.filter((c) => c !== company),
    }));
  };

  const filteredCompanies = POPULAR_COMPANIES.filter(
    (c) =>
      !data.dreamCompanies.some((picked) => picked.toLowerCase() === c.toLowerCase()) &&
      (!companyQuery.trim() || c.toLowerCase().includes(companyQuery.trim().toLowerCase()))
  ).slice(0, 10);

  const toggleCompanyType = (id: CompanyTypeId) => {
    onChange((prev) => {
      const exists = prev.companyTypes.includes(id);
      const next = exists
        ? prev.companyTypes.filter((item) => item !== id)
        : [...prev.companyTypes, id];
      return { ...prev, companyTypes: next };
    });
    if (errors.companyTypes) setErrors((prev) => ({ ...prev, companyTypes: undefined }));
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const nextErrors: typeof errors = {};
    const answers = {
      ...data,
      skills: withTyped(data.skills, skillQuery, limits.skillsMax),
      dreamCompanies: withTyped(data.dreamCompanies, companyQuery, limits.dreamCompaniesMax),
    };
    if (skillQuery.trim() || companyQuery.trim()) {
      onChange(() => answers);
      setSkillQuery('');
      setCompanyQuery('');
    }

    if (answers.skills.length < limits.skillsMin) {
      nextErrors.skills = `Add at least ${limits.skillsMin} top skills.`;
    }
    if (!data.experience.trim()) {
      nextErrors.experience = 'Select an experience range or enter exact years.';
    }
    if (data.companyTypes.length < 2) {
      nextErrors.companyTypes = 'Pick at least 2 company types.';
    }
    if (!data.qualification.trim()) {
      nextErrors.qualification = 'Select your highest qualification.';
    }

    setErrors(nextErrors);
    if (Object.keys(nextErrors).length > 0) return;

    onNext(answers);
  };

  return (
    <div className="w-full text-left">
      <h2
        id="skills-companies-heading"
        className="text-[22px] sm:text-[25px] font-extrabold tracking-[-0.025em] text-[#111318]"
      >
        {editing ? 'Edit skills and companies' : "Tell us what you're great at"}
      </h2>
      {!editing && (
        <p className="mt-1.5 text-[14px] text-[#646A7A]">
          We&apos;ll match you with teams looking for your exact stack &amp; preferences.
        </p>
      )}

      <form onSubmit={handleSubmit} className="mt-5 space-y-4 sm:space-y-5" noValidate>
        {/* 1. Top skills */}
        <div ref={skillBoxRef} className="relative">
          <div className="mb-1.5 flex items-center justify-between gap-2">
            <label htmlFor="top-skills-input" className="text-[13px] font-semibold text-[#1B1F2A]">
              Top skills ({skillsRange})
            </label>
            <span
              className={`text-[12px] font-medium tabular-nums ${
                data.skills.length >= limits.skillsMin ? 'text-[#15803D]' : 'text-[#7D8496]'
              }`}
            >
              {data.skills.length}/{limits.skillsMax}
            </span>
          </div>

          <div
            onClick={() => skillInputRef.current?.focus()}
            className={`min-h-[54px] w-full cursor-text rounded-[10px] border bg-white px-3 py-2 transition-all duration-150 ${
              errors.skills
                ? 'border-[#DC2626] ring-2 ring-[#DC2626]/15'
                : skillOpen
                  ? 'border-[#5B45F5] ring-2 ring-[#5B45F5]/15'
                  : 'border-[#D8DCE6] hover:border-[#BFC6D4]'
            }`}
          >
            <div className="flex flex-wrap items-center gap-1.5">
              {data.skills.map((skill) => (
                <span
                  key={skill}
                  className="inline-flex items-center gap-1 rounded-[7px] bg-[#EEF1F8] px-2.5 py-1 text-[12.5px] font-medium text-[#1F2433]"
                >
                  <span>{skill}</span>
                  <button
                    type="button"
                    onClick={(e) => {
                      e.stopPropagation();
                      removeSkill(skill);
                    }}
                    aria-label={`Remove ${skill}`}
                    className="ml-0.5 flex h-4 w-4 cursor-pointer items-center justify-center rounded-sm text-[#6E7588] transition-colors hover:bg-[#DCE2F0] hover:text-[#111318]"
                  >
                    <X className="h-3 w-3" />
                  </button>
                </span>
              ))}

              {data.skills.length < limits.skillsMax && (
                <input
                  ref={skillInputRef}
                  id="top-skills-input"
                  type="text"
                  value={skillQuery}
                  onFocus={() => setSkillOpen(true)}
                  onChange={(e) => {
                    setSkillQuery(e.target.value);
                    if (!skillOpen) setSkillOpen(true);
                  }}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' || e.key === ',') {
                      e.preventDefault();
                      if (skillQuery.trim()) {
                        addSkill(skillQuery);
                      } else if (filteredSkills[0]) {
                        addSkill(filteredSkills[0]);
                      }
                    } else if (e.key === 'Backspace' && !skillQuery && data.skills.length > 0) {
                      removeSkill(data.skills[data.skills.length - 1]);
                    } else if (e.key === 'Escape') {
                      setSkillOpen(false);
                    }
                  }}
                  placeholder={data.skills.length === 0 ? 'Add skill (e.g. React, Node.js)...' : 'Add skill...'}
                  className="min-w-[110px] flex-1 bg-transparent py-1 text-[13.5px] text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
                />
              )}
            </div>
          </div>

          {skillOpen && data.skills.length < limits.skillsMax && (
            <div className="absolute left-0 right-0 z-30 mt-1.5 max-h-[196px] overflow-y-auto rounded-[11px] border border-[#DFE3EC] bg-white py-1.5 shadow-[0_18px_40px_-12px_rgba(15,23,42,0.22)]">
              {filteredSkills.length > 0 ? (
                filteredSkills.map((skill) => (
                  <button
                    key={skill}
                    type="button"
                    onMouseDown={(e) => {
                      e.preventDefault();
                      addSkill(skill);
                    }}
                    className="flex w-full cursor-pointer items-center justify-between px-3.5 py-2 text-left text-[13.5px] font-medium text-[#181C26] transition-colors hover:bg-[#F4F2FF] hover:text-[#4B35E5]"
                  >
                    <span>{skill}</span>
                    <Plus className="h-3.5 w-3.5 text-[#9299A8]" />
                  </button>
                ))
              ) : skillQuery.trim() ? (
                <button
                  type="button"
                  onMouseDown={(e) => {
                    e.preventDefault();
                    addSkill(skillQuery);
                  }}
                  className="flex w-full cursor-pointer items-center gap-2 px-3.5 py-2 text-left text-[13px] text-[#2563EB] hover:bg-[#F4F2FF]"
                >
                  <Plus className="h-3.5 w-3.5" />
                  <span>Add &ldquo;{skillQuery.trim()}&rdquo;</span>
                </button>
              ) : null}
            </div>
          )}

          {errors.skills && (
            <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.skills}</p>
          )}
        </div>

        {/* 2. Experience (4 preset ranges + custom exact years input) */}
        <div>
          <span className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]">Experience</span>
          <div
            role="radiogroup"
            aria-label="Experience level"
            className={`grid grid-cols-2 gap-1 rounded-[10px] border bg-[#F8F9FC] p-1 sm:grid-cols-5 ${
              errors.experience ? 'border-[#DC2626]' : 'border-[#E2E6EF]'
            }`}
          >
            {EXPERIENCE_LEVELS.map((level) => {
              const isSelected = data.experience === level;
              return (
                <button
                  key={level}
                  type="button"
                  role="radio"
                  aria-checked={isSelected}
                  onClick={() => {
                    setCustomYears('');
                    onChange((prev) => ({ ...prev, experience: level }));
                    if (errors.experience) setErrors((prev) => ({ ...prev, experience: undefined }));
                  }}
                  className={`flex h-[36px] cursor-pointer items-center justify-center rounded-[7px] px-2 text-[13px] font-semibold transition-all duration-150 active:scale-[0.98] whitespace-nowrap ${
                    isSelected
                      ? 'bg-[#2563EB] text-white shadow-[0_2px_8px_rgba(37,99,235,0.3)]'
                      : 'text-[#474E5F] hover:bg-white hover:text-[#14171F]'
                  }`}
                >
                  {level}
                </button>
              );
            })}

            {/* Custom exact number of years input */}
            {(() => {
              const hasCustomValue =
                Boolean(customYears.replace(/\.$/, '')) && !isPresetExperience(data.experience);
              return (
                <div
                  onClick={() => customExpInputRef.current?.focus()}
                  className={`col-span-2 flex h-[36px] cursor-text items-center justify-center gap-1 rounded-[7px] px-2.5 transition-all duration-150 sm:col-span-1 ${
                    hasCustomValue
                      ? 'bg-[#2563EB] text-white shadow-[0_2px_8px_rgba(37,99,235,0.3)]'
                      : customExpFocused
                        ? 'bg-white text-[#14171F] ring-2 ring-[#2563EB]/30'
                        : 'bg-white/70 text-[#474E5F] hover:bg-white hover:text-[#14171F]'
                  }`}
                >
                  <input
                    ref={customExpInputRef}
                    type="text"
                    inputMode="decimal"
                    maxLength={4}
                    aria-label="Custom exact years of experience"
                    value={customYears}
                    onFocus={() => setCustomExpFocused(true)}
                    onBlur={() => setCustomExpFocused(false)}
                    onChange={(e) => {
                      const sanitized = sanitizeExperienceNumberInput(e.target.value);
                      setCustomYears(sanitized);
                      const formatted = formatCustomExperience(sanitized);
                      onChange((prev) => ({ ...prev, experience: formatted }));
                      if (formatted && errors.experience) {
                        setErrors((prev) => ({ ...prev, experience: undefined }));
                      }
                    }}
                    placeholder="Exact yrs"
                    className={`w-full min-w-0 bg-transparent text-center text-[13px] font-semibold tabular-nums focus:outline-none ${
                      hasCustomValue
                        ? 'text-white placeholder:text-white/75'
                        : 'text-[#14171F] placeholder:text-[#7D8496]'
                    }`}
                  />
                  {customYears && (
                    <span
                      className={`shrink-0 text-[12px] font-semibold select-none ${
                        hasCustomValue ? 'text-white/90' : 'text-[#646B7D]'
                      }`}
                    >
                      {parseFloat(customYears) === 1 ? 'yr' : 'yrs'}
                    </span>
                  )}
                </div>
              );
            })()}
          </div>
          {errors.experience && (
            <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.experience}</p>
          )}
        </div>

        {/* 3. Company types (pick at least 2) */}
        <div>
          <span className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]">
            Company types (pick at least 2)
          </span>
          <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-4 sm:gap-3">
            {COMPANY_TYPES.map((type) => {
              const Icon = COMPANY_ICONS[type.id];
              const isSelected = data.companyTypes.includes(type.id);
              return (
                <button
                  key={type.id}
                  type="button"
                  aria-pressed={isSelected}
                  onClick={() => toggleCompanyType(type.id)}
                  className={`relative flex h-[78px] cursor-pointer flex-col items-center justify-center gap-1.5 rounded-[11px] border px-2 text-center transition-all duration-150 active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] ${
                    isSelected
                      ? 'border-[#2563EB] bg-[#F4F8FF] text-[#1D4ED8] shadow-[0_2px_10px_rgba(37,99,235,0.12)]'
                      : 'border-[#E2E6EF] bg-white text-[#4A5162] hover:border-[#C2C8D6] hover:bg-[#FAFBFD]'
                  }`}
                >
                  {isSelected && (
                    <span
                      aria-hidden="true"
                      className="absolute top-2 right-2 text-[#2563EB]"
                    >
                      <Check className="h-3.5 w-3.5 stroke-[2.5]" />
                    </span>
                  )}
                  <Icon
                    className={`h-[20px] w-[20px] transition-colors ${
                      isSelected ? 'text-[#2563EB]' : 'text-[#6D7487]'
                    }`}
                  />
                  <span className="text-[12.5px] font-semibold leading-tight whitespace-nowrap">
                    {type.label}
                  </span>
                </button>
              );
            })}
          </div>
          {errors.companyTypes && (
            <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.companyTypes}</p>
          )}
        </div>

        {/* 4. Dream companies */}
        <div ref={companyBoxRef} className="relative">
          <div className="mb-1.5 flex items-center justify-between gap-2">
            <label
              htmlFor="dream-companies-input"
              className="text-[13px] font-semibold text-[#1B1F2A]"
            >
              Dream companies
            </label>
            <span className="text-[12px] font-medium tabular-nums text-[#7D8496]">
              {data.dreamCompanies.length}/{limits.dreamCompaniesMax}
            </span>
          </div>
          <div
            onClick={() => companyInputRef.current?.focus()}
            className={`flex min-h-[44px] w-full cursor-text flex-wrap items-center gap-1.5 rounded-[10px] border bg-white px-3 py-1.5 transition-all duration-150 ${
              companyOpen
                ? 'border-[#5B45F5] ring-2 ring-[#5B45F5]/15'
                : 'border-[#D8DCE6] hover:border-[#BFC6D4]'
            }`}
          >
            <Search className="mr-0.5 h-4 w-4 shrink-0 text-[#848B9D]" aria-hidden="true" />
            {data.dreamCompanies.map((company) => (
              <span
                key={company}
                className="inline-flex items-center gap-1 rounded-[7px] bg-[#EEF1F8] px-2.5 py-1 text-[12.5px] font-medium text-[#1F2433]"
              >
                <span>{company}</span>
                <button
                  type="button"
                  onClick={(e) => {
                    e.stopPropagation();
                    removeDreamCompany(company);
                  }}
                  aria-label={`Remove ${company}`}
                  className="ml-0.5 flex h-4 w-4 cursor-pointer items-center justify-center rounded-sm text-[#6E7588] transition-colors hover:bg-[#DCE2F0] hover:text-[#111318]"
                >
                  <X className="h-3 w-3" />
                </button>
              </span>
            ))}

            {data.dreamCompanies.length < limits.dreamCompaniesMax && (
              <input
                ref={companyInputRef}
                id="dream-companies-input"
                type="text"
                value={companyQuery}
                onFocus={() => setCompanyOpen(true)}
                onChange={(e) => {
                  setCompanyQuery(e.target.value);
                  if (!companyOpen) setCompanyOpen(true);
                }}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' || e.key === ',') {
                    e.preventDefault();
                    if (companyQuery.trim()) {
                      addDreamCompany(companyQuery);
                    } else if (filteredCompanies[0]) {
                      addDreamCompany(filteredCompanies[0]);
                    }
                  } else if (
                    e.key === 'Backspace' &&
                    !companyQuery &&
                    data.dreamCompanies.length > 0
                  ) {
                    removeDreamCompany(data.dreamCompanies[data.dreamCompanies.length - 1]);
                  } else if (e.key === 'Escape') {
                    setCompanyOpen(false);
                  }
                }}
                placeholder={data.dreamCompanies.length === 0 ? 'Search companies...' : 'Add...'}
                className="min-w-[90px] flex-1 bg-transparent py-1 text-[13.5px] text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
              />
            )}
          </div>

          {companyOpen && data.dreamCompanies.length < limits.dreamCompaniesMax && (
            <div className="absolute left-0 right-0 z-30 mt-1.5 max-h-[192px] overflow-y-auto rounded-[11px] border border-[#DFE3EC] bg-white py-1.5 shadow-[0_18px_40px_-12px_rgba(15,23,42,0.22)]">
              {filteredCompanies.length > 0 ? (
                filteredCompanies.map((company) => (
                  <button
                    key={company}
                    type="button"
                    onMouseDown={(e) => {
                      e.preventDefault();
                      addDreamCompany(company);
                    }}
                    className="flex w-full cursor-pointer items-center justify-between px-3.5 py-2 text-left text-[13.5px] font-medium text-[#181C26] transition-colors hover:bg-[#F4F2FF] hover:text-[#4B35E5]"
                  >
                    <span>{company}</span>
                    <Plus className="h-3.5 w-3.5 text-[#9299A8]" />
                  </button>
                ))
              ) : companyQuery.trim() ? (
                <button
                  type="button"
                  onMouseDown={(e) => {
                    e.preventDefault();
                    addDreamCompany(companyQuery);
                  }}
                  className="flex w-full cursor-pointer items-center gap-2 px-3.5 py-2 text-left text-[13px] text-[#2563EB] hover:bg-[#F4F2FF]"
                >
                  <Plus className="h-3.5 w-3.5" />
                  <span>Add &ldquo;{companyQuery.trim()}&rdquo;</span>
                </button>
              ) : null}
            </div>
          )}
        </div>

        {/* 5. Highest qualification & Resume upload (compact 2-column row) */}
        <div className={`grid grid-cols-1 gap-3.5 ${isResumeEnabled() ? 'sm:grid-cols-2' : ''}`}>
          <div ref={qualRef} className="relative">
            <label
              htmlFor="highest-qualification-btn"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              Highest qualification
            </label>
            <button
              id="highest-qualification-btn"
              type="button"
              aria-haspopup="listbox"
              aria-expanded={qualOpen}
              onClick={() => setQualOpen((prev) => !prev)}
              className={`flex h-[44px] w-full cursor-pointer items-center justify-between gap-2 rounded-[9px] border bg-white px-3.5 text-left text-[13.5px] transition-all duration-150 focus-visible:outline-none focus-visible:ring-2 ${
                errors.qualification
                  ? 'border-[#DC2626] focus-visible:ring-[#DC2626]/15'
                  : qualOpen
                    ? 'border-[#5B45F5] ring-2 ring-[#5B45F5]/15'
                    : 'border-[#D8DCE6] hover:border-[#BFC6D4] focus-visible:border-[#5B45F5] focus-visible:ring-[#5B45F5]/15'
              }`}
            >
              <span className={`truncate ${data.qualification ? 'font-medium text-[#14171F]' : 'text-[#989EAC]'}`}>
                {data.qualification || 'Select qualification'}
              </span>
              <ChevronDown
                className={`h-4 w-4 shrink-0 text-[#6F7689] transition-transform duration-150 ${
                  qualOpen ? 'rotate-180 text-[#5B45F5]' : ''
                }`}
                aria-hidden="true"
              />
            </button>

            {qualOpen && (
              <div
                role="listbox"
                className="absolute left-0 right-0 bottom-full mb-1.5 z-30 max-h-[212px] overflow-y-auto rounded-[11px] border border-[#DFE3EC] bg-white py-1 shadow-[0_18px_40px_-12px_rgba(15,23,42,0.24)]"
              >
                {QUALIFICATIONS.map((qual) => {
                  const isSelected = data.qualification === qual;
                  return (
                    <button
                      key={qual}
                      type="button"
                      role="option"
                      aria-selected={isSelected}
                      onClick={() => {
                        onChange((prev) => ({ ...prev, qualification: qual }));
                        setQualOpen(false);
                        if (errors.qualification) {
                          setErrors((prev) => ({ ...prev, qualification: undefined }));
                        }
                      }}
                      className={`flex w-full cursor-pointer items-center justify-between px-3.5 py-2 text-left text-[13.5px] transition-colors ${
                        isSelected
                          ? 'bg-[#F3F1FF] font-semibold text-[#4B35E5]'
                          : 'font-medium text-[#181C26] hover:bg-[#F8F9FC]'
                      }`}
                    >
                      <span>{qual}</span>
                      {isSelected && <Check className="h-4 w-4 text-[#5B45F5]" />}
                    </button>
                  );
                })}
              </div>
            )}

            {errors.qualification && (
              <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.qualification}</p>
            )}
          </div>

          {/* Resume upload */}
          {isResumeEnabled() && (
            <div>
              <div className="mb-1.5 flex items-center justify-between gap-2">
                <label
                  htmlFor="onboarding-resume-upload"
                  className="text-[13px] font-semibold text-[#1B1F2A]"
                >
                  Resume
                </label>
                <span className="text-[11.5px] text-[#7D8496]">PDF, DOCX · max 5MB</span>
              </div>

              <input
                ref={resumeInputRef}
                id="onboarding-resume-upload"
                type="file"
                accept=".pdf,.doc,.docx"
                onChange={(e) => {
                  handleResumeFile(e.target.files?.[0]);
                  e.target.value = '';
                }}
                className="hidden"
              />

              {data.resume ? (
                <div className="flex h-[44px] items-center justify-between gap-2 rounded-[9px] border border-[#C7D2FE] bg-[#F5F7FF] px-3">
                  <div className="flex min-w-0 items-center gap-2">
                    <FileText className="h-4 w-4 shrink-0 text-[#4F46E5]" aria-hidden="true" />
                    <div className="min-w-0">
                      <p className="truncate text-[12.5px] font-semibold text-[#14171F]">
                        {data.resume.name}
                      </p>
                      <p className="text-[11px] leading-none text-[#646A7A] tabular-nums">
                        {formatFileSize(data.resume.sizeBytes)}
                      </p>
                    </div>
                  </div>
                  <div className="flex shrink-0 items-center gap-1">
                    <button
                      type="button"
                      onClick={() => resumeInputRef.current?.click()}
                      className="cursor-pointer rounded-md px-2 py-1 text-[11.5px] font-semibold text-[#2563EB] transition-colors hover:bg-[#E0E7FF]"
                    >
                      Replace
                    </button>
                    <button
                      type="button"
                      onClick={() => onChange((prev) => ({ ...prev, resume: null }))}
                      aria-label="Remove resume"
                      className="flex h-6 w-6 cursor-pointer items-center justify-center rounded-md text-[#6E7588] transition-colors hover:bg-[#FEE2E2] hover:text-[#DC2626]"
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </button>
                  </div>
                </div>
              ) : (
                <button
                  type="button"
                  onClick={() => resumeInputRef.current?.click()}
                  onDragOver={(e) => {
                    e.preventDefault();
                    setResumeDragOver(true);
                  }}
                  onDragLeave={() => setResumeDragOver(false)}
                  onDrop={(e) => {
                    e.preventDefault();
                    setResumeDragOver(false);
                    handleResumeFile(e.dataTransfer.files?.[0]);
                  }}
                  className={`flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[9px] border border-dashed px-3 text-[13px] font-medium transition-all duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5] ${
                    resumeDragOver
                      ? 'border-[#5B45F5] bg-[#F4F2FF] text-[#4B35E5]'
                      : errors.resume
                        ? 'border-[#DC2626] bg-[#FEF2F2] text-[#DC2626]'
                        : 'border-[#CBD2E1] bg-[#FAFBFD] text-[#4B5263] hover:border-[#5B45F5] hover:bg-[#F6F5FF] hover:text-[#4B35E5]'
                  }`}
                >
                  <Upload className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                  <span className="truncate">Upload resume</span>
                </button>
              )}

              {errors.resume && (
                <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.resume}</p>
              )}
            </div>
          )}
        </div>

        {/* Footer Actions */}
        <div className="flex items-center justify-between gap-4 pt-2">
          <button
            type="button"
            onClick={onBack}
            className="inline-flex h-[42px] cursor-pointer items-center justify-center rounded-[9px] px-4 text-[14px] font-semibold text-[#555C6E] transition-colors duration-150 hover:bg-[#F3F4F8] hover:text-[#111318] active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5]"
          >
            {editing ? 'Cancel' : 'Back'}
          </button>

          <button
            type="submit"
            className="inline-flex h-[42px] min-w-[110px] cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#2563EB] px-6 text-[14px] font-semibold text-white shadow-[0_3px_12px_rgba(37,99,235,0.34)] transition-all duration-150 hover:bg-[#1D4ED8] active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 whitespace-nowrap"
          >
            <span>{editing ? 'Save' : 'Next'}</span>
            {!editing && <ArrowRight className="h-4 w-4" aria-hidden="true" />}
          </button>
        </div>
      </form>
    </div>
  );
}
