import { useState } from 'react';
import { Link, Navigate } from 'react-router';
import { api, setSession } from '../../api/client';
import type { Session } from '../../api/types';
import { useSession } from '../../app/session';
import { useI18n } from '../../i18n';
import { Button } from '../../ui/Button';
import { PasswordField, TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { requireFilled, useAction } from '../../ui/useAction';
import { AccountPage, useNext } from './AccountPage';

export function SignIn() {
  const { t } = useI18n();
  const { next, keep } = useNext();
  const signedIn = useSession() !== null;
  const [account, setAccount] = useState('');
  const [password, setPassword] = useState('');
  const signIn = useAction(async () => {
    requireFilled({ account, password });
    return api.post<Session>('/auth/sign-in', { account, password });
  }, { form: true, onDone: setSession });

  if (signedIn) return <Navigate to={next} replace />;
  return (
    <AccountPage
      title={t.account.signInTitle}
      below={<>
        <span>{t.account.noAccount} <Link to={`/sign-up${keep}`}>{t.account.signUp}</Link></span>
        <Link to="/forgot-password">{t.account.forgot}</Link>
      </>}
    >
      <Form onSubmit={() => signIn.run()} message={signIn.message} failed={signIn.failed}>
        <TextField label={t.account.phoneOrEmail} value={account} onValue={setAccount} error={signIn.errorFor('account')} autoComplete="username" ltr />
        <PasswordField label={t.account.password} value={password} onValue={setPassword} error={signIn.errorFor('password')} autoComplete="current-password" />
        <Button type="submit" look="primary" wide busy={signIn.busy}>{t.account.signIn}</Button>
      </Form>
    </AccountPage>
  );
}
