import { useQuery } from '@tanstack/react-query';
import { ArrowLeft, Check, CircleAlert, CircleCheck, Shuffle, Wifi } from 'lucide-react';
import { type ReactNode, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router';
import { api, ApiError } from '../../api/client';
import { useLive } from '../../api/live';
import { queries } from '../../api/queries';
import type { Committee, Draw } from '../../api/types';
import { useI18n } from '../../i18n';
import { openBook } from '../../lib/book';
import { dueDate } from '../../lib/dates';
import { checkDraw, newMark } from '../../lib/draw';
import { markArrived, recallDraw, sawSeal, sendingMark } from '../../lib/drawMemory';
import { readEntry } from '../../lib/ledger';
import { Button, ButtonLink } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { Facts } from '../../ui/Facts';
import { Disclosure } from '../../ui/Field';
import { LoadError, Loading } from '../../ui/Notices';
import { UrduNames } from '../../ui/UrduNames';
import { useAction } from '../../ui/useAction';
import { Missing } from '../Missing';
import { Bowl } from './Bowl';
import './draw.css';

/** The bowl everybody stands around: shaking it, watching the names come out, and checking the result. */
export function DrawRoom() {
  const { id, drawId } = useParams() as { id: string; drawId: string };
  const { connected, enterDraw } = useLive();
  const committee = useQuery(queries.committee(`/committees/${id}`));
  const draw = useQuery({
    ...queries.draw(id, drawId),
    // Names arrive over the live connection. Asking as well keeps the draw going when that drops.
    refetchInterval: ({ state: { data } }) => (data?.status === 'open' || data?.status === 'revealing' ? (connected ? 15_000 : 1500) : false),
  });
  const [here, setHere] = useState<string[]>([]);
  useEffect(() => enterDraw(drawId, setHere), [enterDraw, drawId]);

  const seal = draw.data?.status === 'open' ? draw.data.seal : null;
  useEffect(() => { if (seal) sawSeal(drawId, seal); }, [drawId, seal]);

  const error = committee.error ?? draw.error;
  if (error instanceof ApiError && error.status === 404) return <Missing />;
  if (!committee.data || !draw.data) {
    return <div className="page">{error ? <LoadError error={error} retry={() => { void committee.refetch(); void draw.refetch(); }} /> : <Loading />}</div>;
  }
  return <Room c={committee.data} draw={draw.data} receivedAt={draw.dataUpdatedAt} here={here} connected={connected} />;
}

function Room({ c, draw, receivedAt, here, connected }: { c: Committee; draw: Draw; receivedAt: number; here: string[]; connected: boolean }) {
  const { t } = useI18n();
  const book = useMemo(() => openBook(c), [c]);
  const nameOf = (seatId: string) => book.holderOf(seatId).name;
  const single = draw.scope === 'oneTurn';
  const title = single ? t.draw.titleRound(draw.round!) : t.draw.title;
  const last = draw.revealed.at(-1);

  // The bowl wobbles whenever somebody shakes it, so everyone sees the others taking part.
  const shakes = draw.marks.map((mark) => mark.value).join();
  const [shake, setShake] = useState(0);
  const before = useRef(shakes);
  useEffect(() => {
    if (before.current === shakes) return;
    before.current = shakes;
    setShake((count) => count + 1);
  }, [shakes]);

  // The start button sits below the bowl. Whoever scrolled down to it, or read on, still sees the names come out.
  const stage = useRef<HTMLElement>(null);
  const statusBefore = useRef(draw.status);
  useEffect(() => {
    if (statusBefore.current === 'open' && draw.status === 'revealing') {
      const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
      stage.current?.scrollIntoView({ block: 'start', behavior: calm ? 'auto' : 'smooth' });
    }
    statusBefore.current = draw.status;
  }, [draw.status]);

  const announce = !last ? '' : single ? t.draw.picked(nameOf(last), draw.round!) : t.draw.cameOut(draw.revealed.length, nameOf(last));

  return (
    <div className="page draw">
      <title>{`${title} · ${c.name}`}</title>
      <UrduNames among={[c.name, ...c.members.map((member) => member.name)]} />
      <header className="draw-head">
        <Link to={`/committees/${c.id}`} className="draw-back"><ArrowLeft className="flip" aria-hidden="true" />{c.name}</Link>
        <h1>{title}</h1>
      </header>

      <section className="draw-stage" ref={stage}>
        <div className="draw-top">
          {draw.status !== 'completed' && draw.status !== 'cancelled' && (connected
            ? <span className="draw-here">{t.draw.here(Math.max(1, here.length))}</span>
            : <span className="draw-here"><Wifi aria-hidden="true" />{t.draw.reconnecting}</span>)}
        </div>
        <div className="draw-air">
          {draw.status === 'open' && <p className="draw-say">{t.draw.openText}</p>}
          {draw.status === 'cancelled' && <div className="draw-say"><h2>{t.draw.cancelledTitle}</h2><p>{t.draw.cancelledText}</p></div>}
          {draw.status === 'revealing' && !last && <Countdown until={receivedAt + (draw.nextInMs ?? 0)} />}
          {last && <Slip key={draw.revealed.length} number={single ? draw.round! : draw.revealed.length} name={nameOf(last)} />}
        </div>
        <Bowl slips={draw.entrants.length - draw.revealed.length} shake={shake} />
        <p className="only-heard" role="status">{announce}</p>
        <div className="draw-controls">
          {draw.status === 'open' && <Controls c={c} draw={draw} />}
          {draw.status === 'revealing' && <p>{t.draw.stillIn(draw.entrants.length - draw.revealed.length)}</p>}
          {draw.status === 'completed' && <Result c={c} draw={draw} />}
          {draw.status === 'cancelled' && <ButtonLink look="primary" to={`/committees/${c.id}`}>{t.draw.toCommittee}</ButtonLink>}
        </div>
      </section>

      {draw.status === 'open' || single ? <InBowl c={c} draw={draw} here={here} /> : draw.status !== 'cancelled' && <Order c={c} draw={draw} />}
      {draw.status === 'completed' ? <CheckPanel c={c} draw={draw} /> : draw.status !== 'cancelled' && <Fairness draw={draw} />}
    </div>
  );
}

function Countdown({ until }: { until: number }) {
  const { t } = useI18n();
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 100);
    return () => clearInterval(timer);
  }, []);
  const seconds = Math.max(1, Math.ceil((until - now) / 1000));
  return <div className="draw-countdown"><span>{t.draw.getReady}</span><strong key={seconds} aria-hidden="true">{seconds}</strong></div>;
}

