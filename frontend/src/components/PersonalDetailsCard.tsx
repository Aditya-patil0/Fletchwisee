import React, { useEffect, useRef, useState } from 'react';
import { motion } from 'motion/react';
import { ArrowRight, ChevronDown, Lightbulb, Link2, Lock, Search } from 'lucide-react';
import { COUNTRY_DIAL_CODES, type CountryDialCode } from '../data/locations';
import { splitPhone } from '../lib/phone';
import { readPhoto } from '../lib/photo';
import { CityCombobox } from './CityCombobox';

export interface UserProfileData {
  fullName: string;
  email: string;
  countryIso: string;
  phoneNumber: string;
  city: string;
  isWhatsApp: boolean;
  linkedinUrl: string;
  photoDataUrl: string | null;
}

interface PersonalDetailsCardProps {
  profile: UserProfileData;
  onChange: (updater: (prev: UserProfileData) => UserProfileData) => void;
  onComplete: (profile: UserProfileData) => void;
  /** Given when editing saved details in the dashboard: shows Cancel and Save, not Next. */
  onCancel?: () => void;
}

/** With the country code, a phone number has at most 15 digits. The API checks the same. */
const MAX_PHONE_DIGITS = 15;

/** A LinkedIn address, or only the name at its end. The API has the same rule (SaveDetailsRequest). */
const LINKEDIN = /^(?:(?:https?:\/\/)?(?:[a-z0-9-]+\.)*linkedin\.com(?:\/[^\s<>"']*)?|[a-z0-9-]+)$/i;

/** How many digits the country code has. */
function getDialDigits(countryIso: string): number {
  const country = COUNTRY_DIAL_CODES.find(({ iso }) => iso === countryIso);
  return (country?.dial ?? '').replace(/\D/g, '').length;
}

function getInitials(name: string, fallbackEmail: string): string {
  const parts = name
    .trim()
    .split(/\s+/)
    .filter(Boolean);

  if (parts.length >= 2) {
    return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
  }
  if (parts.length === 1 && parts[0].length > 0) {
    return parts[0].slice(0, 2).toUpperCase();
  }
  const emailHandle = fallbackEmail.split('@')[0] || 'U';
  return emailHandle.slice(0, 2).toUpperCase();
}

/**
 * Onboarding step 1: name, mobile number, city, and an optional LinkedIn link and photo.
 * The parent owns the data; `onComplete` runs only when every field is valid.
 */
export function PersonalDetailsCard({
  profile,
  onChange,
  onComplete,
  onCancel,
}: PersonalDetailsCardProps) {
  const [countryMenuOpen, setCountryMenuOpen] = useState(false);
  const [countrySearch, setCountrySearch] = useState('');
  const [errors, setErrors] = useState<{
    fullName?: string;
    phoneNumber?: string;
    city?: string;
    linkedinUrl?: string;
    photo?: string;
  }>({});

  const fileInputRef = useRef<HTMLInputElement>(null);
  const countryDropdownRef = useRef<HTMLDivElement>(null);

  const selectedCountry: CountryDialCode =
    COUNTRY_DIAL_CODES.find((c) => c.iso === profile.countryIso) ?? COUNTRY_DIAL_CODES[0];

  const initials = getInitials(profile.fullName, profile.email);

  useEffect(() => {
    if (!countryMenuOpen) return;
    const handleOutside = (e: MouseEvent) => {
      if (countryDropdownRef.current && !countryDropdownRef.current.contains(e.target as Node)) {
        setCountryMenuOpen(false);
        setCountrySearch('');
      }
    };
    document.addEventListener('mousedown', handleOutside);
    return () => document.removeEventListener('mousedown', handleOutside);
  }, [countryMenuOpen]);

  const filteredCountries = countrySearch.trim()
    ? COUNTRY_DIAL_CODES.filter((c) => {
        const q = countrySearch.trim().toLowerCase();
        return (
          c.name.toLowerCase().includes(q) ||
          c.dial.includes(q) ||
          c.iso.toLowerCase().includes(q)
        );
      })
    : COUNTRY_DIAL_CODES;

  const handlePhotoUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = ''; // so the same file can be chosen again
    if (!file) return;
    try {
      const photoDataUrl = await readPhoto(file);
      onChange((prev) => ({ ...prev, photoDataUrl }));
      setErrors((prev) => ({ ...prev, photo: undefined }));
    } catch {
      setErrors((prev) => ({ ...prev, photo: 'This picture cannot be opened. Try a JPG or PNG.' }));
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const nextErrors: typeof errors = {};

    if (!profile.fullName.trim()) {
      nextErrors.fullName = 'Please enter your full name.';
    }
    // The number may have been typed with its country code, and submitted with Enter, so without leaving the field.
    const details = { ...profile, ...splitPhone(profile.phoneNumber, profile.countryIso) };
    if (details.phoneNumber !== profile.phoneNumber) onChange(() => details);
    const digitsOnly = details.phoneNumber.replace(/\D/g, '');
    const dialDigits = getDialDigits(details.countryIso);
    if (details.phoneNumber.startsWith('+') || digitsOnly.length < 7 || dialDigits + digitsOnly.length > MAX_PHONE_DIGITS) {
      nextErrors.phoneNumber = 'Enter a valid mobile number.';
    }
    if (!profile.city.trim()) {
      nextErrors.city = 'Select or enter your current city.';
    }
    if (profile.linkedinUrl.trim() && !LINKEDIN.test(profile.linkedinUrl.trim())) {
      nextErrors.linkedinUrl = 'Enter a valid LinkedIn profile URL.';
    }

    setErrors(nextErrors);
    if (Object.keys(nextErrors).length > 0) return;

    onComplete(details);
  };

  return (
    <div className="w-full text-left">
      {/* Header */}
      <h2
        id="personal-details-heading"
        className="text-center text-[22px] sm:text-[25px] font-extrabold tracking-[-0.025em] text-[#111318]"
      >
        {onCancel ? 'Edit personal details' : 'First, a little about you'}
      </h2>

      {/* Avatar (Initials by default, optional upload via Change photo) */}
      <div className="mt-5 flex flex-col items-center">
        <div className="relative h-[82px] w-[82px] overflow-hidden rounded-full bg-gradient-to-br from-[#6A54F6] via-[#5744E8] to-[#3B5BFF] shadow-[0_10px_24px_-8px_rgba(87,68,232,0.52)] ring-4 ring-[#F3F1FF]">
          {profile.photoDataUrl ? (
            <img
              src={profile.photoDataUrl}
              alt={`${profile.fullName || 'Profile'} avatar`}
              className="h-full w-full object-cover"
            />
          ) : (
            <div className="flex h-full w-full items-center justify-center select-none">
              <span className="text-[27px] font-bold tracking-[-0.02em] text-white">
                {initials}
              </span>
            </div>
          )}
        </div>

        <input
          ref={fileInputRef}
          type="file"
          accept="image/*"
          onChange={handlePhotoUpload}
          className="hidden"
          aria-label="Upload profile photo"
        />

        <div className="mt-2 flex items-center gap-3">
          <button
            type="button"
            onClick={() => fileInputRef.current?.click()}
            className="cursor-pointer rounded-sm text-[13px] font-semibold text-[#2563EB] transition-colors hover:text-[#1D4ED8] hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5]"
          >
            Change photo
          </button>
          {profile.photoDataUrl && (
            <>
              <span className="text-[#CBD2E0]" aria-hidden="true">
                ·
              </span>
              <button
                type="button"
                onClick={() => onChange((prev) => ({ ...prev, photoDataUrl: null }))}
                className="cursor-pointer text-[12.5px] font-medium text-[#7A8193] transition-colors hover:text-[#111318]"
              >
                Use initials
              </button>
            </>
          )}
        </div>
        {errors.photo && (
          <p role="alert" className="mt-1 text-[12px] font-medium text-[#DC2626]">
            {errors.photo}
          </p>
        )}
      </div>

      {/* Form Grid */}
      <form onSubmit={handleSubmit} className="mt-6" noValidate>
        <div className="grid grid-cols-1 gap-x-5 gap-y-4 sm:grid-cols-2">
          {/* Full name */}
          <div>
            <label
              htmlFor="profile-full-name"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              Full name
            </label>
            <input
              id="profile-full-name"
              type="text"
              autoComplete="name"
              value={profile.fullName}
              onChange={(e) => {
                onChange((prev) => ({ ...prev, fullName: e.target.value }));
                if (errors.fullName) setErrors((prev) => ({ ...prev, fullName: undefined }));
              }}
              placeholder="Enter your full name"
              className={`h-[44px] w-full rounded-[9px] border bg-white px-3.5 text-[14px] text-[#14171F] placeholder:text-[#989EAC] transition-all focus:outline-none focus:ring-2 ${
                errors.fullName
                  ? 'border-[#DC2626] focus:border-[#DC2626] focus:ring-[#DC2626]/15'
                  : 'border-[#D8DCE6] hover:border-[#BFC6D4] focus:border-[#5B45F5] focus:ring-[#5B45F5]/15'
              }`}
            />
            {errors.fullName && (
              <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.fullName}</p>
            )}
          </div>

          {/* Email */}
          <div>
            <label className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]">Email</label>
            <div className="flex h-[44px] w-full items-center justify-between gap-2 rounded-[9px] border border-[#E5E8F0] bg-[#F4F6FA] px-3.5">
              <span className="truncate text-[13.5px] text-[#6B7284]">{profile.email}</span>
              <span className="shrink-0 rounded-full bg-[#E8ECF4] px-2.5 py-0.5 text-[11px] font-medium text-[#555D70] whitespace-nowrap">
                verified
              </span>
            </div>
          </div>

          {/* Mobile number with varying country dial selector */}
          <div>
            <label
              htmlFor="profile-mobile"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              Mobile number
            </label>
            <div ref={countryDropdownRef} className="relative">
              <div
                className={`flex h-[44px] w-full items-center rounded-[9px] border bg-white transition-all ${
                  errors.phoneNumber
                    ? 'border-[#DC2626] ring-2 ring-[#DC2626]/15'
                    : countryMenuOpen
                      ? 'border-[#5B45F5] ring-2 ring-[#5B45F5]/15'
                      : 'border-[#D8DCE6] hover:border-[#BFC6D4] focus-within:border-[#5B45F5] focus-within:ring-2 focus-within:ring-[#5B45F5]/15'
                }`}
              >
                <button
                  type="button"
                  onClick={() => setCountryMenuOpen((prev) => !prev)}
                  aria-expanded={countryMenuOpen}
                  aria-label={`Select country code, current ${selectedCountry.name} ${selectedCountry.dial}`}
                  className="flex h-full shrink-0 cursor-pointer items-center gap-1.5 rounded-l-[9px] border-r border-[#E4E7F0] px-2.5 text-[13.5px] font-medium text-[#1F2430] transition-colors hover:bg-[#F8F9FC]"
                >
                  <span className="text-[15px] leading-none" aria-hidden="true">
                    {selectedCountry.flag}
                  </span>
                  <span className="tabular-nums">{selectedCountry.dial}</span>
                  <ChevronDown className="h-3.5 w-3.5 text-[#7C8396]" />
                </button>

                <input
                  id="profile-mobile"
                  type="tel"
                  autoComplete="tel-national"
                  value={profile.phoneNumber}
                  onChange={(e) => {
                    // A plus is kept at the start only: it tells that the country code follows.
                    const cleaned = e.target.value.replace(/(?!^\+)[^\d\s()-]/g, '').slice(0, 22);
                    onChange((prev) => ({ ...prev, phoneNumber: cleaned }));
                    if (errors.phoneNumber) {
                      setErrors((prev) => ({ ...prev, phoneNumber: undefined }));
                    }
                  }}
                  onBlur={() => {
                    const parts = splitPhone(profile.phoneNumber, profile.countryIso);
                    if (parts.phoneNumber !== profile.phoneNumber) onChange((prev) => ({ ...prev, ...parts }));
                  }}
                  placeholder={selectedCountry.placeholder}
                  className="h-full w-full min-w-0 bg-transparent px-3 text-[14px] tabular-nums text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
                />
              </div>

              {countryMenuOpen && (
                <div className="absolute left-0 right-0 z-30 mt-1.5 overflow-hidden rounded-[11px] border border-[#DFE3EC] bg-white shadow-[0_16px_38px_-10px_rgba(15,23,42,0.22)]">
                  <div className="flex items-center gap-2 border-b border-[#ECEEF4] px-3 py-2">
                    <Search className="h-3.5 w-3.5 text-[#8A91A3]" />
                    <input
                      type="text"
                      value={countrySearch}
                      onChange={(e) => setCountrySearch(e.target.value)}
                      placeholder="Search country or code..."
                      autoFocus
                      className="w-full bg-transparent text-[13px] text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
                    />
                  </div>
                  <div className="max-h-[200px] overflow-y-auto py-1">
                    {filteredCountries.length > 0 ? (
                      filteredCountries.map((country) => (
                        <button
                          key={country.iso}
                          type="button"
                          onClick={() => {
                            onChange((prev) => ({ ...prev, countryIso: country.iso }));
                            setCountryMenuOpen(false);
                            setCountrySearch('');
                          }}
                          className={`flex w-full cursor-pointer items-center justify-between px-3 py-2 text-left text-[13px] transition-colors ${
                            country.iso === selectedCountry.iso
                              ? 'bg-[#F4F2FF] font-semibold text-[#4B35E5]'
                              : 'text-[#1F2430] hover:bg-[#F8F9FC]'
                          }`}
                        >
                          <span className="flex items-center gap-2 truncate">
                            <span>{country.flag}</span>
                            <span className="truncate">{country.name}</span>
                          </span>
                          <span className="ml-2 shrink-0 tabular-nums text-[#6E7588]">
                            {country.dial}
                          </span>
                        </button>
                      ))
                    ) : (
                      <p className="px-3 py-2.5 text-[12.5px] text-[#7A8193]">No country found</p>
                    )}
                  </div>
                </div>
              )}
            </div>
            {errors.phoneNumber && (
              <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.phoneNumber}</p>
            )}
          </div>

          {/* Current city */}
          <div>
            <label
              htmlFor="current-city"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              Current city
            </label>
            <CityCombobox
              value={profile.city}
              onChange={(city) => {
                onChange((prev) => ({ ...prev, city }));
                if (errors.city) setErrors((prev) => ({ ...prev, city: undefined }));
              }}
              error={Boolean(errors.city)}
            />
            {errors.city && (
              <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.city}</p>
            )}
          </div>

          {/* WhatsApp Toggle Box */}
          <div className="flex flex-col justify-end">
            <div className="flex h-[44px] w-full items-center justify-between gap-3 rounded-[9px] border border-[#E0E4EE] bg-white px-3.5">
              <span className="text-[13.5px] font-medium text-[#1D222D]">
                This number is on WhatsApp
              </span>
              <button
                type="button"
                role="switch"
                aria-checked={profile.isWhatsApp}
                aria-label="This number is on WhatsApp"
                onClick={() => onChange((prev) => ({ ...prev, isWhatsApp: !prev.isWhatsApp }))}
                className={`relative inline-flex h-[24px] w-[42px] shrink-0 cursor-pointer items-center rounded-full transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 ${
                  profile.isWhatsApp ? 'bg-[#2563EB]' : 'bg-[#CBD2E1]'
                }`}
              >
                <span
                  className={`inline-block h-[18px] w-[18px] transform rounded-full bg-white shadow-xs transition-transform duration-150 ${
                    profile.isWhatsApp ? 'translate-x-[21px]' : 'translate-x-[3px]'
                  }`}
                />
              </button>
            </div>
          </div>

          {/* LinkedIn profile URL */}
          <div>
            <label
              htmlFor="profile-linkedin"
              className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]"
            >
              LinkedIn profile URL
            </label>
            <div
              className={`flex h-[44px] w-full items-center gap-2 rounded-[9px] border bg-white px-3.5 transition-all ${
                errors.linkedinUrl
                  ? 'border-[#DC2626] ring-2 ring-[#DC2626]/15'
                  : 'border-[#D8DCE6] hover:border-[#BFC6D4] focus-within:border-[#5B45F5] focus-within:ring-2 focus-within:ring-[#5B45F5]/15'
              }`}
            >
              <Link2 className="h-4 w-4 shrink-0 text-[#7C8396]" aria-hidden="true" />
              <input
                id="profile-linkedin"
                type="text"
                value={profile.linkedinUrl}
                onChange={(e) => {
                  onChange((prev) => ({ ...prev, linkedinUrl: e.target.value }));
                  if (errors.linkedinUrl) {
                    setErrors((prev) => ({ ...prev, linkedinUrl: undefined }));
                  }
                }}
                placeholder="linkedin.com/in/yourprofile"
                className="h-full w-full min-w-0 bg-transparent text-[14px] text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
              />
            </div>
            {errors.linkedinUrl && (
              <p className="mt-1 text-[12px] font-medium text-[#DC2626]">{errors.linkedinUrl}</p>
            )}
          </div>
        </div>

        {/* Pro Tip Callout */}
        {!onCancel && (
          <div className="mt-5 flex items-start gap-2.5 rounded-[10px] border border-[#DBEAFE] bg-[#EFF6FF] px-4 py-3 text-[13px] leading-snug text-[#27344D] sm:items-center">
            <Lightbulb className="mt-0.5 h-4 w-4 shrink-0 text-[#2563EB] sm:mt-0" aria-hidden="true" />
            <p>
              <strong className="font-semibold text-[#162138]">Pro tip:</strong> add your LinkedIn
              link to your resume so recruiters notice you faster.
            </p>
          </div>
        )}

        {/* Footer Privacy Note & Next CTA */}
        <div className="mt-6 flex flex-col items-start justify-between gap-4 sm:flex-row sm:items-center">
          <p className="inline-flex items-center gap-1.5 text-[12.5px] text-[#7D8394]">
            <Lock className="h-3.5 w-3.5 shrink-0 text-[#8B91A3]" aria-hidden="true" />
            <span>We only use your number for job alerts. No spam, ever.</span>
          </p>

          <div className="flex w-full items-center gap-2 sm:w-auto">
            {onCancel && (
              <button
                type="button"
                onClick={onCancel}
                className="inline-flex h-[42px] cursor-pointer items-center justify-center rounded-[9px] px-4 text-[14px] font-semibold text-[#555C6E] transition-colors duration-150 hover:bg-[#F3F4F8] hover:text-[#111318] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5]"
              >
                Cancel
              </button>
            )}
            <motion.button
              type="submit"
              whileHover={{ y: -1 }}
              whileTap={{ scale: 0.97 }}
              transition={{ duration: 0.14 }}
              className="inline-flex h-[42px] w-full cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#2563EB] px-6 text-[14px] font-semibold text-white shadow-[0_3px_12px_rgba(37,99,235,0.34)] transition-colors duration-150 hover:bg-[#1D4ED8] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 sm:w-auto whitespace-nowrap"
            >
              <span>{onCancel ? 'Save' : 'Next'}</span>
              {!onCancel && <ArrowRight className="h-4 w-4" aria-hidden="true" />}
            </motion.button>
          </div>
        </div>
      </form>
    </div>
  );
}
