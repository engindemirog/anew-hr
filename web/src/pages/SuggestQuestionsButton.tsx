import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { InterviewKitState } from './kitApi';
import { ReplaceKitSuggestionsDialog } from './ReplaceKitSuggestionsDialog';

/**
 * Suggest interview questions (spec 0018, Requirement 3), under the Assessment information card as brief Screen 1's
 * violet button: HR only, with the paid-call line, or unavailable with its reason under it (announced, focusable,
 * looking unavailable). While it runs — here, or in another session as the view reports — it says so, is announced busy
 * and keeps focus. With undecided suggestions it asks the replace confirmation first. The result, the engine being unavailable and every refusal show on the kit card.
 */
export function SuggestQuestionsButton({ kit }: { kit: InterviewKitState }) {
  const { t } = useTranslation();
  const hintId = useId();
  const [confirming, setConfirming] = useState(false);
  const view = kit.load.kind === 'loaded' ? kit.load.view : undefined;
  const suggest = view?.suggest;
  if (!view || !suggest || view.retentionEnded) return null;

  const unavailable = suggest.unavailable;
  // A request of another session shows as running too, with its reason under it; the server still refuses a press.
  const running = kit.suggesting || unavailable === 'Running';
  const blocked = running || unavailable !== null;
  const undecided = view.run?.undecided ?? 0;

  return (
    <div className="kit-suggest match-ask">
      <button
        type="button"
        className="button-primary kit-suggest-button"
        aria-disabled={blocked || undefined}
        aria-busy={running || undefined}
        aria-describedby={hintId}
        onClick={() => {
          if (blocked) return;
          if (undecided > 0) setConfirming(true);
          else void kit.suggest();
        }}
      >
        {running ? t('kit.running') : suggest.uncertain > 0 ? t('kit.suggestCount', { count: suggest.uncertain }) : t('kit.suggest')}
      </button>
      <p id={hintId} className="field-hint match-hint">
        {unavailable ? t(`kit.reason.${unavailable}`) : t('kit.paidCall')}
      </p>
      {confirming && (
        <ReplaceKitSuggestionsDialog
          count={undecided}
          onCancel={() => setConfirming(false)}
          onConfirm={() => {
            setConfirming(false);
            void kit.suggest();
          }}
        />
      )}
    </div>
  );
}
