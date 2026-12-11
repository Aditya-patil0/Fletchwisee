import { useId } from 'react';


interface IconProps {
  className?: string;
}

export function FletchwiseLogoIcon({ className = 'w-7 h-7' }: IconProps) {
  // Unique per logo: a gradient shared with a hidden logo would not be drawn.
  const id = useId();

  return (
    <svg
      viewBox="0 0 32 32"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <defs>
        <linearGradient id={`${id}-stroke`} x1="4" y1="26" x2="28" y2="5" gradientUnits="userSpaceOnUse">
          <stop offset="0%" stopColor="#5B6BFF" />
          <stop offset="55%" stopColor="#7C5CFF" />
          <stop offset="100%" stopColor="#9A7BFF" />
        </linearGradient>
        <linearGradient id={`${id}-fill`} x1="5" y1="18" x2="27" y2="5" gradientUnits="userSpaceOnUse">
          <stop offset="0%" stopColor="#5B6BFF" stopOpacity="0.22" />
          <stop offset="100%" stopColor="#9A7BFF" stopOpacity="0.34" />
        </linearGradient>
      </defs>
      {/* Outer folded paper-dart silhouette */}
      <path
        d="M27.2 5.3L4.9 13.7C4.2 14 4.2 15 4.9 15.3L13.2 18.8L16.7 27.1C17 27.8 18 27.8 18.3 27.1L26.7 4.8C26.9 4.4 27.4 4.9 27.2 5.3Z"
        fill={`url(#${id}-fill)`}
        stroke={`url(#${id}-stroke)`}
        strokeWidth="1.9"
        strokeLinejoin="round"
      />
      {/* Inner crease line */}
      <path
        d="M26.5 5.5L13.2 18.8"
        stroke={`url(#${id}-stroke)`}
        strokeWidth="1.8"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}

export function SparkleIcon({ className = 'w-3 h-3' }: IconProps) {
  return (
    <svg
      viewBox="0 0 16 16"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <path
        d="M8 1.25L9.55 6.45L14.75 8L9.55 9.55L8 14.75L6.45 9.55L1.25 8L6.45 6.45L8 1.25Z"
        fill="currentColor"
      />
    </svg>
  );
}

export function ClockFeatureIcon({ className = 'w-[22px] h-[22px]' }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <circle cx="12" cy="12" r="9.25" stroke="#F57C2B" strokeWidth="1.85" />
      <path
        d="M12 7.25V12.2L15.1 14.35"
        stroke="#F57C2B"
        strokeWidth="1.85"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}

export function TargetFeatureIcon({ className = 'w-[22px] h-[22px]' }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <path
        d="M19.8 10.6A8.1 8.1 0 1 1 13.4 4.2"
        stroke="#8B5CF6"
        strokeWidth="1.8"
        strokeLinecap="round"
      />
      <path
        d="M16.2 11.4A4.4 4.4 0 1 1 12.6 7.8"
        stroke="#8B5CF6"
        strokeWidth="1.8"
        strokeLinecap="round"
      />
      <circle cx="11.8" cy="12.2" r="1.45" fill="#8B5CF6" />
      <path
        d="M11.8 12.2L19.6 4.4"
        stroke="#9D78FF"
        strokeWidth="1.8"
        strokeLinecap="round"
      />
      <path
        d="M16.8 3.6L19.6 4.4L20.4 7.2"
        stroke="#9D78FF"
        strokeWidth="1.75"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}

export function MailAlertFeatureIcon({ className = 'w-[22px] h-[22px]' }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <path
        d="M20.5 11.2V17C20.5 18.2426 19.4926 19.25 18.25 19.25H5.75C4.50736 19.25 3.5 18.2426 3.5 17V8.25C3.5 7.00736 4.50736 6 5.75 6H14.5"
        stroke="#4D7CFE"
        strokeWidth="1.85"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <path
        d="M4.2 7.2L10.85 12.25C11.53 12.77 12.47 12.77 13.15 12.25L16.3 9.85"
        stroke="#4D7CFE"
        strokeWidth="1.85"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <circle cx="19" cy="6.4" r="2.7" fill="#E8EEFF" />
    </svg>
  );
}

export function GoogleGIcon({ className = 'w-[19px] h-[19px]' }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <path
        d="M22.56 12.25c0-.78-.07-1.53-.2-2.25H12v4.26h5.92c-.26 1.37-1.04 2.53-2.21 3.31v2.77h3.57c2.08-1.92 3.28-4.74 3.28-8.09z"
        fill="#4285F4"
      />
      <path
        d="M12 23c2.97 0 5.46-.98 7.28-2.66l-3.57-2.77c-.98.66-2.23 1.06-3.71 1.06-2.86 0-5.29-1.93-6.16-4.53H2.18v2.84C3.99 20.53 7.7 23 12 23z"
        fill="#34A853"
      />
      <path
        d="M5.84 14.09c-.22-.66-.35-1.36-.35-2.09s.13-1.43.35-2.09V7.07H2.18C1.43 8.55 1 10.22 1 12s.43 3.45 1.18 4.93l2.85-2.22.81-.62z"
        fill="#FBBC05"
      />
      <path
        d="M12 5.38c1.62 0 3.06.56 4.21 1.64l3.15-3.15C17.45 2.09 14.97 1 12 1 7.7 1 3.99 3.47 2.18 7.07l3.66 2.84c.87-2.6 3.3-4.53 6.16-4.53z"
        fill="#EA4335"
      />
    </svg>
  );
}

export function LockMiniIcon({ className = 'w-3.5 h-3.5' }: IconProps) {
  return (
    <svg
      viewBox="0 0 16 16"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <path
        d="M5.25 7V5.25C5.25 3.73122 6.48122 2.5 8 2.5C9.51878 2.5 10.75 3.73122 10.75 5.25V7"
        stroke="#9AA2B1"
        strokeWidth="1.5"
        strokeLinecap="round"
      />
      <rect x="3.5" y="6.75" width="9" height="6.75" rx="1.75" fill="#D9AF37" />
      <rect x="3.5" y="6.75" width="9" height="6.75" rx="1.75" stroke="#C09523" strokeWidth="0.6" />
      <circle cx="8" cy="9.9" r="0.9" fill="#8A6810" />
    </svg>
  );
}

export function PrivacyShieldIcon({ className = 'w-[22px] h-[22px]' }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-hidden="true"
    >
      <path
        d="M12 2.8L4.7 5.75V11.3C4.7 16.05 7.82 20.18 12 21.45C16.18 20.18 19.3 16.05 19.3 11.3V5.75L12 2.8Z"
        fill="#F4F2FF"
        stroke="#6B5BF0"
        strokeWidth="1.9"
        strokeLinejoin="round"
      />
      <path
        d="M12 2.8V21.45C16.18 20.18 19.3 16.05 19.3 11.3V5.75L12 2.8Z"
        fill="#6B5BF0"
        fillOpacity="0.16"
      />
    </svg>
  );
}
