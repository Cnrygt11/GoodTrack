import { Component, type ReactNode } from 'react';
import { CloudOff } from 'lucide-react';
import { translations } from '../../services/translations';
import { currentLanguage } from '../../utils/errorUtils';
import { PageLoadError } from '../../utils/pageFiles';
import styles from './DataStatus.module.css';

interface Props {
  children: ReactNode;
}

/** Yalnız indirilemeyen sayfayı karşılar; diğer hatalar üstteki ErrorBoundary'ye gider. */
export default class PageLoadBoundary extends Component<Props, { error: unknown }> {
  state = { error: null };

  static getDerivedStateFromError(error: unknown) {
    return { error };
  }

  render() {
    const { error } = this.state;
    if (!error) return this.props.children;
    if (!((error as unknown) instanceof PageLoadError)) throw error;

    const labels = translations[currentLanguage()];
    return (
      <div className={styles.status} role="alert">
        <CloudOff size={28} />
        <span>{labels.pageLoadError}</span>
        <button type="button" className="btn-secondary" onClick={() => window.location.reload()}>
          {labels.retryAction}
        </button>
      </div>
    );
  }
}
