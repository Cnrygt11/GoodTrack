export type FeedbackCategory = 'bug' | 'suggestion' | 'other';

/** Kategori ayrı bir alan olarak saklanmaz; başlığın başındaki bu etiketle taşınır. */
const TITLE_TAGS: Record<FeedbackCategory, string> = {
  bug: '[BUG]',
  suggestion: '[SUGGESTION]',
  other: '[OTHER]',
};

export const FEEDBACK_CATEGORIES = Object.keys(TITLE_TAGS) as FeedbackCategory[];

const TITLE_LIMIT = 100;

/** Etiketle birlikte sunucunun başlık sınırını aşmayan en uzun konu. */
export const SUBJECT_LIMIT =
  TITLE_LIMIT - Math.max(...Object.values(TITLE_TAGS).map((tag) => tag.length)) - 1;

export const toFeedbackTitle = (category: FeedbackCategory, subject: string) =>
  `${TITLE_TAGS[category]} ${subject.trim()}`;

export function parseFeedbackTitle(title: string): { category: FeedbackCategory; subject: string } {
  const category = FEEDBACK_CATEGORIES.find((key) => title.startsWith(TITLE_TAGS[key]));
  if (!category) return { category: 'other', subject: title };
  return { category, subject: title.slice(TITLE_TAGS[category].length).trim() };
}
