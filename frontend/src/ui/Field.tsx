import { ChevronRight, Eye, EyeOff, Minus, Plus } from 'lucide-react';
import { type ComponentProps, type ReactNode, useId, useState } from 'react';
import { useI18n } from '../i18n';
import { IconButton } from './Button';
import { useFieldError } from './fieldError';

interface FieldText { label: ReactNode; hint?: ReactNode; error?: string | null; optional?: boolean }
interface Wiring { 'id': string; 'aria-describedby': string | undefined; 'aria-invalid': true | undefined }

/** A label, a hint and an error, tied to the input so screen readers say them together. */
export function Field({ label, hint, error: sentError, optional, value, children }: FieldText & { value: unknown; children: (wiring: Wiring) => ReactNode }) {
  const { t } = useI18n();
  const id = useId();
  const error = useFieldError(sentError, value);
  const described = [error && `${id}-error`, hint && `${id}-hint`].filter(Boolean).join(' ') || undefined;
  return (
    <div className="field">
      <label className="field-label" htmlFor={id}>{label}{optional && <span className="field-optional"> ({t.common.optional})</span>}</label>
      {children({ 'id': id, 'aria-describedby': described, 'aria-invalid': error ? true : undefined })}
      {error && <span className="field-error" id={`${id}-error`}>{error}</span>}
      {hint && <span className="field-hint" id={`${id}-hint`}>{hint}</span>}
    </div>
  );
}

type Changes = { onValue: (value: string) => void };

/** `ltr` is for numbers, phones and emails, which read left to right in Urdu too. */
export function TextField({ label, hint, error, optional, onValue, ltr, ...input }: FieldText & Changes & { ltr?: boolean } & Omit<ComponentProps<'input'>, 'onChange'>) {
  return (
    <Field label={label} hint={hint} error={error} optional={optional} value={input.value}>
      {(wiring) => <input className={`input${ltr ? ' input-ltr' : ''}`} {...input} {...wiring} onChange={(event) => onValue(event.target.value)} />}
    </Field>
  );
}

export function TextArea({ label, hint, error, optional, onValue, ...input }: FieldText & Changes & Omit<ComponentProps<'textarea'>, 'onChange'>) {
  return (
    <Field label={label} hint={hint} error={error} optional={optional} value={input.value}>
      {(wiring) => <textarea className="input" {...input} {...wiring} onChange={(event) => onValue(event.target.value)} />}
    </Field>
  );
}

export function SelectField({ label, hint, error, value, onValue, options }: FieldText & Changes & { value: string; options: readonly (readonly [string, string])[] }) {
  return (
    <Field label={label} hint={hint} error={error} value={value}>
      {(wiring) => <select className="input" value={value} {...wiring} onChange={(event) => onValue(event.target.value)}>{options.map(([option, text]) => <option key={option} value={option}>{text}</option>)}</select>}
    </Field>
  );
}

export function PasswordField({ label, hint, error, onValue, ...input }: FieldText & Changes & Omit<ComponentProps<'input'>, 'onChange' | 'type'>) {
  const { t } = useI18n();
  const [shown, show] = useState(false);
  return (
    <Field label={label} hint={hint} error={error} value={input.value}>
      {(wiring) => (
        <span className="input-with-button">
          <input className="input input-ltr" type={shown ? 'text' : 'password'} {...input} {...wiring} onChange={(event) => onValue(event.target.value)} />
          <IconButton icon={shown ? EyeOff : Eye} label={t.account.showPassword} aria-pressed={shown} onClick={() => show(!shown)} />
        </span>
      )}
    </Field>
  );
}

interface Options<T extends string> { legend: ReactNode; name: string; value: T | null; onValue: (value: T) => void; error?: string | null; hint?: ReactNode }

/** A few short options side by side. */
export function Segments<T extends string>({ legend, name, value, onValue, options, error: sentError, hint, wrap, hideLegend }: Options<T> & { options: readonly (readonly [T, string])[]; wrap?: boolean; hideLegend?: boolean }) {
  const id = useId();
  const error = useFieldError(sentError, value);
  return (
    <fieldset className="field" aria-describedby={error ? `${id}-error` : undefined}>
      <legend className={hideLegend ? 'only-heard' : 'field-label'}>{legend}</legend>
      <div className={wrap ? 'segments segments-wrap' : 'segments'}>
        {options.map(([option, text]) => (
          <label key={option} className="segment">
            <input type="radio" name={name} value={option} checked={value === option} data-invalid={error ? true : undefined} onChange={() => onValue(option)} />
            <span>{text}</span>
          </label>
        ))}
      </div>
      {error && <span className="field-error" id={`${id}-error`}>{error}</span>}
      {hint && <span className="field-hint">{hint}</span>}
    </fieldset>
  );
}

/** Options that need a sentence of explanation. */
export function Choices<T extends string>({ legend, name, value, onValue, options }: Options<T> & { options: readonly { value: T; title: string; text: string }[] }) {
  return (
    <fieldset className="field">
      <legend className="field-label">{legend}</legend>
      <div className="choices">
        {options.map((option) => (
          <label key={option.value} className="choice">
            <input type="radio" name={name} value={option.value} checked={value === option.value} onChange={() => onValue(option.value)} />
            <span className="choice-title">{option.title}</span>
            <span className="choice-text">{option.text}</span>
          </label>
        ))}
      </div>
    </fieldset>
  );
}

export function Tick({ checked, onValue, error: sentError, children }: { checked: boolean; onValue: (checked: boolean) => void; error?: string | null; children: ReactNode }) {
  const id = useId();
  const error = useFieldError(sentError, checked);
  return (
    <div className="field">
      <label className="tick">
        <input type="checkbox" checked={checked} aria-invalid={error ? true : undefined} aria-describedby={error ? id : undefined} onChange={(event) => onValue(event.target.checked)} />
        <span>{children}</span>
      </label>
      {error && <span className="field-error" id={id}>{error}</span>}
    </div>
  );
}

/** A small whole number with buttons big enough for a thumb. */
export function Stepper({ label, value, onValue, min, max }: { label: string; value: number; onValue: (value: number) => void; min: number; max: number }) {
  return (
    <span className="stepper" role="group" aria-label={label}>
      <IconButton icon={Minus} label={`${label} −1`} disabled={value <= min} onClick={() => onValue(value - 1)} />
      <output aria-live="polite">{value}</output>
      <IconButton icon={Plus} label={`${label} +1`} disabled={value >= max} onClick={() => onValue(value + 1)} />
    </span>
  );
}

export function StepperField({ label, hint, ...stepper }: { label: string; hint?: string; value: number; onValue: (value: number) => void; min: number; max: number }) {
  return <div className="field"><span className="field-label" aria-hidden="true">{label}</span><Stepper label={label} {...stepper} />{hint && <span className="field-hint">{hint}</span>}</div>;
}

export function Disclosure({ title, children, open }: { title: ReactNode; children: ReactNode; open?: boolean }) {
  return <details className="disclosure" open={open}><summary><ChevronRight aria-hidden="true" />{title}</summary><div className="disclosure-body stack-close">{children}</div></details>;
}
