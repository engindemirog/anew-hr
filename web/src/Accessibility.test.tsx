import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { renderApp } from './test/renderApp';
import { healthy, server, statusFails, statusReturns } from './test/server';

describe('accessibility (spec 0001, AC-6)', () => {
  it('operates the language switch from the keyboard', async () => {
    renderApp();
    await screen.findByText('All systems running');
    const user = userEvent.setup();

    await user.tab();
    expect(screen.getByRole('button', { name: 'English' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('button', { name: 'Türkçe' })).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(await screen.findByText('Tüm sistemler çalışıyor')).toBeInTheDocument();
    await user.keyboard('{Shift>}{Tab}{/Shift}');
    expect(screen.getByRole('button', { name: 'English' })).toHaveFocus();
    await user.keyboard(' ');
    expect(await screen.findByText('All systems running')).toBeInTheDocument();
  });

  it('operates the retry action from the keyboard', async () => {
    server.use(statusFails());
    renderApp();
    await screen.findByText('The system could not be reached.');
    server.use(statusReturns(healthy));
    const user = userEvent.setup();

    await user.tab();
    await user.tab();
    await user.tab();
    expect(screen.getByRole('button', { name: 'Try again' })).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(await screen.findByText('All systems running')).toBeInTheDocument();
  });

  it('gives the controls accessible names and announces the status in a live region', async () => {
    renderApp();
    expect(screen.getByRole('group', { name: 'Language' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'English' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'Türkçe' })).toHaveAttribute('aria-pressed', 'false');
    const live = screen.getByRole('status');
    expect(live).toHaveAttribute('aria-live', 'polite');
    expect(screen.getByRole('region', { name: 'System status' })).toContainElement(live);
    await screen.findByText('All systems running');
  });
});
