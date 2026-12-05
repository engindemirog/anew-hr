import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { aMaskedApplication, aPosition, hilal, meReturns, mert, positionOrganization, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { MaskedApplication } from './candidateApi';
import { POSITIONS_URL, type PositionStatus } from './positionBadges';

const two: MaskedApplication[] = [
  aMaskedApplication({ id: 'app-2', candidateBusinessId: 'A-0002', appliedAt: '2026-12-04T15:00:00Z' }),
  aMaskedApplication({ id: 'app-1', candidateBusinessId: 'A-0001', appliedAt: '2026-12-01T09:00:00Z' }),
];

function show({ status = 'Open' as PositionStatus, applications = two, user = sena, extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = positionOrganization({ positions: [aPosition({ status })], applications: { 'p-1': applications } });
  server.use(...extra, sessionContinues(), meReturns(user), ...organization.handlers);
  return renderApp(undefined, { route: '/positions/p-1' });
}

describe('Position details → Applications (spec 0010, AC-7, AC-10)', () => {
  it.each([sena, mert, hilal])('shows $role every application masked: #id, [Masked profile], stage, applied date, and the notice', async (user) => {
    show({ user });

    const card = await screen.findByRole('region', { name: 'Applications · 2 in total' });
    const cards = within(card).getAllByRole('listitem');
    expect(cards.map((item) => item.textContent)).toEqual(['#A-0002[Masked profile]ScreeningApplied Dec 4, 2026', '#A-0001[Masked profile]ScreeningApplied Dec 1, 2026']);
    expect(within(cards[0]).getByText('#A-0002')).toHaveClass('masked-id');
    expect(within(cards[0]).getByText('[Masked profile]').tagName).toBe('STRONG');
    expect(within(cards[0]).getByText('Screening')).toHaveClass('status-badge', 'stage-badge');
    expect(within(card).getByText('Masked screening')).toHaveClass('status-badge', 'masked-badge');
    expect(within(card).getByText('Identity stays hidden during screening. No candidate is removed without a human decision.')).toHaveClass('masked-notice');
    // Spec 0011 (User experience, Flow): each card opens its Application screen, and the card links to the
    // position's pipeline; spec 0010's cards linked nowhere. No other link, no button.
    expect(within(card).getAllByRole('link').map((link) => [link.getAttribute('aria-label') ?? link.textContent, link.getAttribute('href')])).toEqual([
      ['Open pipeline', '/positions/p-1/pipeline'],
      ['Application #A-0002, Screening', '/applications/app-2'],
      ['Application #A-0001, Screening', '/applications/app-1'],
    ]);
    expect(within(card).queryByRole('button')).not.toBeInTheDocument();
  });

  it('sits below the Criteria card', async () => {
    show();

    const applications = await screen.findByRole('region', { name: 'Applications · 2 in total' });
    const criteria = screen.getByRole('region', { name: 'Criteria' });
    expect(criteria.compareDocumentPosition(applications) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it.each(['Open', 'Closed'] as const)('says there is none yet on an %s position', async (status) => {
    show({ status, applications: [] });

    const card = await screen.findByRole('region', { name: 'Applications' });
    expect(await within(card).findByText('No applications yet.')).toBeInTheDocument();
    expect(within(card).queryByText('Masked screening')).not.toBeInTheDocument();
    expect(within(card).getByText('Identity stays hidden during screening. No candidate is removed without a human decision.')).toBeInTheDocument();
  });

  it('says applications come once a draft is open, without asking the server', async () => {
    let asked = false;
    show({
      status: 'Draft',
      extra: [
        http.get(`${POSITIONS_URL}/:id/applications`, () => {
          asked = true;
          return HttpResponse.json({ applications: [] });
        }),
      ],
    });

    const card = await screen.findByRole('region', { name: 'Applications' });
    expect(within(card).getByText('Applications can be added once the position is open.')).toBeInTheDocument();
    expect(asked).toBe(false);
  });

  it('shows the loading state with the details', async () => {
    show({
      extra: [
        http.get(`${POSITIONS_URL}/:id/applications`, async () => {
          await delay('infinite');
          return HttpResponse.json({});
        }),
      ],
    });

    const card = await screen.findByRole('region', { name: 'Applications' });
    expect(within(card).getByRole('status')).toHaveTextContent('Loading the applications…');
  });

  it('shows an error with a retry that loads the applications', async () => {
    let failing = true;
    show({
      extra: [
        http.get(`${POSITIONS_URL}/:id/applications`, () => (failing ? HttpResponse.error() : HttpResponse.json({ applications: two }))),
      ],
    });
    const user = userEvent.setup();

    const card = await screen.findByRole('region', { name: 'Applications' });
    expect(await within(card).findByText('The applications could not be loaded.')).toBeInTheDocument();
    failing = false;
    await user.click(within(card).getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('region', { name: 'Applications · 2 in total' })).toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { i18n, container, missingKeys } = show();
    await i18n.changeLanguage('tr');

    const card = await screen.findByRole('region', { name: 'Başvurular · toplam 2' });
    expect(within(card).getAllByRole('listitem')[0]).toHaveTextContent('#A-0002[Maskeli profil]Ön değerlendirmeBaşvuru: 4 Ara 2026');
    expect(within(card).getByText('Maskeli ilk değerlendirme')).toBeInTheDocument();
    expect(within(card).getByText('Kimlik, ön değerlendirme süresince gizli kalır. Hiçbir aday insan kararı olmadan elenmez.')).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('says a draft waits in Turkish', async () => {
    const { i18n } = show({ status: 'Draft' });
    await i18n.changeLanguage('tr');
    expect(await screen.findByText('Başvurular, pozisyon açıldıktan sonra eklenebilir.')).toBeInTheDocument();
  });
});
