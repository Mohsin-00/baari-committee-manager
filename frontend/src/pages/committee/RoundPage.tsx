import { ChevronLeft, ChevronRight, MessageCircle, PencilLine } from 'lucide-react';
import type { ReactNode } from 'react';
import { useSearchParams } from 'react-router';
import type { Installment, Review, Round } from '../../api/types';
import { useI18n } from '../../i18n';
import { type Group, groupPayments, sum } from '../../lib/book';
import { when } from '../../lib/when';
import { Button, ButtonAway, ButtonLink } from '../../ui/Button';
import { Facts } from '../../ui/Facts';
import { Mark, Meter, Stamp, useStateText } from '../../ui/State';
import { Typed } from '../../ui/Typed';
import { useCommittee } from './context';
import { DrawButton } from './DrawButton';
import { GettingReady } from './GettingReady';
import { useOpenPayment } from './openPayment';
import { PaymentDialog } from './PaymentDialog';
import { OpenPot, openPots, PayoutCard } from './PayoutCard';
import { useReminder } from './reminder';
import { Repeats } from './Repeats';

export function RoundPage() {
  const { c } = useCommittee();
  const { t, f } = useI18n();
  if (c.status === 'forming') return <GettingReady />;
  if (c.rounds.length === 0) return <p className="note note-late"><strong>{f.sentences(t.committee.cancelledTitle)}</strong> {t.committee.neverStarted}</p>;
  return <OneRound />;
}

const isPaid = (payment: Installment) => payment.state === 'paid' || payment.state === 'paidLate';

function OneRound() {
  const { c, book, base, shared } = useCommittee();
  const { t, f } = useI18n();
  const [params] = useSearchParams();

  // Once every pot is handed over there is no current round, but somebody may still owe a payment.
  const fallback = c.currentRound ?? c.installments.find((payment) => !isPaid(payment))?.round ?? c.rounds.length;
  const round = book.round(Number(params.get('round'))) ?? book.round(fallback)!;
  const payments = book.paymentsIn(round.number);
  const mine = book.me ? book.payment(book.me.id, round.number) : undefined;
  // The committee moves on while somebody still owes. The round that is on now keeps showing it.
  const stillLate = round.number === fallback ? c.installments.filter((payment) => payment.round < round.number && payment.state === 'late') : [];
  const potsElsewhere = round.number === fallback && !shared ? openPots(c, book, round) : [];
  const at = (number: number) => `${base}?round=${number}`;
  const { opened, open, close } = useOpenPayment(at, mine);

  // On a phone the organizer first sees who to check and chase, unless a pot is waiting for them.
  const potReady = round.payout !== null || (round.number === c.currentRound && payments.every(isPaid)) || potsElsewhere.length > 0;
  const side = (
    <div className="round-side">
      {potsElsewhere.map((other) => <OpenPot key={other.number} round={other} />)}
      {!shared && stillLate.filter((payment) => payment.memberId === book.me?.id).map((payment) => <MyPayment key={payment.id} payment={payment} earlier onOpen={() => open(payment)} />)}
      {mine && !shared && <MyPayment payment={mine} onOpen={() => open(mine)} />}
      <PayoutCard round={round} payments={payments} />
    </div>
  );
  const sideFirst = !c.isOrganizer || potReady;

  return (
    <div className="round-page">
      {c.status === 'completed' && <p className="note note-paid"><strong>{f.sentences(t.committee.completedTitle)}</strong> {t.committee.completedText(c.rounds.length)}</p>}
      {c.status === 'cancelled' && <p className="note note-late"><strong>{t.committee.cancelledTitle}</strong></p>}
      <Pot round={round} payments={payments} at={at} />
      {sideFirst && side}
      <Groups round={round} payments={payments} stillLate={stillLate} onOpen={open} />
      {!sideFirst && side}
      {opened && <PaymentDialog key={opened.id} payment={opened} onClose={close} onNext={open} />}
    </div>
  );
}