/** One slip, up from the bowl and unfolded. */
function Slip({ number, name }: { number: number; name: string }) {
  return <div className="slip" aria-hidden="true"><div className="slip-paper"><span className="slip-number">{number}</span><span className="slip-name">{name}</span></div></div>;
}

function Controls({ c, draw }: { c: Committee; draw: Draw }) {
  const { t, f } = useI18n();
  const [cancelling, setCancelling] = useState(false);
  const path = `/committees/${c.id}/draws/${draw.id}`;
  const shaken = draw.marks.some((mark) => mark.memberId === c.myMemberId);
  const able = c.members.filter((member) => member.status === 'active' && member.hasAccount);
  const missing = able.filter((member) => !draw.marks.some((mark) => mark.memberId === member.id)).length;
  const shakes = t.draw.shakes(able.length - missing, able.length);

  const shake = useAction(async () => {
    const value = newMark();
    sendingMark(draw.id, value);
    await api.put(`${path}/mark`, { value });
    markArrived(draw.id, value);
  });
  const start = useAction(() => api.post(`${path}/start`));

  return (
    <>
      <div className="row">
        <Button look={shaken ? 'plain' : 'primary'} icon={shaken ? undefined : Shuffle} busy={shake.busy} onClick={() => shake.run()}>{shaken ? t.draw.shakeAgain : t.draw.shake}</Button>
        {shaken && <span className="row draw-shaken"><Check aria-hidden="true" />{t.draw.shaken}</span>}
      </div>
      <p>{c.isOrganizer ? shakes : f.sentences(shakes, t.draw.waitStart(c.organizerName))}</p>
      {c.isOrganizer && (
        <div className="draw-start">
          <p>{missing > 0 && `${t.draw.startEarly(missing)} `}{t.draw.startText}</p>
          <div className="row">
            <Button look={shaken ? 'primary' : 'plain'} busy={start.busy} onClick={() => start.run()}>{t.draw.start}</Button>
            <Button look="quiet" onClick={() => setCancelling(true)}>{t.draw.cancel}</Button>
          </div>
        </div>
      )}
      {cancelling && <CancelDialog path={path} onClose={() => setCancelling(false)} />}
    </>
  );
}

