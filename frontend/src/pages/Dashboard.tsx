import { useQuery } from '@tanstack/react-query';
import { Ban, CircleCheck, CircleCheckBig, Plus, UsersRound } from 'lucide-react';
import { Link } from 'react-router';
import { queries } from '../api/queries';
import type { CommitteeCard, Todo } from '../api/types';
import { useI18n } from '../i18n';
import { ButtonLink } from '../ui/Button';
import { Facts } from '../ui/Facts';
import { LoadError, Loading } from '../ui/Notices';
import { Mark, Meter, useStateText } from '../ui/State';
import { UrduNames } from '../ui/UrduNames';
import './dashboard.css';

export function Dashboard() {
  const { t } = useI18n();
  const { data, error, refetch } = useQuery(queries.dashboard());

  if (error && !data) return <div className="page"><LoadError error={error} retry={() => void refetch()} /></div>;
  if (!data) return <div className="page"><Loading /></div>;

  const over = (card: CommitteeCard) => card.status === 'completed' || card.status === 'cancelled';
  const running = data.committees.filter((card) => !over(card));
  const finished = data.committees.filter(over);

  return (
    <div className="page stack">
      <title>{`${t.home.title} · ${t.app.name}`}</title>
      <UrduNames among={[...data.committees.flatMap((card) => [card.name, card.receiver]), ...data.todos.map((todo) => todo.person)]} />
      <div className="row row-apart">
        <h1>{t.home.title}</h1>
        {data.committees.length > 0 && <ButtonLink icon={Plus} to="/new">{t.home.start}</ButtonLink>}
      </div>

      {data.committees.length === 0 ? (
        <div className="sheet empty">
          <h2>{t.home.emptyTitle}</h2>
          <p>{t.home.emptyText}</p>
          <ButtonLink look="primary" icon={Plus} to="/new">{t.home.start}</ButtonLink>
        </div>
      ) : (
        <>
          <Todos todos={data.todos} own={new Set(data.committees.filter((card) => card.isOrganizer).map((card) => card.id))} />
          {running.length > 0 && <ul className="cards">{running.map((card) => <li key={card.id}><Card card={card} /></li>)}</ul>}
          {finished.length > 0 && (
            <section>
              <h2 className="section-title">{t.home.finishedOnes}</h2>
              <ul className="cards">{finished.map((card) => <li key={card.id}><Card card={card} /></li>)}</ul>
            </section>
          )}
        </>
      )}
    </div>
  );
}

/** What this person has to do, most urgent first. `own` are the committees they run themselves. */
function Todos({ todos, own }: { todos: Todo[]; own: Set<string> }) {
  const { t } = useI18n();
  if (todos.length === 0) return <p className="row quiet"><CircleCheck aria-hidden="true" className="calm-icon" />{t.home.nothing}</p>;
  return (
    <section>
      <h2 className="section-title">{t.home.needsYou}</h2>
      <ol className="sheet ruled todos">
        {todos.map((todo, index) => <TodoLine key={`${todo.committeeId}-${todo.kind}-${todo.round}-${index}`} todo={todo} own={own.has(todo.committeeId)} number={index + 1} />)}
      </ol>
    </section>
  );
}

