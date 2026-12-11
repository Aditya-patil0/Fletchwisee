import { useEffect } from 'react';
import { X } from 'lucide-react';
import { AnimatePresence, motion } from 'motion/react';

export type LegalModalType = 'terms' | 'privacy' | null;

interface LegalModalProps {
  type: LegalModalType;
  onClose: () => void;
}

export function LegalModal({ type, onClose }: LegalModalProps) {
  useEffect(() => {
    if (!type) return;
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [type, onClose]);

  const isTerms = type === 'terms';

  return (
    <AnimatePresence>
      {type && (
        <motion.div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/65 p-4 backdrop-blur-xs"
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={{ duration: 0.16 }}
          onClick={onClose}
          role="dialog"
          aria-modal="true"
          aria-labelledby="legal-modal-title"
        >
          <motion.div
            className="w-full max-w-md rounded-2xl border border-white/10 bg-[#1B122C] p-6 text-left text-white shadow-2xl"
            initial={{ opacity: 0, scale: 0.97, y: 8 }}
            animate={{ opacity: 1, scale: 1, y: 0 }}
            exit={{ opacity: 0, scale: 0.97, y: 6 }}
            transition={{ duration: 0.18, ease: [0.16, 1, 0.3, 1] }}
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between gap-4 border-b border-white/10 pb-4">
              <h2 id="legal-modal-title" className="text-base font-semibold tracking-tight text-white">
                {isTerms ? 'Terms of Service' : 'Privacy Policy'}
              </h2>
              <button
                type="button"
                onClick={onClose}
                className="flex h-8 w-8 items-center justify-center rounded-lg text-[#9D95B3] transition-colors hover:bg-white/10 hover:text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
                aria-label="Close modal"
              >
                <X className="h-4 w-4" />
              </button>
            </div>

            <div className="mt-4 space-y-3 text-sm leading-relaxed text-[#B6AFC9]">
              {isTerms ? (
                <>
                  <p>
                    Fletchwise delivers curated, newly opened job roles matched to your profile
                    preferences via email and WhatsApp alerts.
                  </p>
                  <p>
                    By signing in, you confirm your account details are accurate and
                    agree to receive role alerts that you can pause or customize at any time.
                  </p>
                </>
              ) : (
                <>
                  <p>
                    We use your Google sign-in or your password only to sign you in. We store passwords
                    in a protected form that nobody can read back. We never post anything on your behalf.
                  </p>
                  <p>
                    Your matching preferences and alert channels are used solely to filter and
                    deliver relevant openings directly to you.
                  </p>
                </>
              )}
            </div>

            <div className="mt-6 flex justify-end">
              <button
                type="button"
                onClick={onClose}
                className="rounded-lg bg-[#7C5CFF] px-4 py-2 text-xs font-semibold text-white transition-colors hover:bg-[#6D4BF2] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] focus-visible:ring-offset-2 focus-visible:ring-offset-[#1B122C]"
              >
                Got it
              </button>
            </div>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
