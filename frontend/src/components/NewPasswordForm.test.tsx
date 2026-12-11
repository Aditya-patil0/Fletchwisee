import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { NewPasswordForm } from './NewPasswordForm';

const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } });

describe('NewPasswordForm', () => {
  it.each([
    ['a', 1, 'Weak'],
    ['abcdefgh', 2, 'Weak'],
    ['Abcdefgh', 3, 'Fair'],
    ['Abcdefg1', 4, 'Good'],
    ['Abcdef1!', 5, 'Strong'],
  ])('shows how strong %s is', (password, bars, label) => {
    const { container } = render(<NewPasswordForm submitLabel="Save" onSubmit={vi.fn()} />);
    type('Password', password);
    expect(container.querySelectorAll('[data-filled="true"]')).toHaveLength(bars);
    expect(screen.getByRole('status')).toHaveTextContent(new RegExp(`^${label}`));
  });

  it('shows and hides the password', () => {
    render(<NewPasswordForm submitLabel="Save" onSubmit={vi.fn()} />);
    expect(screen.getByLabelText('Password')).toHaveAttribute('type', 'password');
    fireEvent.click(screen.getByRole('button', { name: 'Show password' }));
    expect(screen.getByLabelText('Password')).toHaveAttribute('type', 'text');
    fireEvent.click(screen.getByRole('button', { name: 'Hide password' }));
    expect(screen.getByLabelText('Password')).toHaveAttribute('type', 'password');
  });

  it('saves only a strong password and a valid username, and shows errors from the API', async () => {
    const onSubmit = vi.fn().mockRejectedValueOnce(new Error('This username is already taken.'));
    render(<NewPasswordForm askUsername submitLabel="Save" onSubmit={onSubmit} />);
    const save = screen.getByRole('button', { name: 'Save' });

    type('Username', 'a b');
    type('Password', 'Abcdef1!');
    fireEvent.click(save);
    expect(screen.getByRole('alert')).toHaveTextContent('3 to 30 letters');

    type('Username', 'asha.rao');
    type('Password', 'Abcdefg1');
    fireEvent.click(save);
    expect(screen.getByRole('alert')).toHaveTextContent('The password still needs a symbol.');
    expect(onSubmit).not.toHaveBeenCalled();

    type('Password', 'Abcdef1!');
    fireEvent.click(save);
    expect(await screen.findByText('This username is already taken.')).toBeInTheDocument();
    expect(save).toBeEnabled();
  });
});
