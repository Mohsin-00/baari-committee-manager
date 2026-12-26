import { useQuery } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router';
import { api, ApiError } from '../api/client';
import { queries } from '../api/queries';
import { useSession } from '../app/session';
import { useI18n } from '../i18n';
import { forTab } from '../lib/format';
import { Button, ButtonLink } from '../ui/Button';
import { LoadError, Loading, useToast } from '../ui/Notices';
import { UrduNames } from '../ui/UrduNames';
import { useAction } from '../ui/useAction';

export function Join() {
  const { t, f } = useI18n();
  const code = useParams().code!;
  const signedIn = useSession() !== null;
  const navigate = useNavigate();
  const toast = useToast();
  const { data, error, refetch } = useQuery(queries.join(code));
  const join = useAction(() => api.post<{ committeeId: string; joined: boolean }>(`/join/${encodeURIComponent(code)}`), {
    onDone: ({ committeeId, joined }) => {
      if (joined) toast(t.join.joined);
      void navigate(`/committees/${committeeId}`, { replace: true });
    },
  });

  if (error instanceof ApiError && error.status === 404) return <div className="page page-narrow stack"><title>{t.join.badLink}</title><h1>{t.join.badLink}</h1><p>{t.join.badLinkText}</p></div>;
  if (error && !data) return <div className="page page-narrow"><LoadError error={error} retry={() => void refetch()} /></div>;
  if (!data) return <div className="page page-narrow"><Loading /></div>;

  const here = `?next=${encodeURIComponent(`/join/${code}`)}`;
  return (
    <div className="page page-narrow stack">
      <title>{forTab(`${t.join.title(data.committeeName)} · ${t.app.name}`)}</title>
      <UrduNames among={[data.committeeName, data.organizerName, data.memberName]} />
      <h1>{t.join.title(data.committeeName)}</h1>
      <div className="sheet sheet-pad stack-close">
        <p><strong>{t.join.runBy(data.organizerName)}</strong></p>
        <p>{f.sentences(t.committee.each(f.money(data.amount), t.every[data.frequency]), data.status === 'forming' ? t.join.size(data.shares) : t.common.shares(data.shares))}</p>
      </div>

      {data.alreadyIn ? (
        <><p>{t.join.alreadyIn}</p><div><ButtonLink look="primary" to={`/committees/${data.committeeId}`}>{t.join.open}</ButtonLink></div></>
      ) : data.waiting ? (
        <p>{t.join.asked}</p>
      ) : !data.open ? (
        <p>{t.join.closed}</p>
      ) : (
        <div className="stack-close">
          {data.memberName && <p>{t.join.forPerson(data.memberName)}</p>}
          {!data.memberName && <p>{data.status === 'forming' ? t.join.askText : t.join.askStarted}</p>}
          {signedIn ? (
            <div><Button look="primary" busy={join.busy} onClick={() => join.run()}>{data.memberName ? t.join.joinAs(data.memberName) : t.join.ask}</Button></div>
          ) : (
            <>
              <p>{t.join.signInFirst}</p>
              <div className="row"><ButtonLink look="primary" to={`/sign-up${here}`}>{t.account.signUp}</ButtonLink><ButtonLink to={`/sign-in${here}`}>{t.account.signIn}</ButtonLink></div>
            </>
          )}
          {data.memberName && <p className="quiet small">{t.join.notMe(data.memberName)}</p>}
        </div>
      )}
    </div>
  );
}
