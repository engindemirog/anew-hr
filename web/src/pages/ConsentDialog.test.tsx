import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { descriptionsAtFocus } from '../test/describedAtFocus';
import { aCandidate, candidateOrganization, meReturns, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { CANDIDATES_URL, shiftDate, utcToday, type CandidateDetails } from './candidateApi';

async function openDialog(candidate: CandidateDetails = aCandidate()) {
  const organization = candidateOrganization({ candidates: [candidate] });
  server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
  const rendered = renderApp(undefined, { route: `/candidates/${candidate.id}` });
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: 'Record consent change' });
  await user.click(opener);
  return { ...rendered, organization, user, opener, dialog: await screen.findByRole('dialog') };
}

const kvkk = () => screen.getByRole('region', { name: 'KVKK' });

describe('Record consent change (spec 0010, AC-5, AC-10)', () => {
  // The fixtures' dates (consent 2026-11-20, retention 2027-12-05) are fixed, so the clock is pinned to their
  // day and the suite reads the same in any year (review round 1, Low-3). Only Date is faked; timers stay real.
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('offers Given → Withdrawn with its date, saves it, shows the new status and returns focus', async () => {
    const { organization, user, dialog, opener } = await openDialog();
    const today = utcToday();

    expect(dialog).toHaveAccessibleName('Record consent change — A-0001');
    expect(dialog).toHaveTextContent('Consent changes from Given to Withdrawn.');
    const date = within(dialog).getByLabelText('Date consent was withdrawn');
    await waitFor(() => expect(date).toHaveFocus());
    expect(date).toHaveAttribute('type', 'date');
    expect(date).toHaveAttribute('min', '2026-11-20');
    expect(date).toHaveAttribute('max', today);
    expect(date).toHaveAccessibleDescription('A date (day, month, year): today or up to two years back, not before Nov 20, 2026.');
    fireEvent.change(date, { target: { value: today } });
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([{ method: 'POST', path: `${CANDIDATES_URL}/cand-1/consent`, body: { status: 'Withdrawn', date: today, version: 7 } }]);
    expect(within(kvkk()).getByText('Withdrawn')).toHaveClass('consent-status-Withdrawn');
    expect(screen.getByText('Consent recorded: Withdrawn.')).toBeInTheDocument();
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it.each([
    ['NotGiven', null, 'Consent changes from Not given to Given.', 'Date consent was given', 'Given'],
    ['Withdrawn', '2026-11-25', 'Consent changes from Withdrawn to Given.', 'Date consent was given', 'Given'],
  ] as const)('offers only the next status from %s', async (status, consentDate, body, label, next) => {
    const { organization, user, dialog } = await openDialog(aCandidate({ consentStatus: status, consentDate }));

    expect(dialog).toHaveTextContent(body);
    expect(within(dialog).queryByRole('radio')).not.toBeInTheDocument();
    const date = within(dialog).getByLabelText(label);
    if (!consentDate) {
      expect(date).toHaveAttribute('min', shiftDate(utcToday(), { years: -2 }));
      expect(date).toHaveAccessibleDescription('A date (day, month, year): today or up to two years back.');
    }
    fireEvent.change(date, { target: { value: utcToday() } });
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0].body).toMatchObject({ status: next });
    expect(within(kvkk()).getByText('Given')).toBeInTheDocument();
  });

  it.each([
    ['validation.required', 'Give the date of the change.'],
    ['validation.date', 'Enter a valid date.'],
    ['candidates.date-future', 'The date cannot be in the future.'],
    ['candidates.date-too-old', 'The date can be at most two years back.'],
  ])('shows a date refused with %s at the field and focuses it once the error is shown', async (code, text) => {
    const { user, dialog } = await openDialog();
    server.use(http.post(`${CANDIDATES_URL}/:id/consent`, () => problem(400, 'validation', { date: [code] })));
    const date = within(dialog).getByLabelText('Date consent was withdrawn');
    const described = descriptionsAtFocus(date);

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByText(text)).toHaveClass('field-error');
    expect(date).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(date).toHaveFocus());
    expect(described.at(-1)).toContain(text); // the error is read with the field as focus lands on it
  });

  it('refuses a date before the current consent date at the field', async () => {
    const { user, dialog } = await openDialog();
    const date = within(dialog).getByLabelText('Date consent was withdrawn');
    const described = descriptionsAtFocus(date);

    fireEvent.change(date, { target: { value: '2026-11-01' } });
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByText('The date cannot be before the current consent date.')).toHaveClass('field-error');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    await waitFor(() => expect(date).toHaveFocus());
    expect(described.at(-1)).toContain('The date cannot be before the current consent date.');
  });

  it('says a change from an outdated view was changed meanwhile and reloads, focusing the heading', async () => {
    const { user, dialog } = await openDialog(aCandidate({ version: 3 }));
    server.use(http.post(`${CANDIDATES_URL}/:id/consent`, () => problem(409, 'candidates.changed')));
    fireEvent.change(within(dialog).getByLabelText('Date consent was withdrawn'), { target: { value: utcToday() } });

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('Someone else changed this candidate meanwhile. Nothing was saved. Reload to see the current consent.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(screen.getByRole('heading', { level: 2 })).toHaveFocus());
  });

  it('says a transition no longer allowed is refused', async () => {
    const { user, dialog } = await openDialog();
    server.use(http.post(`${CANDIDATES_URL}/:id/consent`, () => problem(409, 'candidates.consent-transition')));
    fireEvent.change(within(dialog).getByLabelText('Date consent was withdrawn'), { target: { value: utcToday() } });

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      'This change is no longer possible: the consent changed meanwhile. Nothing was saved. Reload to see the current consent.',
    );
    expect(within(dialog).getByRole('button', { name: 'Reload' })).toBeInTheDocument();
  });

  it('announces a server error and keeps the dialog open to try again', async () => {
    const { user, dialog } = await openDialog();
    server.use(http.post(`${CANDIDATES_URL}/:id/consent`, () => HttpResponse.error()));
    fireEvent.change(within(dialog).getByLabelText('Date consent was withdrawn'), { target: { value: utcToday() } });

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The consent change could not be saved. Please try again.');
    expect(within(dialog).getByRole('button', { name: 'Save' })).toBeEnabled();
  });

  it('shows the saving state, and Escape does not close it then', async () => {
    const { user, dialog } = await openDialog();
    server.use(
      http.post(`${CANDIDATES_URL}/:id/consent`, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const saving = await within(dialog).findByRole('button', { name: 'Saving…' });
    expect(saving).toBeDisabled();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('closes with Escape, changes nothing, and returns focus to the button that opened it', async () => {
    const { organization, user, opener } = await openDialog();

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(opener).toHaveFocus());
    expect(organization.requests).toEqual([]);
  });

  it('keeps Tab inside the dialog', async () => {
    const { user, dialog } = await openDialog();
    const date = within(dialog).getByLabelText('Date consent was withdrawn');
    await waitFor(() => expect(date).toHaveFocus());

    await user.tab();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByRole('button', { name: 'Save' })).toHaveFocus();
    await user.tab();
    expect(date).toHaveFocus();
  });

  it('works in Turkish', async () => {
    const { i18n, user, missingKeys } = await openDialog();
    await i18n.changeLanguage('tr');
    const dialog = screen.getByRole('dialog');

    expect(dialog).toHaveAccessibleName('Açık rıza değişikliği kaydet — A-0001');
    expect(dialog).toHaveTextContent('Açık rıza Verildi durumundan Geri çekildi durumuna geçer.');
    fireEvent.change(within(dialog).getByLabelText('Açık rızanın geri çekildiği tarih'), { target: { value: utcToday() } });
    await user.click(within(dialog).getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Açık rıza kaydedildi: Geri çekildi.')).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
