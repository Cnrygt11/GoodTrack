import { useAuth } from '../../context/AuthContext';
import { useSettings } from '../../context/SettingsContext';
import { translateLogMessage, translateUserName } from '../../services/translations';
import type { OrderLog, Product } from '../../types/api';
import { ORDER_STATUS, ROLES } from '../../utils/constants';

/** Sunucu, bildirilen sorunun açıklamasını kayıt metninin sonuna bu etiketle ekler. */
const NOTE_LABEL = 'Açıklama:';

function noteOf(log: OrderLog): string {
  const start = log.message.indexOf(NOTE_LABEL);
  return start < 0 ? '' : log.message.slice(start + NOTE_LABEL.length).trim();
}

/** Üretici, siparişin satıcı onayından sonraki adımlarını (kargo) görmez. */
function visibleLogs(order: Product, isMfr: boolean): OrderLog[] {
  const logs = order.logs ?? [];
  const approval = logs.findIndex((log) => log.status === ORDER_STATUS.TO_SHIP);
  return isMfr && approval >= 0 ? logs.slice(0, approval + 1) : logs;
}

export default function OrderTimeline({ order }: { order: Product }) {
  const { user } = useAuth();
  const { t, language } = useSettings();
  const logs = visibleLogs(order, user?.role === ROLES.MFR);
  const latest = logs.at(-1);

  return (
    <div className="card order-detail-right-col">
      <h3>{t('timelineTitle')}</h3>
      {logs.length === 0 && <p>{t('noTimelineLogs')}</p>}
      <ol className="order-detail-timeline">
        {logs.map((log) => {
          const note = noteOf(log);
          return (
            <li
              key={`${log.timestamp}-${log.status}-${log.message}`}
              className={`order-detail-timeline-row${log === latest ? ' is-active' : ''}`}
            >
              <span className="order-detail-log-msg">
                {translateLogMessage(log.message, language)}
              </span>
              {note && <p className="order-detail-log-note">{note}</p>}
              <span className="order-detail-log-meta">
                {new Date(log.timestamp).toLocaleString(t('dateLocale'))} ·{' '}
                {translateUserName(log.userName, language)}
              </span>
            </li>
          );
        })}
      </ol>
    </div>
  );
}
