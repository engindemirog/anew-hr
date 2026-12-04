import { screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { setupRequired } from './test/handlers';
import { renderApp } from './test/renderApp';
import { server } from './test/server';

describe('start-up (spec 0002, AC-1 and AC-2)', () => {
  it('opens on Sign in once a tenant exists, wherever the visit starts', async () => {
    renderApp(undefined, { route: '/setup' });
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Set up your organization' })).not.toBeInTheDocument();
  });

  it('opens on Setup on a fresh installation', async () => {
    server.use(setupRequired(true));
    renderApp(undefined, { route: '/users' });
    expect(await screen.findByRole('heading', { name: 'Set up your organization' })).toBeInTheDocument();
  });
});
