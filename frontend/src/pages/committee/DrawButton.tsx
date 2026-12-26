import { Shuffle } from 'lucide-react';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import { useI18n } from '../../i18n';
import { Button, ButtonLink } from '../../ui/Button';
import { useAction } from '../../ui/useAction';
import { useCommittee } from './context';

/** Goes to the draw that is open. Without one, the organizer can open it, and everybody else gets a notification. */
export function DrawButton() {
  const { c, shared } = useCommittee();
  const { t } = useI18n();
  const navigate = useNavigate();
  const at = (drawId: string) => `/committees/${c.id}/draw/${drawId}`;
  const open = useAction(() => api.post<{ id: string }>(`/committees/${c.id}/draws`), { onDone: ({ id }) => void navigate(at(id)) });
  if (shared) return null;
  if (c.openDrawId) return <div><ButtonLink look="primary" icon={Shuffle} to={at(c.openDrawId)}>{t.turns.goToDraw}</ButtonLink></div>;
  if (!c.isOrganizer) return null;
  return <div><Button look="primary" icon={Shuffle} busy={open.busy} onClick={() => open.run()}>{t.turns.openDraw}</Button></div>;
}
