import { useQuery } from '@tanstack/react-query';
import { BellRing, FileText, MessageCircle } from 'lucide-react';
import { useState } from 'react';
import { api } from '../../api/client';
import { queries } from '../../api/queries';
import type { Installment, Review, Submission } from '../../api/types';
import { useI18n } from '../../i18n';
import { inOrder } from '../../lib/bidi';
import { Button, ButtonAway } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { Facts } from '../../ui/Facts';
import { Disclosure } from '../../ui/Field';
import { Mark, Stamp, useStateText } from '../../ui/State';
import { Code, Typed } from '../../ui/Typed';
import { useAction } from '../../ui/useAction';
import { useObjectUrl } from '../../ui/useObjectUrl';
import { useCommittee } from './context';
import { ProofForm, ReasonForm, RecordForm } from './PaymentForms';
import { useReminder } from './reminder';
import { Repeats } from './Repeats';

interface Props {
  payment: Installment;
  onClose: () => void;
  /** Goes straight on to another payment that needs checking. */
  onNext: (payment: Pick<Installment, 'id' | 'round'>) => void;
}

/** Everything about one payment: sending proof, checking it, writing it down, reminding and undoing. */
export function PaymentDialog({ payment, onClose, onNext }: Props) {
  const { c, book, shared } = useCommittee();
  const { t, f } = useI18n();
  const stateText = useStateText();
  const [stamped, setStamped] = useState(false);
  const [undoing, setUndoing] = useState(false);
  const [replacing, setReplacing] = useState(false);

  const member = book.member(payment.memberId);
  const mine = member.id === book.me?.id;
  const paid = payment.state === 'paid' || payment.state === 'paidLate';
  const review = c.reviews.find((candidate) => candidate.installmentId === payment.id);
  const running = c.status === 'active' || (c.status === 'completed' && paid);
  const next = c.reviews.find((candidate) => candidate.installmentId !== payment.id);
  const canSeeHistory = !shared && (mine || c.isOrganizer);

  if (stamped) {
    return (
      <Dialog title={t.payment.title(member.name, payment.round)} onClose={onClose}>
        <div className="done-stamp">
          <Stamp fresh />
          <p>{t.payment.approved}</p>
          <div className="row">
            {next && <Button look="primary" onClick={() => onNext({ id: next.installmentId, round: next.round })}>{t.round.check}: {book.member(next.memberId).name}</Button>}
            <Button look={next ? 'plain' : 'primary'} onClick={onClose}>{t.common.close}</Button>
          </div>
        </div>
      </Dialog>
    );
  }

  return (
    <Dialog title={t.payment.title(member.name, payment.round)} onClose={onClose}>
      <div className="mine-head">
        <p>{t.payment.dueLine(f.money(payment.amount), f.day(book.round(payment.round)!.dueDate))}</p>
        {paid ? <Stamp /> : <span className="row"><Mark state={payment.state} daysLate={payment.daysLate} /><strong>{stateText(payment.state, payment.daysLate)}</strong></span>}
      </div>
      {payment.sentBackReason && <div className="note note-late"><strong>{mine ? t.round.mine.sentBack(c.organizerName) : t.payment.status.sentBack}</strong><Typed text={payment.sentBackReason} /></div>}

      {c.isOrganizer && review && <CheckProof review={review} name={member.name} onApproved={() => setStamped(true)} onSentBack={onClose} />}

      {!paid && running && !review && (c.isOrganizer
        ? <RecordForm payment={payment} onDone={onClose} />
        : mine && (payment.state !== 'inReview' || replacing) && <ProofForm payment={payment} onDone={onClose} />)}
      {mine && !c.isOrganizer && payment.state === 'inReview' && !replacing && <div><Button onClick={() => setReplacing(true)}>{t.round.mine.again}</Button></div>}

      {c.isOrganizer && !mine && !paid && !review && c.status === 'active' && <Remind payment={payment} />}
      {canSeeHistory && !review && <History payment={payment} name={member.name} />}

      {c.isOrganizer && paid && payment.method !== 'carriedOver' && c.status !== 'cancelled' && (
        undoing
          ? <ReasonForm label={t.payment.reopenReason} hint={t.payment.reopenHint} button={t.payment.reopen} path={`/committees/${c.id}/installments/${payment.id}/reopen`} done={t.payment.reopened} onDone={onClose} onCancel={() => setUndoing(false)} />
          : <div><Button look="danger" small onClick={() => setUndoing(true)}>{t.payment.reopen}</Button></div>
      )}
    </Dialog>
  );
}

