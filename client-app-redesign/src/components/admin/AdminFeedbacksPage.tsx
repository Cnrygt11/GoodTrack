import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Bug, Clock, Lightbulb, MessageSquare, RefreshCw, Terminal, User } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { api } from '../../services/apiClient';
import type { Feedback } from '../../types/api';
import { ROLES } from '../../utils/constants';
import { toDataState } from '../../utils/dataState';
import {
  FEEDBACK_CATEGORIES,
  type FeedbackCategory,
  parseFeedbackTitle,
} from '../../utils/feedbackTitle';
import DataStatus from '../common/DataStatus';

const CATEGORY_VIEWS = {
  bug: { Icon: Bug, badge: 'seller', label: 'feedbackTypeBug' },
  suggestion: { Icon: Lightbulb, badge: 'admin', label: 'feedbackTypeSuggestion' },
  other: { Icon: MessageSquare, badge: 'mfr', label: 'feedbackTypeOther' },
} as const;

const FILTERS = ['all', ...FEEDBACK_CATEGORIES] as const;

/** Kullanıcıların gönderdiği geri bildirimler, en yenisi üstte. */
export default function AdminFeedbacksPage() {
  const { t } = useSettings();
  const query = useQuery({ queryKey: ['adminFeedbacks'], queryFn: () => api.getAdminFeedbacks() });
  const [filter, setFilter] = useState<'all' | FeedbackCategory>('all');
  const shown = (query.data ?? []).filter(
    ({ title }) => filter === 'all' || parseFeedbackTitle(title).category === filter,
  );

  return (
    <div className="admin-feedbacks-container">
      <div className="admin-feedbacks-header">
        <h2 className="admin-feedbacks-heading">{t('tabFeedbacks')}</h2>
        <div className="admin-feedbacks-filters">
          {FILTERS.map((option) => (
            <button
              key={option}
              type="button"
              className={`btn-secondary admin-feedbacks-filter${filter === option ? ' active' : ''}`}
              aria-pressed={filter === option}
              onClick={() => setFilter(option)}
            >
              {t(option === 'all' ? 'adminAll' : CATEGORY_VIEWS[option].label)}
            </button>
          ))}
          <button
            type="button"
            className="btn-secondary btn-icon"
            onClick={() => void query.refetch()}
            title={t('adminRefresh')}
            aria-label={t('adminRefresh')}
            disabled={query.isFetching}
          >
            <RefreshCw size={14} className={query.isFetching ? 'animate-spin' : ''} />
          </button>
        </div>
      </div>

      <DataStatus state={toDataState(query)}>
        {shown.length === 0 ? (
          <div className="admin-feedbacks-empty">{t('noFeedbacksFound')}</div>
        ) : (
          shown.map((feedback) => <FeedbackCard key={feedback.id} feedback={feedback} />)
        )}
      </DataStatus>
    </div>
  );
}

function roleLabel(role: string) {
  if (role === ROLES.ADMIN) return 'roleAdminLabel';
  return role === ROLES.MFR ? 'roleMfrLabel' : 'roleSellerLabel';
}

function FeedbackCard({ feedback }: { feedback: Feedback }) {
  const { t } = useSettings();
  const { category, subject } = parseFeedbackTitle(feedback.title);
  const { Icon, badge, label } = CATEGORY_VIEWS[category];

  return (
    <article className="admin-feedback-card">
      <div className="admin-feedback-meta">
        <div className="admin-feedback-user">
          <User size={14} />
          <span className="admin-feedback-username">{feedback.username}</span>
          <span className="admin-feedback-user-role">({t(roleLabel(feedback.role))})</span>
        </div>
        <div className="admin-feedback-date">
          <Clock size={14} />
          <span>{new Date(feedback.createdAt).toLocaleString(t('dateLocale'))}</span>
        </div>
      </div>

      <div className="admin-feedback-title-row">
        <span className={`admin-role-badge ${badge}`}>
          <Icon size={16} />
          {t(label)}
        </span>
        <span className="admin-feedback-title">{subject}</span>
      </div>

      <div className="admin-feedback-message">{feedback.message}</div>

      {feedback.browserInfo && (
        <details>
          <summary className="admin-feedback-sys-toggle">
            <Terminal size={12} />
            {t('feedbackBrowserInfo')}
          </summary>
          <pre className="admin-feedback-sys-info">{feedback.browserInfo}</pre>
        </details>
      )}
    </article>
  );
}
