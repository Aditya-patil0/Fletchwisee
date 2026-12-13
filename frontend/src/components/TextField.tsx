import React from 'react';

interface TextFieldProps extends Omit<React.ComponentProps<'input'>, 'onChange'> {
  id: string;
  label: string;
  hint?: string;
  onChange: (value: string) => void;
  /** Placed inside the box, at the right. */
  action?: React.ReactNode;
}

/** A labelled text box for the white cards and dialogs. */
export function TextField({ id, label, hint, onChange, action, ...input }: TextFieldProps) {
  return (
    <div>
      <label htmlFor={id} className="mb-1.5 block text-[13px] font-semibold text-[#1B1F2A]">
        {label}
      </label>
      <div className="relative">
        <input
          id={id}
          aria-describedby={hint ? `${id}-hint` : undefined}
          onChange={(e) => onChange(e.target.value)}
          className={`h-[44px] w-full rounded-[9px] border border-[#D8DCE6] bg-white pl-3.5 text-[14px] text-[#14171F] transition-all placeholder:text-[#989EAC] hover:border-[#BFC6D4] focus:border-[#5B45F5] focus:ring-2 focus:ring-[#5B45F5]/15 focus:outline-none ${
            action ? 'pr-12' : 'pr-3.5'
          }`}
          {...input}
        />
        {action}
      </div>
      {hint && (
        <p id={`${id}-hint`} className="mt-1.5 text-[12px] text-[#606573]">
          {hint}
        </p>
      )}
    </div>
  );
}
