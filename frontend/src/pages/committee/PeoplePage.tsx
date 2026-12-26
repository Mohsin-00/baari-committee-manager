import { Link2, PencilLine, UserRoundPlus } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import type { Member } from '../../api/types';
import { useI18n } from '../../i18n';
import { showPhone } from '../../lib/phone';
import { Button } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { Facts } from '../../ui/Facts';
import { SelectField, StepperField, TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { ShareLink } from '../../ui/ShareLink';
import { requireFilled, useAction } from '../../ui/useAction';
import { useCommittee } from './context';

type Open = { kind: 'add' | 'leave' } | { kind: 'edit' | 'link'; member: Member } | null;

export function PeoplePage() {
  const { c, book, shared } = useCommittee();
  const { t } = useI18n();
  const [open, setOpen] = useState<Open>(null);
  const forming = c.status === 'forming';
  const close = () => setOpen(null);
  return (
    <div className="stack">
      {c.isOrganizer && book.requests.length > 0 && (
        <section>
          <h2 className="section-title">{t.people.requests}</h2>
          <ul className="sheet ruled">{book.requests.map((member) => <Request key={member.id} member={member} />)}</ul>
        </section>
      )}
      <section>
        <div className="section-title">
          <h2>{t.common.people(book.members.length)}</h2>
          {c.isOrganizer && forming && <Button small icon={UserRoundPlus} onClick={() => setOpen({ kind: 'add' })}>{t.people.add}</Button>}
        </div>
        <ol className="sheet ruled">{book.members.map((member, index) => <Person key={member.id} member={member} number={index + 1} onOpen={setOpen} />)}</ol>
      </section>
      {!shared && forming && book.me && !c.isOrganizer && <div><Button look="danger" onClick={() => setOpen({ kind: 'leave' })}>{t.people.leave}</Button></div>}

      {open?.kind === 'add' && <PersonDialog onClose={close} />}
      {open?.kind === 'edit' && <PersonDialog member={open.member} onClose={close} />}
      {open?.kind === 'link' && <LinkDialog member={open.member} onClose={close} />}
      {open?.kind === 'leave' && <LeaveDialog onClose={close} />}
    </div>
  );
}

/** Somebody who opened the group link. Most are on the list already, under the name the organizer knows them by. */
function Request({ member }: { member: Member }) {
  const { c, book } = useCommittee();
  const { t } = useI18n();
  const forming = c.status === 'forming';
  const listed = book.members.filter((other) => !other.hasAccount);
  const sameNumber = listed.find((other) => other.phone !== null && other.phone === member.phone);
  const sameName = listed.find((other) => other.name.toLowerCase() === member.name.toLowerCase());
  const [picked, pick] = useState((sameNumber ?? sameName)?.id ?? (listed.length === 0 ? 'new' : ''));
  // Somebody else may have got that place in the meantime.
  const who = picked === 'new' || listed.some((other) => other.id === picked) ? picked : '';
  const [shares, setShares] = useState(1);
  const path = `/committees/${c.id}/members/${member.id}`;
  const accept = useAction(async () => {
    requireFilled({ who });
    await (who === 'new' ? api.post(`${path}/accept`, { shares }) : api.post(`${path}/match`, { listedId: who }));
  }, { form: true, done: t.people.acceptedDone(member.name) });
  const decline = useAction(() => api.delete(path), { done: t.people.declinedDone });
  const place = forming || listed.length > 0;
  const options: [string, string][] = [
    ...(who === '' ? [['', t.people.choose] as [string, string]] : []),
    ...listed.map((other): [string, string] => [other.id, other.name]),
    ...(forming ? [['new', t.people.someoneNew] as [string, string]] : []),
  ];

  return (
    <li className="line person-request">
      <span className="line-mark" aria-hidden="true">?</span>
      <div className="line-body">
        <span className="line-name">{member.name}</span>
        {member.phone && <bdi className="line-detail nums">{showPhone(member.phone)}</bdi>}
        <Form onSubmit={() => accept.run()} message={accept.message} failed={accept.failed}>
          {listed.length > 0 && <SelectField label={t.people.whoIs} hint={sameNumber && who === sameNumber.id ? t.people.sameNumber(sameNumber.name) : undefined} value={who} onValue={pick} error={accept.errorFor('who')} options={options} />}
          {who === 'new' && place && <StepperField label={t.terms.shares} value={shares} onValue={setShares} min={1} max={10} />}
          {!place && <p className="line-detail">{t.people.noPlace}</p>}
          <div className="row">
            {place && <Button type="submit" small look="primary" busy={accept.busy}>{t.people.accept}</Button>}
            <Button small busy={decline.busy} onClick={() => decline.run()}>{t.people.decline}</Button>
          </div>
        </Form>
      </div>
    </li>
  );
}

function Person({ member, number, onOpen }: { member: Member; number: number; onOpen: (open: Open) => void }) {
  const { c, book, shared } = useCommittee();
  const { t } = useI18n();
  const paid = member.paidOnTime + member.paidLate;
  const running = c.status === 'forming' || c.status === 'active';
  return (
    <li className="line">
      <span className="line-mark" aria-hidden="true">{number}</span>
      <div className="line-body">
        <div className="row person-name">
          <span className="line-name">{member.name}{member.id === book.me?.id && <span className="quiet"> ({t.common.you})</span>}</span>
          {member.isOrganizer && <span className="chip chip-pen">{t.people.organizer}</span>}
          {member.lateNow > 0 && <span className="chip chip-late">{t.people.lateNow(member.lateNow)}</span>}
          {!member.hasAccount && !shared && <span className="chip">{t.people.noAccount}</span>}
        </div>
        <Facts>
          {c.status !== 'forming' && (paid > 0 ? t.people.paidOnTime(member.paidOnTime, paid) : t.people.noPayments)}
          {member.shares !== 1 && t.common.shares(member.shares)}
          {member.phone && <bdi className="nums">{showPhone(member.phone)}</bdi>}
        </Facts>
      </div>
      {c.isOrganizer && running && (
        <div className="line-end no-print">
          {member.claimCode && <Button small icon={Link2} onClick={() => onOpen({ kind: 'link', member })}>{t.people.link}</Button>}
          <Button small icon={PencilLine} aria-label={t.people.editTitle(member.name)} onClick={() => onOpen({ kind: 'edit', member })}>{t.people.edit}</Button>
        </div>
      )}
    </li>
  );
}

/** Adds somebody, or changes somebody who is already on the list. */
function PersonDialog({ member, onClose }: { member?: Member; onClose: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [name, setName] = useState(member?.name ?? '');
  const [phone, setPhone] = useState(member?.phone ? showPhone(member.phone) : '');
  const [shares, setShares] = useState(member?.shares ?? 1);
  const [asking, setAsking] = useState<'remove' | 'unlink' | null>(null);
  const forming = c.status === 'forming';
  const path = `/committees/${c.id}/members`;
  const save = useAction(async () => {
    requireFilled({ name });
    const details = { name, phone: phone.trim() || null, shares };
    await (member ? api.put(`${path}/${member.id}`, details) : api.post(path, details));
  }, { form: true, done: member ? t.manage.saved : t.people.added, onDone: onClose });

  if (member && asking) return <Ask kind={asking} member={member} onClose={onClose} onBack={() => setAsking(null)} />;
  return (
    <Dialog title={member ? t.people.editTitle(member.name) : t.people.addTitle} onClose={onClose}>
      <Form onSubmit={() => save.run()} message={save.message} failed={save.failed}>
        <TextField label={t.terms.person} value={name} onValue={setName} error={save.errorFor('name')} maxLength={80} autoComplete="off" />
        <TextField label={t.terms.phone} optional value={phone} onValue={setPhone} error={save.errorFor('phone')} type="tel" autoComplete="off" ltr />
        {forming ? <StepperField label={t.terms.shares} value={shares} onValue={setShares} min={member?.isOrganizer ? 0 : 1} max={10} /> : <p className="quiet small">{t.people.fixed}</p>}
        <Button type="submit" look="primary" wide busy={save.busy}>{member ? t.common.save : t.people.add}</Button>
      </Form>
      {member && !member.isOrganizer && (member.hasAccount || forming) && (
        <div className="dialog-part person-actions">
          {member.hasAccount && <Button small onClick={() => setAsking('unlink')}>{t.people.unlink}</Button>}
          {forming && <Button small look="danger" onClick={() => setAsking('remove')}>{t.common.remove}</Button>}
        </div>
      )}
    </Dialog>
  );
}

function Ask({ kind, member, onClose, onBack }: { kind: 'remove' | 'unlink'; member: Member; onClose: () => void; onBack: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const path = `/committees/${c.id}/members/${member.id}`;
  const removing = kind === 'remove';
  const go = useAction(() => (removing ? api.delete(path) : api.post(`${path}/unlink`)), { done: removing ? t.people.removed : t.people.unlinked, onDone: onClose });
  return (
    <Dialog title={removing ? t.people.removeAsk(member.name) : `${t.people.unlink}: ${member.name}`} onClose={onClose}>
      <p>{removing ? t.people.removeText : t.people.unlinkText}</p>
      <div className="form-actions"><Button look="danger" busy={go.busy} onClick={() => go.run()}>{removing ? t.common.remove : t.people.unlink}</Button><Button onClick={onBack}>{t.common.back}</Button></div>
    </Dialog>
  );
}

function LinkDialog({ member, onClose }: { member: Member; onClose: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const link = `${window.location.origin}/join/${member.claimCode}`;
  return (
    <Dialog title={t.people.linkFor(member.name)} onClose={onClose}>
      <p>{t.people.linkText}</p>
      <ShareLink link={link} message={t.invite.textFor(member.name, c.name, link)} phone={member.phone} />
    </Dialog>
  );
}

function LeaveDialog({ onClose }: { onClose: () => void }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const navigate = useNavigate();
  const leave = useAction(() => api.delete(`/committees/${c.id}/members/${c.myMemberId}`), { done: t.people.left, onDone: () => void navigate('/', { replace: true }) });
  return (
    <Dialog title={t.people.leaveAsk} onClose={onClose}>
      <p>{t.people.leaveText}</p>
      <div className="form-actions"><Button look="danger" busy={leave.busy} onClick={() => leave.run()}>{t.people.leave}</Button><Button onClick={onClose}>{t.common.cancel}</Button></div>
    </Dialog>
  );
}
