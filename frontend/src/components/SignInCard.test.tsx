import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { SignInCard } from './SignInCard';

const config = vi.hoisted(() => ({ google: true, apple: true }));
const openApple = vi.hoisted(() => vi.fn());

vi.mock('../auth/google', () => ({
  get isGoogleConfigured() {
    return config.google;
  },
  // Google's script draws its own button into the container.
  renderGoogleButton: vi.fn(async (container: HTMLElement) => {
    container.innerHTML = '<button>Continue with Google</button>';
  }),
}));
vi.mock('../auth/apple', () => ({
  get isAppleConfigured() {
    return config.apple;
  },
  signInWithApple: openApple,
}));

describe('SignInCard', () => {
  beforeEach(() => {
    config.google = true;
    config.apple = true;
    openApple.mockReset();
  });

  it("leaves Google's button visible, because Google ignores clicks on a hidden one", () => {
    render(<SignInCard onSignedIn={vi.fn()} />);

    const button = screen.getByRole('button', { name: 'Continue with Google' });
    for (let el: HTMLElement | null = button; el; el = el.parentElement)
      expect(el.className).not.toMatch(/opacity-0|invisible/);
  });

  it('says that Google is not set up without a client id', () => {
    config.google = false;
    render(<SignInCard onSignedIn={vi.fn()} />);

    expect(screen.getByRole('alert')).toHaveTextContent('Google sign-in is not set up yet.');
  });

  it('switches the Apple button off and says why without a Services ID', () => {
    config.apple = false;
    render(<SignInCard onSignedIn={vi.fn()} />);

    expect(screen.getByRole('button', { name: 'Continue with Apple' })).toBeDisabled();
    expect(screen.getByText('Apple sign-in is not set up yet.')).toBeInTheDocument();
  });

  it('can try Apple again after its window was closed', async () => {
    openApple.mockRejectedValue({ error: 'popup_closed_by_user' });
    render(<SignInCard onSignedIn={vi.fn()} />);
    fireEvent.click(screen.getByRole('button', { name: 'Continue with Apple' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Apple sign-in did not finish.');
    expect(screen.getByRole('button', { name: 'Continue with Apple' })).toBeEnabled();
  });
});
