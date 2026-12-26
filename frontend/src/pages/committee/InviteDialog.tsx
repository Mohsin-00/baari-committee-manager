import { useState } from 'react';
import { useI18n } from '../../i18n';
import { Button } from '../../ui/Button';
import { Dialog } from '../../ui/Dialog';
import { ShareLink } from '../../ui/ShareLink';
import { useCommittee } from './context';

export function InviteDialog({ onClose }: { onClose: () => void }) {
  const { c, book } = useCommittee();
  const { t } = useI18n();
  const missing = book.members.filter((member) => !member.hasAccount && member.claimCode);
  const group = `${window.location.origin}/join/${c.inviteCode}`;
  // After the start the group link is only for people who are on the list and have no account yet.
  const open = c.inviteCode !== null && (c.status === 'forming' || missing.length > 0);
  return (
    <Dialog title={t.invite.title} onClose={onClose}>
      {open && (
        <section className="stack-close">
          <h3>{t.invite.group}</h3>
          <p className="line-detail">{c.status === 'forming' ? t.invite.groupText : t.invite.groupStarted}</p>
          <ShareLink link={group} message={t.invite.text(c.name, group)} />
        </section>
      )}
      <section className={open ? 'dialog-part' : 'stack-close'}>
        <h3>{t.invite.personal}</h3>
        <p className="line-detail">{missing.length > 0 ? t.invite.personalText : t.invite.allJoined}</p>
        <ul className="history">{missing.map((member) => <li key={member.id}><PersonalLink name={member.name} code={member.claimCode!} phone={member.phone} /></li>)}</ul>
      </section>
      {!open && <p className="line-detail">{t.invite.groupClosed}</p>}
    </Dialog>
  );
}

function PersonalLink({ name, code, phone }: { name: string; code: string; phone: string | null }) {
  const { c } = useCommittee();
  const { t } = useI18n();
  const [shown, show] = useState(false);
  const link = `${window.location.origin}/join/${code}`;
  return (
    <>
      <div className="row row-apart"><strong>{name}</strong>{!shown && <Button small onClick={() => show(true)}>{t.people.link}</Button>}</div>
      {shown && <ShareLink link={link} message={t.invite.textFor(name, c.name, link)} phone={phone} />}
    </>
  );
}
