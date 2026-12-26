import { HandCoins, Undo2 } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import type { Committee, Installment, Member, Payout, PaymentMethod, Round } from '../../api/types';
import { useI18n } from '../../i18n';
import { type Book, sum } from '../../lib/book';
import { Button } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { Facts } from '../../ui/Facts';
import { Disclosure, TextField, Tick } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { Code, Typed } from '../../ui/Typed';
import { requireFilled, useAction } from '../../ui/useAction';
import { useCommittee } from './context';
import { MethodPicker, ReasonForm } from './PaymentForms';

/** Handing the pot over, and what happened to it afterwards. */
export function PayoutCard({ round, payments }: { round: Round; payments: Installment[] }) {
  const { c, book, base } = useCommittee();
  const { t } = useI18n();
  const navigate = useNavigate();
  const [giving, setGiving] = useState(false);
  const receiver = book.receiverOf(round);

  if (round.payout && receiver) return <Given round={round} payout={round.payout} receiver={receiver} />;
  if (!receiver || !c.isOrganizer || c.status !== 'active' || c.currentRound === null || round.number > c.currentRound) return null;

  // The committee moves on to the next round now. Stay here, where the handover shows and can be undone.
  const given = () => {
    setGiving(false);
    window.scrollTo({ top: 0, behavior: 'instant' });
    void navigate(`${base}?round=${round.number}`, { replace: true });
  };
  const missing = payments.filter((payment) => payment.state !== 'paid' && payment.state !== 'paidLate');
  return (
    <section className="sheet sheet-pad mine">
      <h2>{t.payout.title(receiver.name)}</h2>
      <p className="line-detail">{missing.length === 0 ? t.payout.ready : t.payout.unpaid(missing.length)}</p>
      <Button look={missing.length === 0 ? 'primary' : 'plain'} icon={HandCoins} onClick={() => setGiving(true)}>{t.payout.give}</Button>
      {giving && <GiveDialog round={round} receiver={receiver} short={sum(missing)} onGiven={given} onClose={() => setGiving(false)} />}
    </section>
  );
}

function GiveDialog({ round, receiver, short, onGiven, onClose }: { round: Round; receiver: Member; short: number; onGiven: () => void; onClose: () => void }) {
  const { c } = useCommittee();
  const { t, f } = useI18n();
  const [method, setMethod] = useState<PaymentMethod | null>(null);
  const [givenOn, setGivenOn] = useState(c.today);
  const [reference, setReference] = useState('');
  const [acceptShort, setAcceptShort] = useState(false);
  const give = useAction(async () => {
    requireFilled({ method: method ?? '', givenOn }, { acceptShort: short > 0 && !acceptShort && 'payout.tick_short' });
    await api.post(`/committees/${c.id}/rounds/${round.number}/payout`, { method, reference: reference || null, givenOn, acceptShort });
  }, { form: true, done: t.payout.saved, onDone: onGiven });

  return (
    <Dialog title={t.payout.title(receiver.name)} onClose={onClose}>
      <p className="pot-amount">{f.money(c.pot)} {f.spoken(c.pot) && <span className="quiet small nums">{f.spoken(c.pot)}</span>}</p>
      <Form onSubmit={() => give.run()} message={give.message} failed={give.failed}>
        <MethodPicker label={t.payout.how} value={method} onValue={setMethod} error={give.errorFor('method')} />
        <TextField label={t.payout.givenOn} type="date" max={c.today} value={givenOn} onValue={setGivenOn} error={give.errorFor('givenOn') ?? give.errorFor('paidOn')} />
        <Disclosure title={t.payment.reference}>
          <TextField label={t.payment.reference} optional value={reference} onValue={setReference} error={give.errorFor('reference')} maxLength={60} ltr />
        </Disclosure>
        {short > 0 && <Tick checked={acceptShort} onValue={setAcceptShort} error={give.errorFor('acceptShort')}>{t.payout.short(f.money(short))}</Tick>}
        <Button type="submit" look="primary" wide busy={give.busy}>{t.payout.save}</Button>
      </Form>
    </Dialog>
  );
}

