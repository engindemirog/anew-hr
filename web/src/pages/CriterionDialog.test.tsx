import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { aCriterion, aPosition, aSuggestionRun, criteriaNamed, meReturns, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { Criterion } from './criterionBadges';
import { POSITIONS_URL } from './positionBadges';

const TWO: Criterion[] = [
  aCriterion({ id: 'c-1', text: '5+ years of backend experience', type: 'Required', note: 'CV, experience section' }),
  aCriterion({ id: 'c-2', text: 'English B2+', type: 'Preferred', note: 'Reference call' }),
];

/** Opens Add criterion (or a row's Edit) on HR's draft; extra handlers go in front of the organization's. */
async function openDialog(opener: string, { criteria = TWO, version = 100, before = [] as Parameters<typeof server.use> } = {}) {
  const organization = positionOrganization({ positions: [aPosition({ criteria, version })] });
  server.use(sessionContinues(), meReturns(sena), ...before, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  const user = userEvent.setup();
  const button = await screen.findByRole('button', { name: opener });
  await user.click(button);
  return { ...rendered, organization, user, opener: button, dialog: await screen.findByRole('dialog') };
}

const texts = () => Array.from(document.querySelectorAll('.criteria-list .criterion-text'), (e) => e.textContent);

describe('Criterion dialog (spec 0009, AC-1, AC-2, AC-3, AC-9)', () => {
  it('adds a criterion: labelled fields, Required preselected, the note on several lines; it appears last and focus returns to Add criterion', async () => {
    const { organization, user, dialog, opener, container } = await openDialog('Add criterion', { version: 41 });

    expect(dialog).toHaveAccessibleName('Add criterion');
    const text = within(dialog).getByRole('textbox', { name: 'Criterion' });
    await waitFor(() => expect(text).toHaveFocus());
    expect(text).toHaveAccessibleDescription('One line, at most 200 characters. For example: 5+ years of backend experience.');
    const type = within(dialog).getByRole('group', { name: 'Type' });
    expect(within(type).getByRole('radio', { name: 'Must-have' })).toBeChecked();
    expect(within(type).getByRole('radio', { name: 'Nice-to-have' })).not.toBeChecked();
    const note = within(dialog).getByRole('textbox', { name: 'How it is verified' });
    expect(note.tagName).toBe('TEXTAREA');

    await user.type(text, '  Kubernetes in production ');
    await user.click(within(type).getByRole('radio', { name: 'Nice-to-have' }));
    await user.type(note, 'CV;{Enter}interview');
    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([
      { method: 'POST', path: `${POSITIONS_URL}/p-1/criteria`, body: { text: '  Kubernetes in production ', type: 'Preferred', note: 'CV;\ninterview', version: 41 } },
    ]);
    expect(texts()).toEqual(['5+ years of backend experience', 'English B2+', 'Kubernetes in production']);
    await waitFor(() => expect(opener).toHaveFocus());
    expect(document.querySelector('.criteria-status')).toHaveTextContent('“Kubernetes in production” added.');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('edits a criterion from its values, shows the new ones, and returns focus to its Edit button', async () => {
    const { organization, user, dialog, opener } = await openDialog('Edit “English B2+”');

    expect(dialog).toHaveAccessibleName('Edit criterion');
    const text = within(dialog).getByRole('textbox', { name: 'Criterion' });
    expect(text).toHaveValue('English B2+');
    expect(within(dialog).getByRole('radio', { name: 'Nice-to-have' })).toBeChecked();
    expect(within(dialog).getByRole('textbox', { name: 'How it is verified' })).toHaveValue('Reference call');

    await user.clear(text);
    await user.type(text, 'English C1');
    await user.click(within(dialog).getByRole('radio', { name: 'Must-have' }));
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0]).toEqual({ method: 'PUT', path: `${POSITIONS_URL}/p-1/criteria/c-2`, body: { text: 'English C1', type: 'Required', note: 'Reference call', version: 100 } });
    expect(texts()).toEqual(['5+ years of backend experience', 'English C1']);
    expect(document.querySelectorAll('.criterion-type-badge')[1]).toHaveTextContent('Must-have');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Edit “English C1”' })).toHaveFocus());
    expect(opener).toHaveFocus(); // the same button, now named after the new text
  });

  it.each([
    ['text', 'validation.required', 'Criterion', 'Write the criterion.'],
    ['text', 'validation.too-long', 'Criterion', 'This is too long: at most 200 characters.'],
    ['text', 'validation.single-line', 'Criterion', 'Keep the criterion on one line.'],
    ['note', 'validation.required', 'How it is verified', 'Say how this criterion can be verified.'],
    ['note', 'validation.too-long', 'How it is verified', 'This is too long: at most 500 characters.'],
    ['text', 'something.unknown', 'Criterion', 'This value is not valid.'],
  ])('shows the %s refusal %s at its field, focused and described', async (field, code, label, message) => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria`, () => problem(400, 'validation', { [field]: [code] }))];
    const { user, dialog } = await openDialog('Add criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    const input = await within(dialog).findByRole('textbox', { name: label, description: new RegExp(message.replace(/[.:]/g, '\\$&')) });
    expect(input).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(input).toHaveFocus());
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(texts()).toEqual(['5+ years of backend experience', 'English B2+']);
  });

  it('shows a type refusal under the type choice', async () => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria`, () => problem(400, 'validation', { type: ['criteria.type-invalid'] }))];
    const { user, dialog } = await openDialog('Add criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    const group = within(dialog).getByRole('group', { name: 'Type' });
    await waitFor(() => expect(group).toHaveAccessibleDescription('Choose Must-have or Nice-to-have.'));
    await waitFor(() => expect(within(group).getByRole('radio', { name: 'Must-have' })).toHaveFocus());
  });

  it('shows a duplicate text at the text field', async () => {
    const { user, dialog } = await openDialog('Add criterion');

    await user.type(within(dialog).getByRole('textbox', { name: 'Criterion' }), ' english b2+ ');
    await user.type(within(dialog).getByRole('textbox', { name: 'How it is verified' }), 'CV');
    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    const text = await within(dialog).findByRole('textbox', { name: 'Criterion', description: /This position already has this criterion\./ });
    await waitFor(() => expect(text).toHaveFocus());
  });

  it('waits while saving: the button says so, Escape does not close, nothing is sent twice', async () => {
    const before = [
      http.post(`${POSITIONS_URL}/p-1/criteria`, async () => {
        await delay('infinite');
        return problem(500, 'never');
      }),
    ];
    const { user, dialog } = await openDialog('Add criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    const saving = await within(dialog).findByRole('button', { name: 'Saving…' });
    expect(saving).toBeDisabled();
    expect(saving).toHaveAttribute('aria-busy', 'true');
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it.each([
    ['criteria.limit', 'This position already has 30 criteria. Remove one to add another.', false],
    ['positions.changed', 'Someone else changed this position meanwhile. Your criterion is not saved. Reload to see the current criteria.', true],
    ['positions.not-draft', 'This position is no longer a draft, so its criteria are fixed. Your criterion is not saved.', true],
  ])('explains an addition refused as %s and offers what fits', async (code, message, reload) => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria`, () => problem(409, code))];
    const { user, dialog } = await openDialog('Add criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(message);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).queryByRole('button', { name: 'Reload' }) !== null).toBe(reload);
    expect(within(dialog).queryByRole('button', { name: 'Add criterion' })).not.toBeInTheDocument();
  });

  it('explains an edit of a criterion removed meanwhile, and Reload closes the dialog and loads the position again', async () => {
    let loads = 0;
    const before = [
      http.put(`${POSITIONS_URL}/p-1/criteria/c-2`, () => problem(404, 'not-found')),
      http.get(`${POSITIONS_URL}/p-1`, () => {
        loads += 1;
        return undefined;
      }),
    ];
    const { user, dialog } = await openDialog('Edit “English B2+”', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('This criterion was removed meanwhile. Reload to see the current criteria.');
    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(loads).toBe(2));
  });

  it('says a server error and keeps the form to try again', async () => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria`, () => problem(500, 'server-error'))];
    const { user, dialog } = await openDialog('Add criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The criterion could not be saved. Please try again.');
    expect(within(dialog).getByRole('button', { name: 'Add criterion' })).toBeEnabled();
    expect(within(dialog).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
  });

  it('says the criterion could not be saved when a refusal names no field of the form', async () => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria`, () => problem(400, 'validation', { version: ['validation.required'] }))];
    const { user, dialog } = await openDialog('Add criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    // Nothing to show at a field, so the refusal is said, never swallowed (spec 0009, review round 1, Info-3).
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The criterion could not be saved. Please try again.');
    expect(within(dialog).getByRole('button', { name: 'Add criterion' })).toBeEnabled();
    within(dialog)
      .getAllByRole('textbox')
      .forEach((input) => expect(input).not.toHaveAttribute('aria-invalid'));
  });

  it('keeps Tab inside, closes with Escape and returns focus to the control that opened it', async () => {
    const { user, dialog, opener } = await openDialog('Edit “5+ years of backend experience”');

    const focusable = within(dialog).getAllByRole('textbox').concat(within(dialog).getAllByRole('radio'), within(dialog).getAllByRole('button'));
    for (let i = 0; i < focusable.length + 2; i += 1) {
      await user.tab();
      expect(dialog.contains(document.activeElement)).toBe(true);
    }
    await user.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it('reaches the limit with the 30th criterion: Add criterion becomes unavailable and keeps focus', async () => {
    const { user, dialog, opener } = await openDialog('Add criterion', { criteria: criteriaNamed(29) });

    await user.type(within(dialog).getByRole('textbox', { name: 'Criterion' }), 'Criterion 30');
    await user.type(within(dialog).getByRole('textbox', { name: 'How it is verified' }), 'CV');
    await user.click(within(dialog).getByRole('button', { name: 'Add criterion' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveAttribute('aria-disabled', 'true'));
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it('shows the dialog in Turkish', async () => {
    const organization = positionOrganization({ positions: [aPosition({ criteria: TWO })] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    const { i18n, missingKeys } = renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();
    await screen.findByRole('button', { name: 'Add criterion' });
    await i18n.changeLanguage('tr');

    await user.click(await screen.findByRole('button', { name: 'Kriter ekle' }));

    const dialog = await screen.findByRole('dialog', { name: 'Kriter ekle' });
    expect(within(dialog).getByRole('textbox', { name: 'Kriter' })).toBeInTheDocument();
    expect(within(dialog).getByRole('group', { name: 'Tür' })).toBeInTheDocument();
    expect(within(dialog).getByRole('radio', { name: 'Olmazsa olmaz' })).toBeChecked();
    expect(within(dialog).getByRole('radio', { name: 'Olsa iyi olur' })).toBeInTheDocument();
    expect(within(dialog).getByRole('textbox', { name: 'Nasıl doğrulanır' })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });
});

/** Opens a suggestion's Edit and accept on HR's draft (spec 0014); extra handlers go in front of the organization's. */
async function openAccept(opener = 'Edit and accept “PostgreSQL”', { version = 100, before = [] as Parameters<typeof server.use> } = {}) {
  const organization = positionOrganization({ positions: [aPosition({ criteria: TWO, version })], suggestions: { 'p-1': aSuggestionRun() } });
  server.use(sessionContinues(), meReturns(sena), ...before, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  const user = userEvent.setup();
  const button = await screen.findByRole('button', { name: opener });
  await user.click(button);
  return { ...rendered, organization, user, opener: button, dialog: await screen.findByRole('dialog') };
}

const suggestionTexts = () => Array.from(document.querySelectorAll('.suggestion-list .criterion-text'), (e) => e.textContent);

describe('Criterion dialog → Edit and accept suggestion (spec 0014, AC-4, AC-10)', () => {
  it('opens with the suggestion’s values, accepts the edited ones as a new criterion, and moves focus to the next row’s Accept', async () => {
    const { organization, user, dialog, container } = await openAccept(undefined, { version: 12 });

    expect(dialog).toHaveAccessibleName('Edit and accept suggestion');
    const text = within(dialog).getByRole('textbox', { name: 'Criterion' });
    expect(text).toHaveValue('PostgreSQL');
    expect(within(dialog).getByRole('radio', { name: 'Nice-to-have' })).toBeChecked();
    expect(within(dialog).getByRole('textbox', { name: 'How it is verified' })).toHaveValue('Interview, technical part');

    await user.clear(text);
    await user.type(text, 'PostgreSQL 15');
    await user.click(within(dialog).getByRole('radio', { name: 'Must-have' }));
    await user.click(within(dialog).getByRole('button', { name: 'Accept' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([
      { method: 'POST', path: `${POSITIONS_URL}/p-1/criteria-suggestions/s-2/accept`, body: { version: 12, text: 'PostgreSQL 15', type: 'Required', note: 'Interview, technical part' } },
    ]);
    expect(texts()).toEqual(['5+ years of backend experience', 'English B2+', 'PostgreSQL 15']);
    expect(suggestionTexts()).toEqual(['5+ years backend', 'English B2+']);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Accept “English B2+”' })).toHaveFocus());
    expect(document.querySelector('.suggestions-status')).toHaveTextContent('“PostgreSQL 15” added to the criteria.');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('shows a validation refusal at its field and clears it on edit', async () => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria-suggestions/:sid/accept`, () => problem(400, 'validation', { text: ['validation.too-long'] }))];
    const { user, dialog } = await openAccept(undefined, { before });

    await user.click(within(dialog).getByRole('button', { name: 'Accept' }));

    const text = await within(dialog).findByRole('textbox', { name: 'Criterion', description: /This is too long: at most 200 characters\./ });
    expect(text).toHaveAttribute('aria-invalid', 'true');
    await user.type(text, 'x');
    expect(text).not.toHaveAttribute('aria-invalid', 'true');
  });

  it('waits while accepting: the button says so and nothing is sent twice', async () => {
    let sent = 0;
    const before = [
      http.post(`${POSITIONS_URL}/p-1/criteria-suggestions/:sid/accept`, async () => {
        sent += 1;
        await delay(100);
        return problem(409, 'criteria-suggestions.decided');
      }),
    ];
    const { user, dialog } = await openAccept(undefined, { before });

    await user.click(within(dialog).getByRole('button', { name: 'Accept' }));
    const saving = await within(dialog).findByRole('button', { name: 'Accepting…' });
    await user.click(saving);
    await within(dialog).findByRole('alert');
    expect(sent).toBe(1);
  });

  it.each([
    ['criteria-suggestions.decided', 'This suggestion was already decided. Reload to see the current suggestions.'],
    ['criteria-suggestions.replaced', 'This suggestion was replaced by newer suggestions. Reload to see them.'],
    ['positions.changed', 'Someone else changed this position meanwhile. Nothing was accepted. Reload to see the current criteria.'],
  ])('explains the refusal %s, and Reload closes the dialog and loads again', async (code, message) => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria-suggestions/:sid/accept`, () => problem(409, code))];
    const { user, dialog } = await openAccept(undefined, { before });

    await user.click(within(dialog).getByRole('button', { name: 'Accept' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(message);
    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(suggestionTexts()).toHaveLength(3);
  });

  it('cancels with Escape, sends nothing and returns focus to Edit and accept', async () => {
    const { user, organization, opener } = await openAccept();

    await user.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
    expect(organization.requests).toEqual([]);
  });

  it('reads in Turkish', async () => {
    const organization = positionOrganization({ positions: [aPosition({ criteria: TWO })], suggestions: { 'p-1': aSuggestionRun() } });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    const { i18n } = renderApp(undefined, { route: '/positions/p-1' });
    await i18n.changeLanguage('tr');
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: '“PostgreSQL” önerisini düzenleyip kabul et' }));

    const dialog = await screen.findByRole('dialog');
    expect(dialog).toHaveAccessibleName('Öneriyi düzenleyip kabul et');
    expect(within(dialog).getByRole('button', { name: 'Kabul et' })).toBeInTheDocument();
  });
});
