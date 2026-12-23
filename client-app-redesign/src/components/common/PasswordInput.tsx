import { ComponentProps, useState } from 'react';
import { Eye, EyeOff } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';

/** Göster/gizle düğmeli şifre alanı. */
export default function PasswordInput(props: Omit<ComponentProps<'input'>, 'type'>) {
  const { t } = useSettings();
  const [isVisible, setIsVisible] = useState(false);

  return (
    <div className="password-field">
      <input {...props} type={isVisible ? 'text' : 'password'} />
      <button
        type="button"
        className="password-toggle"
        onClick={() => setIsVisible(!isVisible)}
        aria-label={t(isVisible ? 'hidePassword' : 'showPassword')}
      >
        {isVisible ? <EyeOff size={16} /> : <Eye size={16} />}
      </button>
    </div>
  );
}
