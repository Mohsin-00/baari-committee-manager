import { ArrowDown, ArrowLeftRight, ArrowUp } from 'lucide-react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../../api/client';
import type { Committee, Round, Seat, Swap } from '../../api/types';
import { useI18n } from '../../i18n';
import type { Book } from '../../lib/book';
import { when } from '../../lib/when';
import { Button, ButtonLink, IconButton } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { SelectField, TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { Typed } from '../../ui/Typed';
import { useAction } from '../../ui/useAction';
import { useCommittee } from './context';
import { DrawButton } from './DrawButton';

export function TurnsPage() {
  const { c, shared } = useCommittee();
  const { t } = useI18n();
  if (c.status === 'forming') {
    // The list starts over when people are added or leave while it is being arranged.
    return c.turnMethod === 'fixed' ? <Arrange key={c.seats.map((seat) => seat.id).join()} /> : <InTheBowl />;
  }
  if (c.rounds.length === 0) return <p className="quiet">{t.committee.neverStarted}</p>;
  return (
    <div className="stack">
      {!shared && c.status === 'active' && <NextDraw />}
      {!shared && <Swaps />}
      <Turns />
    </div>
  );
}

function Turns() {
  const { c, book, shared } = useCommittee();
  const { t, f } = useI18n();
  const [asking, setAsking] = useState(false);
  const canSwap = c.status === 'active' && c.seats.some((seat) => isAhead(c.rounds, seat) && canMove(c, book, seat));

  return (
    <section>
      <div className="section-title">
        <h2>{t.turns.title}</h2>
        <span className="row">
          {c.lastDrawId && !shared && <ButtonLink small look="quiet" to={`/committees/${c.id}/draw/${c.lastDrawId}`}>{t.turns.seeDraw}</ButtonLink>}
          {canSwap && <Button small icon={ArrowLeftRight} onClick={() => setAsking(true)}>{t.turns.swap}</Button>}
        </span>
      </div>
      <ol className="sheet ruled">
        {c.rounds.map((round) => {
          const receiver = book.receiverOf(round);
          const isMine = receiver !== null && receiver.id === book.me?.id;
          const isNow = round.number === c.currentRound;
          return (
            <li key={round.number} className={['line', isMine && 'turn-mine', isNow && 'turn-now', round.payout && 'turn-past'].filter(Boolean).join(' ')} aria-current={isNow || undefined}>
              <span className="line-mark">{round.number}</span>
              <div className="line-body">
                <div className="line-name">{receiver ? receiver.name : <span className="quiet">{t.turns.undecided}</span>}</div>
                <div className="line-detail">{f.list(f.day(round.dueDate), !round.payout && c.status === 'active' && when(round.dueDate, c.today, t))}</div>
              </div>
              <div className="line-end">
                {isMine && <span className="chip chip-pen">{t.turns.yours}</span>}
                {round.payout ? <span className="chip chip-paid">{t.turns.given}</span> : isNow && <span className="chip">{t.turns.now}</span>}
              </div>
            </li>
          );
        })}
      </ol>
      {asking && <SwapDialog onClose={() => setAsking(false)} />}
    </section>
  );
}

/** Its turn is decided and the pot hasn't been handed over yet. */
const isAhead = (rounds: Round[], seat: Seat) => rounds.some((round) => round.number === seat.turn && !round.payout);

/** Your own turn, and for the organizer also those of people who can't ask here themselves. */
const canMove = (c: Committee, book: Book, seat: Seat) => seat.memberId === book.me?.id || (c.isOrganizer && !book.holderOf(seat.id).hasAccount);

function SwapDialog({ onClose }: { onClose: () => void }) {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const ahead = c.seats.filter((seat) => isAhead(c.rounds, seat)).toSorted((a, b) => a.turn! - b.turn!);
  const movable = ahead.filter((seat) => canMove(c, book, seat));
  const speaksForOthers = movable.some((seat) => seat.memberId !== book.me?.id);
  const [from, setFrom] = useState((movable.find((seat) => seat.memberId === book.me?.id) ?? movable[0]!).id);
  const asker = book.holderOf(from);
  const others = ahead.filter((seat) => seat.memberId !== asker.id);
  const [chosen, setChosen] = useState('');
  const to = (others.find((seat) => seat.id === chosen) ?? others[0])?.id ?? '';
  const other = to ? book.holderOf(to) : null;
  const [note, setNote] = useState('');
  // With nobody else to wait for, the organizer swaps the turns on the spot.
  const atOnce = c.isOrganizer && other !== null && (other.isOrganizer || !other.hasAccount);
  const ask = useAction(() => api.post(`/committees/${c.id}/swaps`, { fromSeatId: from, toSeatId: to, note: (!atOnce && note) || null }), { form: true, done: atOnce ? t.turns.approved : t.turns.swapSent(other?.name ?? ''), onDone: onClose });
  const whoAgrees = !other || other.id === book.me?.id ? undefined
    : other.isOrganizer ? t.turns.swapOrganizer
    : !other.hasAccount ? (c.isOrganizer ? t.turns.swapNoAccountYou : t.turns.swapNoAccount)(other.name)
    : c.isOrganizer ? t.turns.swapMember : t.turns.swapHint;
  const turn = (seat: Seat) => f.list(t.register.round(seat.turn!), f.day(book.round(seat.turn!)!.dueDate));
  const named = (seat: Seat): [string, string] => [seat.id, `${book.holderOf(seat.id).name} · ${turn(seat)}`];

  return (
    <Dialog title={speaksForOthers ? t.turns.swapAnyTitle : t.turns.swapTitle} onClose={onClose}>
      {others.length === 0 ? <p>{t.turns.swapNobody}</p> : (
        <Form onSubmit={() => ask.run()} message={ask.message} failed={ask.failed}>
          <SelectField label={speaksForOthers ? t.turns.swapAny : t.turns.swapMine} hint={asker.hasAccount ? undefined : t.turns.swapNoAccountYou(asker.name)} value={from} onValue={setFrom} options={movable.map((seat) => (speaksForOthers ? named(seat) : [seat.id, turn(seat)]))} />
          <SelectField label={t.turns.swapWith} hint={whoAgrees} value={to} onValue={setChosen} options={others.map(named)} />
          {!atOnce && <TextField label={t.turns.swapNote} optional value={note} onValue={setNote} error={ask.errorFor('note')} maxLength={300} />}
          <Button type="submit" look="primary" wide busy={ask.busy}>{atOnce ? t.turns.swapNow : t.turns.swapSend}</Button>
        </Form>
      )}
    </Dialog>
  );
}

function Swaps() {
  const { c } = useCommittee();
  const { t } = useI18n();
  const waiting = c.swaps.filter((swap) => swap.status === 'awaitingMember' || swap.status === 'awaitingOrganizer');
  if (waiting.length === 0) return null;
  return <section><h2 className="section-title">{t.turns.pending}</h2><ul className="sheet ruled">{waiting.map((swap) => <SwapLine key={swap.id} swap={swap} />)}</ul></section>;
}

function SwapLine({ swap }: { swap: Swap }) {
  const { c, book } = useCommittee();
  const { t } = useI18n();
  const path = `/committees/${c.id}/swaps/${swap.id}`;
  const turnOf = (seatId: string) => c.seats.find((seat) => seat.id === seatId)!.turn!;
  const from = book.holderOf(swap.fromSeatId);
  const to = book.holderOf(swap.toSeatId);
  const canAnswer = swap.canAccept || swap.canApprove;
  // A swap with the organizer doesn't need the organizer's answer on top.
  const settles = c.isOrganizer || from.isOrganizer;
  const agree = useAction(() => api.post(`${path}/${swap.canApprove ? 'approve' : 'accept'}`), { done: settles ? t.turns.approved : t.turns.accepted });
  const close = useAction(() => api.post(`${path}/close`), { done: t.turns.closed });
  const waitingFor = swap.status === 'awaitingMember' ? t.turns.awaitingMember(to.name)
    : to.hasAccount ? t.turns.awaitingOrganizer
    : (c.isOrganizer ? t.turns.swapNoAccountYou : t.turns.swapNoAccount)(to.name);

  return (
    <li className="line">
      <span className="line-mark"><ArrowLeftRight aria-hidden="true" /></span>
      <div className="line-body">
        <div className="line-name">{t.turns.swapLine(from.name, turnOf(swap.fromSeatId), to.name, turnOf(swap.toSeatId))}</div>
        <div className="line-detail">{waitingFor}</div>
        {swap.note && <Typed text={`“${swap.note}”`} />}
      </div>
      {(canAnswer || swap.canCancel) && (
        <div className="line-end">
          {canAnswer && <Button small look="primary" busy={agree.busy} onClick={() => agree.run()}>{t.turns.accept}</Button>}
          <Button small busy={close.busy} onClick={() => close.run()}>{canAnswer ? t.turns.decline : t.turns.withdraw}</Button>
        </div>
      )}
    </li>
  );
}

/** When every round has its own draw and this one hasn't been held. */
function NextDraw() {
  const { c, book } = useCommittee();
  const { t } = useI18n();
  const round = c.currentRound ? book.round(c.currentRound) : undefined;
  if (!round || book.receiverOf(round)) return null;
  return (
    <section className="note stack-close">
      <p>{t.turns.noName(round.number)} {!c.openDrawId && (c.isOrganizer ? t.turns.drawBox : t.turns.drawMember)}</p>
      <DrawButton />
    </section>
  );
}

function InTheBowl() {
  const { c, book } = useCommittee();
  const { t } = useI18n();
  const once = c.turnMethod === 'drawOnce';
  return (
    <div className="stack">
      <section className="note stack-close">
        <p>{!once ? t.ready.eachText : c.isOrganizer ? t.ready.drawText : t.ready.memberDraw}</p>
        {once && c.seats.length > 1 && <DrawButton />}
      </section>
      <section>
        <h2 className="section-title">{t.turns.undecidedText(c.seats.length)}</h2>
        <ul className="sheet ruled">
          {book.members.filter((member) => member.shares > 0).map((member) => (
            <li key={member.id} className="line"><span className="line-mark">{member.shares}×</span><div className="line-body line-name">{member.name}</div></li>
          ))}
        </ul>
      </section>
    </div>
  );
}

/** Putting the turns in order before the committee starts. Moves save themselves, so leaving the page can't lose one. */
function Arrange() {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  // Moves the server doesn't know yet. Without any, the list follows the server, also on a member's phone.
  const [draft, setDraft] = useState<string[] | null>(null);
  const order = draft ?? book.seatsInOrder.map((seat) => seat.id);
  const [moved, setMoved] = useState<{ seat: string; by: -1 | 1 } | null>(null);
  const list = useRef<HTMLOListElement>(null);
  const save = useAction(async (seatIds: string[]) => {
    await api.put(`/committees/${c.id}/order`, { seatIds });
    return seatIds;
  }, { done: t.turns.orderSaved, onDone: (seatIds) => setDraft((now) => (now === seatIds ? null : now)) });

  const waiting = useRef<{ seatIds: string[]; timer: number } | null>(null);
  const { run } = save;
  const send = useCallback(() => {
    if (!waiting.current) return;
    clearTimeout(waiting.current.timer);
    run(waiting.current.seatIds);
    waiting.current = null;
  }, [run]);
  useEffect(() => send, [send]); // Runs when the page is left.

  // Moving a line in the page drops the keyboard focus, so it goes back to the button that was pressed.
  useEffect(() => {
    if (!moved) return;
    const buttons = [...list.current!.children[order.indexOf(moved.seat)]!.querySelectorAll('button')];
    const pressed = buttons[moved.by === -1 ? 0 : 1]!;
    (pressed.disabled ? buttons.find((button) => !button.disabled) : pressed)?.focus();
  }, [moved, order]);

  const move = (index: number, by: -1 | 1) => {
    const next = [...order];
    [next[index], next[index + by]] = [next[index + by]!, next[index]!];
    setDraft(next);
    setMoved({ seat: order[index]!, by });
    // A few moves in a row become one line on the record.
    clearTimeout(waiting.current?.timer);
    waiting.current = { seatIds: next, timer: window.setTimeout(send, 1000) };
  };

  return (
    <section className="stack-close">
      <p className="quiet">{t.turns.arrangeHint} {c.isOrganizer && t.turns.arrangeSaves}</p>
      <ol ref={list} className="sheet ruled">
        {order.map((seat, index) => {
          const name = book.holderOf(seat).name;
          return (
            <li key={seat} className="line">
              <span className="line-mark">{index + 1}</span>
              <div className="line-body line-name">{name}</div>
              {c.isOrganizer && (
                <div className="line-end"><span className="turn-moves">
                  <IconButton icon={ArrowUp} label={t.turns.up(name)} disabled={index === 0} onClick={() => move(index, -1)} />
                  <IconButton icon={ArrowDown} label={t.turns.down(name)} disabled={index === order.length - 1} onClick={() => move(index, 1)} />
                </span></div>
              )}
            </li>
          );
        })}
      </ol>
      <p className="only-heard" role="status">{moved && `${book.holderOf(moved.seat).name}: ${f.number(order.indexOf(moved.seat) + 1)}`}</p>
      {draft && save.failed && (
        <div className="turn-save row row-apart"><span>{t.turns.unsaved}</span><Button look="primary" onClick={() => run(draft)}>{t.turns.saveOrder}</Button></div>
      )}
    </section>
  );
}
