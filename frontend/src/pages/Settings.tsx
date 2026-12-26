import { LogOut } from 'lucide-react';
import { useState } from 'react';
import { api, setSession, signOut, updateUser } from '../api/client';
import type { Language, Session, User } from '../api/types';
import { readTheme, saveTheme, type Theme } from '../app/preferences';
import { useSession } from '../app/session';
import { useI18n } from '../i18n';
import { showPhone } from '../lib/phone';
import { Button } from '../ui/Button';
import { PasswordField, Segments, TextField } from '../ui/Field';
import { Form } from '../ui/Form';
import { requireFilled, useAction } from '../ui/useAction';

export function Settings() {
  const { t } = useI18n();
  const user = useSession()?.user;
  const [leaving, setLeaving] = useState(false);
  if (!user) return null;
  return (
    <div className="page page-narrow stack">
      <title>{`${t.settings.title} · ${t.app.name}`}</title>
      <h1>{t.settings.title}</h1>
      <Look user={user} />
      <Profile user={user} />
      <Password />
      <div><Button icon={LogOut} busy={leaving} onClick={() => { setLeaving(true); void signOut(); }}>{t.settings.signOut}</Button></div>
    </div>
  );
}

function Look({ user }: { user: User }) {
  const { t, language, setLanguage } = useI18n();
  const [theme, setTheme] = useState(readTheme);
  // Reminders by email come in the account's language, so it follows along.
  const keep = useAction((next: Language) => api.put<User>('/me', { name: user.name, email: user.email, language: next }), { onDone: updateUser });
  return (
    <section className="sheet sheet-pad form">
      <h2>{t.settings.look}</h2>
      <Segments<Language> legend={t.settings.language} name="language" value={language} options={[['en', 'English'], ['ur', 'اردو']]} onValue={(next) => { setLanguage(next); keep.run(next); }} />
      <Segments<Theme> legend={t.settings.theme} name="theme" value={theme} options={[['system', t.settings.themes.system], ['light', t.settings.themes.light], ['dark', t.settings.themes.dark]]} onValue={(next) => { setTheme(next); saveTheme(next); }} />
    </section>
  );
}

function Profile({ user }: { user: User }) {
  const { t } = useI18n();
  const [name, setName] = useState(user.name);
  const [email, setEmail] = useState(user.email ?? '');
  const save = useAction(async () => {
    requireFilled({ name });
    return api.put<User>('/me', { name, email: email.trim() || null, language: user.language });
  }, { form: true, done: t.settings.saved, onDone: updateUser });
  return (
    <section className="sheet sheet-pad stack-close">
      <h2>{t.settings.you}</h2>
      <Form onSubmit={() => save.run()} message={save.message} failed={save.failed}>
        <TextField label={t.account.name} hint={t.settings.nameHint} value={name} onValue={setName} error={save.errorFor('name')} autoComplete="name" maxLength={80} />
        <TextField label={t.settings.phone} hint={t.settings.phoneFixed} value={showPhone(user.phone)} onValue={() => {}} readOnly ltr />
        <TextField label={t.account.email} hint={t.account.emailHint} optional value={email} onValue={setEmail} error={save.errorFor('email')} type="email" autoComplete="email" ltr />
        <div><Button type="submit" look="primary" busy={save.busy}>{t.common.save}</Button></div>
      </Form>
    </section>
  );
}

function Password() {
  const { t } = useI18n();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const change = useAction(async () => {
    requireFilled({ current, next });
    return api.post<Session>('/me/password', { current, next });
  }, { form: true, done: t.settings.changed, onDone: (session) => { setCurrent(''); setNext(''); if (session) setSession(session); } });
  return (
    <section className="sheet sheet-pad stack-close">
      <h2>{t.settings.password}</h2>
      <Form onSubmit={() => change.run()} message={change.message} failed={change.failed}>
        <PasswordField label={t.settings.current} value={current} onValue={setCurrent} error={change.errorFor('current')} autoComplete="current-password" />
        <PasswordField label={t.settings.next} hint={t.account.passwordHint} value={next} onValue={setNext} error={change.errorFor('next')} autoComplete="new-password" />
        <div><Button type="submit" busy={change.busy}>{t.settings.change}</Button></div>
      </Form>
    </section>
  );
}
