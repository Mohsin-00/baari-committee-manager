import type { Installment } from '../../api/types';
import { useI18n } from '../../i18n';
import { whatsApp } from '../../lib/phone';
import { useCommittee } from './context';

/** A WhatsApp message that asks for one payment, with the link that helps this person most. */
export function useReminder(payment: Installment): string {
  const { c, book } = useCommittee();
  const { t, f } = useI18n();
  const member = book.member(payment.memberId);
  const origin = window.location.origin;
  const link = member.hasAccount ? `${origin}/committees/${c.id}?round=${payment.round}&open=mine`
    : member.claimCode ? `${origin}/join/${member.claimCode}`
    : '';
  const write = payment.state === 'late' ? t.payment.whatsAppText : t.payment.whatsAppSoon;
  return whatsApp(write(member.name, f.money(payment.amount), c.name, f.day(book.round(payment.round)!.dueDate), link).trim(), member.phone);
}
