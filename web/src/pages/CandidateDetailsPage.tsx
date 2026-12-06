import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { PlusIcon } from '../shell/icons';
import { AddToPositionDialog } from './AddToPositionDialog';
import { candidateUrl, formatDate, type CandidateDetails } from './candidateApi';
import { ConsentBadge, RetentionEndedBadge, StageBadge } from './candidateBadges';
import { ConsentDialog } from './ConsentDialog';
import { CvCard } from './CvCard';
import { BusinessId } from './positionBadges';

type DetailsState = { kind: 'loading' } | { kind: 'loaded'; candidate: CandidateDetails } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };

/**
 * Recruiting → Candidates → Candidate record (spec 0010, Requirements 4–6), as Position details: the contact
 * card, the KVKK card (consent with its date, retention end) with Record consent change, and the candidate's
 * applications with Add to position. HR only; the server refuses everyone else.
 */
export function CandidateDetailsPage() {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const { id = '' } = useParams();
  const contactId = useId();
  const kvkkId = useId();
  const applicationsId = useId();
  const retentionNoteId = useId();
  const [state, setState] = useState<DetailsState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [dialog, setDialog] = useState<'consent' | 'add'>();
  const [done, setDone] = useState<{ text: string; at: number }>();
  const headingRef = useRef<HTMLHeadingElement>(null);
  const focusHeading = useRef(false);

  useEffect(() => {
    let current = true;
    api
      .request<CandidateDetails>(candidateUrl(id))
      .then((candidate) => {
        if (current) setState({ kind: 'loaded', candidate });
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 404) setState({ kind: 'not-found' });
        else if (error instanceof ApiError && error.status === 403) setState({ kind: 'forbidden' });
        else setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, id, attempt]);

  // After a reload from a dialog the dialog is gone and the page no longer inert: focus goes to the heading
  // (a passive effect, after the dialog's own cleanup; as Position details).
  useEffect(() => {
    if (state.kind === 'loaded' && focusHeading.current) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
  }, [state]);

  const reload = () => {
    setDone(undefined);
    focusHeading.current = true;
    setDialog(undefined);
    setAttempt((value) => value + 1);
  };
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const announce = (text: string) => setDone((previous) => ({ text, at: (previous?.at ?? 0) + 1 }));

  const candidate = state.kind === 'loaded' ? state.candidate : undefined;
  return (
    <section aria-labelledby="candidate-details-heading" className="page candidate-details-page">
      <p className="back-link">
        <Link to="/candidates">{t('candidateRecord.back')}</Link>
      </p>
      <h2 id="candidate-details-heading" tabIndex={-1} ref={headingRef} className="position-heading">
        {candidate ? (
          <>
            {candidate.fullName} — <BusinessId value={candidate.businessId} />
          </>
        ) : (
          t('candidateRecord.heading')
        )}
      </h2>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('candidateRecord.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('candidateRecord.error')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('candidateRecord.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('candidateRecord.noPermission')}</p>}
        {done && (
          <p className="form-message form-message-info" key={done.at}>
            {done.text}
          </p>
        )}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('candidateRecord.retry')}
        </button>
      )}
      {candidate && (
        <>
          <div className="candidate-cards">
            <section className="card details-card" aria-labelledby={contactId}>
              <h3 id={contactId} className="card-title details-card-title">
                {t('candidateRecord.contact')}
              </h3>
              <dl className="details-list candidate-details-list">
                <div>
                  <dt>{t('candidateRecord.email')}</dt>
                  <dd className={candidate.email ? undefined : 'cell-muted'}>{candidate.email ?? t('candidateRecord.none')}</dd>
                </div>
                <div>
                  <dt>{t('candidateRecord.phone')}</dt>
                  <dd className={candidate.phone ? undefined : 'cell-muted'}>{candidate.phone ?? t('candidateRecord.none')}</dd>
                </div>
                <div>
                  <dt>{t('candidateRecord.source')}</dt>
                  <dd>{t(`candidateSource.${candidate.source}`)}</dd>
                </div>
                <div>
                  <dt>{t('candidateRecord.added')}</dt>
                  {/* Spec 0022: an imported candidate's origin, beside the date added. */}
                  <dd>{candidate.addedByImport ? `${day(candidate.createdAt)} · ${t('import.byImport')}` : day(candidate.createdAt)}</dd>
                </div>
              </dl>
            </section>
            <section className="card details-card" aria-labelledby={kvkkId}>
              <h3 id={kvkkId} className="card-title details-card-title">
                {t('candidateRecord.kvkk')}
              </h3>
              <dl className="details-list candidate-details-list">
                <div>
                  <dt>{t('candidateRecord.consent')}</dt>
                  <dd className="candidate-badge-line">
                    <ConsentBadge status={candidate.consentStatus} />
                    {candidate.consentDate && <span>{t('candidateRecord.consentSince', { date: formatDate(candidate.consentDate, i18n.language) })}</span>}
                  </dd>
                </div>
                <div>
                  <dt>{t('candidateRecord.retentionEnd')}</dt>
                  <dd className="candidate-badge-line">
                    <span>{formatDate(candidate.retentionEndsOn, i18n.language)}</span>
                    {candidate.retentionEnded && <RetentionEndedBadge />}
                  </dd>
                </div>
              </dl>
              <div className="details-actions">
                <div className="inline-controls">
                  <button type="button" className="button-secondary" onClick={() => setDialog('consent')}>
                    {t('candidateRecord.changeConsent')}
                  </button>
                </div>
              </div>
            </section>
            <CvCard candidateId={candidate.id} businessId={candidate.businessId} />
          </div>
          <section className="card candidate-applications-card" aria-labelledby={applicationsId}>
            <div className="criteria-card-header">
              <h3 id={applicationsId} className="card-title criteria-card-title">
                {t('candidateRecord.applications')}
                {candidate.applications.length > 0 && (
                  <>
                    {' · '}
                    <span className="criteria-counts">{t('candidateRecord.applicationsCount', { count: String(candidate.applications.length) })}</span>
                  </>
                )}
              </h3>
              <button
                type="button"
                className="button-primary button-inline candidate-add"
                aria-disabled={candidate.retentionEnded || undefined}
                aria-describedby={candidate.retentionEnded ? retentionNoteId : undefined}
                onClick={() => {
                  if (!candidate.retentionEnded) setDialog('add');
                }}
              >
                <PlusIcon />
                {t('candidateRecord.addToPosition')}
              </button>
            </div>
            {candidate.retentionEnded && (
              <p id={retentionNoteId} className="criteria-line">
                {t('candidateRecord.retentionEndedNoAdd')}
              </p>
            )}
            {candidate.applications.length === 0 ? (
              <p className="criteria-empty">{t('candidateRecord.noApplications')}</p>
            ) : (
              <ul className="candidate-application-list">
                {candidate.applications.map((application) => (
                  <li key={application.id} className="candidate-application-row">
                    <span className="candidate-application-position">
                      <Link to={`/positions/${application.positionId}`}>
                        <BusinessId value={application.positionBusinessId} /> {application.positionTitle}
                      </Link>
                    </span>
                    <StageBadge stage={application.stage} />
                    <span className="candidate-application-date">
                      {t('applications.applied', { date: day(application.appliedAt) })}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}
      {dialog === 'consent' && candidate && (
        <ConsentDialog
          candidate={candidate}
          onClose={() => setDialog(undefined)}
          onDone={(next) => {
            setDialog(undefined);
            setState({ kind: 'loaded', candidate: next });
            announce(t('candidateRecord.consentRecorded', { status: t(`consentStatus.${next.consentStatus}`) }));
          }}
          onReload={reload}
        />
      )}
      {dialog === 'add' && candidate && (
        <AddToPositionDialog
          candidate={candidate}
          onClose={() => setDialog(undefined)}
          onDone={(next, position) => {
            setDialog(undefined);
            setState({ kind: 'loaded', candidate: next });
            announce(t('candidateRecord.applicationAdded', { candidate: next.businessId, position: position.businessId }));
          }}
        />
      )}
    </section>
  );
}
