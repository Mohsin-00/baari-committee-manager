import { useRouteError } from 'react-router';
import { useI18n } from '../i18n';
import { Button, ButtonLink } from '../ui/Button';

export function Missing() {
  const { t } = useI18n();
  return (
    <div className="page page-narrow stack">
      <title>{`${t.missing.title} · ${t.app.name}`}</title>
      <h1>{t.missing.title}</h1>
      <p>{t.missing.text}</p>
      <div><ButtonLink look="primary" to="/">{t.missing.home}</ButtonLink></div>
    </div>
  );
}

/** The last resort, when a page itself fails. */
export function Broken() {
  const { t } = useI18n();
  console.error(useRouteError());
  return (
    <main className="page page-narrow stack">
      <h1>{t.missing.broken}</h1>
      <p>{t.missing.brokenText}</p>
      <div><Button look="primary" onClick={() => window.location.reload()}>{t.missing.reload}</Button></div>
    </main>
  );
}
