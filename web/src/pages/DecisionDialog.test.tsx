import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { anApplication, meReturns, pipelineOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { APPLICATIONS_URL, type ApplicationDetails } from './pipelineApi';

const RATIONALE = 'Strong system design answers in the first call.';

async function openDialog(button: string, { application = anApplication(), extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = pipelineOrganization({ applications: [application] });
  server.use(...extra, sessionContinues(), meReturns(sena), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: button });
  await user.click(opener);
  const dialog = await screen.findByRole('dialog');
  return { ...rendered, organization, user, dialog, opener };
}

const rationaleIn = (dialog: HTMLElement) => within(dialog).getByLabelText('Rationale');
const heading = () => screen.getByRole('heading', { name: 'Application #A-0001 · [Masked profile]', level: 2 });

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Move, archive and restore dialogs (spec 0011, AC-1–AC-4, AC-10)', () => {
  it('moves one step forward with a rationale: the dialog closes, the new stage and history line show, focus goes to the heading and the result is announced', async () => {
    const { organization, user, dialog } = await openDialog('Move to Interview');

    expect(dialog).toHaveAccessibleName('Move to Interview');
    expect(dialog).toHaveTextContent('Screening → Interview');
    const rationale = rationaleIn(dialog);
    await waitFor(() => expect(rationale).toHaveFocus());
    expect(rationale).toHaveAccessibleDescription("Write about the decision, not about the person’s identity. 0 / 1000 characters");
    await user.type(rationale, RATIONALE);
    expect(within(dialog).getByText(`${RATIONALE.length} / 1000 characters`)).toHaveAttribute('aria-live', 'polite');
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([{ path: `${APPLICATIONS_URL}/app-1/moves`, body: { toStage: 'Interview', rationale: RATIONALE, version: 11 } }]);
    await waitFor(() => expect(heading()).toHaveFocus());
    expect(screen.getByText('Moved to Interview.').closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
    expect(heading().nextElementSibling).toHaveTextContent('Interview');
    const lines = within(screen.getByRole('region', { name: 'History' })).getAllByRole('listitem');
    expect(lines.at(-1)!.querySelector('.history-action')).toHaveTextContent('Moved Screening → Interview');
    expect(lines.at(-1)!.querySelector('.history-rationale')).toHaveTextContent(RATIONALE);
    expect(within(screen.getByRole('group', { name: 'Decisions' })).getAllByRole('button').map((b) => b.textContent)).toEqual(['Move to Offer', 'Move back to Screening', 'Archive']);
  });

  it('moves one step back', async () => {
    const { organization, user, dialog } = await openDialog('Move back to Interview', { application: anApplication({ stage: 'Offer' }) });

    expect(dialog).toHaveAccessibleName('Move to Interview');
    expect(dialog).toHaveTextContent('Offer → Interview');
    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0].body).toMatchObject({ toStage: 'Interview' });
    expect(screen.getByText('Moved to Interview.')).toBeInTheDocument();
  });

  it.each([
    ['123456789', 'Write at least 10 characters.'],
    ['          ', 'Write a rationale.'],
    ['x'.repeat(1001), 'Write at most 1000 characters.'],
  ])('refuses a rationale of %#: the error is shown at the field, which gets focus, and nothing changes', async (text, message) => {
    const { organization, user, dialog } = await openDialog('Move to Interview');

    fireEvent.change(rationaleIn(dialog), { target: { value: text } });
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByText(message)).toHaveClass('field-error');
    const rationale = rationaleIn(dialog);
    expect(rationale).toHaveAttribute('aria-invalid', 'true');
    expect(rationale).toHaveAccessibleDescription(expect.stringContaining(message));
    await waitFor(() => expect(rationale).toHaveFocus());
    expect(organization.rows()[0].stage).toBe('Screening');
  });

  it('archives with a reason from the radio group and a rationale; the application shows as archived and offers Restore', async () => {
    const { organization, user, dialog } = await openDialog('Archive', { application: anApplication({ stage: 'Interview' }) });

    expect(dialog).toHaveAccessibleName('Archive application #A-0001');
    expect(dialog).toHaveTextContent('The application keeps its stage (Interview) and leaves the columns. Nothing is sent to the candidate.');
    const reasons = within(dialog).getByRole('group', { name: 'Reason' });
    expect(within(reasons).getAllByRole('radio').map((r) => r.closest('label')!.textContent)).toEqual([
      'Does not meet the criteria',
      'Candidate withdrew',
      'No response',
      'Offer declined',
      'Position closed or filled',
      'Other',
    ]);
    await waitFor(() => expect(within(reasons).getByRole('radio', { name: 'Does not meet the criteria' })).toHaveFocus());
    await user.click(within(reasons).getByRole('radio', { name: 'Other' }));
    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Archive' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0]).toEqual({ path: `${APPLICATIONS_URL}/app-1/archive`, body: { reason: 'Other', rationale: RATIONALE, version: 11 } });
    await waitFor(() => expect(heading()).toHaveFocus());
    expect(screen.getByText('Archived.')).toBeInTheDocument();
    expect(within(heading().nextElementSibling as HTMLElement).getByText('Archived')).toHaveClass('archived-badge');
    expect(within(screen.getByRole('region', { name: 'History' })).getByText('Archived — Other')).toBeInTheDocument();
    expect(within(screen.getByRole('group', { name: 'Decisions' })).getAllByRole('button').map((b) => b.textContent)).toEqual(['Restore']);
  });

  it('refuses an archive without a reason at the reason group, which gets focus', async () => {
    const { organization, user, dialog } = await openDialog('Archive');

    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Archive' }));

    const reasons = within(dialog).getByRole('group', { name: 'Reason' });
    expect(await within(reasons).findByText('Choose a reason.')).toHaveClass('field-error');
    expect(reasons).toHaveAccessibleDescription('Choose a reason.');
    await waitFor(() => expect(within(reasons).getByRole('radio', { name: 'Does not meet the criteria' })).toHaveFocus());
    expect(organization.rows()[0].archived).toBe(false);
  });

  it('restores an archived application to the stage it was archived from', async () => {
    const archived = anApplication({ stage: 'Offer', archived: true, archivedAt: '2026-12-04T10:00:00Z', archiveReason: 'NoResponse' });
    const { organization, user, dialog } = await openDialog('Restore', { application: archived });

    expect(dialog).toHaveAccessibleName('Restore to Offer');
    expect(dialog).toHaveTextContent('The application returns to Offer, where it was archived from.');
    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Restore' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0]).toEqual({ path: `${APPLICATIONS_URL}/app-1/restore`, body: { rationale: RATIONALE, version: 11 } });
    expect(screen.getByText('Restored to Offer.')).toBeInTheDocument();
    await waitFor(() => expect(heading()).toHaveFocus());
    expect(within(screen.getByRole('group', { name: 'Decisions' })).getAllByRole('button').map((b) => b.textContent)).toEqual(['Move to Outcome', 'Move back to Interview', 'Archive']);
  });

  it('shows the saving state', async () => {
    const { user, dialog } = await openDialog('Move to Interview', {
      extra: [
        http.post(`${APPLICATIONS_URL}/:id/moves`, async () => {
          await delay('infinite');
          return HttpResponse.json({});
        }),
      ],
    });

    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    const saving = await within(dialog).findByRole('button', { name: 'Moving…' });
    expect(saving).toBeDisabled();
    expect(saving).toHaveAttribute('aria-busy', 'true');
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
  });

  it('refuses a decision from an outdated view as changed meanwhile; Reload shows the current state', async () => {
    const current: ApplicationDetails = anApplication({ stage: 'Interview', version: 12 });
    const { user, dialog } = await openDialog('Move to Interview', {
      extra: [http.get(`${APPLICATIONS_URL}/:id`, () => HttpResponse.json(anApplication()), { once: true })],
      application: current,
    });

    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('The application was changed meanwhile. Reload to see its current state.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).queryByLabelText('Rationale')).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(await within(screen.getByRole('group', { name: 'Decisions' })).findByRole('button', { name: 'Move to Offer' })).toBeInTheDocument();
  });

  it.each([
    ['applications.archived', 'The application is archived; restore it first.'],
    ['applications.not-archived', 'The application is not archived.'],
    ['applications.retention-ended', 'The candidate’s retention period has ended; the application can only be archived.'],
    ['applications.stage-transition', 'This move is not allowed from the application’s current stage.'],
  ])('announces the refusal %s and offers Reload', async (code, message) => {
    const { user, dialog } = await openDialog('Move to Interview', { extra: [http.post(`${APPLICATIONS_URL}/:id/moves`, () => problem(409, code))] });

    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(message);
    expect(within(dialog).getByRole('button', { name: 'Reload' })).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Move' })).not.toBeInTheDocument();
  });

  it('announces a server error and keeps the form to try again', async () => {
    const { user, dialog } = await openDialog('Move to Interview', { extra: [http.post(`${APPLICATIONS_URL}/:id/moves`, () => problem(500, 'server-error'))] });

    await user.type(rationaleIn(dialog), RATIONALE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The decision could not be saved. Please try again.');
    expect(rationaleIn(dialog)).toHaveValue(RATIONALE);
    expect(within(dialog).getByRole('button', { name: 'Move' })).toBeEnabled();
  });

  it.each(['{Escape}', 'Cancel'])('closes with %s, changes nothing and returns focus to the button that opened it', async (how) => {
    const { organization, user, opener } = await openDialog('Archive');

    if (how === 'Cancel') await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    else await user.keyboard(how);

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
    expect(organization.requests).toEqual([]);
  });

  it('works in Turkish', async () => {
    const { i18n, user, dialog, missingKeys } = await openDialog('Archive');
    await i18n.changeLanguage('tr');

    expect(dialog).toHaveAccessibleName('#A-0001 başvurusunu arşivle');
    expect(within(dialog).getByRole('group', { name: 'Neden' })).toBeInTheDocument();
    expect(within(dialog).getByRole('radio', { name: 'Pozisyon kapandı veya doldu' })).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Gerekçe')).toHaveAccessibleDescription('Kişinin kimliği hakkında değil, karar hakkında yazın. 0 / 1000 karakter');
    await user.click(within(dialog).getByRole('button', { name: 'Arşivle' }));
    expect(await within(dialog).findByText('Bir neden seçin.')).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
