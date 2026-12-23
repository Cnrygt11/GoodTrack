import { useRef } from 'react';
import { Camera } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { ProfileFormState } from '../../hooks/useProfile';

export default function ProfileAvatarSection({ form }: { form: ProfileFormState }) {
  const { t } = useSettings();
  const fileInput = useRef<HTMLInputElement>(null);
  const { isMfr, values } = form;
  const chooseFile = () => fileInput.current?.click();

  return (
    <div className="profile-avatar-section">
      <button
        type="button"
        onClick={chooseFile}
        className="profile-avatar"
        title={t('changePictureBtn')}
      >
        {values.profilePicture ? (
          <img src={values.profilePicture} alt={t('profilePictureLabel')} />
        ) : (
          <span className="profile-avatar-initials">
            {values.firstName.charAt(0).toUpperCase()}
            {values.lastName.charAt(0).toUpperCase()}
          </span>
        )}
        <span className="profile-avatar-overlay">
          <Camera size={18} />
        </span>
      </button>
      <input
        type="file"
        ref={fileInput}
        onChange={(e) => form.changePicture(e.target)}
        accept="image/*"
        className="hidden-file-input"
      />

      <div className="profile-avatar-info">
        <div className="title-row">
          <h2>{t('profileTitle')}</h2>
          <span className={`badge-role ${isMfr ? 'mfr' : 'seller'}`}>
            {t(isMfr ? 'mfr' : 'seller')}
          </span>
        </div>
        <div className="button-row">
          <button
            type="button"
            onClick={chooseFile}
            className="btn-secondary btn-profile-pic-action"
          >
            {t('changePictureBtn')}
          </button>
          {values.profilePicture && (
            <button
              type="button"
              onClick={form.removePicture}
              className="btn-secondary btn-profile-pic-action delete"
            >
              {t('removePictureBtn')}
            </button>
          )}
        </div>
      </div>
    </div>
  );
}