function TodoLine({ todo, own, number }: { todo: Todo; own: boolean; number: number }) {
  const { t, f } = useI18n();
  const amount = f.money(todo.amount ?? 0);
  const day = todo.date ? f.day(todo.date) : '';
  const round = todo.round ?? 0;
  const person = todo.person ?? '';
  const count = todo.count ?? 0;
  const committee = `/committees/${todo.committeeId}`;

  const { text, action } = {
    resend: () => t.todo.resend(round),
    pay_late: () => t.todo.pay_late(amount, day),
    pay: () => t.todo.pay(amount, day),
    join_draw: () => t.todo.join_draw(),
    confirm_pot: () => t.todo.confirm_pot(amount),
    answer_swap: () => t.todo.answer_swap(person),
    answer_requests: () => t.todo.answer_requests(count),
    review: () => t.todo.review(count),
    chase_late: () => t.todo.chase_late(count),
    pot_problem: () => t.todo.pot_problem(person, round),
    approve_swap: () => t.todo.approve_swap(count),
    open_draw: () => t.todo.open_draw(round, day),
    give_pot: () => t.todo.give_pot(person, amount),
  }[todo.kind]();
  const link = {
    resend: `${committee}?round=${round}&open=mine`,
    pay_late: `${committee}?round=${round}&open=mine`,
    pay: `${committee}?round=${round}&open=mine`,
    join_draw: `${committee}/draw/${todo.drawId}`,
    confirm_pot: `${committee}?round=${round}`,
    answer_swap: `${committee}/turns`,
    answer_requests: `${committee}/people`,
    review: committee,
    chase_late: `${committee}?round=${round}`,
    pot_problem: `${committee}?round=${round}`,
    approve_swap: `${committee}/turns`,
    open_draw: `${committee}/turns`,
    give_pot: `${committee}?round=${round}`,
  }[todo.kind];
  // Someone who runs the committee has nobody to send proof to. They write their own payment down.
  const label = own && (todo.kind === 'pay' || todo.kind === 'pay_late') ? t.round.record : action;
  const urgent = todo.kind === 'pay_late' || todo.kind === 'resend' || todo.kind === 'pot_problem';

  return (
    <li className="line">
      <span className={urgent ? 'line-mark todo-urgent' : 'line-mark'} aria-hidden="true">{number}</span>
      <div className="line-body"><div className="line-name">{text}</div><div className="line-detail">{todo.committee}</div></div>
      <div className="line-end"><ButtonLink small look={urgent ? 'primary' : 'plain'} to={link}>{label}</ButtonLink></div>
    </li>
  );
}

function Card({ card }: { card: CommitteeCard }) {
  const { t, f } = useI18n();
  const stateText = useStateText();
  const Sign = card.status === 'completed' ? CircleCheckBig : card.status === 'cancelled' ? Ban : UsersRound;
  const about = card.waiting ? t.home.waiting
    : card.status === 'completed' ? t.home.completed
    : card.status === 'cancelled' ? t.home.cancelled
    : card.status === 'forming' ? t.home.forming
    : null;

  return (
    <Link to={`/committees/${card.id}`} className="card sheet">
      <span className="card-margin" aria-hidden="true">
        {card.round && card.status === 'active' ? <><strong>{card.round}</strong><small>{t.round.of(card.rounds)}</small></> : <Sign />}
      </span>
      <span className="card-body">
        <span className="card-name">{card.name}</span>
        <Facts>{t.committee.each(f.money(card.amount), t.every[card.frequency])}{card.isOrganizer && t.home.youRun}</Facts>

        {about && <span className="row"><span className={card.waiting ? 'chip chip-waiting' : 'chip'}>{about}</span>{card.status === 'forming' && card.dueDate && <span className="line-detail">{t.home.starts(f.day(card.dueDate))}</span>}</span>}

        {card.status === 'active' && card.round && !card.waiting && (
          <>
            <span className="card-receiver">{card.receiverIsMe ? t.home.potToYou : card.receiver ? t.home.potTo(card.receiver) : t.home.potUndecided}</span>
            <Meter paid={card.paid} waiting={card.inReview} late={card.late} total={card.paying} label={t.home.paidOf(card.paid, card.paying)} />
            <span className="card-foot">
              <Facts>
                {t.home.paidOf(card.paid, card.paying)}
                {card.inReview > 0 && t.home.inReview(card.inReview)}
                {card.late > 0 && <strong className="card-late">{t.home.late(card.late)}</strong>}
                {card.dueDate && t.home.due(f.day(card.dueDate))}
              </Facts>
              {card.myState && <span className="card-mine"><Mark state={card.myState} /><span>{t.home.mine(card.myState === 'late' ? t.state.late : stateText(card.myState))}</span></span>}
            </span>
            {card.myNextTurn && card.myNextTurnDate && !card.receiverIsMe && <span className="line-detail">{t.home.myTurn(card.myNextTurn, f.day(card.myNextTurnDate))}</span>}
          </>
        )}
      </span>
    </Link>
  );
}
