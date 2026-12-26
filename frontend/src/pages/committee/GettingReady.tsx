import { useIsMutating } from '@tanstack/react-query';
import { ListOrdered, Play, UserRoundPlus } from 'lucide-react';
import { type ReactNode, useState } from 'react';
import { api } from '../../api/client';
import { useI18n } from '../../i18n';
import { dueDate } from '../../lib/dates';
import { Button, ButtonLink } from '../../ui/Button';
import { Disclosure, StepperField } from '../../ui/Field';
import { useAction } from '../../ui/useAction';
import { useCommittee } from './context';
import { DrawButton } from './DrawButton';
import { InviteDialog } from './InviteDialog';

/** Before the first round: what is left to do, in order. */
export function GettingReady() {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const me = book.me;
  return (
    <div className="stack">
      {!c.isOrganizer && (
        <section className="note">
          <h2>{t.ready.memberTitle(c.organizerName)}</h2>
          {me && <p>{t.ready.memberText(me.shares, f.longDay(c.firstDueDate))}</p>}
          {c.turnMethod === 'drawOnce' && !c.openDrawId && <p>{t.ready.memberDraw}</p>}
        </section>
      )}
      {!c.isOrganizer && <DrawButton />}
      <Summary />
      {c.isOrganizer && <Steps />}
    </div>
  );
}

function Summary() {
  const { c } = useCommittee();
  const { t, f } = useI18n();
  if (c.seats.length < 2) return null;
  return (
    <dl className="facts sheet sheet-pad">
      <dt>{t.terms.sum.shares}</dt><dd>{c.seats.length}</dd>
      <dt>{t.terms.sum.pot}</dt><dd>{f.money(c.pot)} {f.spoken(c.pot) && <span className="quiet nums">{f.spoken(c.pot)}</span>}</dd>
      <dt>{t.terms.firstDue}</dt><dd>{f.longDay(c.firstDueDate)}</dd>
      <dt>{t.terms.sum.ends}</dt><dd>{f.longDay(dueDate(c.firstDueDate, c.frequency, c.seats.length))}</dd>
    </dl>
  );
}

function Steps() {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [inviting, setInviting] = useState(false);
  const steps = [<People key="people" onInvite={() => setInviting(true)} />, c.turnMethod === 'fixed' ? <Order key="order" /> : c.turnMethod === 'drawOnce' ? <Draw key="draw" /> : null, c.turnMethod !== 'drawOnce' && <Start key="start" />].filter(Boolean);

  return (
    <section>
      <h2 className="section-title">{t.ready.title}</h2>
      <ol className="sheet ruled steps">
        {steps.map((step, index) => <li key={index}><span className="line-mark" aria-hidden="true">{index + 1}</span>{step}</li>)}
      </ol>
      {inviting && <InviteDialog onClose={() => setInviting(false)} />}
    </section>
  );
}

function Step({ title, children }: { title: string; children: ReactNode }) {
  return <div className="step"><h3 className="step-title">{title}</h3>{children}</div>;
}

function People({ onInvite }: { onInvite: () => void }) {
  const { book, base } = useCommittee();
  const { t } = useI18n();
  const joined = book.members.filter((member) => member.hasAccount).length;
  return (
    <Step title={t.ready.peopleTitle}>
      <p><strong>{t.ready.joined(joined, book.members.length)}</strong></p>
      <p className="line-detail">{t.ready.peopleText}</p>
      {book.requests.length > 0 && <p className="note note-waiting">{t.ready.requests(book.requests.length)} <ButtonLink small look="quiet" to={`${base}/people`}>{t.todo.answer_requests(1).action}</ButtonLink></p>}
      <div><Button icon={UserRoundPlus} onClick={onInvite}>{t.ready.invite}</Button></div>
    </Step>
  );
}

function Order() {
  const { base, book } = useCommittee();
  const { t, f } = useI18n();
  return (
    <Step title={t.ready.orderTitle}>
      <p className="line-detail">{t.ready.orderText}</p>
      <ol className="step-order">{book.seatsInOrder.map((seat, index) => <li key={seat.id}><span className="quiet nums">{f.number(index + 1)}</span> {book.holderOf(seat.id).name}</li>)}</ol>
      <div><ButtonLink icon={ListOrdered} to={`${base}/turns`}>{t.ready.arrange}</ButtonLink></div>
    </Step>
  );
}

function Draw() {
  const { c } = useCommittee();
  const { t } = useI18n();
  return (
    <Step title={t.ready.drawTitle}>
      <p className="line-detail">{t.ready.drawText}</p>
      {c.seats.length < 2 ? <p className="line-detail">{t.ready.tooFew}</p> : <DrawButton />}
    </Step>
  );
}

function Start() {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [settled, setSettled] = useState(0);
  const start = useAction(() => api.post(`/committees/${c.id}/start`, { settledRounds: settled }), { done: t.ready.started });
  // Starting fixes the turns, so it waits for a new order that is still being saved.
  const saving = useIsMutating() > 0;
  return (
    <Step title={t.ready.startTitle}>
      <p className="line-detail">{c.turnMethod === 'drawEachRound' ? `${t.ready.eachText} ${t.ready.startText}` : `${t.ready.startText} ${t.ready.startOrder}`}</p>
      {c.turnMethod === 'fixed' && c.seats.length > 1 && (
        <Disclosure title={t.ready.already} open={c.firstDueDate < c.today}>
          <StepperField label={t.ready.settled} hint={t.ready.settledHint} value={settled} onValue={setSettled} min={0} max={c.seats.length - 1} />
        </Disclosure>
      )}
      {c.seats.length < 2
        ? <p className="line-detail">{t.ready.tooFew}</p>
        : <div><Button look="primary" icon={Play} busy={saving} onClick={() => start.run()}>{settled > 0 ? t.ready.startAt(settled + 1) : t.ready.start}</Button></div>}
    </Step>
  );
}
