import React, { useState } from 'react';
import { Loader2 } from 'lucide-react';
import { isUsername, passwordStrength } from '../lib/password';
import { PasswordField } from './PasswordField';
import { TextField } from './TextField';

export interface NewPasswordValues {
  fullName: string;
  username: string;
  currentPassword: string;
  password: string;
}

interface NewPasswordFormProps {
  askFullName?: boolean;
  askUsername?: boolean;
  askCurrentPassword?: boolean;
  submitLabel: string;
  /** Saves the password. Throws an Error with a message to show to the user. */
  onSubmit: (values: NewPasswordValues) => Promise<void>;
  /** Shows a second button, for leaving without a password. */
  cancelLabel?: string;
  onCancel?: () => void;
}

/** Choosing a password: to sign up, after forgetting it, and for a user who signed up with Google. */
export function NewPasswordForm({
  askFullName = false,
  askUsername = false,
  askCurrentPassword = false,
  submitLabel,
  onSubmit,
  cancelLabel,
  onCancel,
}: NewPasswordFormProps) {
  const [values, setValues] = useState<NewPasswordValues>({
    fullName: '',
    username: '',
    currentPassword: '',
    password: '',
  });
  const [error, setError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const change = (field: keyof NewPasswordValues) => (value: string) =>
    setValues((prev) => ({ ...prev, [field]: value }));

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (askFullName && !values.fullName.trim()) return setError('Enter your full name.');
    if (askUsername && !isUsername(values.username)) {
      return setError('Use 3 to 30 letters, numbers, dots or underscores for the username.');
    }
    const { missing } = passwordStrength(values.password);
    if (missing.length > 0) return setError(`The password still needs ${missing.join(', ')}.`);

    setError(null);
    setIsSaving(true);
    try {
      await onSubmit(values);
    } catch (reason) {
      setError((reason as Error).message);
      setIsSaving(false);
    }
  };

  return (
    // Our own messages replace the browser's, which differ from browser to browser.
    <form noValidate onSubmit={handleSubmit} className="flex flex-col gap-4">
      {askFullName && (
        <TextField
          id="new-full-name"
          label="Full name"
          autoComplete="name"
          maxLength={200}
          value={values.fullName}
          onChange={change('fullName')}
        />
      )}
      {askUsername && (
        <TextField
          id="new-username"
          label="Username"
          hint="You can sign in with this or with your email."
          autoComplete="username"
          autoCapitalize="none"
          spellCheck={false}
          maxLength={30}
          value={values.username}
          onChange={change('username')}
        />
      )}
      {askCurrentPassword && (
        <PasswordField
          id="current-password"
          label="Current password"
          value={values.currentPassword}
          onChange={change('currentPassword')}
        />
      )}
      <PasswordField
        id="new-password"
        label={askCurrentPassword ? 'New password' : 'Password'}
        value={values.password}
        onChange={change('password')}
        showStrength
      />

      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#DC2626]">
          {error}
        </p>
      )}

      <div className="flex gap-2">
        {onCancel && (
          <button
            type="button"
            onClick={onCancel}
            className="h-[44px] flex-1 cursor-pointer rounded-[9px] border border-[#D8DCE6] text-[14px] font-semibold text-[#555C6E] hover:bg-[#F3F4F8] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:outline-none"
          >
            {cancelLabel}
          </button>
        )}
        <button
          type="submit"
          disabled={isSaving}
          className="inline-flex h-[44px] flex-1 cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#2563EB] text-[14px] font-semibold text-white transition-colors hover:bg-[#1D4ED8] focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 focus-visible:outline-none disabled:cursor-default disabled:opacity-70"
        >
          {isSaving && <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />}
          {submitLabel}
        </button>
      </div>
    </form>
  );
}