/** The head of the page: whose round it is, how much, and how much of it is in. */
function Pot({ round, payments, at }: { round: Round; payments: Installment[]; at: (number: number) => string }) {
  const { c, book, shared } = useCommittee();
  const { t, f } = useI18n();
  const receiver = book.receiverOf(round);
  const amounts = Object.fromEntries(groupPayments(payments).map(({ group, payments: found }) => [group, sum(found)])) as Partial<Record<Group, number>>;
  const collected = t.round.collected(f.money(amounts.paid ?? 0), f.money(c.pot));
  const step = (to: number, icon: typeof ChevronLeft, label: string) => {
    const Icon = icon;
    return to < 1 || to > c.rounds.length
      ? <button type="button" className="icon-button" disabled aria-label={label}><Icon className="flip" aria-hidden="true" /></button>
      : <ButtonLink className="icon-button" to={at(to)} replace preventScrollReset aria-label={label} title={label} look="quiet"><Icon className="flip" aria-hidden="true" /></ButtonLink>;
  };

  return (
    <section className="sheet ruled pot">
      <div className="pot-margin" aria-hidden="true"><strong>{round.number}</strong><span>{t.round.of(c.rounds.length)}</span></div>
      <div className="pot-body">
        <div className="pot-top">
          <h2 className="only-heard">{t.round.title(round.number, c.rounds.length)}</h2>
          <span className="quiet">{t.round.potTo}</span>
          <nav className="no-print">{step(round.number - 1, ChevronLeft, t.round.previous)}{step(round.number + 1, ChevronRight, t.round.next)}</nav>
        </div>
        <div className="pot-who">
          <span className="pot-name">{receiver?.name ?? t.round.undecided}</span>
          <span className="pot-amount">{f.money(c.pot)}</span>
        </div>
        {!receiver && !shared && c.status === 'active' && round.number === c.currentRound && (
          <>
            {!c.openDrawId && !c.isOrganizer && <p className="line-detail">{t.turns.drawMember}</p>}
            <DrawButton />
          </>
        )}
        <p className="quiet">{t.round.due(f.day(round.dueDate), when(round.dueDate, c.today, t))}</p>
        <Meter paid={amounts.paid ?? 0} waiting={amounts.inReview ?? 0} late={amounts.late ?? 0} total={c.pot} label={collected} />
        <p className="small">{collected}</p>
      </div>
    </section>
  );
}

function MyPayment({ payment, earlier, onOpen }: { payment: Installment; earlier?: boolean; onOpen: () => void }) {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const running = c.status !== 'cancelled';
  const amount = f.money(payment.amount);
  const nextTurn = book.turnsOf(payment.memberId).find((round) => !round.payout);

  return (
    <section className="sheet sheet-pad mine">
      {isPaid(payment) ? (
        <div className="mine-head"><div><h2>{t.round.mine.paid}</h2><p className="line-detail">{f.list(payment.method && t.method[payment.method], payment.paidOn && f.day(payment.paidOn))}</p></div><Stamp /></div>
      ) : (
        <div className="mine-head">
          <h2>{payment.state === 'inReview' ? t.round.mine.inReview(c.organizerName) : payment.state === 'late' ? earlier ? t.round.mine.lateFrom(amount, t.common.days(payment.daysLate), payment.round) : t.round.mine.late(amount, t.common.days(payment.daysLate)) : t.round.mine.due(amount, f.day(book.round(payment.round)!.dueDate))}</h2>
          <Mark state={payment.state} daysLate={payment.daysLate} />
        </div>
      )}
      {payment.sentBackReason && <div className="note note-late"><strong>{t.round.mine.sentBack(c.organizerName)}</strong><Typed text={payment.sentBackReason} /></div>}
      {!isPaid(payment) && running && (
        c.isOrganizer
          ? <Button look="primary" icon={PencilLine} onClick={onOpen}>{t.round.record}</Button>
          : payment.state === 'inReview'
            ? <Button onClick={onOpen}>{t.round.mine.see}</Button>
            : <><p className="line-detail">{t.round.mine.hint}</p><Button look="primary" onClick={onOpen}>{payment.sentBackReason ? t.round.mine.again : t.round.mine.send}</Button></>
      )}
      {nextTurn && !earlier && <p className="line-detail">{t.home.myTurn(nextTurn.number, f.day(nextTurn.dueDate))}</p>}
    </section>
  );
}

