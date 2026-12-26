import { type ReactNode, useCallback, useEffect, useMemo, useState } from 'react';
import { ApiError } from '../api/client';
import type { Language } from '../api/types';
import { formats } from '../lib/format';
import { codeText, type I18n, I18nContext } from '.';
import { type Dictionary, en } from './en';
import { ur } from './ur';

const dictionaries: Record<Language, Dictionary> = { en, ur };

export function LanguageProvider({ children }: { children: ReactNode }) {
  // boot.js has already chosen the language and put it on the page.
  const [language, choose] = useState<Language>(document.documentElement.lang === 'ur' ? 'ur' : 'en');

  const setLanguage = useCallback((next: Language) => {
    localStorage.setItem('baari.language', next);
    choose(next);
  }, []);

  useEffect(() => {
    document.documentElement.lang = language;
    document.documentElement.dir = language === 'ur' ? 'rtl' : 'ltr';
  }, [language]);

  const value = useMemo<I18n>(() => {
    const t = dictionaries[language];
    return { language, setLanguage, t, f: formats[language], explain: (error) => codeText(t, error instanceof ApiError ? error.code : 'unexpected') };
  }, [language, setLanguage]);
  return <I18nContext value={value}>{children}</I18nContext>;
}
