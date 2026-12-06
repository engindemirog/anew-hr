import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ComparisonCell } from './comparisonApi';
import { VerdictPill } from './verdictBadges';

interface EvidenceDisclosureProps {
  cell: ComparisonCell;
  criterion: string;
  businessId: string;
  /** False where the host already shows "Engine: …" beside the verdict (the Candidate summary block, spec 0019); default true. */
  engineLine?: boolean;
}

/**
 * A cell's **Show evidence** (spec 0017, Cells): closed by default; open, it shows exactly what the application's Criteria
 * match card shows for the row — the passages quoted as written with "— CV, page n" / "— CV", the explanation, the
 * passage-not-found line, the engine's verdict when a person's differs, and the person's verdict with note, author and
 * time. Nothing is fetched: the words came with the comparison. Focus stays on the button when it toggles. A host that
 * shows the engine's verdict itself passes `engineLine={false}`, so the line is not shown twice.
 */
export function EvidenceDisclosure({ cell, criterion, businessId, engineLine = true }: EvidenceDisclosureProps) {
  const { t, i18n } = useTranslation();
  const [open, setOpen] = useState(false);
  const panelId = useId();
  const row = cell.evidence;
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  return (
    <div className="comparison-disclosure">
      <button
        type="button"
        className="button-secondary comparison-toggle"
        aria-expanded={open}
        aria-controls={panelId}
        aria-label={t(open ? 'comparison.hideLabel' : 'comparison.showLabel', { criterion, businessId })}
        onClick={() => setOpen((value) => !value)}
      >
        {open ? t('comparison.hide') : t('comparison.show')}
      </button>
      <div id={panelId} className="comparison-evidence" hidden={!open}>
        {open && (
          <>
            {row.passages.map((passage, index) => (
              <blockquote key={index} className="match-passage">
                <p>{t('match.quoted', { text: passage.text })}</p>
                <footer className="match-source">{passage.page === null ? t('match.sourceCv') : t('match.sourcePage', { page: String(passage.page) })}</footer>
              </blockquote>
            ))}
            <p className="match-explanation">{row.explanation}</p>
            {row.passageNotFound && <p className="match-not-found">{t('match.passageNotFound')}</p>}
            {engineLine && cell.byPerson && row.verdict !== cell.verdict && (
              <p className="comparison-engine">
                <span className="match-human-label">{t('comparison.engineLine')}</span> <VerdictPill verdict={row.verdict} />
              </p>
            )}
            {row.humanVerdict && (
              <p className="match-human">
                <span className="match-human-label">{t('match.humanLabel')}</span> <VerdictPill verdict={row.humanVerdict.verdict} />{' '}
                <span className="match-human-note">{t('match.humanLine', { note: row.humanVerdict.note, name: row.humanVerdict.actorName, date: day(row.humanVerdict.at) })}</span>
              </p>
            )}
          </>
        )}
      </div>
    </div>
  );
}
