import { FormEvent, useState } from 'react';
import { AlertTriangle, Loader2 } from 'lucide-react';
import { useAuth } from '../../context/AuthContext';
import { useSettings } from '../../context/SettingsContext';
import { useToast } from '../../context/ToastContext';
import useRequest from '../../hooks/useRequest';
import { api } from '../../services/apiClient';
import PasswordInput from '../common/PasswordInput';
import Modal from '../ui/Modal';

const REQUEST_KEY = 'deactivate';

/**
 * Hesabı pasifleştirme; şifre onayı ister ve oturumu kapatır. Kullanıcı doğru şifreyle yeniden
 * giriş yaparsa hesabı tekrar açılır.
 */
export default function DeactivateAccountSection() {
  const { t } = useSettings();
  const { logout } = useAuth();
  const { showToast } = useToast();
  const { request, busyKeys } = useRequest();
  const isBusy = busyKeys.has(REQUEST_KEY);

  const [isOpen, setIsOpen] = useState(false);
  const [password, setPassword] = useState('');

  const close = () => {
    if (isBusy) return;
    setIsOpen(false);
    setPassword('');
  };

  const deactivate = async (e: FormEvent) => {
    e.preventDefault();
    if (!(await request(REQUEST_KEY, () => api.deactivateAccount(password)))) return;
    showToast(t('deactivateSuccess'));
    logout();
  };

  return (
    <div className="card danger-zone">
      <div className="danger-zone-header">
        <AlertTriangle size={18} />
        <h3>{t('deactivateTitle')}</h3>
      </div>
      <p className="danger-zone-desc">{t('deactivateDesc')}</p>
      <button type="button" className="btn-danger" onClick={() => setIsOpen(true)}>
        {t('deactivateButton')}
      </button>

      <Modal isOpen={isOpen} onClose={close} isForm>
        <form className="deactivate-modal" onSubmit={deactivate}>
          <div className="deactivate-modal-header">
            <AlertTriangle size={20} />
            <h3>{t('deactivateModalTitle')}</h3>
          </div>
          <p className="deactivate-modal-desc">{t('deactivateModalDesc')}</p>

          <div className="form-group">
            <label htmlFor="deactivate-password">{t('deactivatePasswordLabel')}</label>
            <PasswordInput
              id="deactivate-password"
              autoComplete="current-password"
              required
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              disabled={isBusy}
            />
          </div>

          <div className="modal-actions modal-actions--tight">
            <button type="button" className="btn-secondary" onClick={close} disabled={isBusy}>
              {t('cancelBtn')}
            </button>
            <button type="submit" className="btn-danger" disabled={isBusy}>
              {isBusy && <Loader2 className="animate-spin" size={14} />}
              {t('deactivateConfirm')}
            </button>
          </div>
        </form>
      </Modal>
    </div>
  );
}
