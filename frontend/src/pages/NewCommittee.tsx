import { ClipboardPaste, Plus, X } from 'lucide-react';
import { useRef, useState } from 'react';
import { useNavigate } from 'react-router';
import { api, ApiError } from '../api/client';
import { useI18n } from '../i18n';
import { addMonths, dueDate, todayInPakistan } from '../lib/dates';
import { readPeople } from '../lib/people';
import { normalizePhone } from '../lib/phone';
import { Button, IconButton } from '../ui/Button';
import { Dialog } from '../ui/Dialog';
import { Facts } from '../ui/Facts';
import { StepperField, TextArea, TextField } from '../ui/Field';
import { Form } from '../ui/Form';
import { useAction } from '../ui/useAction';
import { amountOf, emptyErrors, readTerms, TermsFields, type TermsDraft } from './TermsFields';
import './new-committee.css';

interface Person { key: number; name: string; phone: string; shares: number }

export function NewCommittee() {
  const { t, f } = useI18n();
  const navigate = useNavigate();
  const lastKey = useRef(3);
  const blank = (): Person => ({ key: ++lastKey.current, name: '', phone: '', shares: 1 });
  const [terms, setTerms] = useState<TermsDraft>(() => ({
    name: '', note: '', amount: '', frequency: 'monthly', firstDueDate: `${addMonths(todayInPakistan(), 1).slice(0, 8)}01`,
    graceDays: 0, remindDaysBefore: 3, turnMethod: 'drawOnce',
  }));
  const [myShares, setMyShares] = useState(1);
  const [people, setPeople] = useState<Person[]>([1, 2, 3].map((key) => ({ key, name: '', phone: '', shares: 1 })));
  const [pasting, setPasting] = useState(false);

  const filled = people.filter((person) => person.name.trim() || person.phone.trim());
  const shares = myShares + filled.reduce((total, person) => total + person.shares, 0);
  const update = (key: number, change: Partial<Person>) => setPeople(people.map((person) => (person.key === key ? { ...person, ...change } : person)));

  const create = useAction(async () => {
    const problems: Record<string, string> = {};
    for (const [name, value] of Object.entries(emptyErrors(terms))) if (!value.trim()) problems[`terms.${name}`] = 'required';
    for (const [index, person] of filled.entries()) {
      if (!person.name.trim()) problems[`members[${index}].name`] = 'required';
      if (person.phone.trim() && !normalizePhone(person.phone)) problems[`members[${index}].phone`] = 'phone.invalid';
    }
    if (Object.keys(problems).length > 0) throw new ApiError(400, 'invalid', problems);
    return api.post<{ id: string }>('/committees', {
      terms: readTerms(terms),
      organizerShares: myShares,
      members: filled.map(({ name, phone, shares: count }) => ({ name, phone: phone.trim() || null, shares: count })),
    });
  }, { form: true, done: t.terms.created, onDone: ({ id }) => void navigate(`/committees/${id}`, { replace: true }) });

  return (
    <div className="page">
      <title>{`${t.terms.newTitle} · ${t.app.name}`}</title>
      <h1>{t.terms.newTitle}</h1>
      <Form onSubmit={() => create.run()} message={create.message} failed={create.failed}>
        <div className="new-page">
          <div className="stack">
            <section className="sheet sheet-pad form">
              <h2>{t.terms.basics}</h2>
              <TermsFields draft={terms} onChange={setTerms} errorFor={(input) => create.errorFor(`terms.${input}`) ?? create.errorFor(input)} />
            </section>

            <section className="sheet sheet-pad form">
              <div className="row row-apart">
                <h2>{t.terms.people}</h2>
                <Button small icon={ClipboardPaste} onClick={() => setPasting(true)}>{t.terms.paste}</Button>
              </div>
              <p className="line-detail">{t.terms.peopleHint}</p>
              <StepperField label={t.terms.yourShares} hint={t.terms.yourSharesHint} value={myShares} onValue={setMyShares} min={0} max={10} />
              <ul className="new-people">
                {people.map((person) => {
                  const index = filled.indexOf(person);
                  const problem = (field: string) => (index < 0 ? null : create.errorFor(`members[${index}].${field}`));
                  return (
                    <li key={person.key} className="new-person">
                      <TextField label={t.terms.person} value={person.name} onValue={(name) => update(person.key, { name })} error={problem('name')} maxLength={80} autoComplete="off" />
                      <TextField label={t.terms.phone} optional value={person.phone} onValue={(phone) => update(person.key, { phone })} error={problem('phone')} type="tel" autoComplete="off" ltr />
                      <StepperField label={t.terms.shares} value={person.shares} onValue={(count) => update(person.key, { shares: count })} min={1} max={10} />
                      <IconButton icon={X} label={t.terms.removePerson(person.name)} onClick={() => setPeople(people.filter((other) => other.key !== person.key))} />
                    </li>
                  );
                })}
              </ul>
              <div className="row"><Button icon={Plus} onClick={() => setPeople([...people, blank()])}>{t.terms.addPerson}</Button><span className="quiet small">{t.terms.later}</span></div>
            </section>
          </div>

          <aside className="sheet ruled new-sum" aria-live="polite">
            <div className="pot-margin" aria-hidden="true"><strong>{shares}</strong></div>
            <div className="pot-body">
              {shares >= 2 && amountOf(terms) > 0 && terms.firstDueDate ? (
                <dl className="stack-close">
                  <div><dt className="quiet">{t.terms.sum.pot}</dt><dd className="pot-amount">{f.money(amountOf(terms) * shares)}</dd>{f.spoken(amountOf(terms) * shares) && <dd className="line-detail">{f.spoken(amountOf(terms) * shares)}</dd>}</div>
                  <div><dt className="quiet">{t.terms.sum.shares}</dt><dd><strong>{shares}</strong> × {f.money(amountOf(terms))}</dd></div>
                  <div><dt className="quiet">{t.terms.sum.ends}</dt><dd><strong>{f.longDay(dueDate(terms.firstDueDate, terms.frequency, shares))}</strong></dd></div>
                </dl>
              ) : <p className="line-detail">{t.terms.sum.empty}</p>}
              <Button type="submit" look="primary" wide busy={create.busy}>{t.terms.create}</Button>
            </div>
          </aside>
        </div>
      </Form>
      {pasting && (
        <PasteDialog
          onClose={() => setPasting(false)}
          onAdd={(lines) => { setPeople([...filled, ...lines.map((line) => ({ ...blank(), ...line }))]); setPasting(false); }}
        />
      )}
    </div>
  );
}

/** Takes the whole list from a notebook photo's text or a WhatsApp message in one go. */
function PasteDialog({ onAdd, onClose }: { onAdd: (people: { name: string; phone: string; shares: number }[]) => void; onClose: () => void }) {
  const { t } = useI18n();
  const [text, setText] = useState('');
  const found = readPeople(text);
  return (
    <Dialog title={t.terms.paste} onClose={onClose}>
      <TextArea label={t.terms.people} hint={t.terms.pasteHint} placeholder={t.terms.pasteExample} value={text} onValue={setText} rows={8} data-first />
      {found.length > 0 && (
        <ul className="paste-found">
          {found.map((person, index) => <li key={index}><strong>{person.name}</strong><Facts>{person.phone}{person.shares > 1 && t.common.shares(person.shares)}</Facts></li>)}
        </ul>
      )}
      <Button look="primary" wide disabled={found.length === 0} onClick={() => onAdd(found)}>{t.terms.pasteAdd(found.length)}</Button>
    </Dialog>
  );
}