function CancelDialog({ path, onClose }: { path: string; onClose: () => void }) {
  const { t } = useI18n();
  const cancel = useAction(() => api.post(`${path}/cancel`), { onDone: onClose });
  return (
    <Dialog title={t.draw.cancel} onClose={onClose}>
      <p>{t.draw.cancelText}</p>
      <div className="form-actions"><Button look="danger" busy={cancel.busy} onClick={() => cancel.run()}>{t.draw.cancel}</Button><Button onClick={onClose}>{t.common.back}</Button></div>
    </Dialog>
  );
}

function Result({ c, draw }: { c: Committee; draw: Draw }) {
  const { t, f } = useI18n();
  const book = openBook(c);
  const mine = draw.revealed.flatMap((seat, index) => (book.holderOf(seat).id === c.myMemberId ? [index + 1] : []));
  return (
    <>
      <h2>{draw.scope === 'oneTurn' ? t.draw.doneOne(book.holderOf(draw.revealed[0]!).name) : t.draw.done}</h2>
      {draw.scope === 'allTurns' && mine.length > 0 && <p className="draw-mine">{mine.length === 1 ? t.draw.yourTurn(mine[0]!, f.longDay(dueDate(c.firstDueDate, c.frequency, mine[0]!))) : t.draw.yourTurns(f.list(...mine.map(String)))}</p>}
      <ButtonLink look="primary" to={`/committees/${c.id}`}>{t.draw.toCommittee}</ButtonLink>
    </>
  );
}

