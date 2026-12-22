import React, { useEffect, useId, useRef } from 'react';
import { ChevronLeft, ChevronRight, Search, X } from 'lucide-react';
import { getPageRange } from '../lib/pagination';
import { getAdminStyles, type Theme } from '../lib/theme';

// Small parts shared by the admin tabs.

interface SearchBoxProps {
  theme: Theme;
  label: string;
  value: string;
  onChange: (value: string) => void;
}

export function SearchBox({ theme, label, value, onChange }: SearchBoxProps) {
  const { input, mutedText } = getAdminStyles(theme);
  return (
    <div className="relative w-full sm:w-[240px]">
      <Search
        aria-hidden="true"
        className={`pointer-events-none absolute left-3 top-1/2 h-3.5 w-3.5 -translate-y-1/2 ${mutedText}`}
      />
      <input
        type="search"
        aria-label={label}
        placeholder={label}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className={`h-9 w-full rounded-[9px] border pl-8.5 pr-3 text-[12.5px] focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
      />
    </div>
  );
}

interface FilterChipsProps<T extends string> {
  theme: Theme;
  label: string;
  options: readonly T[];
  value: T;
  onChange: (value: T) => void;
}

/** A row of filters, one chosen at a time. */
export function FilterChips<T extends string>({
  theme,
  label,
  options,
  value,
  onChange,
}: FilterChipsProps<T>) {
  const { button } = getAdminStyles(theme);
  return (
    <div role="group" aria-label={label} className="flex flex-wrap items-center gap-1.5">
      {options.map((option) => (
        <button
          key={option}
          type="button"
          aria-pressed={option === value}
          onClick={() => onChange(option)}
          className={`h-8 cursor-pointer rounded-full border px-3 text-[12px] font-semibold whitespace-nowrap transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5] ${
            option === value ? 'border-[#2563EB] bg-[#2563EB] text-white' : button
          }`}
        >
          {option}
        </button>
      ))}
    </div>
  );
}

interface PaginationProps {
  theme: Theme;
  /** What is listed, for example "companies". */
  noun: string;
  page: number;
  pageSize: number;
  total: number;
  onChange: (page: number) => void;
}

export function Pagination({ theme, noun, page, pageSize, total, onChange }: PaginationProps) {
  const { mutedText, divider } = getAdminStyles(theme);
  const { pageCount, current, start } = getPageRange(page, pageSize, total);
  const arrow =
    'flex h-7 w-7 items-center justify-center rounded-md enabled:cursor-pointer enabled:hover:bg-[#7C5CFF]/15 disabled:opacity-40';
  return (
    <div
      className={`flex flex-wrap items-center justify-between gap-2 border-t px-4 py-3 text-[12px] ${divider}`}
    >
      <span className={`tabular-nums ${mutedText}`}>
        {total === 0
          ? `0 ${noun}`
          : `Showing ${start + 1}–${Math.min(start + pageSize, total)} of ${total} ${noun}`}
      </span>
      <div className="flex items-center gap-1">
        <button
          type="button"
          aria-label="Previous page"
          disabled={current <= 1}
          onClick={() => onChange(current - 1)}
          className={arrow}
        >
          <ChevronLeft className="h-3.5 w-3.5" />
        </button>
        <span className="px-1 font-semibold tabular-nums">
          Page {current} of {pageCount}
        </span>
        <button
          type="button"
          aria-label="Next page"
          disabled={current >= pageCount}
          onClick={() => onChange(current + 1)}
          className={arrow}
        >
          <ChevronRight className="h-3.5 w-3.5" />
        </button>
      </div>
    </div>
  );
}

interface SwitchProps {
  theme: Theme;
  label: string;
  checked: boolean;
  onChange: (checked: boolean) => void;
}

export function Switch({ theme, label, checked, onChange }: SwitchProps) {
  const off = theme === 'light' ? 'bg-[#B9B1DC]' : 'bg-white/25';
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={label}
      onClick={() => onChange(!checked)}
      className={`inline-flex h-5 w-9 shrink-0 cursor-pointer items-center rounded-full p-0.5 transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${
        checked ? 'bg-[#2563EB]' : off
      }`}
    >
      <span
        className={`h-4 w-4 rounded-full bg-white shadow-sm transition-transform ${
          checked ? 'translate-x-4' : ''
        }`}
      />
    </button>
  );
}

interface SidePanelProps {
  theme: Theme;
  title: string;
  onClose: () => void;
  children: React.ReactNode;
}

/**
 * Details or a form beside a list. On smaller screens it sits below the list, so it takes focus
 * when it opens, which also scrolls it into view. Give it a `key` per item shown.
 */
export function SidePanel({ theme, title, onClose, children }: SidePanelProps) {
  const { panel } = getAdminStyles(theme);
  const headingId = useId();
  const headingRef = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    const opener = document.activeElement as HTMLElement | null;
    headingRef.current?.focus();
    return () => {
      // Closing drops focus to <body>; send it back to the button that opened the panel.
      if (document.activeElement === document.body) opener?.focus();
    };
  }, []);

  return (
    <aside
      aria-labelledby={headingId}
      className={`self-start rounded-[14px] border p-4 sm:p-5 ${panel}`}
    >
      <div className="mb-3.5 flex items-center justify-between gap-2">
        <h2
          id={headingId}
          ref={headingRef}
          tabIndex={-1}
          className="min-w-0 truncate text-[15.5px] font-bold focus:outline-none"
        >
          {title}
        </h2>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close panel"
          className="flex h-7 w-7 shrink-0 cursor-pointer items-center justify-center rounded-lg transition-colors hover:bg-[#7C5CFF]/15"
        >
          <X className="h-4 w-4" />
        </button>
      </div>
      {children}
    </aside>
  );
}

interface TextFieldProps {
  theme: Theme;
  label: string;
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  hint?: string;
  error?: string;
  multiline?: boolean;
  /** Hides what is typed, for a key. */
  type?: 'text' | 'password';
  compact?: boolean;
  title?: string;
}

/** Labelled text input with an optional hint, replaced by the error when there is one. */
export function TextField({
  theme,
  label,
  value,
  onChange,
  placeholder,
  hint,
  error,
  multiline = false,
  type = 'text',
  compact = false,
  title,
}: TextFieldProps) {
  const { input, mutedText } = getAdminStyles(theme);
  const id = useId();
  const message = error ?? hint;
  const fieldProps = {
    id,
    value,
    placeholder,
    title,
    'aria-invalid': error ? true : undefined,
    'aria-describedby': message ? `${id}-message` : undefined,
    onChange: (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) =>
      onChange(e.target.value),
    className: `w-full rounded-[9px] border ${compact ? 'px-2.5 text-[12.5px]' : 'px-3 text-[13px]'} focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${
      multiline ? (compact ? 'py-1.5' : 'py-2.5') : compact ? 'h-[32px]' : 'h-[38px]'
    } ${theme === 'dark' ? '[color-scheme:dark]' : ''} ${input}`,
  };
  return (
    <div className="min-w-0">
      <label
        htmlFor={id}
        className={`mb-1 block font-semibold ${compact ? 'truncate text-[11.5px]' : 'text-[12px]'}`}
      >
        {label}
      </label>
      {multiline ? <textarea rows={4} {...fieldProps} /> : (
        // "new-password": a browser must not fill in the admin's own password here.
        <input
          type={type}
          autoComplete={type === 'password' ? 'new-password' : undefined}
          {...fieldProps}
        />
      )}
      {message && (
        <p
          id={`${id}-message`}
          role={error ? 'alert' : undefined}
          className={`mt-1 text-[11.5px] ${
            error ? (theme === 'light' ? 'text-[#DC2626]' : 'text-[#F87171]') : mutedText
          }`}
        >
          {message}
        </p>
      )}
    </div>
  );
}
