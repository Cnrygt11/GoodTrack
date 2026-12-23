import { CheckCircle2, Key, Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { ProfileFormState } from '../../hooks/useProfile';
import GeneralProfileFields from './GeneralProfileFields';
import MfrBusinessFields from './MfrBusinessFields';
import ProductShowcaseGallery from './ProductShowcaseGallery';
import ProfileAvatarSection from './ProfileAvatarSection';

interface ProfileFormProps {
  form: ProfileFormState;
  onChangePassword: () => void;
}

export default function ProfileForm({ form, onChangePassword }: ProfileFormProps) {
  const { t } = useSettings();
  const { isMfr, values, change, isSaving, isBusy } = form;

  return (
    <form onSubmit={form.save} className="card">
      <fieldset className="profile-form" disabled={isSaving}>
        <ProfileAvatarSection form={form} />
        <GeneralProfileFields username={form.username} values={values} onChange={change} />

        {isMfr && (
          <>
            <MfrBusinessFields
              values={values}
              onChange={change}
              onToggleKeyword={form.toggleKeyword}
            />
            <ProductShowcaseGallery
              images={values.productImages}
              onAdd={form.addImages}
              onReplace={form.replaceImage}
              onRemove={form.removeImage}
            />
            <label className="profile-visibility-row">
              <span>
                <strong className="profile-visibility-label">{t('visibilityLabel')}</strong>
                <span className="profile-visibility-sublabel">{t('mfrVisibilitySubLabel')}</span>
              </span>
              <span className="switch">
                <input
                  type="checkbox"
                  checked={values.isVisibleToSellers}
                  onChange={(e) => change({ isVisibleToSellers: e.target.checked })}
                />
                <span className="slider" />
              </span>
            </label>
          </>
        )}

        <div className="profile-actions-footer">
          <button type="button" className="btn-secondary" onClick={onChangePassword}>
            <Key size={14} />
            {t('changePasswordBtn')}
          </button>
          <button type="submit" className="btn-primary" disabled={isBusy}>
            {isBusy ? <Loader2 className="animate-spin" size={14} /> : <CheckCircle2 size={14} />}
            {t('saveProfileBtn')}
          </button>
        </div>
      </fieldset>
    </form>
  );
}
