import { AnimatePresence, motion } from 'motion/react';
import { CheckCircle2, X } from 'lucide-react';

interface ToastProps {
  /** Text to show, or null to hide the toast. */
  message: string | null;
  onDismiss: () => void;
}

/** Short status message in the corner of the screen. */
export function Toast({ message, onDismiss }: ToastProps) {
  return (
    <AnimatePresence>
      {message && (
        <motion.div
          initial={{ opacity: 0, y: 12, scale: 0.98 }}
          animate={{ opacity: 1, y: 0, scale: 1 }}
          exit={{ opacity: 0, y: 8, scale: 0.98 }}
          transition={{ duration: 0.16, ease: [0.16, 1, 0.3, 1] }}
          role="status"
          aria-live="polite"
          className="pointer-events-none fixed bottom-4 right-4 left-4 z-50 flex items-center gap-2.5 rounded-xl border border-white/12 bg-[#1D1230]/95 px-4 py-3 text-[13px] text-[#EAE5F5] shadow-2xl backdrop-blur-md sm:bottom-5 sm:right-5 sm:left-auto sm:max-w-sm"
        >
          <CheckCircle2 className="h-4 w-4 shrink-0 text-[#8B6BFF]" aria-hidden="true" />
          <span className="flex-1 leading-snug">{message}</span>
          <button
            type="button"
            onClick={onDismiss}
            aria-label="Dismiss notification"
            className="pointer-events-auto ml-1 flex h-6 w-6 shrink-0 cursor-pointer items-center justify-center rounded-md text-[#9D95B3] transition-colors hover:bg-white/10 hover:text-white"
          >
            <X className="h-3.5 w-3.5" />
          </button>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
