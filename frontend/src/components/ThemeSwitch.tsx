import { Moon, Sun } from 'lucide-react';
import type { Theme } from '../lib/theme';

interface ThemeSwitchProps {
  theme: Theme;
  onChange: (next: Theme) => void;
  className?: string;
}

/** Two labelled buttons, Light and Dark. The chosen one is filled. */
export function ThemeSwitch({ theme, onChange, className = '' }: ThemeSwitchProps) {
  const isLight = theme === 'light';
  const option = (value: Theme, label: string, Icon: typeof Sun) => {
    const active = theme === value;
    return (
      <button
        type="button"
        aria-pressed={active}
        aria-label={`${label} mode`}
        onClick={() => onChange(value)}
        className={`flex h-[32px] cursor-pointer items-center justify-center gap-1.5 rounded-full text-[12px] font-semibold transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8B5CF6] ${
          active
            ? isLight
              ? 'bg-white text-[#4C1D95] shadow-[0_2px_8px_rgba(79,70,229,0.16)]'
              : 'bg-[#7C5CFF]/[0.28] text-white'
            : isLight
              ? 'text-[#6A6385] hover:text-[#141122]'
              : 'text-[#A79FBE] hover:text-white'
        }`}
      >
        <Icon aria-hidden="true" className="h-[14px] w-[14px]" />
        {label}
      </button>
    );
  };
  return (
    <div
      role="group"
      aria-label="Color theme"
      className={`grid grid-cols-2 rounded-full border p-1 ${
        isLight ? 'border-[#DFDAFA] bg-[#ECE8FA]' : 'border-white/[0.08] bg-[#160D28]/90'
      } ${className}`}
    >
      {option('light', 'Light', Sun)}
      {option('dark', 'Dark', Moon)}
    </div>
  );
}
