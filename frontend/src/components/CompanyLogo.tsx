import { useState } from 'react';
import { logoUrl } from '../lib/companyLogo';
import type { Theme } from '../lib/theme';

interface CompanyLogoProps {
  domain?: string | null;
  monogram: string;
  theme: Theme;
  /** Tailwind size and corner classes, for example "h-11 w-11 rounded-[12px]". */
  className?: string;
}

/** Google answers a 16 pixel globe for a site it has no icon for; that counts as no logo. */
const SMALLEST_LOGO = 32;

/**
 * The company's logo on a white tile, loaded by the browser from the company's domain. Nothing is stored. Without a
 * domain, or when no real logo loads, the initials show instead.
 */
export function CompanyLogo({ domain, monogram, theme, className = 'h-11 w-11 rounded-[12px]' }: CompanyLogoProps) {
  const [failed, setFailed] = useState<string | null>(null);
  const isLight = theme === 'light';
  if (domain && failed !== domain) {
    return (
      <span
        aria-hidden="true"
        className={`flex shrink-0 items-center justify-center overflow-hidden bg-white p-1.5 ${className} ${
          isLight ? 'border border-[#E6E2F6]' : ''
        }`}
      >
        <img
          src={logoUrl(domain)}
          alt=""
          loading="lazy"
          referrerPolicy="no-referrer"
          className="h-full w-full object-contain"
          onLoad={(e) => {
            if (e.currentTarget.naturalWidth < SMALLEST_LOGO) setFailed(domain);
          }}
          onError={() => setFailed(domain)}
        />
      </span>
    );
  }
  return (
    <span
      aria-hidden="true"
      className={`flex shrink-0 items-center justify-center text-[13px] font-bold tracking-wide ${className} ${
        isLight ? 'bg-[#EFEBFD] text-[#4338CA]' : 'bg-white/[0.08] text-[#E6E0F5]'
      }`}
    >
      {monogram}
    </span>
  );
}
