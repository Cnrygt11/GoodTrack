import { Link } from 'react-router-dom';
import { Globe, Moon, Sun } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';

export function Wordmark() {
  return (
    <Link to="/" className="wordmark">
      <img src="/favicon.svg" alt="" width="46" height="38" />
      GoodTrack
    </Link>
  );
}

export function DisplayControls() {
  const { theme, toggleTheme, language, setLanguage, t } = useSettings();
  return (
    <div className="display-controls">
      <button
        type="button"
        onClick={toggleTheme}
        title={t(theme === 'dark' ? 'lightTheme' : 'darkTheme')}
      >
        {theme === 'dark' ? <Sun size={19} /> : <Moon size={19} />}
      </button>
      <button
        type="button"
        onClick={() => setLanguage(language === 'tr' ? 'en' : 'tr')}
        title={language === 'tr' ? 'English' : 'Türkçe'}
      >
        <Globe size={17} />
        {t('langToggleLabel')}
      </button>
    </div>
  );
}
