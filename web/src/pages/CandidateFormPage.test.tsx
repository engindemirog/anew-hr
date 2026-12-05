import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ada, candidateOrganization, hilal, meReturns, mert, problem, sam, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import en from '../i18n/locales/en.json';
import tr from '../i18n/locales/tr.json';
import { CANDIDATES_URL, shiftDate, utcToday } from './candidateApi';

/** The hint's example number, its spaces no-break, so it never wraps inside the number. */
const EXAMPLE_PHONE = '+90 532 123 45 67';

function openForm(user = sena) {
  const organization = candidateOrganization();
  server.use(sessionContinues(), meReturns(user), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/candidates/new' });
  return { ...rendered, organization, user: userEvent.setup() };
}

const form = () => screen.getByRole('heading', { name: 'New candidate', level: 2 }).closest('section') as HTMLElement;

describe('New candidate (spec 0010, AC-1, AC-3, AC-10)', () => {
  // The fixtures' dates (consent 2026-11-20, retention 2027-12-05) are fixed, so the clock is pinned to their
  // day and the suite reads the same in any year (review round 1, Low-3). Only Date is faked; timers stay real.
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('records a candidate with every field and shows their record', async () => {
    const { organization, user } = openForm();
    const today = utcToday();

    await user.type(await screen.findByLabelText('Full name'), '  Zeynep Demir ');
    await user.type(screen.getByLabelText('E-mail'), 'zeynep@example.test');
    await user.type(screen.getByLabelText('Phone'), '+90 532 000 11 22');
    await user.selectOptions(screen.getByLabelText('Source'), 'Job board');
    expect(screen.queryByLabelText('Date consent was given')).not.toBeInTheDocument();
    await user.click(screen.getByRole('radio', { name: 'Given' }));
    const consentDate = screen.getByLabelText('Date consent was given');
    expect(consentDate).toHaveAttribute('type', 'date');
    expect(consentDate).toHaveAttribute('max', today);
    expect(consentDate).toHaveAttribute('min', shiftDate(today, { years: -2 }));
    fireEvent.change(consentDate, { target: { value: today } });
    await user.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('heading', { name: 'Zeynep Demir — A-0002', level: 2 })).toBeInTheDocument();
    expect(organization.requests).toEqual([
      {
        method: 'POST',
        path: CANDIDATES_URL,
        body: { fullName: '  Zeynep Demir ', email: 'zeynep@example.test', phone: '+90 532 000 11 22', source: 'JobBoard', consentStatus: 'Given', consentDate: today, retentionEndsOn: shiftDate(today, { years: 1 }) },
      },
    ]);
  });

  it('prefills the retention end one year from today, a native date field with its bounds and format stated', async () => {
    openForm();
    const today = utcToday();

    const retention = await screen.findByLabelText('Retention end');
    expect(retention).toHaveAttribute('type', 'date');
    expect(retention).toHaveValue(shiftDate(today, { years: 1 }));
    expect(retention).toHaveAttribute('min', shiftDate(today, { days: 1 }));
    expect(retention).toHaveAttribute('max', shiftDate(today, { years: 2 }));
    expect(retention).toHaveAccessibleDescription(
      'A date (day, month, year) until which their data may be kept: after today, at most two years ahead. One year from today is filled in.',
    );
    expect(screen.getByRole('group', { name: 'Consent to keep their data (KVKK)' })).toBeInTheDocument();
    expect(screen.getByLabelText('Phone')).toHaveAccessibleDescription(
      `Give an e-mail, a phone, or both. 7 to 20 characters: digits, spaces and + - ( ). For example: ${EXAMPLE_PHONE}.`,
    );
  });

  it.each([
    ['en', en.candidateForm.phoneHint],
    ['tr', tr.candidateForm.phoneHint],
  ])('keeps the example phone number in the %s hint on one line (VERIFY round 1, Info-2)', (_, hint) => {
    expect(hint).toContain(EXAMPLE_PHONE);
    expect(hint).not.toContain('+90 532');
  });

  it('sends Not given without a date, even one typed under Given before', async () => {
    const { organization, user } = openForm();

    await user.type(await screen.findByLabelText('Full name'), 'Bora Kaya');
    await user.type(screen.getByLabelText('Phone'), '5551234567');
    await user.selectOptions(screen.getByLabelText('Source'), 'Other');
    await user.click(screen.getByRole('radio', { name: 'Given' }));
    fireEvent.change(screen.getByLabelText('Date consent was given'), { target: { value: utcToday() } });
    await user.click(screen.getByRole('radio', { name: 'Not given' }));
    expect(screen.queryByLabelText('Date consent was given')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));

    await screen.findByRole('heading', { name: 'Bora Kaya — A-0002', level: 2 });
    expect(organization.requests[0].body).toMatchObject({ email: null, phone: '5551234567', source: 'Other', consentStatus: 'NotGiven', consentDate: null });
  });

  it('shows each refusal at its field, marks it invalid and moves focus to the first', async () => {
    const { user } = openForm();
    server.use(
      http.post(CANDIDATES_URL, () =>
        problem(400, 'validation', {
          fullName: ['validation.too-long'],
          email: ['candidates.contact-required'],
          phone: ['candidates.contact-required'],
          source: ['validation.required'],
          consentStatus: ['validation.required'],
          retentionEndsOn: ['candidates.retention-too-soon'],
        }),
      ),
    );

    await user.click(await screen.findByRole('button', { name: 'Save' }));

    const name = screen.getByLabelText('Full name');
    await waitFor(() => expect(name).toHaveFocus());
    expect(name).toHaveAttribute('aria-invalid', 'true');
    expect(name).toHaveAccessibleDescription('This is too long: at most 150 characters.');
    expect(screen.getByLabelText('E-mail')).toHaveAccessibleDescription('Give an e-mail, a phone, or both. Give an e-mail or a phone.');
    expect(screen.getByLabelText('Source')).toHaveAccessibleDescription('Choose where the candidate came from.');
    expect(screen.getByRole('group', { name: 'Consent to keep their data (KVKK)' })).toHaveAccessibleDescription('Choose Given or Not given.');
    expect(screen.getByRole('radio', { name: 'Given' })).toHaveAttribute('aria-invalid', 'true');
    expect(within(form()).getByText('The retention end must be after today.')).toHaveClass('field-error');
    expect(screen.getByRole('heading', { name: 'New candidate', level: 2 })).toBeInTheDocument();
  });

  it.each([
    ['email', 'validation.email', 'E-mail', 'Enter an e-mail address such as name@example.com.'],
    ['email', 'validation.too-long', 'E-mail', 'This is too long: at most 254 characters.'],
    ['phone', 'candidates.phone-invalid', 'Phone', 'Enter 7 to 20 characters of digits, spaces and + - ( ), with at least 7 digits.'],
    ['fullName', 'validation.required', 'Full name', 'Write the candidate’s full name.'],
    ['source', 'candidates.source-invalid', 'Source', 'Choose where the candidate came from.'],
    ['retentionEndsOn', 'candidates.retention-too-late', 'Retention end', 'The retention end can be at most two years from today.'],
    ['retentionEndsOn', 'validation.required', 'Retention end', 'Give the retention end.'],
    ['fullName', 'validation.something-new', 'Full name', 'This value is not valid.'],
  ])('explains %s refused with %s', async (field, code, label, text) => {
    const { user } = openForm();
    server.use(http.post(CANDIDATES_URL, () => problem(400, 'validation', { [field]: [code] })));

    await user.click(await screen.findByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.getByLabelText(label)).toHaveFocus());
    expect(within(form()).getByText(text)).toHaveClass('field-error');
  });

  it.each([
    ['validation.required', 'Give the date consent was given.'],
    ['validation.date', 'Enter a valid date.'],
    ['candidates.date-future', 'The date cannot be in the future.'],
    ['candidates.date-too-old', 'The date can be at most two years back.'],
  ])('explains a consent date refused with %s', async (code, text) => {
    const { user } = openForm();
    server.use(http.post(CANDIDATES_URL, () => problem(400, 'validation', { consentDate: [code] })));
    await user.click(await screen.findByRole('radio', { name: 'Given' }));

    await user.click(screen.getByRole('button', { name: 'Save' }));

    const date = screen.getByLabelText('Date consent was given');
    await waitFor(() => expect(date).toHaveFocus());
    expect(date).toHaveAccessibleDescription(`A date (day, month, year): today or up to two years back. ${text}`);
  });

  it('shows the saving state', async () => {
    const { user } = openForm();
    server.use(
      http.post(CANDIDATES_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );

    await user.click(await screen.findByRole('button', { name: 'Save' }));

    const saving = await screen.findByRole('button', { name: 'Saving…' });
    expect(saving).toBeDisabled();
    expect(saving).toHaveAttribute('aria-busy', 'true');
  });

  it('announces a server error and keeps what was typed', async () => {
    const { user } = openForm();
    server.use(http.post(CANDIDATES_URL, () => HttpResponse.error()));
    await user.type(await screen.findByLabelText('Full name'), 'Kept Name');

    await user.click(screen.getByRole('button', { name: 'Save' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The candidate could not be saved. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.getByLabelText('Full name')).toHaveValue('Kept Name');
  });

  it('says so when the server refuses the role', async () => {
    const { user } = openForm(mert);
    server.use(http.post(CANDIDATES_URL, () => problem(403, 'auth.forbidden')));

    await user.click(await screen.findByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Only HR Specialists and HR Managers can record candidates.');
  });

  it('cancels back to the list', async () => {
    const { user } = openForm();
    await user.click(await screen.findByRole('link', { name: 'Cancel' }));
    expect(await screen.findByRole('table', { name: 'Acme candidates' })).toBeInTheDocument();
  });

  it.each([hilal, ada, sam])('shows $role the no-permission state and no form', async (user) => {
    openForm(user);

    expect(await screen.findByText('Only HR Specialists and HR Managers can record candidates.')).toHaveClass('no-permission');
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Full name')).not.toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { i18n, container, missingKeys, user } = openForm();
    await i18n.changeLanguage('tr');
    server.use(http.post(CANDIDATES_URL, () => problem(400, 'validation', { email: ['candidates.contact-required'], phone: ['candidates.contact-required'] })));

    await screen.findByRole('heading', { name: 'Yeni aday', level: 2 });
    await user.click(screen.getByRole('radio', { name: 'Verildi' }));
    expect(screen.getByLabelText('Açık rızanın verildiği tarih')).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'İlan sitesi' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByLabelText('E-posta')).toHaveFocus());
    expect(screen.getAllByText('Bir e-posta ya da telefon girin.')).toHaveLength(2);
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