function CheckProof({ review, name, onApproved, onSentBack }: { review: Review; name: string; onApproved: () => void; onSentBack: () => void }) {
  const { c } = useCommittee();
  const { t, f } = useI18n();
  const [sendingBack, setSendingBack] = useState(false);
  const proof = `/committees/${c.id}/proofs/${review.submissionId}`;
  const approve = useAction(() => api.post(`${proof}/approve`), { onDone: onApproved });
  return (
    <>
      <Repeats review={review} />
      {review.proofType && <Proof submissionId={review.submissionId} type={review.proofType} name={name} />}
      <dl className="facts">
        <dt>{t.payment.how}</dt><dd>{t.method[review.method]}</dd>
        <dt>{t.payment.paidOn}</dt><dd>{f.day(review.paidOn)}</dd>
        {review.reference && <><dt>{t.payment.reference}</dt><dd><Code>{review.reference}</Code></dd></>}
        {review.note && <><dt>{t.payment.note}</dt><dd><Typed text={review.note} /></dd></>}
      </dl>
      {sendingBack
        ? <ReasonForm label={t.payment.sendBackReason} hint={t.payment.sendBackHint} button={t.payment.sendBack} path={`${proof}/send-back`} done={t.payment.sentBack} onDone={onSentBack} onCancel={() => setSendingBack(false)} />
        : <div className="form-actions dialog-actions"><Button look="primary" busy={approve.busy} onClick={() => approve.run()}>{t.payment.approve}</Button><Button onClick={() => setSendingBack(true)}>{t.payment.sendBack}</Button></div>}
    </>
  );
}

/** The picture can only be fetched by the person who sent it and the organizer, so it can't be a plain image address. */
function Proof({ submissionId, type, name }: { submissionId: string; type: string; name: string }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const { data, error } = useQuery(queries.proof(c.id, submissionId));
  const address = useObjectUrl(data);

  if (error) return <p className="note note-late">{t.payment.proofFailed}</p>;
  if (!address) return <div className="loading-line proof-wait" />;
  if (type === 'application/pdf') return <div><ButtonAway icon={FileText} href={address}>{t.payment.openPdf}</ButtonAway></div>;
  return <a className="proof" href={address} target="_blank" rel="noreferrer"><img src={address} alt={t.payment.proofAlt(name)} /></a>;
}

function Remind({ payment }: { payment: Installment }) {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const member = book.member(payment.memberId);
  const whatsApp = useReminder(payment);
  const remind = useAction(() => api.post(`/committees/${c.id}/installments/${payment.id}/remind`), { done: t.payment.reminded });
  return (
    <section className="dialog-part">
      <h3>{t.payment.remindTitle}</h3>
      {!member.hasAccount && <p className="quiet small">{t.payment.noAccount(member.name)}</p>}
      <div className="row">
        <ButtonAway small icon={MessageCircle} href={whatsApp}>{t.common.whatsApp}</ButtonAway>
        {member.hasAccount && <Button small icon={BellRing} busy={remind.busy} onClick={() => remind.run()}>{t.payment.remindHere}</Button>}
      </div>
      {payment.remindedAt && <p className="quiet small">{t.round.remindedAt(f.day(f.dayOf(payment.remindedAt)))}</p>}
    </section>
  );
}

function History({ payment, name }: { payment: Installment; name: string }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const { data } = useQuery(queries.history(c.id, payment.id));
  if (!data || data.length === 0) return null;
  return (
    <Disclosure title={t.payment.history} open={payment.state === 'inReview'}>
      <ul className="history">{data.map((item) => <Sent key={item.id} item={item} name={name} />)}</ul>
    </Disclosure>
  );
}

function Sent({ item, name }: { item: Submission; name: string }) {
  const { t, f } = useI18n();
  const [shown, show] = useState(item.status === 'pending');
  return (
    <li>
      <div className="row row-apart"><strong>{t.payment.status[item.status]}</strong><span className="quiet small">{f.moment(item.sentAt)}</span></div>
      <Facts>{item.byOrganizer && t.payment.byOrganizer}{t.method[item.method]}{f.day(item.paidOn)}{item.reference && <Code>{item.reference}</Code>}{item.note && <bdi>{inOrder(item.note)}</bdi>}</Facts>
      {item.reason && <Typed className="note note-late" text={item.reason} />}
      {item.proofType && (shown ? <Proof submissionId={item.id} type={item.proofType} name={name} /> : <div><Button small onClick={() => show(true)}>{t.payment.picture}</Button></div>)}
    </li>
  );
}
