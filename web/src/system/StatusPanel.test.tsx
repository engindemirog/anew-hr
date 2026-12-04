import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { degraded, healthy, server, statusFails, statusReturns } from '../test/server';
import { renderApp } from '../test/renderApp';
import { SYSTEM_STATUS_URL } from './useSystemStatus';

describe('StatusPanel (spec 0001, AC-3)', () => {
  it('shows the loading state while asking', async () => {
    renderApp();
    expect(screen.getByRole('status')).toHaveTextContent('Checking system status…');
    await screen.findByText('All systems running');
  });

  it('shows the healthy state with version and reachable database', async () => {
    server.use(statusReturns(healthy));
    renderApp();
    expect(await screen.findByText('All systems running')).toBeInTheDocument();
    expect(screen.getByText('Version 0.1.0')).toBeInTheDocument();
    expect(screen.getByText('Database reachable')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Try again' })).not.toBeInTheDocument();
  });

  it('shows the degraded state when the database is unreachable', async () => {
    server.use(statusReturns(degraded));
    renderApp();
    expect(await screen.findByText('Running with problems')).toBeInTheDocument();
    expect(screen.getByText('Database unreachable')).toBeInTheDocument();
  });

  it('shows the error state when the backend cannot be reached', async () => {
    server.use(statusFails());
    renderApp();
    expect(await screen.findByText('The system could not be reached.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });

  it('shows the error state on a non-success response', async () => {
    server.use(http.get(SYSTEM_STATUS_URL, () => new HttpResponse(null, { status: 502 })));
    renderApp();
    expect(await screen.findByText('The system could not be reached.')).toBeInTheDocument();
  });

  it('asks again on retry and shows the new answer', async () => {
    server.use(statusFails());
    renderApp();
    await screen.findByText('The system could not be reached.');

    server.use(statusReturns(healthy));
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('All systems running')).toBeInTheDocument();
  });
});
