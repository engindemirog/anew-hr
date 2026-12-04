import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { SETUP_URL } from '../auth/AuthProvider';
import { problem, setupRequired } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function fillSetup(user: ReturnType<typeof userEvent.setup>, labels = { org: 'Organization name', name: 'Your name', email: 'E-mail address', password: 'Password' }) {
  await user.type(screen.getByLabelText(labels.org), 'Acme');
  await user.type(screen.getByLabelText(labels.name), 'Ada Admin');
  await user.type(screen.getByLabelText(labels.email), 'ada@acme.test');
  await user.type(screen.getByLabelText(labels.password), 'correct horse battery');
}

describe('Setup screen (spec 0002, AC-1, AC-3, AC-10)', () => {
  it('sets up the organization and lands on Sign in with a confirmation', async () => {
    let sent: unknown;
    server.use(
      setupRequired(true),
      http.post(SETUP_URL, async ({ request }) => {
        sent = await request.json();
        server.use(setupRequired(false));
        return new HttpResponse(null, { status: 204 });
      }),
    );
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Set up your organization' });

    await fillSetup(user);
    await user.click(screen.getByRole('button', { name: 'Set up' }));

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.getByText('Your organization is ready. Sign in to continue.')).toBeInTheDocument();
    expect(sent).toEqual({ organizationName: 'Acme', fullName: 'Ada Admin', email: 'ada@acme.test', password: 'correct horse battery' });
  });

  it('shows each refusal on its field, ties it to the field and moves focus to the first one', async () => {
    server.use(
      setupRequired(true),
      http.post(SETUP_URL, () =>
        problem(400, 'validation', { organizationName: ['validation.too-long'], email: ['validation.email'], password: ['validation.password-length'] }),
      ),
    );
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Set up your organization' });

    await fillSetup(user);
    await user.click(screen.getByRole('button', { name: 'Set up' }));

    const organization = screen.getByLabelText('Organization name');
    await waitFor(() => expect(organization).toHaveFocus());
    expect(organization).toHaveAttribute('aria-invalid', 'true');
    expect(organization).toHaveAccessibleDescription('This is too long: at most 100 characters.');
    expect(screen.getByLabelText('E-mail address')).toHaveAccessibleDescription('Enter a valid e-mail address.');
    expect(screen.getByLabelText('Password')).toHaveAccessibleDescription('12 to 128 characters. The password must be 12 to 128 characters long.');
    expect(screen.getByLabelText('Your name')).not.toHaveAttribute('aria-invalid');
  });

  it('shows the submitting state while the setup runs', async () => {
    server.use(
      setupRequired(true),
      http.post(SETUP_URL, async () => {
        await delay('infinite');
        return new HttpResponse(null, { status: 204 });
      }),
    );
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Set up your organization' });

    await fillSetup(user);
    await user.click(screen.getByRole('button', { name: 'Set up' }));

    expect(await screen.findByRole('button', { name: 'Setting up…' })).toBeDisabled();
  });

  it('announces a server error and lets the person try again', async () => {
    server.use(setupRequired(true), http.post(SETUP_URL, () => HttpResponse.error()));
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Set up your organization' });

    await fillSetup(user);
    await user.click(screen.getByRole('button', { name: 'Set up' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Setup could not be completed. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.getByRole('button', { name: 'Set up' })).toBeEnabled();
  });

  it('works in Turkish from the keyboard alone', async () => {
    server.use(setupRequired(true), http.post(SETUP_URL, () => problem(400, 'validation', { fullName: ['validation.required'] })));
    const { i18n } = renderApp();
    await i18n.changeLanguage('tr');
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Kurumunuzu kurun' });

    screen.getByLabelText('Kurum adı').focus();
    await user.keyboard('Acme');
    await user.tab();
    await user.tab();
    await user.keyboard('ada@acme.test');
    await user.tab();
    await user.keyboard('correct horse battery{Enter}');

    const name = screen.getByLabelText('Adınız');
    await waitFor(() => expect(name).toHaveFocus());
    expect(name).toHaveAccessibleDescription('Bu alan zorunludur.');
  });
});
