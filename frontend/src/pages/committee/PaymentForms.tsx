import { ImagePlus } from 'lucide-react';
import { useRef, useState } from 'react';
import { api } from '../../api/client';
import type { Installment, PaymentMethod } from '../../api/types';
import { useI18n } from '../../i18n';
import { prepare } from '../../lib/image';
import { Button } from '../../ui/Button';
import { Disclosure, Field, Segments, TextArea, TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { requireFilled, useAction } from '../../ui/useAction';
import { useObjectUrl } from '../../ui/useObjectUrl';
import { useCommittee } from './context';

const methods = ['cash', 'bankTransfer', 'raast', 'easypaisa', 'jazzCash', 'other'] as const satisfies readonly PaymentMethod[];

export function MethodPicker({ label, value, onValue, error }: { label?: string; value: PaymentMethod | null; onValue: (method: PaymentMethod) => void; error?: string | null }) {
  const { t } = useI18n();
  return <Segments<PaymentMethod> wrap legend={label ?? t.payment.how} name="method" value={value} onValue={onValue} error={error} options={methods.map((method) => [method, t.method[method]])} />;
}

/** A member sends what shows that they paid. */
export function ProofForm({ payment, onDone }: { payment: Installment; onDone: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [method, setMethod] = useState<PaymentMethod | null>(null);
  const [paidOn, setPaidOn] = useState(c.today);
  const [reference, setReference] = useState('');
  const [note, setNote] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const ready = useRef<Promise<File> | null>(null);
  // It gets ready while the rest is filled in, so on a slow phone nobody waits for it at the end.
  const pick = (chosen: File) => { setFile(chosen); ready.current = prepare(chosen); };

  const send = useAction(async () => {
    requireFilled({ file: file ? 'x' : '', method: method ?? '', paidOn });
    const form = new FormData();
    form.set('method', method!);
    form.set('paidOn', paidOn);
    form.set('reference', reference);
    form.set('note', note);
    form.set('file', (await ready.current)!);
    await api.post(`/committees/${c.id}/installments/${payment.id}/proof`, form);
  }, { form: true, done: t.payment.sent, onDone });

  return (
    <Form onSubmit={() => send.run()} message={send.message} failed={send.failed}>
      <PicturePicker file={file} onFile={pick} error={send.errorFor('file')} />
      <MethodPicker value={method} onValue={setMethod} error={send.errorFor('method')} />
      <div className="form-row">
        <TextField label={t.payment.paidOn} type="date" max={c.today} value={paidOn} onValue={setPaidOn} error={send.errorFor('paidOn')} />
        <TextField label={t.payment.reference} hint={t.payment.referenceHint} optional value={reference} onValue={setReference} error={send.errorFor('reference')} maxLength={60} ltr />
      </div>
      <TextField label={t.payment.note} optional value={note} onValue={setNote} error={send.errorFor('note')} maxLength={300} />
      <Button type="submit" look="primary" wide busy={send.busy}>{t.payment.send}</Button>
    </Form>
  );
}

function PicturePicker({ file, onFile, error }: { file: File | null; onFile: (file: File) => void; error: string | null }) {
  const { t } = useI18n();
  const preview = useObjectUrl(file?.type.startsWith('image/') ? file : null);

  return (
    <Field label={t.payment.picture} hint={t.payment.pictureHint} error={error} value={file}>
      {(wiring) => (
        <span className="picker-box">
          {preview ? <img src={preview} alt="" /> : <ImagePlus aria-hidden="true" />}
          <span>{file ? `${file.name} · ${t.payment.changePicture}` : t.payment.choosePicture}</span>
          <input type="file" accept="image/jpeg,image/png,image/webp,application/pdf" {...wiring} onChange={(event) => { const chosen = event.target.files?.[0]; if (chosen) onFile(chosen); }} />
        </span>
      )}
    </Field>
  );
}

/** The organizer writes down a payment, usually cash from somebody without a phone. */
export function RecordForm({ payment, onDone }: { payment: Installment; onDone: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [method, setMethod] = useState<PaymentMethod>('cash');
  const [paidOn, setPaidOn] = useState(c.today);
  const [reference, setReference] = useState('');
  const [note, setNote] = useState('');
  const save = useAction(async () => {
    requireFilled({ paidOn });
    await api.post(`/committees/${c.id}/installments/${payment.id}/record`, { method, paidOn, reference: reference || null, note: note || null });
  }, { form: true, done: t.payment.recorded, onDone });

  return (
    <Form onSubmit={() => save.run()} message={save.message} failed={save.failed}>
      <MethodPicker value={method} onValue={setMethod} error={save.errorFor('method')} />
      <TextField label={t.payment.paidOn} type="date" max={c.today} value={paidOn} onValue={setPaidOn} error={save.errorFor('paidOn')} />
      <Disclosure title={t.payment.extras}>
        <TextField label={t.payment.reference} optional value={reference} onValue={setReference} error={save.errorFor('reference')} maxLength={60} ltr />
        <TextField label={t.payment.note} optional value={note} onValue={setNote} error={save.errorFor('note')} maxLength={300} />
      </Disclosure>
      <Button type="submit" look="primary" wide busy={save.busy}>{t.payment.saveRecord}</Button>
    </Form>
  );
}

const bringIntoView = (element: HTMLElement | null) => { element?.scrollIntoView({ block: 'nearest' }); };

/** Asks for a reason before something goes back or is undone. It opens under a tall picture, so it scrolls until its buttons show. */
export function ReasonForm({ label, hint, button, path, done, onDone, onCancel }: { label: string; hint: string; button: string; path: string; done: string; onDone: () => void; onCancel: () => void }) {
  const { t } = useI18n();
  const [reason, setReason] = useState('');
  const send = useAction(async () => {
    requireFilled({ reason });
    await api.post(path, { reason });
  }, { form: true, done, onDone });
  return (
    <Form onSubmit={() => send.run()} message={send.message} failed={send.failed}>
      <TextArea label={label} hint={hint} value={reason} onValue={setReason} error={send.errorFor('reason')} maxLength={300} autoFocus data-first />
      <div className="form-actions" ref={bringIntoView}><Button type="submit" look="danger" busy={send.busy}>{button}</Button><Button onClick={onCancel}>{t.common.cancel}</Button></div>
    </Form>
  );
}
