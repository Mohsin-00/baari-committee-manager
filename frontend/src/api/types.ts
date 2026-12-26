// The API's answers, field for field: see Views.cs, Dashboard.cs, DrawActions.cs and the request records.
import type { Day } from '../lib/dates';

export type Language = 'en' | 'ur';
export type Frequency = 'weekly' | 'fortnightly' | 'monthly';
export type TurnMethod = 'fixed' | 'drawOnce' | 'drawEachRound';
export type CommitteeStatus = 'forming' | 'active' | 'completed' | 'cancelled';
export type PaymentMethod = 'cash' | 'bankTransfer' | 'raast' | 'easypaisa' | 'jazzCash' | 'other' | 'carriedOver';
export type PaymentState = 'upcoming' | 'due' | 'late' | 'inReview' | 'paid' | 'paidLate';

export interface User { id: string; name: string; phone: string; email: string | null; language: Language }
export interface Session { accessToken: string; expiresAt: string; user: User }

export interface Member {
  id: string;
  name: string;
  status: 'requested' | 'active';
  hasAccount: boolean;
  isOrganizer: boolean;
  shares: number;
  paidOnTime: number;
  paidLate: number;
  lateNow: number;
  /** Only the organizer gets phone numbers and personal links. */
  phone: string | null;
  claimCode: string | null;
}

/** One share. Its turn is null until the order is decided. */
export interface Seat { id: string; memberId: string; number: number; turn: number | null }

export interface Payout {
  amount: number;
  collected: number;
  method: PaymentMethod;
  reference: string | null;
  givenOn: Day;
  confirmed: boolean;
  problem: string | null;
}

export interface Round { number: number; dueDate: Day; receiverSeatId: string | null; collected: number; paidCount: number; payout: Payout | null }

export interface Installment {
  id: string;
  round: number;
  memberId: string;
  amount: number;
  state: PaymentState;
  daysLate: number;
  paidOn: Day | null;
  method: PaymentMethod | null;
  sentBackReason: string | null;
  remindedAt: string | null;
}

export interface Review {
  submissionId: string;
  installmentId: string;
  memberId: string;
  round: number;
  amount: number;
  method: PaymentMethod;
  reference: string | null;
  paidOn: Day;
  note: string | null;
  sentAt: string;
  proofType: string | null;
  repeats: { sameFile: boolean; memberId: string; round: number }[];
}

export interface Swap {
  id: string;
  fromSeatId: string;
  toSeatId: string;
  note: string | null;
  status: 'awaitingMember' | 'awaitingOrganizer' | 'done' | 'declined' | 'cancelled';
  canAccept: boolean;
  canApprove: boolean;
  canCancel: boolean;
}

export interface Committee {
  id: string;
  name: string;
  note: string | null;
  amount: number;
  pot: number;
  frequency: Frequency;
  firstDueDate: Day;
  graceDays: number;
  remindDaysBefore: number;
  turnMethod: TurnMethod;
  status: CommitteeStatus;
  organizerName: string;
  isOrganizer: boolean;
  myMemberId: string | null;
  today: Day;
  currentRound: number | null;
  inviteCode: string | null;
  shareToken: string | null;
  openDrawId: string | null;
  lastDrawId: string | null;
  members: Member[];
  seats: Seat[];
  rounds: Round[];
  installments: Installment[];
  reviews: Review[];
  swaps: Swap[];
  record: { entries: number; lastHash: string | null };
}

/** One attempt at a payment: a proof somebody sent, or a payment the organizer wrote down. */
export interface Submission {
  id: string;
  byOrganizer: boolean;
  method: PaymentMethod;
  reference: string | null;
  paidOn: Day;
  note: string | null;
  status: 'pending' | 'approved' | 'sentBack' | 'replaced' | 'reversed';
  reason: string | null;
  proofType: string | null;
  sentAt: string;
  answeredAt: string | null;
}

export interface CommitteeCard {
  id: string;
  name: string;
  status: CommitteeStatus;
  isOrganizer: boolean;
  /** This person asked to join and hasn't been let in yet. */
  waiting: boolean;
  amount: number;
  pot: number;
  frequency: Frequency;
  people: number;
  rounds: number;
  round: number | null;
  dueDate: Day | null;
  receiver: string | null;
  receiverIsMe: boolean;
  paid: number;
  inReview: number;
  late: number;
  paying: number;
  myState: PaymentState | null;
  myNextTurn: number | null;
  myNextTurnDate: Day | null;
}

export type TodoKind =
  | 'resend' | 'pay_late' | 'pay' | 'join_draw' | 'confirm_pot' | 'answer_swap'
  | 'answer_requests' | 'review' | 'chase_late' | 'pot_problem' | 'approve_swap' | 'open_draw' | 'give_pot';

export interface Todo {
  kind: TodoKind;
  committeeId: string;
  committee: string;
  round: number | null;
  amount: number | null;
  person: string | null;
  date: Day | null;
  count: number | null;
  drawId: string | null;
}

export interface Dashboard { committees: CommitteeCard[]; todos: Todo[] }

export interface Draw {
  id: string;
  committeeId: string;
  scope: 'allTurns' | 'oneTurn';
  round: number | null;
  status: 'open' | 'revealing' | 'completed' | 'cancelled';
  seal: string;
  /** Null until the last name is out. */
  secret: string | null;
  entrants: string[];
  marks: { memberId: string; value: string }[];
  /** Seat ids that are out so far, in turn order. */
  revealed: string[];
  picks: number;
  nextInMs: number | null;
  revealMs: number;
  openedAt: string;
  finishedAt: string | null;
}

export interface Notification { id: string; committeeId: string; kind: string; data: Record<string, string>; createdAt: string; read: boolean }

export interface JoinPreview {
  committeeId: string;
  committeeName: string;
  organizerName: string;
  amount: number;
  frequency: Frequency;
  shares: number;
  status: CommitteeStatus;
  /** Set when the link was made for one person. Everyone else asks to join. */
  memberName: string | null;
  /** Asking still makes sense. After the start, only while somebody on the list has no account. */
  open: boolean;
  alreadyIn: boolean;
  waiting: boolean;
}

export interface Terms {
  name: string;
  note: string | null;
  amount: number;
  frequency: Frequency;
  firstDueDate: Day;
  graceDays: number;
  remindDaysBefore: number;
  turnMethod: TurnMethod;
}

export interface NewMember { name: string; phone: string | null; shares: number }
