import type { Frequency, Terms, TurnMethod } from '../api/types';
import { useI18n } from '../i18n';
import { latinDigits } from '../lib/phone';
import { Choices, Disclosure, Segments, StepperField, TextArea, TextField } from '../ui/Field';

/** The terms while they are being typed: the amount is still text. */
export type TermsDraft = Omit<Terms, 'amount' | 'note'> & { amount: string; note: string };

const digits = (text: string) => latinDigits(text).replace(/\D/g, '');
export const amountOf = (draft: TermsDraft) => Number(digits(draft.amount));
export const readTerms = (draft: TermsDraft): Terms => ({ ...draft, note: draft.note.trim() || null, amount: amountOf(draft) });
export const emptyErrors = (draft: TermsDraft) => ({ name: draft.name, amount: draft.amount, firstDueDate: draft.firstDueDate });

/** Used both to start a committee and to change one that hasn't started. */
export function TermsFields({ draft, onChange, errorFor }: { draft: TermsDraft; onChange: (draft: TermsDraft) => void; errorFor: (input: string) => string | null }) {
  const { t, f } = useI18n();
  const set = <K extends keyof TermsDraft>(key: K) => (value: TermsDraft[K]) => onChange({ ...draft, [key]: value });
  const amount = amountOf(draft);
  const spoken = f.spoken(amount, 1000);
  const frequencies: Frequency[] = ['monthly', 'fortnightly', 'weekly'];
  const methods: TurnMethod[] = ['drawOnce', 'fixed', 'drawEachRound'];
  return (
    <>
      <TextField label={t.terms.name} placeholder={t.terms.namePlaceholder} value={draft.name} onValue={set('name')} error={errorFor('name')} maxLength={80} autoComplete="off" />
      <div className="form-row">
        <TextField
          label={t.terms.amount}
          hint={spoken ? `${t.terms.amountHint} ${f.sentences(spoken)}` : t.terms.amountHint}
          value={draft.amount && f.number(amount)}
          onValue={(text) => set('amount')(digits(text).slice(0, 9))}
          error={errorFor('amount')}
          inputMode="numeric"
          placeholder="10,000"
          ltr
        />
        <TextField label={t.terms.firstDue} hint={t.terms.firstDueHint} type="date" value={draft.firstDueDate} onValue={set('firstDueDate')} error={errorFor('firstDueDate')} />
      </div>
      <Segments<Frequency> legend={t.terms.frequency} name="frequency" value={draft.frequency} onValue={set('frequency')} options={frequencies.map((option) => [option, t.terms.frequencies[option]])} />
      <Choices<TurnMethod> legend={t.terms.order} name="turnMethod" value={draft.turnMethod} onValue={set('turnMethod')} options={methods.map((option) => ({ value: option, ...t.terms.methods[option] }))} />
      <Disclosure title={t.terms.more}>
        <StepperField label={t.terms.grace} hint={t.terms.graceHint} value={draft.graceDays} onValue={set('graceDays')} min={0} max={15} />
        <StepperField label={t.terms.remind} value={draft.remindDaysBefore} onValue={set('remindDaysBefore')} min={0} max={7} />
        <TextArea label={t.terms.note} hint={t.terms.noteHint} optional value={draft.note} onValue={set('note')} error={errorFor('note')} maxLength={500} />
      </Disclosure>
    </>
  );
}
