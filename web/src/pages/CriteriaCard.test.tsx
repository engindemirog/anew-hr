import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it, vi } from 'vitest';
import { AuthProvider } from '../auth/AuthProvider';
import type { CurrentUser, Role } from '../auth/useAuth';
import { createI18n } from '../i18n/i18n';
import { aCriterion, aPosition, criteriaNamed, hilal, meReturns, mert, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { isInsideInert } from '../test/inert';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { CriteriaCard } from './CriteriaCard';
import type { Criterion } from './criterionBadges';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

const THREE: Criterion[] = [
  aCriterion({ id: 'c-1', text: '5+ years of backend experience', type: 'Required', note: 'CV, experience section' }),
  aCriterion({ id: 'c-2', text: 'Microservice architecture', type: 'Required', note: 'Project description #2' }),
  aCriterion({ id: 'c-3', text: 'English B2+', type: 'Preferred', note: 'Reference call' }),
];

function show(user: CurrentUser, position: Partial<PositionDetails> = {}, before: Parameters<typeof server.use> = []) {
  const organization = positionOrganization({ positions: [aPosition({ criteria: THREE, ...position })] });
  server.use(sessionContinues(), meReturns(user), ...before, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  return { ...rendered, organization, user: userEvent.setup() };
}

/** The Criteria card; role queries over thirty rows are slow in jsdom, so it is found by its class and its name asserted. */
const card = () => document.querySelector<HTMLElement>('.criteria-card')!;

async function cardNamed(name: string | RegExp) {
  await waitFor(() => expect(document.querySelector('.criteria-card')).not.toBeNull());
  await waitFor(() => expect(card()).toHaveAccessibleName(name));
  expect(card().tagName).toBe('SECTION'); // a named section: the region role
  return card();
}
const rows = () => Array.from(card().querySelectorAll<HTMLElement>('.criteria-list > li'));
const texts = () => rows().map((row) => row.querySelector('.criterion-text')?.textContent);

/** The card's heading: focus goes there when the control that had it goes away (review round 2, Low-A). */
const cardHeading = () => card().querySelector<HTMLElement>('h3')!;

describe('Criteria card (spec 0009, AC-1, AC-4, AC-6, AC-9)', () => {
  it('lists the criteria in order below the posting text, each with its type badge and note, and the counts in the heading', async () => {
    const { container } = show(sena);

    const region = await cardNamed('Criteria · 3 · 2 must-⁠have, 1 nice-⁠to-⁠have');
    expect(texts()).toEqual(['5+ years of backend experience', 'Microservice architecture', 'English B2+']);
    expect(rows().map((row) => row.querySelector('.criterion-type-badge')?.textContent)).toEqual(['Must-have', 'Must-have', 'Nice-to-have']);
    expect(rows().map((row) => row.querySelector('.criterion-note')?.textContent)).toEqual(['CV, experience section', 'Project description #2', 'Reference call']);
    // Below the posting text, inside the same page.
    const posting = screen.getByRole('region', { name: 'Posting text' });
    expect(posting.compareDocumentPosition(region) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('draws type badges neutral and upper case, never in the colours of a verdict or a status', async () => {
    show(sena);

    await cardNamed(/^Criteria/);
    for (const badge of card().querySelectorAll('.criterion-type-badge')) {
      expect(badge.className).toMatch(/^criterion-type-badge criterion-type-(Required|Preferred)$/);
      expect(badge.className).not.toMatch(/success|warning|danger|healthy|degraded|error|Met|Uncertain|status-badge/);
    }
  });

  it('shows markup in text and note as written, never interpreted, with the note’s line breaks', async () => {
    const criterion = aCriterion({ text: '<b>bold?</b><script>alert(1)</script>', note: '<img src=x onerror=alert(1)>\nSecond line' });
    show(sena, { criteria: [criterion] });

    await cardNamed(/^Criteria/);
    const row = rows()[0];
    expect(row.querySelector('.criterion-text')?.textContent).toBe(criterion.text);
    expect(row.querySelector('.criterion-note')?.textContent).toBe(criterion.note);
    expect(row.querySelector('b, script, img')).toBeNull();
    expect(row.querySelector('.criterion-note')).toHaveClass('criterion-note'); // pre-wrap keeps the line break (app.css)
  });

  it('offers HR on a draft Add criterion and each row’s actions, named after the criterion; the first cannot move up, the last not down', async () => {
    show(mert);

    expect(await within(await cardNamed(/^Criteria/)).findByRole('button', { name: 'Add criterion' })).toBeInTheDocument();
    const actions = rows().map((row) => within(row).getAllByRole('button').map((button) => button.getAttribute('aria-label')));
    expect(actions).toEqual([
      ['Move “5+ years of backend experience” down', 'Edit “5+ years of backend experience”', 'Remove “5+ years of backend experience”'],
      ['Move “Microservice architecture” up', 'Move “Microservice architecture” down', 'Edit “Microservice architecture”', 'Remove “Microservice architecture”'],
      ['Move “English B2+” up', 'Edit “English B2+”', 'Remove “English B2+”'],
    ]);
    expect(within(rows()[1]).getByRole('group', { name: 'Actions for “Microservice architecture”' })).toBeInTheDocument();
  });

  it.each(['Open', 'Closed'] as const)('shows HR the criteria of an %s position read-only, saying they are fixed', async (status) => {
    show(sena, { status });

    expect(await screen.findByText('Criteria are fixed once the position is open.')).toBeInTheDocument();
    expect(texts()).toHaveLength(3);
    expect(within(card()).queryAllByRole('button')).toEqual([]);
  });

  it.each(['Draft', 'Open', 'Closed'] as const)('shows the hiring manager the criteria of a %s position in order, with no action', async (status) => {
    show(hilal, { status });

    await cardNamed(/^Criteria/);
    expect(texts()).toEqual(['5+ years of backend experience', 'Microservice architecture', 'English B2+']);
    expect(within(card()).queryAllByRole('button')).toEqual([]);
    expect(screen.queryByText('Criteria are fixed once the position is open.')).not.toBeInTheDocument();
  });

  it('says what a criterion is when HR’s draft has none, and offers Add criterion', async () => {
    show(sena, { criteria: [] });

    const region = await cardNamed('Criteria');
    expect(within(region).getByText('No criteria yet')).toBeInTheDocument();
    expect(within(region).getByText(/A criterion is something a candidate must or may bring/)).toBeInTheDocument();
    expect(within(region).getByRole('button', { name: 'Add criterion' })).toBeInTheDocument();
    expect(within(region).queryByRole('list')).not.toBeInTheDocument();
  });

  it.each([
    ['the hiring manager', hilal, 'Draft'],
    ['HR on an open position', sena, 'Open'],
  ] as const)('tells %s when no criteria were set', async (_, user, status) => {
    show(user, { criteria: [], status });

    expect(await screen.findByText('No criteria were set for this position.')).toBeInTheDocument();
    expect(screen.queryByText('No criteria yet')).not.toBeInTheDocument();
  });

  it('makes Add criterion unavailable at 30 criteria and says why, while focus can still rest on it', async () => {
    const { user, i18n } = show(sena, { criteria: criteriaNamed(30) });

    const add = await within(await cardNamed(/^Criteria · 30/)).findByRole('button', { name: 'Add criterion' });
    expect(add).toHaveAttribute('aria-disabled', 'true');
    expect(add).toHaveAccessibleDescription('This position has 30 criteria, the most it can have. Remove one to add another.');
    await user.click(add);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

    await i18n.changeLanguage('tr');
    await waitFor(() =>
      expect(within(card()).getByRole('button', { name: 'Kriter ekle' })).toHaveAccessibleDescription(
        'Bu pozisyonda 30 kriter var; bir pozisyonda en fazla bu kadar olabilir. Yenisini eklemek için birini kaldırın.',
      ),
    );
  });

  it('moves a criterion up at once, sends the version, shows the new order, keeps focus on the same button and announces it', async () => {
    let loads = 0;
    const counter = http.get(`${POSITIONS_URL}/p-1`, () => {
      loads += 1;
      return undefined;
    });
    const { organization, user } = show(sena, { version: 7 }, [counter]);

    const button = await screen.findByRole('button', { name: 'Move “English B2+” up' });
    await user.click(button);

    await waitFor(() => expect(texts()).toEqual(['5+ years of backend experience', 'English B2+', 'Microservice architecture']));
    expect(organization.requests).toEqual([{ method: 'POST', path: `${POSITIONS_URL}/p-1/criteria/c-3/move`, body: { direction: 'up', version: 7 } }]);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Move “English B2+” up' })).toHaveFocus());
    expect(within(card()).getByRole('status')).toHaveTextContent('“English B2+” moved to place 2.');
    expect(loads).toBe(1); // the answer is the new details: no reload
  });

  it('moves focus to the row’s other move button when the moved one no longer applies', async () => {
    const { user } = show(sena);

    await user.click(await screen.findByRole('button', { name: 'Move “Microservice architecture” up' }));

    await waitFor(() => expect(texts()[0]).toBe('Microservice architecture'));
    expect(screen.queryByRole('button', { name: 'Move “Microservice architecture” up' })).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Move “Microservice architecture” down' })).toHaveFocus());
  });

  it('moves with the keyboard, and the second move uses the version the first answered', async () => {
    const { organization, user } = show(sena, { version: 7 });

    (await screen.findByRole('button', { name: 'Move “5+ years of backend experience” down' })).focus();
    await user.keyboard('{Enter}');
    await waitFor(() => expect(texts()[1]).toBe('5+ years of backend experience'));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Move “5+ years of backend experience” down' })).toHaveFocus());
    await user.keyboard('{Enter}');

    await waitFor(() => expect(texts()[2]).toBe('5+ years of backend experience'));
    expect(organization.requests.map((r) => (r.body as { version: number }).version)).toEqual([7, 8]);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Move “5+ years of backend experience” up' })).toHaveFocus());
  });

  it('lets the row’s buttons wait while a move is on its way, and sends no second move', async () => {
    const organization = positionOrganization({ positions: [aPosition({ criteria: THREE })] });
    let moves = 0;
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.post(`${POSITIONS_URL}/p-1/criteria/:criterionId/move`, async () => {
        moves += 1;
        await delay('infinite');
        return problem(500, 'never');
      }),
      ...organization.handlers,
    );
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    const button = await screen.findByRole('button', { name: 'Move “English B2+” up' });
    await user.click(button);

    await waitFor(() => expect(rows()[2]).toHaveAttribute('aria-busy', 'true'));
    within(rows()[2]).getAllByRole('button').forEach((b) => expect(b).toHaveAttribute('aria-disabled', 'true'));
    await user.click(button);
    expect(button).toHaveFocus();
    expect(moves).toBe(1);
  });

  it.each([
    [
      'positions.changed',
      'Someone else changed this position meanwhile. Nothing was moved. Reload to see its current state.',
      { criteria: [THREE[2], THREE[0], THREE[1]] },
      () => expect(texts()).toEqual(['English B2+', '5+ years of backend experience', 'Microservice architecture']),
    ],
    [
      'positions.not-draft',
      'This position is no longer a draft, so its criteria are fixed. Nothing was moved. Reload to see its current state.',
      { status: 'Open' as const },
      () => expect(within(card()).queryByRole('button', { name: /^Move/ })).not.toBeInTheDocument(),
    ],
  ])('announces a move refused as %s, with Reload that loads the position again and clears the refusal', async (code, message, meanwhile, showsCurrent) => {
    // Someone else changed the position after it was shown: the reload brings their version.
    const organization = positionOrganization({ positions: [aPosition({ criteria: THREE, ...meanwhile, version: 101 })] });
    let loads = 0;
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.get(`${POSITIONS_URL}/p-1`, () => {
        loads += 1;
        return loads === 1 ? HttpResponse.json(aPosition({ criteria: THREE })) : undefined;
      }),
      http.post(`${POSITIONS_URL}/p-1/criteria/:criterionId/move`, () => problem(409, code)),
      ...organization.handlers,
    );
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Move “English B2+” up' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(message);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(texts()[2]).toBe('English B2+');
    await user.click(within(card()).getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(loads).toBe(2));
    await waitFor(showsCurrent);
    // The refusal was about the view Reload replaced: it does not stay on screen (spec 0009, review round 1, Low-1).
    await waitFor(() => expect(within(card()).queryByRole('alert')).not.toBeInTheDocument());
    expect(within(card()).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
    // Reload went away with the refusal: focus is on the card's heading, not dropped to the page (review round 2, Low-A).
    await waitFor(() => expect(cardHeading()).toHaveFocus()); // set in a passive effect after the reload's commit (as B-52)
    expect(isInsideInert(cardHeading())).toBe(false);
  });

  it('clears a move refusal on Reload even when the position comes back unchanged, and keeps focus in the card', async () => {
    // The move was refused, yet Reload finds the same version (review round 2, Info-B): the refusal still goes.
    let loads = 0;
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.get(`${POSITIONS_URL}/p-1`, () => {
        loads += 1;
        return HttpResponse.json(aPosition({ criteria: THREE }));
      }),
      http.post(`${POSITIONS_URL}/p-1/criteria/:criterionId/move`, () => problem(409, 'positions.changed')),
    );
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Move “English B2+” up' }));
    expect(await within(card()).findByRole('alert')).toBeInTheDocument();
    await user.click(within(card()).getByRole('button', { name: 'Reload' }));

    await waitFor(() => expect(loads).toBe(2));
    await waitFor(() => expect(cardHeading()).toHaveFocus());
    expect(texts()).toEqual(['5+ years of backend experience', 'Microservice architecture', 'English B2+']);
    expect(within(card()).queryByRole('alert')).not.toBeInTheDocument();
    expect(within(card()).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
    expect(cardHeading()).toHaveFocus();
  });

  it('says a move failed on a server error, without Reload', async () => {
    const organization = positionOrganization({ positions: [aPosition({ criteria: THREE })] });
    server.use(sessionContinues(), meReturns(sena), http.post(`${POSITIONS_URL}/p-1/criteria/:criterionId/move`, () => problem(500, 'server-error')), ...organization.handlers);
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Move “English B2+” up' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The criterion could not be moved. Please try again.');
    expect(within(card()).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
  });

  it('drops a move refusal once a newer version of the position is shown', async () => {
    const organization = positionOrganization({ positions: [aPosition({ criteria: THREE })] });
    server.use(sessionContinues(), meReturns(sena), http.post(`${POSITIONS_URL}/p-1/criteria/:criterionId/move`, () => problem(500, 'server-error')), ...organization.handlers);
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Move “English B2+” up' }));
    expect(await within(card()).findByRole('alert')).toHaveTextContent('The criterion could not be moved. Please try again.');

    await user.click(within(card()).getByRole('button', { name: 'Edit “English B2+”' }));
    const dialog = await screen.findByRole('dialog');
    const text = within(dialog).getByRole('textbox', { name: 'Criterion' });
    await user.clear(text);
    await user.type(text, 'English C1');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(texts()[2]).toBe('English C1'));
    // The refusal was about version 100; the edit answered version 101 (spec 0009, review round 1, Low-1).
    await waitFor(() => expect(within(card()).queryByRole('alert')).not.toBeInTheDocument());
  });

  it('shows the card in Turkish, user text as written', async () => {
    const { i18n, container, missingKeys } = show(sena);
    await cardNamed(/^Criteria/);
    await i18n.changeLanguage('tr');

    const region = await cardNamed('Kriterler · 3 · 2 olmazsa olmaz, 1 olsa iyi olur');
    expect(within(region).getByRole('button', { name: 'Kriter ekle' })).toBeInTheDocument();
    expect(rows().map((row) => row.querySelector('.criterion-type-badge')?.textContent)).toEqual(['Olmazsa olmaz', 'Olmazsa olmaz', 'Olsa iyi olur']);
    // Each label names the criterion in the accusative (VERIFY round 1, Info-5).
    expect(within(rows()[1]).getByRole('button', { name: '“Microservice architecture” kriterini yukarı taşı' })).toBeInTheDocument();
    expect(within(rows()[1]).getByRole('button', { name: '“Microservice architecture” kriterini aşağı taşı' })).toBeInTheDocument();
    expect(within(rows()[1]).getByRole('button', { name: '“Microservice architecture” kriterini düzenle' })).toBeInTheDocument();
    expect(within(rows()[1]).getByRole('button', { name: '“Microservice architecture” kriterini kaldır' })).toBeInTheDocument();
    expect(texts()[0]).toBe('5+ years of backend experience');
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it.each([
    ['Draft'],
    ['Open'],
  ] as const)('shows the empty and read-only lines of a %s position in Turkish', async (status) => {
    const { i18n } = show(sena, { criteria: [], status });
    await cardNamed('Criteria');
    await i18n.changeLanguage('tr');

    expect(await cardNamed('Kriterler')).toBeInTheDocument();
    if (status === 'Draft') expect(screen.getByText('Henüz kriter yok')).toBeInTheDocument();
    else {
      expect(screen.getByText('Pozisyon açıldıktan sonra kriterler değişmez.')).toBeInTheDocument();
      expect(screen.getByText('Bu pozisyon için kriter belirlenmedi.')).toBeInTheDocument();
    }
  });
});

describe('Criteria card → Suggest from posting (spec 0014, AC-1, AC-2, AC-8, AC-10)', () => {
  it('offers Suggest from posting to HR on a draft, beside Add criterion', async () => {
    show(sena);

    const region = await cardNamed(/^Criteria/);
    const buttons = within(region.querySelector<HTMLElement>('.criteria-card-actions')!).getAllByRole('button');
    expect(buttons.map((b) => b.textContent)).toEqual(['Suggest from posting', 'Add criterion']);
    expect(buttons[0]).not.toHaveAttribute('aria-disabled');
  });

  it.each([
    ['empty', ''],
    ['spaces only', '   \n  '],
  ])('makes it unavailable when the posting text is %s and says why, while focus can rest on it', async (_, postingText) => {
    const { user, organization, i18n } = show(sena, { postingText });

    const suggest = await within(await cardNamed(/^Criteria/)).findByRole('button', { name: 'Suggest from posting' });
    expect(suggest).toHaveAttribute('aria-disabled', 'true');
    expect(suggest).toHaveAccessibleDescription('Suggestions need a posting text: add it to the draft first.');
    await user.click(suggest);
    expect(suggest).toHaveFocus();
    expect(organization.requests).toEqual([]);

    await i18n.changeLanguage('tr');
    await waitFor(() => expect(within(card()).getByRole('button', { name: 'İlandan öner' })).toHaveAccessibleDescription('Öneri için ilan metni gerekir: önce taslağa ekleyin.'));
  });

  it('makes it unavailable at 30 criteria, saying why', async () => {
    const { user, organization } = show(sena, { criteria: criteriaNamed(30) });

    const suggest = await within(await cardNamed(/^Criteria · 30/)).findByRole('button', { name: 'Suggest from posting' });
    expect(suggest).toHaveAttribute('aria-disabled', 'true');
    expect(suggest).toHaveAccessibleDescription('This position has 30 criteria, the most it can have. Remove one to add another.');
    await user.click(suggest);
    expect(organization.requests).toEqual([]);
  });

  it.each([
    ['the hiring manager on a draft', hilal, 'Draft'],
    ['HR on an open position', sena, 'Open'],
    ['HR on a closed position', mert, 'Closed'],
  ] as const)('is not offered to %s', async (_, person, status) => {
    show(person, { status });

    await cardNamed(/^Criteria/);
    expect(within(card()).queryByRole('button', { name: 'Suggest from posting' })).not.toBeInTheDocument();
  });

  it('marks a criterion that came from an engine suggestion, in words, for everyone who sees the criteria', async () => {
    const criteria = [aCriterion({ id: 'c-1', text: 'Docker' }), aCriterion({ id: 'c-2', text: 'Go', fromSuggestion: true })];
    const { i18n } = show(hilal, { criteria, status: 'Open' });

    await cardNamed(/^Criteria/);
    expect(rows().map((row) => row.querySelector('.criterion-origin')?.textContent ?? null)).toEqual([null, 'From engine suggestion']);
    await i18n.changeLanguage('tr');
    await waitFor(() => expect(rows()[1].querySelector('.criterion-origin')).toHaveTextContent('Motor önerisinden'));
  });
});

describe('Criteria card on its own: its own HR-and-draft check (spec 0014, VERIFY round 1, Info-3)', () => {
  function renderCard(role: Role, status: PositionDetails['status'], postingText = 'We are hiring.') {
    server.use(sessionContinues(), meReturns(sena));
    const i18n = createI18n({});
    const onSuggest = vi.fn();
    render(
      <I18nextProvider i18n={i18n}>
        <AuthProvider>
          <CriteriaCard position={aPosition({ status, postingText })} role={role} onChanged={() => {}} onReload={() => {}} suggest={{ running: false, pending: 0, onSuggest }} />
        </AuthProvider>
      </I18nextProvider>,
    );
    return { onSuggest };
  }

  it.each([
    ['a hiring manager on a draft', 'HiringManager', 'Draft'],
    ['an administrator on a draft', 'Admin', 'Draft'],
    ['HR on an open position', 'HrSpecialist', 'Open'],
    ['HR on a closed position', 'HrManager', 'Closed'],
  ] as const)('offers no Suggest button, and no word about it, to %s even when the page hands it the control', async (_, role, status) => {
    renderCard(role, status, '  ');

    expect(await screen.findByRole('region', { name: /^Criteria/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Suggest from posting' })).not.toBeInTheDocument();
    expect(screen.queryByText('Suggestions need a posting text: add it to the draft first.')).not.toBeInTheDocument();
  });

  it('offers it to HR on a draft, and a press asks', async () => {
    const { onSuggest } = renderCard('HrSpecialist', 'Draft');

    await userEvent.setup().click(await screen.findByRole('button', { name: 'Suggest from posting' }));
    expect(onSuggest).toHaveBeenCalledTimes(1);
  });
});
