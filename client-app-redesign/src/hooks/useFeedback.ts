import { FormEvent, useState } from 'react';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import useRequest from './useRequest';

export type FeedbackCategory = 'bug' | 'suggestion' | 'other';

/** Kategori ayrı bir alan olarak saklanmaz; yönetici ekranı onu başlıktaki bu etiketten okur. */
const TITLE_TAGS: Record<FeedbackCategory, string> = {
  bug: '[BUG]',
  suggestion: '[SUGGESTION]',
  other: '[OTHER]',
};

const SEND_KEY = 'send';
const TITLE_LIMIT = 100;
const BROWSER_INFO_LIMIT = 500;

/** Etiketle birlikte sunucunun başlık sınırını aşmayan en uzun konu. */
export const SUBJECT_LIMIT =
  TITLE_LIMIT - Math.max(...Object.values(TITLE_TAGS).map((tag) => tag.length)) - 1;

const describeBrowser = () =>
  [
    `Page: ${window.location.pathname}`,
    `Screen: ${window.screen.width}x${window.screen.height}`,
    `Viewport: ${window.innerWidth}x${window.innerHeight}`,
    `Language: ${navigator.language}`,
    `UserAgent: ${navigator.userAgent}`,
  ]
    .join('\n')
    .slice(0, BROWSER_INFO_LIMIT);

/** Geri bildirim penceresi. Pencere kapanınca yazılanlar korunur, yalnız gönderilince silinir. */
export default function useFeedback() {
  const { showToast } = useToast();
  const { t } = useSettings();
  const { request, busyKeys } = useRequest();
  const [isOpen, setIsOpen] = useState(false);
  const [isSent, setIsSent] = useState(false);
  const [category, setCategory] = useState<FeedbackCategory>('bug');
  const [subject, setSubject] = useState('');
  const [message, setMessage] = useState('');

  const open = () => {
    setIsSent(false);
    setIsOpen(true);
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!subject.trim() || !message.trim()) {
      showToast(t('fillAllFieldsError'), true);
      return;
    }
    const wasSent = await request(SEND_KEY, () =>
      api.submitFeedback({
        title: `${TITLE_TAGS[category]} ${subject.trim()}`,
        message: message.trim(),
        browserInfo: describeBrowser(),
      }),
    );
    if (!wasSent) return;
    setIsSent(true);
    setCategory('bug');
    setSubject('');
    setMessage('');
  };

  return {
    isOpen,
    isSent,
    isSending: busyKeys.has(SEND_KEY),
    category,
    setCategory,
    subject,
    setSubject,
    message,
    setMessage,
    open,
    close: () => setIsOpen(false),
    submit,
  };
}
