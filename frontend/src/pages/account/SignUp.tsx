import { useState } from 'react';
import { Link, Navigate } from 'react-router';
import { api, setSession } from '../../api/client';
import type { Session } from '../../api/types';
import { useSession } from '../../app/session';
import { useI18n } from '../../i18n';
import { normalizePhone } from '../../lib/phone';
import { Button } from '../../ui/Button';
import { PasswordField, TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { requireFilled, useAction } from '../../ui/useAction';
import { AccountPage, useNext } from './AccountPage';

export function SignUp() {
  const { t, language } = useI18n();
  const { next, keep } = useNext();
  const signedIn = useSession() !== null;
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const signUp = useAction(async () => {
    requireFilled({ name, phone, password }, { phone: normalizePhone(phone) === null && 'phone.invalid', password: password.length < 8 && 'password_length' });
    return api.post<Session>('/auth/register', { name, phone, email: email.trim() || null, password, language });
  }, { form: true, onDone: setSession });

  if (signedIn) return <Navigate to={next} replace />;
  return (
    <AccountPage title={t.account.signUpTitle} below={<span>{t.account.haveAccount} <Link to={`/sign-in${keep}`}>{t.account.signIn}</Link></span>}>
      <Form onSubmit={() => signUp.run()} message={signUp.message} failed={signUp.failed}>
        <TextField label={t.account.name} hint={t.account.nameHint} value={name} onValue={setName} error={signUp.errorFor('name')} autoComplete="name" maxLength={80} />
        <TextField label={t.account.phone} hint={t.account.phoneHint} value={phone} onValue={setPhone} error={signUp.errorFor('phone')} type="tel" autoComplete="tel" ltr />
        <TextField label={t.account.email} hint={t.account.emailHint} optional value={email} onValue={setEmail} error={signUp.errorFor('email')} type="email" autoComplete="email" ltr />
        <PasswordField label={t.account.password} hint={t.account.passwordHint} value={password} onValue={setPassword} error={signUp.errorFor('password')} autoComplete="new-password" />
        <Button type="submit" look="primary" wide busy={signUp.busy}>{t.account.signUp}</Button>
      </Form>
    </AccountPage>
  );
}