/** Everyone who can come out, and who has shaken the bowl. */
function InBowl({ c, draw, here }: { c: Committee; draw: Draw; here: string[] }) {
  const { t } = useI18n();
  const book = openBook(c);
  const slips = new Map<string, number>();
  for (const seat of draw.entrants) slips.set(book.holderOf(seat).id, (slips.get(book.holderOf(seat).id) ?? 0) + 1);
  const people = book.members.filter((member) => slips.has(member.id) || draw.marks.some((mark) => mark.memberId === member.id));
  return (
    <section>
      <h2 className="section-title">{t.draw.inBowl}</h2>
      <ul className="sheet ruled">
        {people.map((member) => {
          const shaken = draw.marks.some((mark) => mark.memberId === member.id);
          const count = slips.get(member.id) ?? 0;
          return (
            <li key={member.id} className="line">
              <span className="line-mark">{shaken && <span className="mark mark-paid" aria-hidden="true"><Check /></span>}</span>
              <div className="line-body">
                <div className="line-name">{member.name}{member.id === c.myMemberId && <span className="quiet"> ({t.common.you})</span>}</div>
                <Facts>{count === 0 ? t.draw.hadTurn : count > 1 && t.common.shares(count)}{shaken && t.draw.hasShaken}</Facts>
              </div>
              <div className="line-end">{draw.status === 'open' && here.includes(member.id) && <span className="chip chip-paid">{t.draw.isHere}</span>}</div>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

/** An empty page of the register that fills up line by line. */
function Order({ c, draw }: { c: Committee; draw: Draw }) {
  const { t, f } = useI18n();
  const book = openBook(c);
  return (
    <section>
      <h2 className="section-title">{t.draw.order}</h2>
      <ol className="sheet ruled draw-order">
        {draw.entrants.map((_, index) => {
          const seat = draw.revealed[index];
          const member = seat ? book.holderOf(seat) : null;
          return (
            <li key={index} className={member?.id === c.myMemberId ? 'line turn-mine' : 'line'}>
              <span className="line-mark">{index + 1}</span>
              <div className="line-body">{member && <span className="line-name draw-written">{member.name}{member.id === c.myMemberId && <span className="quiet"> ({t.common.you})</span>}</span>}</div>
              <span className="line-end line-detail">{f.day(dueDate(c.firstDueDate, c.frequency, index + 1))}</span>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

function Fairness({ draw }: { draw: Draw }) {
  const { t } = useI18n();
  return (
    <section className="draw-wide stack-close">
      <h2>{t.draw.fairTitle}</h2>
      <ul className="draw-points">{t.draw.fair.map((point) => <li key={point}>{point}</li>)}</ul>
      <Disclosure title={t.draw.seal}><code className="draw-code">{draw.seal}</code></Disclosure>
    </section>
  );
}

/** Does the whole draw again on this device and says what it found. */
function CheckPanel({ c, draw }: { c: Committee; draw: Draw }) {
  const { t } = useI18n();
  const record = useQuery(queries.record(`/committees/${c.id}`));
  const book = openBook(c);
  const result = useMemo(() => {
    if (!record.data) return null;
    const memory = recallDraw(draw.id);
    const opened = record.data.map(readEntry).find((entry) => entry.type === 'draw.opened' && entry.data.draw === draw.id);
    const mine = memory?.sent.find((value) => draw.marks.some((mark) => mark.value === value)) ?? memory?.sent.at(-1);
    return checkDraw({
      drawId: draw.id,
      secret: draw.secret!,
      entrants: draw.entrants,
      marks: draw.marks,
      revealed: draw.revealed,
      seals: [draw.seal, String(opened?.data.seal), ...(memory ? [memory.seal] : [])],
      myMark: mine && c.myMemberId ? { memberId: c.myMemberId, value: mine } : null,
    });
  }, [record.data, draw, c.myMemberId]);

  if (!result) return record.error ? null : <div className="draw-wide loading-line" />;
  const fine = result.sealMatches && result.orderMatches;
  return (
    <section className="draw-wide sheet sheet-pad stack-close">
      <h2>{fine ? t.draw.checkTitle : t.draw.checkFailed}</h2>
      <ul className="draw-checks">
        <Finding ok={result.sealMatches}>{t.draw.checkSeal}</Finding>
        <Finding ok={result.orderMatches}>{t.draw.checkOrder}</Finding>
        {result.myMarkUsed !== null && <Finding ok={result.myMarkUsed}>{result.myMarkUsed ? t.draw.checkMark : t.draw.checkMarkOther}</Finding>}
      </ul>
      {!fine && <p className="note note-late" role="alert">{t.draw.checkFailedText}</p>}
      <Disclosure title={t.draw.numbers}>
        <h3>{t.draw.seal}</h3><code className="draw-code">{draw.seal}</code>
        <h3>{t.draw.secret}</h3><code className="draw-code">{draw.secret}</code>
        <h3>{t.draw.mixed}</h3>
        {draw.marks.map((mark) => <div key={mark.memberId}><strong>{book.member(mark.memberId)?.name}</strong><code className="draw-code">{mark.value}</code></div>)}
      </Disclosure>
    </section>
  );
}

function Finding({ ok, children }: { ok: boolean; children: ReactNode }) {
  return <li className={ok ? 'draw-ok' : 'draw-bad'}>{ok ? <CircleCheck aria-hidden="true" /> : <CircleAlert aria-hidden="true" />}<span>{children}</span></li>;
}