/**
 * The committee moves on as soon as a pot is handed over, and so does everybody's screen. What is still open
 * about another round stays in sight: the question to whoever got it, and a problem the organizer has to settle.
 */
export function openPots(c: Committee, book: Book, shown: Round): Round[] {
  if (c.status === 'cancelled') return [];
  return c.rounds.filter((round) => {
    if (round === shown || !round.payout || round.payout.confirmed || round.payout.method === 'carriedOver') return false;
    return c.isOrganizer ? round.payout.problem !== null : book.receiverOf(round)?.id === book.me?.id;
  });
}

export function OpenPot({ round }: { round: Round }) {
  const { book } = useCommittee();
  return <Given round={round} payout={round.payout!} receiver={book.receiverOf(round)!} elsewhere />;
}

function Given({ round, payout, receiver, elsewhere }: { round: Round; payout: Payout; receiver: Member; elsewhere?: boolean }) {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const [reporting, setReporting] = useState(false);
  const path = `/committees/${c.id}/rounds/${round.number}/payout`;
  const confirm = useAction(() => api.post(`${path}/confirm`), { done: t.payout.thanks });
  const undo = useAction(() => api.delete(path), { done: t.payout.undone });

  const mine = receiver.id === book.me?.id;
  // Somebody without an account can't answer, and an organizer doesn't have to answer themself.
  const canAnswer = receiver.hasAccount && !receiver.isOrganizer && payout.method !== 'carriedOver';
  const latest = c.rounds.filter((other) => other.payout).at(-1) === round;
  const asked = mine && canAnswer && !payout.confirmed;

  return (
    <section className="sheet sheet-pad mine">
      {asked && !payout.problem
        ? <><h2>{t.payout.ask(f.money(payout.amount), round.number)}</h2><Facts>{f.list(t.method[payout.method], f.day(payout.givenOn))}{payout.reference && <Code>{payout.reference}</Code>}</Facts></>
        : <p>{elsewhere && <strong>{t.register.round(round.number)}: </strong>}{t.payout.given(f.money(payout.amount), receiver.name, f.day(payout.givenOn), t.method[payout.method])}</p>}
      {payout.collected < payout.amount && payout.method !== 'carriedOver' && <p className="line-detail">{t.payout.covered(f.money(payout.amount - payout.collected))}</p>}
      {payout.confirmed && <p className="note note-paid">{t.payout.confirmed(receiver.name)}</p>}
      {payout.problem && <div className="note note-late"><strong>{t.payout.problem(receiver.name)}</strong><Typed text={payout.problem} /></div>}
      {!payout.confirmed && !payout.problem && canAnswer && !mine && <p className="line-detail">{t.payout.waiting(receiver.name)}</p>}

      {asked && c.status !== 'cancelled' && (
        <div className="form-actions">
          <Button look="primary" busy={confirm.busy} onClick={() => confirm.run()}>{t.payout.yes}</Button>
          {!payout.problem && <Button onClick={() => setReporting(true)}>{t.payout.no}</Button>}
        </div>
      )}
      {c.isOrganizer && c.status === 'active' && latest && !payout.confirmed && payout.method !== 'carriedOver' && <div><Button small icon={Undo2} busy={undo.busy} onClick={() => undo.run()}>{t.payout.undo}</Button></div>}

      {reporting && (
        <Dialog title={t.payout.problemTitle} onClose={() => setReporting(false)}>
          <ReasonForm label={t.payout.problemWhat} hint={t.payout.problemHint} button={t.payout.problemSend} path={`${path}/problem`} done={t.payout.problemSent} onDone={() => setReporting(false)} onCancel={() => setReporting(false)} />
        </Dialog>
      )}
    </section>
  );
}
