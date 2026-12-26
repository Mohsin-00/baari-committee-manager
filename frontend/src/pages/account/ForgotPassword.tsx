import { useState } from 'react';
import { Link } from 'react-router';
import { api } from '../../api/client';
import { useI18n } from '../../i18n';
import { Button } from '../../ui/Button';
import { TextField } from '../../ui/Field';
import { Form } from '../../ui/Form';
import { requireFilled, useAction } from '../../ui/useAction';
import { AccountPage } from './AccountPage';

export function ForgotPassword() {
  const { t } = useI18n();
  const [email, setEmail] = useState('');
  const [sent, setSent] = useState(false);
  const ask = useAction(async () => {
    requireFilled({ email });
    await api.post('/auth/forgot-password', { email });
  }, { form: true, onDone: () => setSent(true) });

  return (
    <AccountPage title={t.account.forgotTitle} below={<Link to="/sign-in">{t.account.signIn}</Link>}>
      {sent ? <p role="status">{t.account.linkSent}</p> : (
        <Form onSubmit={() => ask.run()} message={ask.message} failed={ask.failed}>
          <p>{t.account.forgotText}</p>
          <TextField label={t.account.email} value={email} onValue={setEmail} error={ask.errorFor('email')} type="email" autoComplete="email" ltr />
          <Button type="submit" look="primary" wide busy={ask.busy}>{t.account.sendLink}</Button>
          <p className="quiet small">{t.account.forgotNoEmail}</p>
        </Form>
      )}
    </AccountPage>
  );
}
