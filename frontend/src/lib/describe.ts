import type { Frequency, Notification, PaymentMethod } from '../api/types';
import type { Dictionary } from '../i18n/en';
import type { Format } from './format';
import type { RecordEntry } from './ledger';

/** One line of the record as a sentence. A kind this version doesn't know yet still shows, by its raw name. */
export function describeEntry(entry: RecordEntry, t: Dictionary, f: Format): string {
  const lines = t.record.entries;
  const data = entry.data;
  const text = (key: string) => String(data[key] ?? '');
  const count = (key: string) => Number(data[key] ?? 0);
  const money = (key: string) => f.money(count(key));
  const day = (key: string) => (data[key] ? f.day(text(key)) : '');
  const method = () => t.method[text('method') as PaymentMethod] ?? text('method');
  const every = () => t.every[text('frequency') as Frequency] ?? '';
  const names = (list: unknown) => ((list as (string | { name: string })[] | null) ?? []).map((item, index) => `${index + 1}. ${typeof item === 'string' ? item : item.name}`);

  switch (entry.type) {
    case 'committee.created': return lines[entry.type](text('name'), money('amount'), every());
    case 'committee.terms_changed': return lines[entry.type](text('name'), money('amount'), every());
    case 'committee.details_changed': return lines[entry.type](text('name'));
    case 'committee.started': {
      const settled = count('settledRounds');
      return settled > 0
        ? lines['committee.startedAt'](count('people'), count('rounds'), money('pot'), settled)
        : lines['committee.started'](count('people'), count('rounds'), money('pot'));
    }
    case 'committee.completed': return lines[entry.type](count('rounds'));
    case 'committee.cancelled': case 'sharing.on': case 'sharing.off': case 'draw.cancelled': return lines[entry.type]();
    case 'order.set': return lines[entry.type](f.list(...names(data.order)));
    case 'member.added': case 'member.accepted': return lines[entry.type](text('member'), count('shares'));
    case 'member.changed': return lines[entry.type](text('was'), text('member'), count('shares'));
    case 'member.asked': case 'member.declined': case 'member.joined': case 'member.left': case 'member.removed': case 'member.unlinked':
      return lines[entry.type](text('member'));
    case 'member.matched': return lines[entry.type](text('asked'), text('member'));
    case 'payment.submitted': return lines[entry.type](text('member'), money('amount'), count('round'), method());
    case 'payment.approved': return lines[entry.type](text('member'), money('amount'), count('round'), day('paidOn'));
    case 'payment.sent_back': return lines[entry.type](text('member'), count('round'));
    case 'payment.recorded': return lines[entry.type](text('member'), money('amount'), count('round'), method(), day('paidOn'));
    case 'payment.reopened': return lines[entry.type](text('member'), money('amount'), count('round'), text('reason'));
    case 'payout.given': {
      const short = count('amount') - count('collected');
      return short > 0
        ? lines['payout.givenShort'](text('member'), money('amount'), count('round'), method(), f.money(short))
        : lines[entry.type](text('member'), money('amount'), count('round'), method());
    }
    case 'payout.undone': return lines[entry.type](text('member'), count('round'));
    case 'payout.confirmed': return lines[entry.type](text('member'), money('amount'), count('round'));
    case 'payout.problem': return lines[entry.type](text('member'), count('round'), text('problem'));
    case 'draw.opened': return lines[entry.type]((data.entrants as unknown[]).length);
    case 'draw.completed': return lines[entry.type](f.list(...names(data.order)));
    case 'swap.asked': case 'swap.accepted': case 'swap.done': return lines[entry.type](text('from'), count('fromTurn'), text('to'), count('toTurn'));
    case 'swap.declined': case 'swap.cancelled': case 'swap.dropped': return lines[entry.type](text('from'), text('to'));
    default: return entry.type;
  }
}

/** Where a notification leads, inside its committee. */
export function newsLink({ kind, committeeId, data }: Notification): string {
  const committee = `/committees/${committeeId}`;
  if (kind === 'draw.open' && data.drawId) return `${committee}/draw/${data.drawId}`;
  if (kind === 'member.declined' || kind === 'member.removed') return '/';
  if (kind.startsWith('member.')) return `${committee}/people`;
  if (kind.startsWith('swap.') || kind === 'draw.picked') return `${committee}/turns`;
  if (/^payment\.(soon|today|late|sent_back)$/.test(kind)) return `${committee}?round=${data.round}&open=mine`;
  return data.round ? `${committee}?round=${data.round}` : committee;
}

/** A notification as a sentence. */
export function describeNews({ kind, data }: Pick<Notification, 'kind' | 'data'>, t: Dictionary, f: Format): string {
  const write = (t.news.kinds as Record<string, (details: never) => string>)[kind];
  if (!write) return kind;
  const details: Record<string, string | number> = {};
  for (const [key, value] of Object.entries(data)) {
    if (key === 'amount') details.amount = f.money(Number(value));
    else if (key === 'dueDate' || key === 'date') details.day = f.day(value);
    else if (key === 'names') details.names = f.list(...value.split(', '));
    else if (key === 'turns') {
      const turns = value.split(', ');
      details.turns = f.list(...turns);
      details.count = turns.length;
    }
    else details[key] = /^\d+$/.test(value) ? Number(value) : value;
  }
  return write(details as never);
}
