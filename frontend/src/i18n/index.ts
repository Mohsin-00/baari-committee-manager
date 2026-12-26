import { createContext, useContext } from 'react';
import type { Language } from '../api/types';
import type { Format } from '../lib/format';
import type { Dictionary, ErrorCode } from './en';

export interface I18n {
  language: Language;
  setLanguage: (language: Language) => void;
  t: Dictionary;
  f: Format;
  /** The sentence for anything that went wrong. */
  explain: (error: unknown) => string;
}

export const I18nContext = createContext<I18n | null>(null);

export function useI18n(): I18n {
  const value = useContext(I18nContext);
  if (!value) throw new Error('useI18n needs a LanguageProvider');
  return value;
}

export const codeText = (t: Dictionary, code: string) => (code in t.errors ? t.errors[code as ErrorCode] : t.errors.unexpected);
