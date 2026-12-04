import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { sessionEnded, setupRequired, signInFails } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

const follows = (later: Element, earlier: Element) => Boolean(earlier.compareDocumentPosition(later) & Node.DOCUMENT_POSITION_FOLLOWING);

describe('Setup and Sign in layout (spec 0003, AC-5, AC-6)', () => {
  it('shows Sign in in the centred card: mark, language switch, status, then the form', async () => {
    renderApp();
    await screen.findByText('All systems running');
    await screen.findByRole('heading', { name: 'Sign in' });
    const card = document.querySelector('.auth-card');
    expect(card).not.toBeNull();

    const mark = within(card as HTMLElement).getByRole('heading', { level: 1, name: 'ANEW HR' });
    expect(mark.querySelector('[aria-hidden="true"] .brand-mark-accent')).toHaveTextContent('HR');
    const languages = within(card as HTMLElement).getByRole('group', { name: 'Language' });
    const status = within(card as HTMLElement).getByRole('region', { name: 'System status' });
    const main = within(card as HTMLElement).getByRole('main');
    expect(within(main).getByRole('heading', { name: 'Sign in' })).toBeInTheDocument();

    expect(follows(languages, mark)).toBe(true);
    expect(follows(status, languages)).toBe(true);
    expect(follows(main, status)).toBe(true);
  });

  it('labels every field and makes the action the full-width primary button', async () => {
    renderApp();
    await screen.findByRole('heading', { name: 'Sign in' });
    expect(screen.getByLabelText('E-mail address')).toHaveAttribute('type', 'email');
    expect(screen.getByLabelText('Password')).toHaveAttribute('type', 'password');
    expect(screen.getByRole('button', { name: 'Sign in' })).toHaveClass('button-primary');
  });

  it('shows Setup in the same card', async () => {
    server.use(setupRequired(true));
    renderApp();
    const heading = await screen.findByRole('heading', { name: 'Set up your organization' });
    expect(heading.closest('.auth-card')).not.toBeNull();
    expect(screen.getByRole('button', { name: 'Set up' })).toHaveClass('button-primary');
  });

  it('shows a refused sign-in as an error panel and a notice as a tinted panel', async () => {
    server.use(signInFails(401, 'auth.invalid-credentials'));
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Sign in' });
    await user.type(screen.getByLabelText('E-mail address'), 'ada@acme.test');
    await user.type(screen.getByLabelText('Password'), 'wrong password');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(await screen.findByRole('alert')).toHaveClass('form-message', 'form-message-error');
  });

  it('shows the session-ended notice as a tinted panel', async () => {
    server.use(sessionEnded());
    renderApp();
    expect(await screen.findByText('Your session has ended. Please sign in again.')).toHaveClass('form-message', 'form-message-info');
  });

  it('marks the selected language for the stylesheet and keeps the system status as a strip', async () => {
    renderApp();
    await screen.findByText('All systems running');
    expect(screen.getByRole('button', { name: 'English' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('region', { name: 'System status' })).toHaveClass('status-strip');
    expect(screen.getByText('All systems running')).toHaveClass('status-badge', 'status-badge-healthy');
  });
});
