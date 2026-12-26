import { useQuery } from '@tanstack/react-query';
import { CalendarClock, ListOrdered, ScrollText, Settings2, Table2, UserRoundPlus, UsersRound } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { NavLink, Outlet, useLocation, useParams } from 'react-router';
import { api, ApiError } from '../../api/client';
import { queries, type Source } from '../../api/queries';
import type { Committee } from '../../api/types';
import { useI18n } from '../../i18n';
import { openBook } from '../../lib/book';
import type { RecordRow } from '../../lib/ledger';
import { compareSighting, type Sighting } from '../../lib/witness';
import { Button, ButtonLink } from '../../ui/Button';
import { Facts } from '../../ui/Facts';
import { LoadError, Loading } from '../../ui/Notices';
import { Typed } from '../../ui/Typed';
import { UrduNames } from '../../ui/UrduNames';
import { Missing } from '../Missing';
import { CommitteeContext } from './context';
import { InviteDialog } from './InviteDialog';
import { ManageDialog } from './ManageDialog';
import './committee.css';

export function MyCommittee() {
  const id = useParams().id!;
  return <Layout key={id} source={`/committees/${id}`} base={`/committees/${id}`} shared={false} />;
}

export function SharedCommittee() {
  const token = useParams().token!;
  return <Layout key={token} source={`/shared/${encodeURIComponent(token)}`} base={`/s/${token}`} shared />;
}

/** The line this device saw last, if it's gone from the record. Looked up on every visit and whenever a line is added. */
function useRewritten(source: Source, c: Committee | undefined): Sighting | null {
  const [missing, setMissing] = useState<Sighting | null>(null);
  const [id, line, hash] = [c?.id, c?.record.entries, c?.record.lastHash];
  useEffect(() => {
    if (!id || !line || !hash) return;
    let current = true;
    const lineAt = async (number: number) => (await api.get<RecordRow[]>(`${source}/ledger?take=1&before=${number + 1}`))[0];
    // Without a connection there is nothing to compare. The next visit does it.
    compareSighting(id, { line, hash }, lineAt).then((found) => { if (current) setMissing(found); }, () => undefined);
    return () => { current = false; };
  }, [source, id, line, hash]);
  return missing;
}

function Layout({ source, base, shared }: { source: Source; base: string; shared: boolean }) {
  const { t, f } = useI18n();
  // The read-only page has no live connection, so it looks again now and then.
  const { data: c, error, refetch } = useQuery({ ...queries.committee(source), refetchInterval: shared ? 60_000 : false });
  const [dialog, setDialog] = useState<'invite' | 'manage' | null>(null);
  const open = useMemo(() => c && { c, book: openBook(c), source, base, shared }, [c, source, base, shared]);
  const rewritten = useRewritten(source, c);
  const onRecord = useLocation().pathname === `${base}/record`;

  // Also when the page is open already: the link was turned off, or the organizer removed this person.
  if (error instanceof ApiError && error.status === 404) return shared ? <Missing /> : <WaitingOrMissing id={base.split('/').at(-1)!} />;
  if (!open) return <div className="page">{error ? <LoadError error={error} retry={() => void refetch()} /> : <Loading />}</div>;

  const { c: committee } = open;
  const tabs = [
    { to: '', icon: CalendarClock, text: t.committee.tabs.round },
    { to: 'register', icon: Table2, text: t.committee.tabs.register },
    { to: 'turns', icon: ListOrdered, text: t.committee.tabs.turns },
    { to: 'record', icon: ScrollText, text: t.committee.tabs.record },
    { to: 'people', icon: UsersRound, text: t.committee.tabs.people, count: open.book.requests.length },
  ];
  const running = committee.status === 'forming' || committee.status === 'active';

  return (
    <CommitteeContext value={open}>
      <title>{`${committee.name} · ${t.app.name}`}</title>
      <UrduNames among={[committee.name, ...committee.members.map((member) => member.name)]} />
      <div className="committee-head">
        {shared && <p className="note no-print">{t.committee.sharedBar}</p>}
        <div className="row row-apart committee-title">
          <div>
            <h1>{committee.name}</h1>
            <Facts>
              {t.committee.each(f.money(committee.amount), t.every[committee.frequency])}
              {committee.isOrganizer ? t.committee.youRun : t.committee.runBy(committee.organizerName)}
            </Facts>
          </div>
          {committee.isOrganizer && running && (
            <div className="row no-print">
              <Button small icon={UserRoundPlus} onClick={() => setDialog('invite')}>{t.committee.invite}</Button>
              <Button small icon={Settings2} onClick={() => setDialog('manage')}>{t.committee.manage}</Button>
            </div>
          )}
        </div>
        {committee.note && <Typed className="committee-note" text={committee.note} />}
        {rewritten && !onRecord && (
          <div className="note note-late stack-close" role="alert">
            <p><strong>{f.sentences(t.record.rewritten)}</strong> {t.record.rewrittenText(rewritten.line, f.moment(rewritten.at))}</p>
            <div><ButtonLink small to={`${base}/record`}>{t.committee.tabs.record}</ButtonLink></div>
          </div>
        )}
      </div>

      <nav className="tabs no-print" aria-label={committee.name}>
        {tabs.map(({ to, icon: Icon, text, count }) => (
          <NavLink key={to} to={to === '' ? base : `${base}/${to}`} end={to === ''} className="tab">
            <span className="tab-icon"><Icon aria-hidden="true" />{count ? <span className="badge">{count}</span> : null}</span>
            {text}
          </NavLink>
        ))}
      </nav>

      <div className="page committee-page"><Outlet /></div>

      {dialog === 'invite' && <InviteDialog onClose={() => setDialog(null)} />}
      {dialog === 'manage' && <ManageDialog onClose={() => setDialog(null)} />}
    </CommitteeContext>
  );
}

/** Somebody who asked to join can't see the committee yet, but should hear why. */
function WaitingOrMissing({ id }: { id: string }) {
  const { t } = useI18n();
  const { data, isPending } = useQuery(queries.dashboard());
  const card = data?.committees.find((candidate) => candidate.id === id);
  if (isPending) return <div className="page"><Loading /></div>;
  if (!card?.waiting) return <Missing />;
  return (
    <div className="page page-narrow stack">
      <title>{`${card.name} · ${t.app.name}`}</title>
      <UrduNames among={[card.name]} />
      <h1>{card.name}</h1>
      <div className="note note-waiting"><strong>{t.committee.waitingTitle}</strong><p>{t.committee.waitingText}</p></div>
    </div>
  );
}
