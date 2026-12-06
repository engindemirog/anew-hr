import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { CriterionTypeBadge } from './criterionBadges';
import { EvidenceDisclosure } from './EvidenceDisclosure';
import { FindingBadge } from './findingBadges';
import { useInterviewDay } from './ScorecardPage';
import { blockId, type SummaryBlock, type SummaryEvidence } from './summaryApi';
import { VerdictPill } from './verdictBadges';

interface SummaryCriterionBlockProps {
  block: SummaryBlock;
  /** What is shown of the newest assessment: a block without a verdict says "Not assessed" or that the evidence was deleted. */
  evidence: SummaryEvidence;
  businessId: string;
}

/**
 * One criterion of the Candidate summary (spec 0019, Sections 5), an `article` named by its criterion, laid out as Screen 1's
 * row: the criterion in bold with its type badge and the CV evidence's verdict on the left (a person's verdict marked "by a
 * person", "Engine: …" when it differs); on the right **Show evidence** (spec 0017's cell disclosure), **Interview questions
 * (n)** when the kit holds any, and every shown scorecard's finding with interviewer, date and note. "Still open" and
 * "Findings differ" are words, never colour alone; nothing here weighs one source against another.
 */
export function SummaryCriterionBlock({ block, evidence, businessId }: SummaryCriterionBlockProps) {
  const { t } = useTranslation();
  const interviewDay = useInterviewDay();
  const headingId = useId();
  const cell = block.evidence;
  return (
    <article className="summary-block" id={blockId(block.criterionId)} aria-labelledby={headingId}>
      <div className="summary-block-criterion">
        <h4 id={headingId} tabIndex={-1} className="summary-block-heading">
          <span className="summary-criterion-text">{block.text}</span> <CriterionTypeBadge type={block.type} />
        </h4>
        {(block.stillOpen || block.findingsDiffer) && (
          <p className="summary-flags">
            {block.stillOpen && <span className="summary-flag summary-flag-open">{t('summary.stillOpen')}</span>}
            {block.findingsDiffer && <span className="summary-flag summary-flag-differ">{t('summary.findingsDiffer')}</span>}
          </p>
        )}
        <p className="summary-cv-label">{t('summary.cvEvidence')}</p>
        {cell ? (
          <>
            <p className="comparison-verdict summary-verdict">
              <VerdictPill verdict={cell.verdict} />
              {cell.byPerson && <span className="comparison-by-person">{t('comparison.byPerson')}</span>}
            </p>
            {cell.byPerson && cell.evidence.verdict !== cell.verdict && (
              <p className="comparison-engine summary-engine">
                <span className="match-human-label">{t('comparison.engineLine')}</span> <VerdictPill verdict={cell.evidence.verdict} />
              </p>
            )}
          </>
        ) : (
          <p className="comparison-none summary-none">{evidence === 'CvReplaced' || evidence === 'CvRemoved' ? t('summary.evidenceDeleted') : t('summary.notAssessed')}</p>
        )}
      </div>
      <div className="summary-block-evidence">
        {cell && <EvidenceDisclosure cell={cell} criterion={block.text} businessId={businessId} engineLine={false} />}
        {block.questions.length > 0 && <QuestionsDisclosure block={block} />}
        <div className="summary-findings">
          <p className="summary-findings-title">{t('summary.findings')}</p>
          {block.findings.length === 0 ? (
            <p className="summary-findings-none">{t('summary.noInterview')}</p>
          ) : (
            <ul className="summary-finding-list" aria-label={t('summary.findingsLabel', { criterion: block.text })}>
              {block.findings.map((finding) => (
                <li key={finding.scorecardId} className="summary-finding">
                  <span className="summary-finding-meta">
                    {finding.interviewer} · {t('scorecard.interviewed', { date: interviewDay(finding.interviewDate) })}
                  </span>{' '}
                  <FindingBadge finding={finding.finding} />
                  {finding.beforeAssessment && <span className="summary-before">{t('summary.beforeAssessment')}</span>}
                  {finding.note && <p className="summary-finding-note">{finding.note}</p>}
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </article>
  );
}

/** **Interview questions (n)**: closed by default; open, the kit's questions with their listen-for lines. Focus stays on the button. */
function QuestionsDisclosure({ block }: { block: SummaryBlock }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const panelId = useId();
  return (
    <div className="comparison-disclosure summary-questions">
      <button
        type="button"
        className="button-secondary comparison-toggle"
        aria-expanded={open}
        aria-controls={panelId}
        aria-label={t('summary.questionsLabel', { criterion: block.text, count: block.questions.length })}
        onClick={() => setOpen((value) => !value)}
      >
        {t('summary.questions', { count: block.questions.length })}
      </button>
      <div id={panelId} className="summary-questions-panel" hidden={!open}>
        {open && (
          <ol className="summary-question-list">
            {block.questions.map((question) => (
              <li key={question.id}>
                <p className="kit-question-text">{question.question}</p>
                {question.listenFor && <p className="kit-listen">{t('kit.listenFor', { text: question.listenFor })}</p>}
              </li>
            ))}
          </ol>
        )}
      </div>
    </div>
  );
}
