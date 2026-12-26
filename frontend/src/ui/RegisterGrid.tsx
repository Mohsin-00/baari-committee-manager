import { Check, Hourglass } from 'lucide-react';
import { useEffect, useRef } from 'react';
import type { PaymentState } from '../api/types';
import { useI18n } from '../i18n';
import { useStateText } from './State';
import './register.css';

export interface GridRow { id: string; name: string; you?: boolean; detail?: string }
export interface GridColumn { round: number; date: string; year?: string; now?: boolean }
export interface GridCell { state: PaymentState; daysLate: number; pot: boolean }

interface Props {
  rows: GridRow[];
  columns: GridColumn[];
  cell: (row: GridRow, column: GridColumn) => GridCell | null;
  onOpen?: (row: GridRow, column: GridColumn) => void;
}

/** The register: a line for every person, a column for every round. */
export function RegisterGrid({ rows, columns, cell, onOpen }: Props) {
  const { t, f } = useI18n();
  const stateText = useStateText();
  const now = useRef<HTMLTableCellElement>(null);

  // A committee of fifty rounds opens at the one that matters.
  useEffect(() => {
    const column = now.current;
    const box = column?.closest('.register-scroll');
    if (!column || !box) return;
    const sideways = Math.abs(column.offsetLeft - (getComputedStyle(box).direction === 'rtl' ? box.scrollWidth - column.offsetWidth : 0));
    if (sideways > box.clientWidth * 0.75) box.scrollLeft = (getComputedStyle(box).direction === 'rtl' ? -1 : 1) * (sideways - box.clientWidth * 0.6);
  }, []);

  return (
    <div className="register-scroll" role="region" aria-label={t.register.title} tabIndex={0}>
      <table className="register">
        <thead>
          <tr>
            <th scope="col" className="register-name">{t.register.person}</th>
            {columns.map((column) => (
              <th key={column.round} ref={column.now ? now : undefined} scope="col" className={column.now ? 'register-now' : undefined} aria-current={column.now || undefined}>
                <span className="only-heard">{t.register.round(column.round)}, {column.date} {column.year}</span>
                <span aria-hidden="true" className="register-round">{column.round}</span>
                <span aria-hidden="true" className="register-date">{column.date}</span>
                {column.year && <span aria-hidden="true" className="register-date">{column.year}</span>}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.id}>
              <th scope="row" className="register-name">
                <span>{row.name}{row.you && <span className="quiet no-print"> ({t.common.you})</span>}</span>
                {row.detail && <span className="register-detail">{row.detail}</span>}
              </th>
              {columns.map((column) => {
                const found = cell(row, column);
                if (!found) return <td key={column.round} />;
                const label = t.register.cell(row.name, column.round, f.list(stateText(found.state, found.daysLate), found.pot && t.register.gotPot));
                const className = `cell cell-${found.state}${found.pot ? ' cell-pot' : ''}`;
                return (
                  <td key={column.round} className={column.now ? 'register-now' : undefined}>
                    {onOpen
                      ? <button type="button" className={className} aria-label={label} title={label} onClick={() => onOpen(row, column)}><CellSign {...found} /></button>
                      : <span className={className} role="img" aria-label={label}><CellSign {...found} /></span>}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function CellSign({ state, daysLate }: Pick<GridCell, 'state' | 'daysLate'>) {
  if (state === 'paid' || state === 'paidLate') return <Check aria-hidden="true" />;
  if (state === 'inReview') return <Hourglass aria-hidden="true" />;
  if (state === 'late') return <span aria-hidden="true">{daysLate}</span>;
  return null;
}

/** What each sign means. Colour never carries it alone. */
export function RegisterLegend() {
  const { t } = useI18n();
  const signs: { state: PaymentState; pot?: boolean; text: string }[] = [
    { state: 'paid', text: t.state.paid },
    { state: 'paidLate', text: t.state.paidLate },
    { state: 'inReview', text: t.state.inReview },
    { state: 'late', text: t.state.lateBy(3) },
    { state: 'due', text: t.state.due },
    { state: 'upcoming', pot: true, text: t.register.pot },
  ];
  return (
    <ul className="legend" aria-label={t.register.legend}>
      {signs.map(({ state, pot, text }) => (
        <li key={text}><span className={`cell cell-${state}${pot ? ' cell-pot' : ''}`} aria-hidden="true"><CellSign state={state} daysLate={3} /></span>{text}</li>
      ))}
    </ul>
  );
}
