import { useState } from 'react';
import { api } from '../../api/client';
import { useI18n } from '../../i18n';
import { Button } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { StepperField, TextArea, TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { ShareLink } from '../../ui/ShareLink';
import { requireFilled, useAction } from '../../ui/useAction';
import { emptyErrors, readTerms, TermsFields, type TermsDraft } from '../TermsFields';
import { useCommittee } from './context';

export function ManageDialog({ onClose }: { onClose: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [part, setPart] = useState<'all' | 'terms' | 'cancel'>('all');

  if (part === 'terms') return <EditTerms onClose={onClose} />;
  if (part === 'cancel') return <CancelCommittee onClose={onClose} onBack={() => setPart('all')} />;
  return (
    <Dialog title={t.manage.title} onClose={onClose}>
      {c.status === 'forming' ? (
        <section className="stack-close">
          <h3>{t.manage.terms}</h3>
          <p className="line-detail">{t.manage.termsText}</p>
          <div><Button onClick={() => setPart('terms')}>{t.manage.terms}</Button></div>
        </section>
      ) : <Details onDone={onClose} />}
      <Sharing />
      <section className="dialog-part">
        <h3>{t.manage.cancel}</h3>
        <p className="line-detail">{t.manage.cancelText}</p>
        <div><Button look="danger" onClick={() => setPart('cancel')}>{t.manage.cancel}</Button></div>
      </section>
    </Dialog>
  );
}

function Details({ onDone }: { onDone: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [name, setName] = useState(c.name);
  const [note, setNote] = useState(c.note ?? '');
  const [remind, setRemind] = useState(c.remindDaysBefore);
  const save = useAction(async () => {
    requireFilled({ name });
    await api.put(`/committees/${c.id}/details`, { name, note: note || null, remindDaysBefore: remind });
  }, { form: true, done: t.manage.saved, onDone });
  return (
    <Form onSubmit={() => save.run()} message={save.message} failed={save.failed}>
      <TextField label={t.terms.name} value={name} onValue={setName} error={save.errorFor('name')} maxLength={80} />
      <TextArea label={t.terms.note} hint={t.terms.noteHint} optional value={note} onValue={setNote} error={save.errorFor('note')} maxLength={500} />
      <StepperField label={t.terms.remind} value={remind} onValue={setRemind} min={0} max={7} />
      <div><Button type="submit" look="primary" busy={save.busy}>{t.common.save}</Button></div>
    </Form>
  );
}

function EditTerms({ onClose }: { onClose: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [draft, setDraft] = useState<TermsDraft>({
    name: c.name, note: c.note ?? '', amount: String(c.amount), frequency: c.frequency, firstDueDate: c.firstDueDate,
    graceDays: c.graceDays, remindDaysBefore: c.remindDaysBefore, turnMethod: c.turnMethod,
  });
  const save = useAction(async () => {
    requireFilled(emptyErrors(draft));
    await api.put(`/committees/${c.id}/terms`, readTerms(draft));
  }, { form: true, done: t.manage.saved, onDone: onClose });
  return (
    <Dialog title={t.terms.editTitle} onClose={onClose}>
      <Form onSubmit={() => save.run()} message={save.message} failed={save.failed}>
        <TermsFields draft={draft} onChange={setDraft} errorFor={save.errorFor} />
        <Button type="submit" look="primary" wide busy={save.busy}>{t.common.save}</Button>
      </Form>
    </Dialog>
  );
}

function Sharing() {
  const { c } = useCommittee();
  const { t } = useI18n();
  const on = c.shareToken !== null;
  const link = `${window.location.origin}/s/${c.shareToken}`;
  const change = useAction(() => api.put(`/committees/${c.id}/sharing`, { enabled: !on }), { done: on ? t.manage.sharingTurnedOff : t.manage.sharingTurnedOn });
  return (
    <section className="dialog-part">
      <h3>{t.manage.sharing}</h3>
      <p className="line-detail">{t.manage.sharingText}</p>
      {on && <ShareLink link={link} message={`${c.name}: ${link}`} />}
      <div><Button busy={change.busy} onClick={() => change.run()}>{on ? t.manage.sharingOff : t.manage.sharingOn}</Button></div>
    </section>
  );
}

function CancelCommittee({ onClose, onBack }: { onClose: () => void; onBack: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const cancel = useAction(() => api.post(`/committees/${c.id}/cancel`), { done: t.manage.cancelled, onDone: onClose });
  return (
    <Dialog title={t.manage.cancel} onClose={onClose}>
      <p>{t.manage.cancelText}</p>
      <div className="form-actions"><Button look="danger" busy={cancel.busy} onClick={() => cancel.run()}>{t.manage.cancelConfirm}</Button><Button onClick={onBack}>{t.common.back}</Button></div>
    </Dialog>
  );
}
