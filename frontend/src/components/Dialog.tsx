import React, { useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';

interface DialogProps {
  /** Id of the heading that names the dialog. */
  labelledBy: string;
  onClose: () => void;
  /**
   * Whether Escape or a click outside closes the dialog. Turn off for forms: it would lose the
   * user's edits, and the form's own menus use Escape.
   */
  dismissible?: boolean;
  /** Width and padding classes. */
  className?: string;
  children: React.ReactNode;
}

const FOCUSABLE = 'button:not(:disabled), input:not(.hidden), select, textarea, a[href]';

/** Modal dialog. Takes focus, keeps Tab inside, and gives focus back when it closes. */
export function Dialog({
  labelledBy,
  onClose,
  dismissible = true,
  className = 'max-w-[500px] p-6',
  children,
}: DialogProps) {
  const dialogRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const opener = document.activeElement as HTMLElement | null;
    dialogRef.current?.querySelector<HTMLElement>(FOCUSABLE)?.focus();
    return () => opener?.focus();
  }, []);

  useEffect(() => {
    const handleKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && dismissible) onClose();
      if (e.key !== 'Tab') return;

      const fields = dialogRef.current?.querySelectorAll<HTMLElement>(FOCUSABLE);
      if (!fields?.length) return;
      const first = fields[0];
      const last = fields[fields.length - 1];
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first.focus();
      }
    };
    document.addEventListener('keydown', handleKey);
    return () => document.removeEventListener('keydown', handleKey);
  }, [dismissible, onClose]);

  // Placed directly in <body>, so it covers the whole page wherever it is opened from.
  return createPortal(
    <div
      className="fixed inset-0 z-40 flex items-center justify-center bg-black/60 p-4 backdrop-blur-sm"
      onMouseDown={(e) => {
        if (dismissible && e.target === e.currentTarget) onClose();
      }}
    >
      <div
        ref={dialogRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={labelledBy}
        className={`max-h-full w-full overflow-y-auto rounded-[18px] bg-white text-[#14171F] shadow-2xl ${className}`}
      >
        {children}
      </div>
    </div>,
    document.body
  );
}
