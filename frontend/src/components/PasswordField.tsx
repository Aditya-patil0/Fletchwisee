import { useState } from 'react';
import { Eye, EyeOff } from 'lucide-react';
import { MAX_PASSWORD_LENGTH, passwordStrength, RULE_COUNT } from '../lib/password';
import { TextField } from './TextField';

interface PasswordFieldProps {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  /** For choosing a new password: shows the strength bar and what is missing. */
  showStrength?: boolean;
}

// Bar and text colour for each number of rules met. The text is dark enough to read on white.
const COLORS = [
  { bar: '', text: '' },
  { bar: 'bg-[#EF4444]', text: 'text-[#DC2626]' },
  { bar: 'bg-[#EF4444]', text: 'text-[#DC2626]' },
  { bar: 'bg-[#F59E0B]', text: 'text-[#B45309]' },
  { bar: 'bg-[#84CC16]', text: 'text-[#4D7C0F]' },
  { bar: 'bg-[#22C55E]', text: 'text-[#15803D]' },
];

/** A password box with a show/hide button, and a five-part strength bar for new passwords. */
export function PasswordField({ id, label, value, onChange, showStrength = false }: PasswordFieldProps) {
  const [isVisible, setIsVisible] = useState(false);
  const strength = passwordStrength(value);
  const colors = COLORS[strength.met];

  return (
    <div>
      <TextField
        id={id}
        label={label}
        type={isVisible ? 'text' : 'password'}
        autoComplete={showStrength ? 'new-password' : 'current-password'}
        autoCapitalize="none"
        spellCheck={false}
        maxLength={MAX_PASSWORD_LENGTH}
        required
        value={value}
        onChange={onChange}
        action={
          <button
            type="button"
            onClick={() => setIsVisible(!isVisible)}
            aria-label={isVisible ? 'Hide password' : 'Show password'}
            className="absolute inset-y-0 right-0 flex w-11 cursor-pointer items-center justify-center rounded-r-[9px] text-[#6B7284] hover:text-[#14171F] focus-visible:ring-2 focus-visible:ring-[#5B45F5] focus-visible:outline-none focus-visible:ring-inset"
          >
            {/* The icon shows the state, as the button's name says what a click does. */}
            {isVisible ? <EyeOff className="h-[17px] w-[17px]" /> : <Eye className="h-[17px] w-[17px]" />}
          </button>
        }
      />
      {showStrength && (
        <>
          <div aria-hidden="true" className="mt-2.5 flex gap-1.5">
            {Array.from({ length: RULE_COUNT }, (_, i) => (
              <span
                key={i}
                data-filled={i < strength.met}
                className={`h-1 flex-1 rounded-full transition-colors duration-150 ${
                  i < strength.met ? colors.bar : 'bg-[#E1E5EE]'
                }`}
              />
            ))}
          </div>
          <p role="status" className="mt-1.5 min-h-[18px] text-[12px] text-[#606573]">
            {value === '' ? (
              'Use 8 or more characters, with upper and lower case, a number and a symbol.'
            ) : (
              <>
                <span className={`font-semibold ${colors.text}`}>{strength.label}</span>
                {strength.missing.length > 0 && <>. Add {strength.missing.join(', ')}.</>}
              </>
            )}
          </p>
        </>
      )}
    </div>
  );
}
