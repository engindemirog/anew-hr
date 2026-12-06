import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import {
  aMatchRow,
  anApplication,
  anAssessment,
  assessedView,
  engineUnavailable,
  hilal,
  matchOrganization,
  meReturns,
  mert,
  notAssessed,
  pipelineOrganization,
  problem,
  sena,
  sessionContinues,
} from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { MatchAssessmentView } from './matchApi';
import { APPLICATIONS_URL } from './pipelineApi';

const ASSESS_URL = `${APPLICATIONS_URL}/app-1/match-assessments`;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

type Scripted = MatchAssessmentView | Response | (() => Promise<Response>);

function show(person: CurrentUser = sena, { view = notAssessed(), script = [] as Scripted[], before = [] as Parameters<typeof server.use> } = {}) {
  const match = matchOrganization({ view, script });
  const organization = pipelineOrganization({ applications: [anApplication()] });
  server.use(sessionContinues(), meReturns(person), ...before, ...match.handlers, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  return { ...rendered, match, user: userEvent.setup() };
}

const day = (iso: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium' }).format(new Date(iso));
const card = () => screen.findByRole('region', { name: 'Criteria match' });
const rows = () => Array.from(document.querySelectorAll<HTMLElement>('.match-row'));
const status = () => document.querySelector<HTMLElement>('.match-card')!.previousElementSibling as HTMLElement;

describe('Criteria match card (spec 0016, AC-1, AC-4, AC-10)', () => {
  it('sits in the left column above History', async () => {
    show();

    const region = await card();
    const main = region.parentElement!;
    expect(main).toHaveClass('application-main');
    expect(Array.from(main.querySelectorAll(':scope > section h3'), (h) => h.textContent)).toEqual(['Criteria match', 'Interview kit · 0 questions', 'History']);
  });

  it('offers HR the assessment with the paid-call line when nothing was assessed', async () => {
    show();

    const region = await card();
    expect(await within(region).findByText('Not assessed yet.')).toBeInTheDocument();
    const button = within(region).getByRole('button', { name: 'Assess against criteria' });
    expect(button).toHaveClass('button-primary');
    expect(button).not.toHaveAttribute('aria-disabled');
    expect(button).toHaveAccessibleDescription("Sends the masked CV text and the criteria to your organization’s engine provider. This is a paid call.");
  });

  it.each([
    ['NoCv', 'No CV on file.'],
    ['NoText', 'The CV’s text could not be read.'],
    ['NoCriteria', 'The position has no criteria.'],
    ['PositionNotOpen', 'The position is not open.'],
    ['Archived', 'The application is archived.'],
    ['RetentionEnded', 'Retention period ended.'],
  ] as const)('makes the button unavailable with its reason written under it: %s', async (reason, text) => {
    const { match, user } = show(sena, { view: notAssessed('app-1', 'A-0001', reason) });

    const button = await within(await card()).findByRole('button', { name: 'Assess against criteria' });
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(button).toHaveAccessibleDescription(text);
    await user.click(button);
    expect(match.requests.filter((r) => r.method === 'POST')).toEqual([]);
  });

  it('runs with the button saying so and keeping focus, then shows and announces the assessment', async () => {
    let answer: () => void = () => {};
    const gate = new Promise<void>((resolve) => (answer = resolve));
    const { user, match } = show(sena, {
      script: [
        async () => {
          await gate;
          return HttpResponse.json(assessedView());
        },
      ],
    });

    const button = await within(await card()).findByRole('button', { name: 'Assess against criteria' });
    await user.click(button);

    const running = await screen.findByRole('button', { name: 'Assessing… this can take a minute or two' });
    expect(running).toBe(button);
    expect(running).toHaveAttribute('aria-disabled', 'true');
    expect(running).toHaveAttribute('aria-busy', 'true');
    expect(running).toHaveFocus();
    expect(document.querySelector('.match-card')).toHaveAttribute('aria-busy', 'true');
    await user.click(running); // ignored while it runs
    answer();

    await waitFor(() => expect(rows()).toHaveLength(3));
    expect(match.requests.filter((r) => r.method === 'POST')).toEqual([{ method: 'POST', url: ASSESS_URL, body: {} }]);
    await waitFor(() => expect(status()).toHaveTextContent('Assessed: 1 of 3 criteria met.'));
    expect(screen.getByRole('heading', { name: 'Criteria match' })).toHaveFocus();
  });

  it('draws Screen 1: the violet summary, then each row with its criterion, type, verdict, quoted passages, source and explanation', async () => {
    show(sena, { view: assessedView() });

    const region = await card();
    await waitFor(() => expect(rows()).toHaveLength(3));
    expect(region.querySelector('.match-score-figure')).toHaveTextContent('1/3');
    expect(region.querySelector('.match-score-text')).toHaveTextContent('Criteria met — not a single score; each row’s evidence is below. The final decision is a person’s.');
    expect(region.querySelector('.match-counts')).toHaveTextContent('1 uncertain');
    expect(within(region).getByRole('list')).toBeInTheDocument();
    const [met, uncertain, notMet] = rows();
    expect(met).toHaveAccessibleName('5+ years of backend development in C#');
    expect(met.querySelector('.match-criterion-text')).toHaveTextContent('5+ years of backend development in C#');
    expect(met.querySelector('.criterion-type-badge')).toHaveTextContent('Must-have');
    expect(met.querySelector('.verdict-pill')).toHaveTextContent('Met');
    expect(met.querySelector('.verdict-pill')).toHaveClass('verdict-pill-Met');
    const quote = met.querySelector('blockquote')!;
    expect(quote.querySelector('p')).toHaveTextContent('“Backend developer, C# and .NET (2018 – 2024)”');
    expect(quote.querySelector('footer')).toHaveTextContent('— CV, page 2');
    expect(met.querySelector('.match-explanation')).toHaveTextContent('Six years of backend work in C# are listed.');
    expect(uncertain.querySelector('.verdict-pill')).toHaveClass('verdict-pill-Uncertain');
    expect(uncertain.querySelector('blockquote')).toBeNull();
    expect(uncertain.querySelector('.match-not-found')).toHaveTextContent('The engine’s passage was not found in the CV, so this row is shown as uncertain.');
    expect(notMet.querySelector('.verdict-pill')).toHaveTextContent('Not met');
    expect(notMet.querySelector('.criterion-type-badge')).toHaveTextContent('Nice-to-have');
    expect(region.querySelector('.match-meta')).toHaveTextContent(`Assessed by Claude Opus 5.5 · engine 1.4.0/match-1 · ${day('2026-12-05T09:30:00Z')} by Sena Specialist`);
    expect(within(region).getByRole('button', { name: 'Assess again' })).toHaveClass('button-secondary');
    expect(within(met).getByRole('button', { name: 'Record human verdict: 5+ years of backend development in C#' })).toBeInTheDocument();
    expect(region.querySelector('.match-notice')).toHaveTextContent('The engine only assesses and explains; it does not rank, reject or recommend.');
  });

  it('keeps a DOCX passage without a page and the engine’s words as text, never markup', async () => {
    const row = aMatchRow({ passages: [{ text: '<b>Lead</b> engineer', page: null }], explanation: '<img src=x onerror=alert(1)>' });
    show(sena, { view: assessedView(anAssessment({ rows: [row] })) });

    await waitFor(() => expect(rows()).toHaveLength(1));
    expect(rows()[0].querySelector('blockquote p')).toHaveTextContent('“<b>Lead</b> engineer”');
    expect(rows()[0].querySelector('footer')).toHaveTextContent(/^— CV$/);
    expect(rows()[0].querySelector('.match-explanation')).toHaveTextContent('<img src=x onerror=alert(1)>');
    expect(document.querySelector('.match-card img, .match-card b')).toBeNull();
  });

  it('shows a human verdict beside the engine’s, labelled as human, and counts it in the summary', async () => {
    const rows3 = anAssessment().rows.map((row, index) =>
      index === 1 ? { ...row, humanVerdict: { verdict: 'Met' as const, note: 'Runs our cluster, shown in the interview.', actorName: 'Mert Manager', at: '2026-12-05T09:45:00Z' } } : row,
    );
    show(sena, { view: assessedView(anAssessment({ rows: rows3 })) });

    await waitFor(() => expect(rows()).toHaveLength(3));
    const human = rows()[1].querySelector('.match-human')!;
    expect(human).toHaveTextContent(`Human verdict: Met — Runs our cluster, shown in the interview. · Mert Manager, ${day('2026-12-05T09:45:00Z')}`);
    expect(rows()[1].querySelectorAll('.verdict-pill')[0]).toHaveTextContent('Uncertain');
    expect(document.querySelector('.match-score-figure')).toHaveTextContent('2/3');
    expect(document.querySelector('.match-counts')).toHaveTextContent('1 by a person');
  });

  it('says when an assessment was made with an earlier engine version', async () => {
    show(sena, { view: assessedView(anAssessment({ earlierEngineVersion: true, engineVersion: '1.2.0/match-1' })) });

    expect(await screen.findByText('Made with an earlier engine version (1.2.0/match-1). Assess again to use the current one.')).toBeInTheDocument();
  });

  it.each([
    ['CvReplaced', 'The CV this assessment read was replaced, so its passages and explanations were deleted. Assess again to read the new CV.', null, true],
    ['CvRemoved', 'The CV this assessment read was removed, so its passages and explanations were deleted.', 'NoCv', true],
    ['RetentionEnded', 'The retention period has ended: no verdict, passage or explanation is shown.', 'RetentionEnded', true],
  ] as const)('shows no row when the evidence is gone: %s', async (evidence, text, unavailable, again) => {
    show(sena, { view: assessedView(anAssessment({ evidence, rows: [], summary: null }), unavailable) });

    const region = await card();
    expect(await within(region).findByText(text)).toBeInTheDocument();
    expect(rows()).toEqual([]);
    expect(region.querySelector('.match-summary')).toBeNull();
    expect(within(region).queryByRole('button', { name: /Record human verdict/ })).toBeNull();
    const button = within(region).getByRole('button', { name: 'Assess again' });
    expect(button.hasAttribute('aria-disabled')).toBe(unavailable !== null && again);
  });

  it('shows a load error with Try again, which loads the card again', async () => {
    let fail = true;
    const { user } = show(sena, {
      before: [http.get(`${APPLICATIONS_URL}/app-1/match-assessment`, () => (fail ? problem(500, 'server') : HttpResponse.json(notAssessed())))],
    });

    const region = await card();
    expect(await within(region).findByText('The criteria match could not be loaded.')).toBeInTheDocument();
    fail = false;
    await user.click(within(region).getByRole('button', { name: 'Try again' }));
    expect(await within(region).findByText('Not assessed yet.')).toBeInTheDocument();
  });

  it.each([
    ['assessed', assessedView()],
    ['not assessed', notAssessed()],
  ] as const)('is read-only for the Hiring Manager (%s): no assess, re-assess or human-verdict button', async (_, view: MatchAssessmentView) => {
    show(hilal, { view });

    const region = await card();
    await waitFor(() => expect(region.querySelector('.match-line, .match-row')).not.toBeNull());
    expect(within(region).queryAllByRole('button')).toEqual([]);
    if (view.assessment) expect(rows()).toHaveLength(3);
    else expect(within(region).getByText('Not assessed yet.')).toBeInTheDocument();
  });

  it('shows everything in Turkish', async () => {
    const rows3 = anAssessment().rows.map((row, index) =>
      index === 0 ? { ...row, humanVerdict: { verdict: 'NotMet' as const, note: 'Mülakatta doğrulanamadı.', actorName: 'Mert Manager', at: '2026-12-05T09:45:00Z' } } : row,
    );
    const { i18n, container } = show(mert, { view: assessedView(anAssessment({ rows: rows3, earlierEngineVersion: true })) });
    await i18n.changeLanguage('tr');

    const region = await screen.findByRole('region', { name: 'Kriter eşleşmesi' });
    await waitFor(() => expect(rows()).toHaveLength(3));
    expect(rows().map((row) => row.querySelector('.verdict-pill')?.textContent)).toEqual(['Karşılıyor', 'Belirsiz', 'Karşılamıyor']);
    expect(rows()[0].querySelector('footer')).toHaveTextContent('— özgeçmiş, sayfa 2');
    expect(rows()[0].querySelector('.criterion-type-badge')).toHaveTextContent('Olmazsa olmaz');
    expect(rows()[0].querySelector('.match-human')).toHaveTextContent('İnsan kararı: Karşılamıyor — Mülakatta doğrulanamadı.');
    expect(region.querySelector('.match-score-text')).toHaveTextContent('Kriter karşılanıyor — tek bir puan değil');
    expect(region.querySelector('.match-counts')).toHaveTextContent('1 belirsiz · 1 tanesi insan kararı');
    expect(within(region).getByRole('button', { name: 'Yeniden değerlendir' })).toBeInTheDocument();
    expect(within(rows()[1]).getByRole('button', { name: 'İnsan kararı kaydet: Kubernetes in production' })).toBeInTheDocument();
    expect(region.querySelector('.match-meta')).toHaveTextContent(`Claude Opus 5.5 ile değerlendirildi · motor 1.4.0/match-1 · ${day('2026-12-05T09:30:00Z', 'tr')} · Sena Specialist`);
    const info = screen.getByRole('region', { name: 'Değerlendirme bilgisi' });
    expect(info).toHaveTextContent('Motor sürümü1.4.0/match-1 · insan denetiminde');
    expect(rawKeysIn(container)).toEqual([]);
  });
});

describe('Assessing and assessing again (spec 0016, AC-4, AC-5, AC-10)', () => {
  it.each([
    ['NotConfigured', 'The engine is not set up. An Administrator sets up the engine provider.'],
    ['KeyRejected', 'The engine provider refused the request. Ask an Administrator to check the engine provider.'],
    ['ModelNotAvailable', 'The engine provider refused the request. Ask an Administrator to check the engine provider.'],
    ['Unreachable', 'The engine provider could not be reached. Nothing was assessed. Try again later.'],
    ['RateLimited', 'The engine provider is busy right now. Nothing was assessed. Try again later.'],
    ['TimeLimit', 'The engine took too long to answer. Nothing was assessed. Try again later.'],
    ['InvalidAnswer', 'The engine’s answer could not be used; nothing was assessed. Try again.'],
  ])('announces an engine with no answer (%s) and keeps the earlier assessment below', async (reason, text) => {
    const { user } = show(sena, { view: assessedView(), script: [engineUnavailable(reason)] });

    const region = await card();
    await user.click(await within(region).findByRole('button', { name: 'Assess again' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'Assess again?' })).getByRole('button', { name: 'Assess again' }));

    expect(await within(region).findByRole('alert')).toHaveTextContent(text);
    expect(rows()).toHaveLength(3);
  });

  it.each([
    [problem(500, 'server'), 'The assessment could not be made. Nothing was stored. Try again.', false],
    [problem(409, 'match.running'), 'An assessment of this application is already running. Wait for it to finish.', false],
    [problem(409, 'match.changed'), 'The CV, the criteria or the application changed while the engine worked. Nothing was stored. Reload, then assess again.', true],
    [problem(409, 'match.no-cv'), 'There is no CV on file, so the application was not assessed.', true],
  ])('announces a refusal, with Reload where the view is outdated', async (answer, text, reload) => {
    const { user, match } = show(sena, { script: [answer] });

    const region = await card();
    await user.click(await within(region).findByRole('button', { name: 'Assess against criteria' }));

    expect(await within(region).findByRole('alert')).toHaveTextContent(text);
    const reloadButton = within(region).queryByRole('button', { name: 'Reload' });
    expect(reloadButton !== null).toBe(reload);
    if (reloadButton) {
      const gets = match.requests.filter((r) => r.method === 'GET').length;
      await user.click(reloadButton);
      await waitFor(() => expect(match.requests.filter((r) => r.method === 'GET').length).toBe(gets + 1));
    }
  });
});
