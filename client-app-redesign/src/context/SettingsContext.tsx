import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { useLocalizedValidation } from '../hooks/useLocalizedValidation';
import { translations, Language, TranslationKey } from '../services/translations';

interface SettingsContextProps {
  theme: 'dark' | 'light';
  language: Language;
  toggleTheme: () => void;
  setLanguage: (lang: Language) => void;
  t: (key: TranslationKey) => string;
}

const SettingsContext = createContext<SettingsContextProps | undefined>(undefined);

export function SettingsProvider({ children }: { children: React.ReactNode }) {
  const [theme, setTheme] = useState<'dark' | 'light'>(() => {
    return (localStorage.getItem('theme') as 'dark' | 'light') || 'light';
  });

  const [language, setLanguage] = useState<Language>(() => {
    return (localStorage.getItem('language') as Language) || 'tr';
  });

  useEffect(() => {
    localStorage.setItem('theme', theme);
    const root = document.documentElement;
    if (theme === 'light') {
      root.classList.add('light-theme');
    } else {
      root.classList.remove('light-theme');
    }
  }, [theme]);

  useEffect(() => {
    localStorage.setItem('language', language);
    document.documentElement.lang = language;
  }, [language]);

  useLocalizedValidation(language);

  const toggleTheme = useCallback(() => {
    setTheme((prev) => (prev === 'dark' ? 'light' : 'dark'));
  }, []);

  const t = useCallback(
    (key: TranslationKey): string => translations[language][key] || translations.tr[key] || key,
    [language],
  );

  // Değer yalnız tema veya dil değişince yenilenir; aksi halde her çizimde tüm sayfalar yeniden çizilir.
  const value = useMemo(
    () => ({ theme, language, toggleTheme, setLanguage, t }),
    [theme, language, toggleTheme, t],
  );

  return <SettingsContext.Provider value={value}>{children}</SettingsContext.Provider>;
}

export function useSettings() {
  const context = useContext(SettingsContext);
  if (!context) {
    throw new Error('useSettings must be used within a SettingsProvider');
  }
  return context;
}
