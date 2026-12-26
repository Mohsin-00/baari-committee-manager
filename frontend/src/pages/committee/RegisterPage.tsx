import { Download } from 'lucide-react';
import { useMemo } from 'react';
import { api } from '../../api/client';
import { useI18n } from '../../i18n';
import { download } from '../../lib/download';
import { Button } from '../../ui/Button';
import { type GridRow, RegisterGrid, RegisterLegend } from '../../ui/RegisterGrid';
import { useAction } from '../../ui/useAction';
import { useCommittee } from './context';
import { useOpenPayment } from './openPayment';
import { PaymentDialog } from './PaymentDialog';

export function RegisterPage() {
  const { c, book, base, shared } = useCommittee();
  const { t, f } = useI18n();
  const { opened, open, close } = useOpenPayment(() => `${base}/register`);
  const save = useAction(() => api.file(`/committees/${c.id}/register.csv`), { onDone: (file) => download(file, `${c.name}.csv`) });

  // In the order of the turns, like the notebook. Who gets the pot then runs down as a diagonal.
  const rows = useMemo(() => {
    const first = new Map(book.members.map((member) => [member.id, book.turnsOf(member.id)[0]?.number ?? Infinity]));
    return book.members
      .toSorted((a, b) => first.get(a.id)! - first.get(b.id)!)
      .map((member): GridRow => ({ id: member.id, name: member.name, you: member.id === book.me?.id, detail: member.shares > 1 ? t.common.shares(member.shares) : undefined }));
  }, [book, t]);

  // The year is written once, where it changes.
  const newYear = (index: number) => {
    const year = c.rounds[index]!.dueDate.slice(0, 4);
    return year === (c.rounds[index - 1]?.dueDate ?? c.today).slice(0, 4) ? undefined : year;
  };

  if (c.rounds.length === 0) return <p className="quiet">{c.status === 'cancelled' ? t.committee.neverStarted : t.register.empty}</p>;
  return (
    <div className="stack-close">
      <RegisterGrid
        rows={rows}
        columns={c.rounds.map((round, index) => ({ round: round.number, date: f.shortDay(round.dueDate), year: newYear(index), now: round.number === c.currentRound }))}
        cell={(row, column) => {
          const payment = book.payment(row.id, column.round);
          return payment ? { state: payment.state, daysLate: payment.daysLate, pot: book.receiverOf(book.round(column.round)!)?.id === row.id } : null;
        }}
        onOpen={shared ? undefined : (row, column) => open(book.payment(row.id, column.round)!)}
      />
      <div className="row row-apart register-foot">
        <RegisterLegend />
        {!shared && <Button small icon={Download} busy={save.busy} className="no-print" onClick={() => save.run()}>{t.register.download}</Button>}
      </div>
      {opened && !shared && <PaymentDialog key={opened.id} payment={opened} onClose={close} onNext={open} />}
    </div>
  );
}
