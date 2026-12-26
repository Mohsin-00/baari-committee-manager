import { Check, Hourglass } from 'lucide-react';
import type { PaymentState } from '../api/types';
import { useI18n } from '../i18n';

/** The mark in the margin. It is never the only sign: the words are always next to it or read out. */
export function Mark({ state, daysLate = 0 }: { state: PaymentState; daysLate?: number }) {
  return (
    <span className={`mark mark-${state}`} aria-hidden="true">
      {state === 'paid' || state === 'paidLate' ? <Check /> : state === 'inReview' ? <Hourglass /> : state === 'late' ? daysLate || '!' : null}
    </span>
  );
}

export function useStateText() {
  const { t } = useI18n();
  return (state: PaymentState, daysLate = 0) => (state === 'late' ? t.state.lateBy(daysLate) : t.state[state]);
}

export interface Parts { paid: number; waiting: number; late: number; total: number }

/** How much of the pot is in. The groups listed under it say the same in words and are its legend. */
export function Meter({ paid, waiting, late, total, label }: Parts & { label: string }) {
  const rest = Math.max(0, total - paid - waiting - late);
  return (
    <div className="meter" role="img" aria-label={label}>
      {paid > 0 && <span className="meter-paid" style={{ flex: paid }} />}
      {waiting > 0 && <span className="meter-waiting" style={{ flex: waiting }} />}
      {late > 0 && <span className="meter-late" style={{ flex: late }} />}
      {rest > 0 && <span style={{ flex: rest }} />}
    </div>
  );
}

/** The rubber stamp. `fresh` plays it landing on the page. */
export function Stamp({ fresh }: { fresh?: boolean }) {
  const { t, language } = useI18n();
  return <span className={fresh ? 'stamp stamp-fresh' : 'stamp'}>{language === 'ur' ? 'ادا شدہ' : t.state.paid.toUpperCase()}</span>;
}
