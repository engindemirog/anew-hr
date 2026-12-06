import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { ada, anApplication, assessedView, hilal, matchOrganization, meReturns, mert, pipelineOrganization, problem, sam, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { APPLICATIONS_URL, type ApplicationDetails } from './pipelineApi';

function show({ user = sena as CurrentUser, application = anApplication(), route = '/applications/app-1', extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = pipelineOrganization({ applications: [application] });
  server.use(...extra, sessionContinues(), meReturns(user), ...organization.handlers);
  return { ...renderApp(undefined, { route }), organization };
}

const decisions = () => screen.getByRole('group', { name: 'Decisions' });
const info = () => screen.getByRole('region', { name: 'Assessment information' });

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Application (spec 0011, AC-6, AC-7, AC-9, AC-10)', () => {
  it('adds the engine version and the assessment date to the assessment information once assessed (spec 0016)', async () => {
    const match = matchOrganization({ view: assessedView() });
    show({ extra: match.handlers });

    await waitFor(() => expect(info().querySelectorAll('.profile-item')).toHaveLength(7));
    expect(Array.from(info().querySelectorAll('.profile-item'), (item) => item.textContent).slice(5)).toEqual([
      'Engine version1.4.0/match-1 · under human review',
      'AssessedDec 5, 2026',
    ]);
  });

  it('shows the masked heading with its pills, the way back to the pipeline, and the assessment information', async () => {
    show({ application: anApplication({ stage: 'Interview' }) });

    const heading = await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]', level: 2 });
    const badges = heading.nextElementSibling!;
    expect(within(badges as HTMLElement).getByText('Masked screening')).toHaveClass('status-badge', 'masked-badge');
    expect(within(badges as HTMLElement).getByText('Interview')).toHaveClass('status-badge', 'stage-badge');
    expect(screen.getByRole('link', { name: 'Back to the pipeline' })).toHaveAttribute('href', '/positions/p-1/pipeline');
    expect(Array.from(info().querySelectorAll('.profile-item'), (item) => item.textContent)).toEqual([
      'PositionPOZ-2026-001 — Backend Developer',
      'Mask stateMasked — name, age, gender, photo hidden',
      'StageInterview',
      'Applied onDec 1, 2026',
      'EvidenceNo CV',
    ]);
    expect(document.querySelector('.topbar-title')).toHaveTextContent('Hiring pipeline');
  });

  it.each([
    ['Screening', ['Move to Interview', 'Archive']],
    ['Interview', ['Move to Offer', 'Move back to Screening', 'Archive']],
    ['Offer', ['Move to Outcome', 'Move back to Interview', 'Archive']],
    ['Outcome', ['Move back to Offer', 'Archive']],
  ] as const)('offers HR the decisions an application in %s allows: no step back from Screening, none forward from Outcome', async (stage, buttons) => {
    show({ application: anApplication({ stage }) });

    await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' });
    expect(within(decisions()).getAllByRole('button').map((b) => b.textContent)).toEqual(buttons);
    expect(screen.getByRole('region', { name: 'Human decision' })).toHaveTextContent(
      'The engine only suggests and explains; no candidate is rejected automatically. Every decision needs your rationale.',
    );
  });

  it('shows an archived application as ARCHIVED with its reason, offering Restore only', async () => {
    show({ user: mert, application: anApplication({ stage: 'Offer', archived: true, archivedAt: '2026-12-04T10:00:00Z', archiveReason: 'OfferDeclined' }) });

    const heading = await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' });
    expect(within(heading.nextElementSibling as HTMLElement).getByText('Archived')).toHaveClass('status-badge', 'archived-badge');
    expect(within(heading.nextElementSibling as HTMLElement).queryByText('Offer')).not.toBeInTheDocument();
    // Every value of the card is plain text, label left and value right, as brief Screen 1; the pill stays in the heading (VERIFY round 1, Info-4).
    expect(info().querySelector('dd .status-badge')).toBeNull();
    expect(within(info()).getByText('Archive reason').nextElementSibling).toHaveTextContent('Offer declined');
    expect(within(decisions()).getAllByRole('button').map((b) => b.textContent)).toEqual(['Restore']);
  });

  it('after the retention end offers Archive only, and says so', async () => {
    show({ application: anApplication({ stage: 'Interview', retentionEnded: true }) });

    await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' });
    expect(within(decisions()).getAllByRole('button').map((b) => b.textContent)).toEqual(['Archive']);
    expect(screen.getByText('Retention period ended — the application can only be archived')).toBeInTheDocument();
    expect(screen.getByText('Retention period ended')).toHaveClass('status-badge', 'retention-ended');
  });

  it('after the retention end offers nothing on an archived application', async () => {
    show({ application: anApplication({ archived: true, archivedAt: '2026-12-04T10:00:00Z', archiveReason: 'Other', retentionEnded: true }) });

    await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' });
    expect(within(decisions()).queryAllByRole('button')).toEqual([]);
  });

  it('shows the hiring manager everything, read-only: no Human decision panel', async () => {
    show({ user: hilal, application: anApplication({ stage: 'Interview' }) });

    await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' });
    expect(screen.getByRole('region', { name: 'History' })).toBeInTheDocument();
    expect(info()).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Human decision' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Move|Archive|Restore/ })).not.toBeInTheDocument();
  });

  it('shows the history oldest first: date and time, the actor, the action, and the rationale exactly as written', async () => {
    const application: ApplicationDetails = anApplication({
      stage: 'Interview',
      history: [
        { at: '2026-12-01T09:00:00Z', actorName: 'Sena Specialist', action: 'Added', fromStage: null, toStage: 'Screening', archiveReason: null, rationale: null },
        { at: '2026-12-02T09:30:00Z', actorName: 'Mert Manager', action: 'Moved', fromStage: 'Screening', toStage: 'Interview', archiveReason: null, rationale: '<b>Strong</b> answers\nsecond line' },
        { at: '2026-12-03T09:30:00Z', actorName: 'Mert Manager', action: 'Archived', fromStage: 'Interview', toStage: 'Interview', archiveReason: 'NoResponse', rationale: 'No answer for two weeks.' },
        { at: '2026-12-04T09:30:00Z', actorName: 'Sena Specialist', action: 'Restored', fromStage: 'Interview', toStage: 'Interview', archiveReason: null, rationale: 'The candidate answered.' },
      ],
    });
    show({ application });

    const history = await screen.findByRole('region', { name: 'History' });
    const lines = within(history).getAllByRole('listitem');
    expect(lines.map((line) => line.querySelector('.history-action')!.textContent)).toEqual([
      'Added in Screening',
      'Moved Screening → Interview',
      'Archived — No response from the candidate',
      'Restored to Interview',
    ]);
    expect(lines[1].querySelector('.history-meta')).toHaveTextContent('Dec 2, 2026');
    expect(lines[1].querySelector('.history-meta')).toHaveTextContent('Mert Manager');
    expect(lines[1].querySelector('time')).toHaveAttribute('datetime', '2026-12-02T09:30:00Z');
    const rationale = lines[1].querySelector('.history-rationale')!;
    expect(rationale.textContent).toBe('<b>Strong</b> answers\nsecond line');
    expect(rationale.querySelector('b')).toBeNull();
    expect(lines[0].querySelector('.history-rationale')).toBeNull();
  });

  it('shows the loading state', async () => {
    show({
      extra: [
        http.get(`${APPLICATIONS_URL}/:id`, async () => {
          await delay('infinite');
          return HttpResponse.json({});
        }),
      ],
    });

    expect(await screen.findByText('Loading the application…')).toBeInTheDocument();
  });

  it('shows not found for an unknown application, as for one a hiring manager may not see', async () => {
    show({ user: hilal, route: '/applications/app-404' });

    expect(await screen.findByText('This application was not found.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'History' })).not.toBeInTheDocument();
  });

  it.each([ada, sam])('shows $role the no-permission state', async (user) => {
    show({ user, extra: [http.get(`${APPLICATIONS_URL}/:id`, () => problem(403, 'forbidden'))] });

    expect(await screen.findByText('You do not have permission to see this application.')).toBeInTheDocument();
  });

  it('shows the error state and retries from the keyboard', async () => {
    show({ extra: [http.get(`${APPLICATIONS_URL}/:id`, () => HttpResponse.error(), { once: true })] });
    const user = userEvent.setup();

    expect(await screen.findByText('The application could not be loaded.')).toBeInTheDocument();
    screen.getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText('The application could not be loaded.')).not.toBeInTheDocument());
  });

  it('works in Turkish', async () => {
    const { i18n, container, missingKeys } = show({ application: anApplication({ stage: 'Interview', retentionEnded: true }) });
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { name: 'Başvuru #A-0001 · [Maskeli profil]' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Değerlendirme bilgisi' })).toHaveTextContent('Kapalı — ad, yaş, cinsiyet, fotoğraf gizli');
    expect(screen.getByRole('region', { name: 'İnsan kararı' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Arşivle' })).toBeInTheDocument();
    expect(screen.getByText('Saklama süresi doldu — başvuru yalnızca arşivlenebilir')).toBeInTheDocument();
    expect(screen.getByText('Ön değerlendirme aşamasına eklendi')).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});

describe('Application: the Evidence row (spec 0015, AC-7)', () => {
  const evidenceOf = (name: string, label: string) =>
    Array.from(screen.getByRole('region', { name }).querySelectorAll('.profile-item')).find((item) => item.querySelector('dt')?.textContent === label)?.querySelector('dd');

  it.each([
    [sena, 'TextRead', '2026-12-04T10:00:00Z', 'CV on file — text read · Dec 4, 2026'],
    [hilal, 'TextRead', '2026-12-04T10:00:00Z', 'CV on file — text read · Dec 4, 2026'],
    [sena, 'NoTextFound', '2026-12-03T10:00:00Z', 'CV on file — no text found · Dec 3, 2026'],
    [hilal, 'NoTextFound', '2026-12-03T10:00:00Z', 'CV on file — no text found · Dec 3, 2026'],
    [sena, 'None', null, 'No CV'],
    [hilal, 'None', null, 'No CV'],
  ] as const)('shows %o the evidence state %s with its date', async (user, evidence, at, text) => {
    show({ user, application: anApplication({ evidence, evidenceUploadedAt: at }) });

    await screen.findByRole('heading', { name: 'Application #A-0001 · [Masked profile]' });
    expect(evidenceOf('Assessment information', 'Evidence')).toHaveTextContent(text);
  });

  it.each([
    ['TextRead', '2026-12-04T10:00:00Z', 'Özgeçmiş var — metin okundu · 4 Ara 2026'],
    ['NoTextFound', '2026-12-03T10:00:00Z', 'Özgeçmiş var — metin bulunamadı · 3 Ara 2026'],
    ['None', null, 'Özgeçmiş yok'],
  ] as const)('shows %s in Turkish', async (evidence, at, text) => {
    const { i18n, missingKeys } = show({ application: anApplication({ evidence, evidenceUploadedAt: at }) });
    await i18n.changeLanguage('tr');

    await screen.findByRole('heading', { name: 'Başvuru #A-0001 · [Maskeli profil]' });
    expect(evidenceOf('Değerlendirme bilgisi', 'Kanıt')).toHaveTextContent(text);
    expect(missingKeys).toEqual([]);
  });
});