function Groups({ round, payments, stillLate, onOpen }: { round: Round; payments: Installment[]; stillLate: Installment[]; onOpen: (payment: Pick<Installment, 'id' | 'round'>) => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  // The organizer checks proofs from every round in one place.
  const groups = groupPayments(payments).filter(({ group }) => !(c.isOrganizer && group === 'inReview'));
  return (
    <div className="round-groups">
      {c.isOrganizer && c.reviews.length > 0 && (
        <GroupOf title={t.round.groups.check} count={c.reviews.length} state="inReview">
          {c.reviews.map((review) => <ReviewLine key={review.submissionId} review={review} otherRound={review.round !== round.number} onOpen={() => onOpen({ id: review.installmentId, round: review.round })} />)}
        </GroupOf>
      )}
      {stillLate.length > 0 && (
        <GroupOf title={t.round.groups.stillLate} count={stillLate.length}>
          {stillLate.map((payment) => <PaymentLine key={payment.id} payment={payment} earlier onOpen={() => onOpen(payment)} />)}
        </GroupOf>
      )}
      {groups.map(({ group, payments: found }) => (
        <GroupOf key={group} title={t.round.groups[group]} count={found.length} state={group}>
          {found.map((payment) => <PaymentLine key={payment.id} payment={payment} onOpen={() => onOpen(payment)} />)}
        </GroupOf>
      ))}
    </div>
  );
}

const swatches: Partial<Record<Group, string>> = { paid: 'meter-paid', inReview: 'meter-waiting', late: 'meter-late' };

/** The coloured square ties the group to its part of the bar above. */
function GroupOf({ title, count, state, children }: { title: string; count: number; state?: Group; children: ReactNode }) {
  return (
    <section className="group">
      <h2 className="group-title">{state && swatches[state] && <span className={`swatch ${swatches[state]}`} aria-hidden="true" />}{title} <span className="group-count">{count}</span></h2>
      <ul className="sheet ruled">{children}</ul>
    </section>
  );
}

function ReviewLine({ review, otherRound, onOpen }: { review: Review; otherRound: boolean; onOpen: () => void }) {
  const { book } = useCommittee();
  const { t, f } = useI18n();
  const name = book.member(review.memberId).name;
  return (
    <li className="line">
      <span className="line-mark"><Mark state="inReview" /></span>
      <button type="button" className="line-body line-open" onClick={onOpen}>
        <span className="line-name">{name}</span>
        <Facts>{f.money(review.amount)}{f.list(t.method[review.method], f.day(review.paidOn))}{otherRound && t.register.round(review.round)}</Facts>
        <Repeats review={review} />
      </button>
      <span className="line-end"><Button small look="primary" onClick={onOpen}>{t.round.check}</Button></span>
    </li>
  );
}

function PaymentLine({ payment, earlier, onOpen }: { payment: Installment; earlier?: boolean; onOpen: () => void }) {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const stateText = useStateText();
  const reminder = useReminder(payment);
  const member = book.member(payment.memberId);
  const mine = member.id === book.me?.id;
  const open = !isPaid(payment);

  const detail = isPaid(payment)
    ? [payment.method && t.method[payment.method], payment.paidOn && f.day(payment.paidOn), payment.state === 'paidLate' && t.state.paidLate.toLowerCase()]
    : [earlier && t.register.round(payment.round), f.money(payment.amount), payment.state === 'late' && stateText('late', payment.daysLate), payment.sentBackReason && t.payment.status.sentBack, payment.remindedAt && t.round.remindedAt(f.day(f.dayOf(payment.remindedAt)))];
  const text = (
    <>
      <span className="line-name">{member.name}{mine && <span className="quiet"> ({t.common.you})</span>}</span>
      <Facts>{detail}</Facts>
    </>
  );

  return (
    <li className="line">
      <span className="line-mark"><Mark state={payment.state} daysLate={payment.daysLate} /><span className="only-heard">{stateText(payment.state, payment.daysLate)}</span></span>
      {c.isOrganizer || mine
        ? <button type="button" className="line-body line-open" aria-label={t.round.details(member.name)} onClick={onOpen}>{text}</button>
        : <div className="line-body">{text}</div>}
      {c.isOrganizer && open && c.status === 'active' && (
        <span className="line-end no-print">
          {!mine && payment.state !== 'upcoming' && <ButtonAway small icon={MessageCircle} href={reminder}>{t.round.remind}</ButtonAway>}
          <Button small icon={PencilLine} onClick={onOpen}>{t.round.record}</Button>
        </span>
      )}
    </li>
  );
}
