import React, { useEffect, useState } from 'react';
import { ArrowRight, CheckCircle2 } from 'lucide-react';
import { useProfileLimits } from '../data/limits';
import { RoleSelect } from './RoleSelect';
import { MultiCityCombobox } from './MultiCityCombobox';

export type WorkMode = 'Remote' | 'Hybrid' | 'Onsite';

export interface JobPreferencesData {
  primaryRole: string;
  secondaryRole: string;
  workModes: WorkMode[];
  preferredLocations: string[];
}

interface JobPreferencesStepProps {
  /** True when editing saved answers in the dashboard: shows Cancel and Save, not Back and Next. */
  editing?: boolean;
  /** Names of the roles to choose from. */
  roles: string[];
  data: JobPreferencesData;
  onChange: (updater: (prev: JobPreferencesData) => JobPreferencesData) => void;
  onBack: () => void;
  onNext: (data: JobPreferencesData) => void;
}

const WORK_MODES: WorkMode[] = ['Remote', 'Hybrid', 'Onsite'];

/**
 * Onboarding step 2: main role, optional second role, work modes, and the preferred cities (as many as the admins allow).
 * Cities are asked for only with Hybrid or Onsite; choosing Remote alone clears them on submit.
 */
export function JobPreferencesStep({
  editing = false,
  roles,
  data,
  onChange,
  onBack,
  onNext,
}: JobPreferencesStepProps) {
  const limits = useProfileLimits();
  const [errors, setErrors] = useState<{
    primaryRole?: string;
    workModes?: string;
    preferredLocations?: string;
  }>({});

  const requiresLocations =
    data.workModes.includes('Hybrid') || data.workModes.includes('Onsite');

  // Keep overflow-hidden during accordion transition, switch to overflow-visible once settled so dropdown never clips
  const [allowOverflow, setAllowOverflow] = useState(requiresLocations);

  useEffect(() => {
    if (!requiresLocations) return;
    const timer = window.setTimeout(() => setAllowOverflow(true), 210);
    return () => {
      window.clearTimeout(timer);
      setAllowOverflow(false);
    };
  }, [requiresLocations]);

  const toggleWorkMode = (mode: WorkMode) => {
    onChange((prev) => {
      const exists = prev.workModes.includes(mode);
      const nextModes = exists
        ? prev.workModes.filter((m) => m !== mode)
        : [...prev.workModes, mode];
      return { ...prev, workModes: nextModes };
    });
    if (errors.workModes) setErrors((prev) => ({ ...prev, workModes: undefined }));
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const nextErrors: typeof errors = {};

    if (!data.primaryRole.trim()) {
      nextErrors.primaryRole = 'Select a primary software role.';
    }
    if (data.workModes.length === 0) {
      nextErrors.workModes = 'Select at least one work mode.';
    }
    if (requiresLocations && data.preferredLocations.length === 0) {
      nextErrors.preferredLocations = 'Add at least one preferred city for Hybrid or Onsite roles.';
    }

    setErrors(nextErrors);
    if (Object.keys(nextErrors).length > 0) return;

    onNext({
      ...data,
      preferredLocations: requiresLocations ? data.preferredLocations : [],
    });
  };

  return (
    <div className="w-full text-left">
      <h2
        id="job-preferences-heading"
        className="text-[22px] sm:text-[25px] font-extrabold tracking-[-0.025em] text-[#111318]"
      >
        {editing ? 'Edit job preferences' : 'What roles are you looking for?'}
      </h2>
      {!editing && (
        <p className="mt-1.5 text-[14px] text-[#646A7A]">
          We&apos;ll tailor your job recommendations based on your preferences.
        </p>
      )}

      <form onSubmit={handleSubmit} className="mt-6 space-y-5" noValidate>
        {/* Primary & Secondary Software Roles */}
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <div>
            <label
              htmlFor="primary-role"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              Primary role
            </label>
            <RoleSelect
              id="primary-role"
              roles={roles}
              value={data.primaryRole}
              onChange={(role) => {
                onChange((prev) => ({
                  ...prev,
                  primaryRole: role,
                  secondaryRole: prev.secondaryRole === role ? '' : prev.secondaryRole,
                }));
                if (errors.primaryRole) setErrors((prev) => ({ ...prev, primaryRole: undefined }));
              }}
              placeholder="Select primary role"
              error={Boolean(errors.primaryRole)}
            />
            {errors.primaryRole && (
              <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.primaryRole}</p>
            )}
          </div>

          <div>
            <label
              htmlFor="secondary-role"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              Secondary role
            </label>
            <RoleSelect
              id="secondary-role"
              roles={roles}
              value={data.secondaryRole}
              onChange={(role) => onChange((prev) => ({ ...prev, secondaryRole: role }))}
              placeholder="Optional second role"
              excludeRole={data.primaryRole}
              allowClear
            />
          </div>
        </div>

        {/* Work Mode Multi-Select (1, 2, or all 3) */}
        <div>
          <div className="mb-1.5 flex items-center justify-between gap-2">
            <span className="text-[13px] font-semibold text-[#1B1F2A]">Work mode</span>
            <span className="text-[12px] text-[#7D8496]">Select one or more</span>
          </div>

          <div
            role="group"
            aria-label="Work mode preferences"
            className={`grid grid-cols-3 gap-1.5 rounded-[11px] border p-1 transition-colors duration-150 ${
              errors.workModes
                ? 'border-[#DC2626] bg-[#FEF2F2]/40'
                : 'border-[#E2E6EF] bg-[#F8F9FC]'
            }`}
          >
            {WORK_MODES.map((mode) => {
              const isSelected = data.workModes.includes(mode);
              return (
                <button
                  key={mode}
                  type="button"
                  aria-pressed={isSelected}
                  onClick={() => toggleWorkMode(mode)}
                  className={`flex h-[40px] cursor-pointer items-center justify-center gap-1.5 rounded-[8px] px-2.5 text-[13.5px] font-semibold transition-all duration-150 active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-1 whitespace-nowrap ${
                    isSelected
                      ? 'bg-[#2563EB] text-white shadow-[0_3px_10px_rgba(37,99,235,0.32)]'
                      : 'bg-transparent text-[#464D5E] hover:bg-white hover:text-[#14171F]'
                  }`}
                >
                  {isSelected && (
                    <CheckCircle2 className="h-[15px] w-[15px] shrink-0" aria-hidden="true" />
                  )}
                  <span>{mode}</span>
                </button>
              );
            })}
          </div>
          {errors.workModes && (
            <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.workModes}</p>
          )}
        </div>

        {/* Ultra-Smooth CSS Grid Accordion for Preferred Locations (only when Hybrid or Onsite selected) */}
        <div
          aria-hidden={!requiresLocations}
          className={`grid transition-[grid-template-rows,opacity,margin] duration-200 ease-[cubic-bezier(0.22,1,0.36,1)] ${
            requiresLocations
              ? 'grid-rows-[1fr] opacity-100 mt-5'
              : 'grid-rows-[0fr] opacity-0 -mt-5 pointer-events-none'
          }`}
        >
          <div className={allowOverflow && requiresLocations ? 'overflow-visible' : 'overflow-hidden'}>
            <div className="pt-0.5">
              <div className="mb-1.5 flex items-center justify-between gap-2">
                <label
                  htmlFor="preferred-locations-search"
                  className="text-[13px] font-semibold text-[#1B1F2A]"
                >
                  Preferred locations (max {limits.locationsMax})
                </label>
                <span className="text-[12px] tabular-nums text-[#7D8496]">
                  {data.preferredLocations.length}/{limits.locationsMax} selected
                </span>
              </div>

              <MultiCityCombobox
                selectedCities={data.preferredLocations}
                onChange={(cities) => {
                  onChange((prev) => ({ ...prev, preferredLocations: cities }));
                  if (errors.preferredLocations) {
                    setErrors((prev) => ({ ...prev, preferredLocations: undefined }));
                  }
                }}
                maxCities={limits.locationsMax}
                error={Boolean(errors.preferredLocations)}
              />

              {errors.preferredLocations && (
                <p className="mt-1.5 text-[12px] font-medium text-[#DC2626]">
                  {errors.preferredLocations}
                </p>
              )}
            </div>
          </div>
        </div>

        {/* Bottom Navigation Actions */}
        <div className="flex items-center justify-between gap-4 pt-3">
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
