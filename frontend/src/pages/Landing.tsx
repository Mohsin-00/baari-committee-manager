import { useQuery } from '@tanstack/react-query';
import { queries } from '../api/queries';
import { api, setSession } from '../api/client';
import type { PaymentState, Session } from '../api/types';
import { useI18n } from '../i18n';
import { addDays, addMonths, todayInPakistan } from '../lib/dates';
import { Button, ButtonLink } from '../ui/Button';
import { type GridCell, RegisterGrid, RegisterLegend } from '../ui/RegisterGrid';
import { useAction } from '../ui/useAction';
import './landing.css';

// p paid, l paid late, r waiting for a check, 2 two days late, . still to come
const sample = [
  { en: 'Nani Jan', ur: 'نانی جان', states: 'pppp..' },
  { en: 'Bilal', ur: 'بلال', states: 'pplp..' },
  { en: 'Fatima', ur: 'فاطمہ', states: 'pppp..' },
  { en: 'Usman', ur: 'عثمان', states: 'plp2..' },
  { en: 'Hira', ur: 'حرا', states: 'pppr..' },
  { en: 'Zubair', ur: 'زبیر', states: 'pppp..' },
];
const signs: Record<string, PaymentState> = { 'p': 'paid', 'l': 'paidLate', 'r': 'inReview', '2': 'late', '.': 'upcoming' };

export function Landing() {
  const { t, f, language } = useI18n();
  const about = useQuery(queries.about());
  const now = 4;
  // The fourth payment was due two days ago, which is how late Usman is.
  const first = addMonths(addDays(todayInPakistan(), -2), 1 - now);
  const rows = sample.map((person, index) => ({ id: String(index), name: person[language], states: person.states }));
  const columns = sample.map((_, index) => ({ round: index + 1, date: f.shortDay(addMonths(first, index)), now: index + 1 === now }));
  const cell = (row: { id: string }, column: { round: number }): GridCell => ({
    state: signs[rows[Number(row.id)]!.states[column.round - 1]!]!,
    daysLate: 2,
    pot: Number(row.id) + 1 === column.round,
  });

  return (
    <div className="landing">
      <title>{`${t.app.name} · ${t.landing.title}`}</title>
      <section className="landing-hero">
        <div className="landing-words">
          <h1>{t.landing.title}</h1>
          <p className="landing-lead">{t.landing.lead}</p>
          <div className="row">
            <ButtonLink look="primary" to="/sign-up?next=/new">{t.landing.start}</ButtonLink>
            <ButtonLink to="/sign-in">{t.landing.signIn}</ButtonLink>
          </div>
          {about.data?.demo && <DemoDoor />}
        </div>
        <figure className="landing-sample">
          <RegisterGrid rows={rows} columns={columns} cell={cell} />
          <figcaption className="stack-close"><span>{t.landing.sampleTitle}</span><RegisterLegend /></figcaption>
        </figure>
      </section>

      <section className="landing-points">
        {t.landing.points.map((point) => (
          <div key={point.title} className="landing-point"><h2>{point.title}</h2><p>{point.text}</p></div>
        ))}
        <div className="landing-point landing-money"><h2>{t.landing.moneyTitle}</h2><p>{t.landing.moneyText}</p></div>
      </section>
    </div>
  );
}

/** Only there when the server runs with sample data. */
function DemoDoor() {
  const { t } = useI18n();
  const enter = useAction((account: string) => api.post<Session>('/auth/sign-in', { account, password: 'demo1234' }), { onDone: setSession });
  return (
    <div className="landing-demo">
      <div><strong>{t.landing.demo}</strong><p className="quiet small">{t.landing.demoHint}</p></div>
      <div className="row">
        <Button small busy={enter.busy} onClick={() => enter.run('03001111111')}>{t.landing.demoOrganizer}</Button>
        <Button small busy={enter.busy} onClick={() => enter.run('03002222222')}>{t.landing.demoMember}</Button>
      </div>
    </div>
  );
}
