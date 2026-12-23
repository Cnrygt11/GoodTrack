import { CheckCircle2, Loader2, MessageSquarePlus, X } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useDismiss from '../../hooks/useDismiss';
import useFeedback from '../../hooks/useFeedback';
import { type FeedbackCategory, SUBJECT_LIMIT } from '../../utils/feedbackTitle';

export default function FeedbackModal() {
  const { t } = useSettings();
  const feedback = useFeedback();
  useDismiss(feedback.isOpen, feedback.close);

  if (!feedback.isOpen) {
    return (
      <button
        type="button"
        className="feedback-fab"
        onClick={feedback.open}
        title={t('feedbackBtnTooltip')}
        aria-label={t('feedbackBtnTooltip')}
      >
        <MessageSquarePlus size={20} />
        <span className="feedback-fab-text">{t('feedbackBtnTooltip')}</span>
      </button>
    );
  }

  return (
    <div className="feedback-backdrop" onClick={feedback.close}>
      <div
        className="feedback-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="feedback-title"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="feedback-modal-header">
          <h3 id="feedback-title">{t('feedbackTitle')}</h3>
          <button
            type="button"
            className="feedback-close"
            onClick={feedback.close}
            aria-label={t('feedbackCloseBtn')}
          >
            <X size={18} />
          </button>
        </div>

        {feedback.isSent ? (
          <div className="feedback-success-state" role="status">
            <CheckCircle2 size={48} className="feedback-success-icon" />
            <p>{t('feedbackSuccess')}</p>
            <button type="button" className="btn-primary" onClick={feedback.close}>
              {t('feedbackCloseBtn')}
            </button>
          </div>
        ) : (
          <form onSubmit={feedback.submit} className="feedback-form">
            <div className="form-group">
              <label htmlFor="feedback-category">{t('feedbackType')}</label>
              <select
                id="feedback-category"
                value={feedback.category}
                onChange={(e) => feedback.setCategory(e.target.value as FeedbackCategory)}
                disabled={feedback.isSending}
                className="form-control"
              >
                <option value="bug">{t('feedbackTypeBug')}</option>
                <option value="suggestion">{t('feedbackTypeSuggestion')}</option>
                <option value="other">{t('feedbackTypeOther')}</option>
              </select>
            </div>

            <div className="form-group">
              <label htmlFor="feedback-subject">{t('feedbackSubject')}</label>
              <input
                id="feedback-subject"
                type="text"
                value={feedback.subject}
                onChange={(e) => feedback.setSubject(e.target.value)}
                placeholder={t('feedbackPlaceholderSubject')}
                disabled={feedback.isSending}
                className="form-control"
                required
                maxLength={SUBJECT_LIMIT}
              />
            </div>

            <div className="form-group">
              <label htmlFor="feedback-message">{t('feedbackMessage')}</label>
              <textarea
                id="feedback-message"
                value={feedback.message}
                onChange={(e) => feedback.setMessage(e.target.value)}
                placeholder={t('feedbackPlaceholderMessage')}
                disabled={feedback.isSending}
                className="form-control"
                rows={4}
                required
                maxLength={1000}
              />
            </div>

            <div className="feedback-modal-footer">
              <button type="button" className="btn-secondary" onClick={feedback.close}>
                {t('feedbackCloseBtn')}
              </button>
              <button
                type="submit"
                className="btn-primary btn-submit"
                disabled={
                  feedback.isSending || !feedback.subject.trim() || !feedback.message.trim()
                }
              >
                {feedback.isSending && <Loader2 size={16} className="animate-spin" />}
                {t(feedback.isSending ? 'feedbackSending' : 'feedbackSendBtn')}
              </button>
            </div>
          </form>
        )}
      </div>
    </div>
  );
}
