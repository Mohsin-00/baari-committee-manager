import { useQuery } from '@tanstack/react-query';
import { ChevronDown, MessageCircle, ShieldAlert, ShieldCheck } from 'lucide-react';
import { useMemo, useState } from 'react';
import { queries } from '../../api/queries';
import { useI18n } from '../../i18n';
import { describeEntry } from '../../lib/describe';
import { checkRecord, findFingerprint, readEntry, type RecordRow, shortFingerprint } from '../../lib/ledger';
import { whatsApp } from '../../lib/phone';
import { contradicted, sightings } from '../../lib/witness';
import { Button, ButtonAway } from '../../ui/Button';
import { Facts } from '../../ui/Facts';
import { Disclosure, TextArea } from '../../ui/Field';
import { LoadError, Loading } from '../../ui/Notices';
import { CopyButton } from '../../ui/ShareLink';
import { useCommittee } from './context';

export function RecordPage() {
  const { source, shared } = useCommittee();
  const { data, error, refetch, dataUpdatedAt, isFetching } = useQuery({ ...queries.record(source), refetchInterval: shared ? 60_000 : false });
  if (error && !data) return <LoadError error={error} retry={() => void refetch()} />;
  if (!data) return <Loading />;
  return <div className="record-page"><CheckPanel rows={data} loadedAt={isFetching ? 0 : dataUpdatedAt} /><Lines rows={data} /></div>;
}

function Lines({ rows }: { rows: RecordRow[] }) {
  const { t, f } = useI18n();
  const [count, setCount] = useState(40);

  const days: { day: string; lines: RecordRow[] }[] = [];
  for (const row of rows.slice(-count).toReversed()) {
    const day = f.dayOf(readEntry(row).at);
    if (days.at(-1)?.day !== day) days.push({ day, lines: [] });
    days.at(-1)!.lines.push(row);
  }

  return (
    <section className="stack-close">
      <p className="quiet">{t.record.intro}</p>
      <div className="sheet">
        {days.map(({ day, lines }) => (
          <section key={`${day}-${lines[0]!.sequence}`}>
            <h2 className="record-day">{f.longDay(day)}</h2>
            <ol className="ruled">{lines.map((row) => <Line key={row.sequence} row={row} />)}</ol>
          </section>
        ))}
      </div>
      {rows.length > count && <div><Button icon={ChevronDown} onClick={() => setCount(count + 100)}>{t.record.more}</Button></div>}
    </section>
  );
}

function Line({ row }: { row: RecordRow }) {
  const { t, f } = useI18n();
  const entry = readEntry(row);
  return (
    <li className="line record-line">
      <span className="line-mark">{row.sequence}</span>
      <details className="line-body record-raw">
        <summary title={t.record.raw}>
          <span className="line-name">{describeEntry(entry, t, f)}</span>
          <Facts>{f.time(entry.at)}{t.record.by(entry.by)}</Facts>
        </summary>
        <code>{row.body}</code>
        <code>{row.hash}</code>
      </details>
    </li>
  );
}

/** Works the whole record out again, compares it with what this device saw on earlier visits, and helps to share its fingerprint. */
function CheckPanel({ rows, loadedAt }: { rows: RecordRow[]; loadedAt: number }) {
  const { c } = useCommittee();
  const { t, f } = useI18n();
  const [seen] = useState(() => sightings(c.id));
  const [saved, setSaved] = useState('');
  const check = useMemo(() => checkRecord(rows), [rows]);
  const [rewritten] = contradicted(rows, seen, loadedAt);
  const [first] = seen;
  const newest = rows.at(-1);
  const match = saved.trim() ? findFingerprint(rows, saved) : null;

  if (!newest) return null;
  const fingerprint = shortFingerprint(newest.hash);
  return (
    <aside className="sheet sheet-pad record-check">
      {!check.ok ? (
        <div className="note note-late" role="alert"><h2 className="row"><ShieldAlert aria-hidden="true" />{t.record.broken(check.brokenAt)}</h2><p>{t.record.brokenText}</p></div>
      ) : rewritten ? (
        <div className="note note-late" role="alert"><h2 className="row"><ShieldAlert aria-hidden="true" />{t.record.rewritten}</h2><p>{t.record.rewrittenText(rewritten.line, f.moment(rewritten.at))}</p></div>
      ) : (
        <div className="stack-close"><h2 className="row record-fine"><ShieldCheck aria-hidden="true" />{t.record.ok(check.entries)}</h2><p className="small">{t.record.okText} {first && t.record.seen(f.day(f.dayOf(first.at)))}</p></div>
      )}

      <div className="dialog-part">
        <h3>{t.record.fingerprint}</h3>
        <p className="fingerprint">{fingerprint}</p>
        <p className="line-detail">{t.record.fingerprintText}</p>
        <div className="row">
          <ButtonAway small icon={MessageCircle} href={whatsApp(t.record.shareText(c.name, newest.sequence, fingerprint))}>{t.record.share}</ButtonAway>
          <CopyButton text={fingerprint} label={t.record.copy} />
        </div>
      </div>

      <Disclosure title={t.record.compare}>
        <TextArea label={t.record.compareLabel} value={saved} onValue={setSaved} rows={3} />
        <div role="status">
          {saved.trim() && (match
            ? <p className="note note-paid">{t.record.found(match.sequence, f.moment(readEntry(match).at))}</p>
            : <p className="note note-late">{t.record.notFound}</p>)}
        </div>
      </Disclosure>
    </aside>
  );
}
