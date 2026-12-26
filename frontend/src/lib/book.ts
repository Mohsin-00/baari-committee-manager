import type { Committee, Installment, Member, Round, Seat } from '../api/types';

/** Answers the questions the committee pages keep asking, without searching the lists every time. */
export interface Book {
  /** People with a place in the committee. Those still waiting to be let in are not in it. */
  members: Member[];
  requests: Member[];
  me: Member | null;
  member: (id: string) => Member;
  holderOf: (seatId: string) => Member;
  /** Every share in the order of its turn, or in the order they were added while there are no turns yet. */
  seatsInOrder: Seat[];
  /** Who gets the pot of a round. Null until the draw decides. */
  receiverOf: (round: Round) => Member | null;
  round: (number: number) => Round | undefined;
  payment: (memberId: string, round: number) => Installment | undefined;
  paymentsIn: (round: number) => Installment[];
  /** The rounds in which somebody gets the pot, earliest first. */
  turnsOf: (memberId: string) => Round[];
}

export function openBook(c: Committee): Book {
  const members = new Map(c.members.map((member) => [member.id, member]));
  const seats = new Map(c.seats.map((seat) => [seat.id, seat]));
  const rounds = new Map(c.rounds.map((round) => [round.number, round]));
  const payments = new Map(c.installments.map((payment) => [`${payment.memberId}:${payment.round}`, payment]));
  const holderOf = (seatId: string) => members.get(seats.get(seatId)!.memberId)!;
  const receiverOf = (round: Round) => (round.receiverSeatId ? holderOf(round.receiverSeatId) : null);

  return {
    members: c.members.filter((member) => member.status === 'active'),
    requests: c.members.filter((member) => member.status === 'requested'),
    me: c.myMemberId ? (members.get(c.myMemberId) ?? null) : null,
    member: (id) => members.get(id)!,
    holderOf,
    seatsInOrder: c.seats.toSorted((a, b) => (a.turn ?? a.number) - (b.turn ?? b.number)),
    receiverOf,
    round: (number) => rounds.get(number),
    payment: (memberId, round) => payments.get(`${memberId}:${round}`),
    paymentsIn: (round) => c.installments.filter((payment) => payment.round === round),
    turnsOf: (memberId) => c.rounds.filter((round) => receiverOf(round)?.id === memberId),
  };
}

export type Group = 'inReview' | 'late' | 'due' | 'upcoming' | 'paid';

/** The payments of one round, in the order they need attention. */
export function groupPayments(payments: Installment[]): { group: Group; payments: Installment[] }[] {
  const groupOf = (payment: Installment): Group => (payment.state === 'paidLate' ? 'paid' : payment.state);
  return (['inReview', 'late', 'due', 'upcoming', 'paid'] as const)
    .map((group) => ({ group, payments: payments.filter((payment) => groupOf(payment) === group) }))
    .filter(({ payments: found }) => found.length > 0);
}

export const sum = (payments: Installment[]) => payments.reduce((total, payment) => total + payment.amount, 0);
