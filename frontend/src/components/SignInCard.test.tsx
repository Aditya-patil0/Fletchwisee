import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { SignInCard } from './SignInCard';

// No client id: Google's script is never loaded, so it draws no button.
vi.mock('../auth/google', () => ({
  isGoogleConfigured: false,
  renderGoogleButton: vi.fn(),
}));

describe('SignInCard provider buttons', () => {
  it('shows Apple and no Google button when Google is not configured', () => {
    render(<SignInCard onSignedIn={vi.fn()} />);

    expect(screen.getByRole('button', { name: 'Sign up with Apple' })).toBeEnabled();
    expect(screen.queryByText('Sign up with Google')).not.toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Google sign-in is not set up yet.');
  });
});
