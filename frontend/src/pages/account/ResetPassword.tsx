import { useState } from 'react';
import { Link, Navigate } from 'react-router';
import { api, setSession } from '../../api/client';
import type { Session } from '../../api/types';
import { useI18n } from '../../i18n';
import { Button } from '../../ui/Button';
import { PasswordField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { requireFilled, useAction } from '../../ui/useAction';
import { AccountPage } from './AccountPage';

export function ResetPassword() {
  const { t } = useI18n();
  // The token comes after the #, which browsers never send to a server or a log.
  const [token] = useState(() => window.location.hash.slice(1));
  const [password, setPassword] = useState('');
  const [done, setDone] = useState(false);
  const reset = useAction(async () => {
    requireFilled({ password });
    return api.post<Session>('/auth/reset-password', { token, password });
  }, { form: true, done: t.account.resetDone, onDone: (session) => { setSession(session); setDone(true); } });

  if (done) return <Navigate to="/" replace />;
  return (
    <AccountPage title={t.account.resetTitle} below={<Link to="/forgot-password">{t.account.forgot}</Link>}>
      <Form onSubmit={() => reset.run()} message={reset.message} failed={reset.failed}>
        <PasswordField label={t.account.newPassword} hint={t.account.passwordHint} value={password} onValue={setPassword} error={reset.errorFor('password')} autoComplete="new-password" />
        <Button type="submit" look="primary" wide busy={reset.busy}>{t.common.save}</Button>
      </Form>
    </AccountPage>
  );
}
