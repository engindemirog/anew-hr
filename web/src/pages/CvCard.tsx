import { useEffect, useId, useRef, useState, type ChangeEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { CvTextBadge } from './cvBadges';
import { CV_ACCEPT, CV_MAX_BYTES, cvApi, formatSize, isCvRefusal, saveFile, type CandidateCv, type CvEvidenceText } from './cvApi';
import { RemoveCvDialog } from './RemoveCvDialog';

type CardState = { kind: 'loading' } | { kind: 'error' } | { kind: 'loaded'; cv: CandidateCv };
type Evidence = { kind: 'hidden' } | { kind: 'loading' } | { kind: 'shown'; text: CvEvidenceText } | { kind: 'error' };
type Message = { tone: 'info' | 'error'; text: string; reload?: boolean; at: number };

interface CvCardProps {
  candidateId: string;
  businessId: string;
}

/**
 * The CV card of the Candidate record (spec 0015, User experience): No CV yet with Upload CV; a CV on file with its
 * format, size, pages, upload and text state, Download original, the masked evidence text as a disclosure, Replace
 * and Remove; after the retention end only Remove. Choosing a file uploads it at once. Results and refusals are
 * announced politely in the card; a busy file button keeps its focus (aria-disabled, guarded while in flight).
 */
export function CvCard({ candidateId, businessId }: CvCardProps) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const headingId = useId();
  const formatsId = useId();
  const evidenceId = useId();
  const noTextId = useId();
  const [state, setState] = useState<CardState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [busy, setBusy] = useState<'upload' | 'replace' | 'download'>();
  const inFlight = useRef(false);
  const [message, setMessage] = useState<Message>();
  const [evidence, setEvidence] = useState<Evidence>({ kind: 'hidden' });
  const [removing, setRemoving] = useState(false);
  const fileInput = useRef<HTMLInputElement>(null);
  const pending = useRef<'upload' | 'replace'>('upload');
  const headingRef = useRef<HTMLHeadingElement>(null);
  const focusHeading = useRef(false);

  useEffect(() => {
    let current = true;
    cvApi
      .get(api, candidateId)
      .then((cv) => {
        if (current) setState({ kind: 'loaded', cv });
      })
      .catch(() => {
        if (current) setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, candidateId, attempt]);

  // After the card changed under the person's focus (a file stored, a CV removed), focus goes to the card's heading,
  // once the new card has rendered (a passive effect, after a dialog's own cleanup).
  useEffect(() => {
    if (state.kind === 'loaded' && focusHeading.current) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
  }, [state]);

  const announce = (tone: Message['tone'], text: string, reload = false) => setMessage((previous) => ({ tone, text, reload, at: (previous?.at ?? 0) + 1 }));

  const refusalText = (error: unknown, fallback: string) => {
    const code = error instanceof ApiError ? error.code : undefined;
    return isCvRefusal(code) ? { text: t(`errors.cvs.${code.slice('cvs.'.length)}`), reload: code === 'cvs.changed' || code === 'cvs.already-exists' } : { text: fallback, reload: false };
  };

  const loaded = (cv: CandidateCv, text: string) => {
    setEvidence({ kind: 'hidden' });
    focusHeading.current = true;
    setState({ kind: 'loaded', cv });
    announce('info', text);
  };

  const reload = () => {
    setMessage(undefined);
    setEvidence({ kind: 'hidden' });
    setRemoving(false);
    focusHeading.current = true;
    setState({ kind: 'loading' });
    setAttempt((value) => value + 1);
  };

  const chooseFile = (kind: 'upload' | 'replace') => {
    if (inFlight.current) return;
    pending.current = kind;
    fileInput.current?.click();
  };

  async function onFile(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file || inFlight.current || state.kind !== 'loaded') return;
    if (file.size > CV_MAX_BYTES) {
      // Refused here with the server's own message (VERIFY F1): a body over the server's limit is never sent.
      announce('error', t('errors.cvs.too-large'));
      return;
    }
    const kind = pending.current;
    const cvId = state.cv.cvId;
    inFlight.current = true;
    setBusy(kind);
    announce('info', t('cv.uploading'));
    try {
      const next = kind === 'replace' && cvId ? await cvApi.replace(api, candidateId, cvId, file) : await cvApi.upload(api, candidateId, file);
      loaded(next, t(kind === 'replace' ? 'cv.replaced' : 'cv.uploaded'));
    } catch (error) {
      const refused = refusalText(error, t('cv.serverError'));
      announce('error', refused.text, refused.reload);
    } finally {
      inFlight.current = false;
      setBusy(undefined);
    }
  }

  async function download(cvId: string) {
    if (inFlight.current) return;
    inFlight.current = true;
    setBusy('download');
    try {
      const { blob, fileName } = await cvApi.original(api, candidateId, cvId);
      saveFile(blob, fileName ?? `${businessId}-cv`);
    } catch (error) {
      const refused = refusalText(error, t('cv.downloadError'));
      announce('error', refused.text, refused.reload);
    } finally {
      inFlight.current = false;
      setBusy(undefined);
    }
  }

  async function toggleEvidence(cvId: string) {
    if (evidence.kind === 'shown' || evidence.kind === 'error') {
      setEvidence({ kind: 'hidden' });
      return;
    }
    if (evidence.kind === 'loading') return;
    setEvidence({ kind: 'loading' });
    try {
      setEvidence({ kind: 'shown', text: await cvApi.evidenceText(api, candidateId, cvId) });
    } catch (error) {
      setEvidence({ kind: 'error' });
      const refused = refusalText(error, t('cv.evidence.error'));
      announce('error', refused.text, refused.reload);
    }
  }

  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const cv = state.kind === 'loaded' ? state.cv : undefined;
  const view = cv?.cv;
  const fileButton = (kind: 'upload' | 'replace') => (
    <button
      type="button"
      className={kind === 'upload' ? 'button-primary button-inline' : 'button-secondary'}
      aria-describedby={formatsId}
      aria-disabled={busy !== undefined || undefined}
      aria-busy={busy === kind || undefined}
      onClick={() => chooseFile(kind)}
    >
      {busy === kind ? t('cv.uploadingShort') : t(kind === 'upload' ? 'cv.upload' : 'cv.replace')}
    </button>
  );

  return (
    <section className="card details-card cv-card" aria-labelledby={headingId}>
      <h3 id={headingId} ref={headingRef} tabIndex={-1} className="card-title details-card-title">
        {t('cv.title')}
      </h3>
      <div role="status" aria-live="polite" className="cv-status">
        {state.kind === 'loading' && <p className="cv-note">{t('cv.loading')}</p>}
        {message && (
          <p className={`form-message form-message-${message.tone}`} key={message.at}>
            {message.text}
          </p>
        )}
      </div>
      {message?.reload && (
        <div className="inline-controls">
          <button type="button" className="button-secondary" onClick={reload}>
            {t('cv.reload')}
          </button>
        </div>
      )}
      {state.kind === 'error' && (
        <>
          <p className="form-message form-message-error">{t('cv.loadError')}</p>
          <div className="inline-controls">
            <button type="button" className="button-secondary" onClick={reload}>
              {t('cv.retry')}
            </button>
          </div>
        </>
      )}
      {cv && (
        <input
          ref={fileInput}
          type="file"
          accept={CV_ACCEPT}
          className="visually-hidden"
          tabIndex={-1}
          aria-hidden="true"
          onChange={(event) => void onFile(event)}
        />
      )}
      {cv && cv.retentionEnded && (
        <p className="cv-note">{cv.cvId ? t('cv.retentionEnded') : t('cv.retentionEndedNoCv')}</p>
      )}
      {cv && !cv.cvId && (
        <>
          <p className="cv-note">{t('cv.none')}</p>
          {!cv.retentionEnded && (
            <div className="details-actions">
              <p id={formatsId} className="cv-formats">
                {t('cv.formats')}
              </p>
              <div className="inline-controls">{fileButton('upload')}</div>
            </div>
          )}
        </>
      )}
      {cv && view && (
        <>
          <dl className="details-list candidate-details-list">
            <div>
              <dt>{t('cv.format')}</dt>
              <dd>{t(`cv.formatName.${view.format}`)}</dd>
            </div>
            <div>
              <dt>{t('cv.size')}</dt>
              <dd>{formatSize(view.sizeBytes, i18n.language)}</dd>
            </div>
            {view.pageCount !== null && (
              <div>
                <dt>{t('cv.pages')}</dt>
                <dd>{view.pageCount}</dd>
              </div>
            )}
            <div>
              <dt>{t('cv.uploadedOn')}</dt>
              <dd>{t('cv.uploadedValue', { date: day(view.uploadedAt), name: view.uploadedByName })}</dd>
            </div>
            <div>
              <dt>{t('cv.text')}</dt>
              <dd className="candidate-badge-line">
                <CvTextBadge state={view.textState} />
              </dd>
            </div>
          </dl>
          {view.textState === 'NoTextFound' && (
            <p id={noTextId} className="cv-note">
              {t('cv.noTextNotice')}
            </p>
          )}
          {view.textState === 'TextRead' && (
            <>
              <button
                type="button"
                className="button-link cv-disclosure"
                aria-expanded={evidence.kind !== 'hidden'}
                aria-controls={evidenceId}
                onClick={() => void toggleEvidence(view.cvId)}
              >
                {evidence.kind === 'hidden' ? t('cv.evidence.show') : t('cv.evidence.hide')}
              </button>
              <div
                id={evidenceId}
                role="region"
                aria-label={t('cv.evidence.label')}
                hidden={evidence.kind === 'hidden'}
                className="cv-evidence"
                // The text scrolls inside the card when it is long: the region takes focus so the keyboard can scroll it.
                tabIndex={evidence.kind === 'shown' ? 0 : undefined}
              >
                {evidence.kind === 'loading' && <p className="cv-note">{t('cv.evidence.loading')}</p>}
                {evidence.kind === 'shown' && (
                  <>
                    <p className="cv-evidence-risk">{t('cv.evidence.risk')}</p>
                    {evidence.text.sections.map((section) => (
                      <div key={section.number} className="cv-evidence-section">
                        {evidence.text.format === 'Pdf' && <h4 className="cv-evidence-page">{t('cv.evidence.page', { number: String(section.number) })}</h4>}
                        {/* The masked text is a text node: markup in it shows as written (BR-12b); line breaks are kept by CSS. */}
                        <p className="cv-evidence-text">{section.text}</p>
                      </div>
                    ))}
                  </>
                )}
              </div>
            </>
          )}
          <div className="details-actions">
            <p id={formatsId} className="cv-formats">
              {t('cv.formats')}
            </p>
            <div className="inline-controls cv-actions">
              <button
                type="button"
                className="button-secondary"
                aria-disabled={busy !== undefined || undefined}
                aria-busy={busy === 'download' || undefined}
                onClick={() => void download(view.cvId)}
              >
                {t('cv.download')}
              </button>
              {fileButton('replace')}
              <button type="button" className="button-danger" aria-disabled={busy !== undefined || undefined} onClick={() => !inFlight.current && setRemoving(true)}>
                {t('cv.removeButton')}
              </button>
            </div>
          </div>
        </>
      )}
      {cv && cv.cvId && !view && (
        <div className="details-actions">
          <div className="inline-controls cv-actions">
            <button type="button" className="button-danger" onClick={() => setRemoving(true)}>
              {t('cv.removeButton')}
            </button>
          </div>
        </div>
      )}
      {removing && cv?.cvId && (
        <RemoveCvDialog
          candidateId={candidateId}
          businessId={businessId}
          cvId={cv.cvId}
          onClose={() => setRemoving(false)}
          onRemoved={(next) => {
            setRemoving(false);
            loaded(next, t('cv.removed'));
          }}
          onReload={reload}
        />
      )}
    </section>
  );
}
