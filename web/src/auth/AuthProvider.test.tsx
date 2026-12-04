import { screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { USERS_URL } from '../pages/UsersPage';
import { ada, meReturns, problem, sessionEnded, usersReturn } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { SESSION_URL } from './apiClient';

describe('session (spec 0002, AC-6)', () => {
  it('stays signed in across a reload by continuing the session once', async () => {
    let exchanges = 0;
    server.use(
      http.post(SESSION_URL, () => HttpResponse.json({ accessToken: `access-${++exchanges}` })),
      meReturns(ada),
    );
    renderApp();

    expect(await screen.findByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();
    expect(exchanges).toBe(1);
  });

  it('continues the session past an expired access token and repeats the request', async () => {
    let exchanges = 0;
    let usersCalls = 0;
    server.use(
      http.post(SESSION_URL, () => HttpResponse.json({ accessToken: `access-${++exchanges}` })),
      meReturns(ada),
      http.get(USERS_URL, ({ request }) => {
        usersCalls++;
        return request.headers.get('Authorization') === 'Bearer access-1'
          ? problem(401, 'auth.session-required')
          : HttpResponse.json({ users: [{ id: '1', fullName: 'Ada Admin', email: 'ada@acme.test', role: 'Admin' }] });
      }),
    );
    renderApp(undefined, { route: '/users' });

    expect(await screen.findByRole('table', { name: 'Users of Acme' })).toBeInTheDocument();
    expect(exchanges).toBe(2);
    expect(usersCalls).toBe(2);
  });

  it('returns to Sign in with the session-ended message when the session is over', async () => {
    server.use(
      http.post(SESSION_URL, () => HttpResponse.json({ accessToken: 'access-1' }), { once: true }),
      meReturns(ada),
      http.get(USERS_URL, () => problem(401, 'auth.session-required')),
    );
    renderApp(undefined, { route: '/users' });
    server.use(sessionEnded());

    expect(await screen.findByText('Your session has ended. Please sign in again.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    server.use(usersReturn([]));
  });

  it('returns to Sign in when a call finds the session ended on the server', async () => {
    // Review round 1, M-3: an access token is refused once its session has ended.
    server.use(
      http.post(SESSION_URL, () => HttpResponse.json({ accessToken: 'access-1' }), { once: true }),
      meReturns(ada),
      http.get(USERS_URL, () => problem(401, 'auth.session-ended')),
    );
    renderApp(undefined, { route: '/users' });

    expect(await screen.findByText('Your session has ended. Please sign in again.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
  });
});
