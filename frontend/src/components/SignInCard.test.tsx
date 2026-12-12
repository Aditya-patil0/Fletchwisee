import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { SignInCard } from './SignInCard';

// No client id: Google's script is never loaded, so it draws no button.
vi.mock('../auth/google', () => ({
  isGoogleConfigured: false,
  renderGoogleButton: vi.fn(),
}));

describe('SignInCard without a Google client id', () => {
  it('shows where the Google button goes, switched off, and says why', () => {
    render(<SignInCard onSignedIn={vi.fn()} onUseSampleUser={vi.fn()} />);

    expect(screen.getByRole('button', { name: 'Sign in with Google' })).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('Google sign-in is not set up yet.');
  });
});
