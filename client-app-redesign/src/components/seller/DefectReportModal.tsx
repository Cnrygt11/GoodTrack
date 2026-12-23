import { Camera, X, Loader2 } from 'lucide-react';
import Modal from '../ui/Modal';
import { useSettings } from '../../context/SettingsContext';
import type useDefectReport from '../../hooks/useDefectReport';

type DefectReportModalProps = ReturnType<typeof useDefectReport>['modal'];

export default function DefectReportModal({
  isOpen,
  onClose,
  note,
  setNote,
  image,
  imageName,
  isBusy,
  changeImage,
  onSubmit,
}: DefectReportModalProps) {
  const { t } = useSettings();

  return (
    <Modal isOpen={isOpen} onClose={onClose} isForm>
      <div className="modal-header">
        <h3 className="modal-header-danger">
          <X size={20} />
          {t('defectReportTitle')}
        </h3>
        <button onClick={onClose} className="modal-close-btn">
          <X size={18} />
        </button>
      </div>
      <form onSubmit={onSubmit}>
        <div className="form-group mb-14">
          <label>{t('defectNoteLabel')}</label>
          <textarea
            placeholder={t('defectNotePlaceholder')}
            value={note}
            onChange={(e) => setNote(e.target.value)}
            required
            maxLength={1000}
            rows={4}
            className="modal-textarea modal-textarea-danger"
          />
        </div>
        <div className="form-group mb-20">
          <label>{t('defectImageLabel')}</label>
          <div className="image-upload-area">
            <input
              type="file"
              accept="image/*"
              id="defect-image-input"
              title={t('clickToUpload')}
              onChange={(e) => changeImage(e.target)}
            />
            {!image ? (
              <>
                <div className="upload-icon">
                  <Camera size={24} />
                </div>
                <div className="upload-text">{t('clickToUpload')}</div>
              </>
            ) : (
              <>
                <img className="image-preview" src={image} alt={t('defectPhoto')} />
                <span className="filename-preview">{imageName}</span>
              </>
            )}
          </div>
        </div>
        <div className="modal-actions">
          <button type="button" className="btn-secondary" onClick={onClose} disabled={isBusy}>
            {t('btnCancel')}
          </button>
          <button type="submit" className="btn-danger" disabled={isBusy}>
            {isBusy ? <Loader2 className="animate-spin" size={16} /> : <X size={16} />}
            {t('btnReport')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
