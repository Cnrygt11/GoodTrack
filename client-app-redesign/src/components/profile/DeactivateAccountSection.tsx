import { AlertTriangle, Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useAccountDeactivation from '../../hooks/useAccountDeactivation';
import PasswordInput from '../common/PasswordInput';
import Modal from '../ui/Modal';

/**
 * Hesabı pasifleştirme; şifre onayı ister ve oturumu kapatır. Kullanıcı doğru şifreyle yeniden
 * giriş yaparsa hesabı tekrar açılır.
 */
export default function DeactivateAccountSection() {
  const { t } = useSettings();
  const { isOpen, open, close, password, setPassword, isBusy, submit } = useAccountDeactivation();

  return (
    <div className="card danger-zone">
      <div className="danger-zone-header">
        <AlertTriangle size={18} />
        <h3>{t('deactivateTitle')}</h3>
      </div>
      <p className="danger-zone-desc">{t('deactivateDesc')}</p>
      <button type="button" className="btn-danger" onClick={open}>
        {t('deactivateButton')}
      </button>

      <Modal isOpen={isOpen} onClose={close} isForm>
        <form className="deactivate-modal" onSubmit={submit}>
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
