import { useEffect, useRef, useState } from 'react';
import { brandfetchClientId, logoUrl, searchCompanyDomain } from '../lib/companyLogo';
import type { Theme } from '../lib/theme';

interface CompanyLogoProps {
  domain?: string | null;
  /** The company's name, to look its website up by name when the domain is not known. */
  company?: string;
  monogram: string;
  theme: Theme;
  /** Tailwind size and corner classes, for example "h-11 w-11 rounded-[12px]". */
  className?: string;
}

/** Google answers a 16 pixel globe for a site it has no icon for; that counts as no logo. */
const SMALLEST_LOGO = 32;

/**
 * The company's website by its name, asked only once the card is on the screen, so a long list does not send a
 * search for every company at once.
 */
function useSearchedDomain(company: string | undefined, known: string | null | undefined) {
  const ref = useRef<HTMLSpanElement>(null);
  const [found, setFound] = useState<{ company: string; domain: string | null } | null>(null);
  const shouldSearch = !known && !!company && !!brandfetchClientId() && typeof IntersectionObserver !== 'undefined';

  useEffect(() => {
    const element = ref.current;
    if (!shouldSearch || !element || !company) return;
    let active = true;
    const observer = new IntersectionObserver((entries) => {
      if (!entries.some((entry) => entry.isIntersecting)) return;
      observer.disconnect();
      void searchCompanyDomain(company).then((domain) => {
        if (active) setFound({ company, domain });
      });
    });
    observer.observe(element);
    return () => {
      active = false;
      observer.disconnect();
    };
  }, [company, shouldSearch]);

  return { ref, domain: known ?? (found && found.company === company ? found.domain : null) };
}

/**
 * The company's logo on a white tile, loaded by the browser. Nothing is stored. Without a domain, or when no real
 * logo loads, the initials show instead.
 */
export function CompanyLogo({
  domain: knownDomain,
  company,
  monogram,
  theme,
  className = 'h-11 w-11 rounded-[12px]',
}: CompanyLogoProps) {
  const { ref, domain } = useSearchedDomain(company, knownDomain);
  const [failed, setFailed] = useState<string | null>(null);
  const isLight = theme === 'light';
  const fromBrandfetch = !!brandfetchClientId();
  if (domain && failed !== domain) {
    return (
      <span
        ref={ref}
        aria-hidden="true"
        className={`flex shrink-0 items-center justify-center overflow-hidden bg-white p-1.5 ${className} ${
          isLight ? 'border border-[#E6E2F6]' : ''
        }`}
      >
        <img
          src={logoUrl(domain)}
          alt=""
          loading="lazy"
          referrerPolicy={fromBrandfetch ? 'strict-origin-when-cross-origin' : 'no-referrer'}
          className="h-full w-full object-contain"
          onLoad={(e) => {
            if (!fromBrandfetch && e.currentTarget.naturalWidth < SMALLEST_LOGO) setFailed(domain);
          }}
          onError={() => setFailed(domain)}
        />
      </span>
    );
  }
  return (
    <span
      ref={ref}
      aria-hidden="true"
      className={`flex shrink-0 items-center justify-center text-[13px] font-bold tracking-wide ${className} ${
        isLight ? 'bg-[#EFEBFD] text-[#4338CA]' : 'bg-white/[0.08] text-[#E6E0F5]'
      }`}
    >
      {monogram}
    </span>
  );
}
