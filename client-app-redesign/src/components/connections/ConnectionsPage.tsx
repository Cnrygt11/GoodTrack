import type { ReactNode } from 'react';
import { ArrowLeft, Check, Clock, Trash2, UserPlus, X, XCircle } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ROUTES } from '../../constants/routes';
import { useAuth } from '../../context/AuthContext';
import { useSettings } from '../../context/SettingsContext';
import useConnections from '../../hooks/useConnections';
import { ROLES } from '../../utils/constants';
import DataStatus from '../common/DataStatus';
import styles from './ConnectionsPage.module.css';

export default function ConnectionsPage() {
  const { user } = useAuth();
  const { t } = useSettings();
  const page = useConnections();

  const isSeller = user?.role === ROLES.SELLER;
  const profileBase = isSeller ? ROUTES.sellerProfile : ROUTES.mfrProfile;
  const isBusy = (key: string) => page.busyKeys.has(key);

  return (
    <div className={styles.page}>
      <Link to={isSeller ? ROUTES.sellerOrders : ROUTES.mfrOrders} className="btn-back">
        <ArrowLeft size={14} />
        {t('backToDashboard')}
      </Link>

      <h2 className={styles.title}>{t(isSeller ? 'btnMyManufacturers' : 'btnMySellers')}</h2>

      <DataStatus state={page.state}>
        <div className={styles.columns}>
          <div className={styles.requests}>
            <section className={styles.card}>
              <h3>{t(isSeller ? 'addNewManufacturer' : 'addNewSeller')}</h3>
              <form onSubmit={page.handleSend} className={styles.form}>
                <label htmlFor="connection-username">
                  {t(isSeller ? 'connectManufacturerPrompt' : 'connectSellerPrompt')}
                </label>
                <div className={styles.inputRow}>
                  <input
                    id="connection-username"
                    type="text"
                    autoCapitalize="none"
                    autoComplete="off"
                    spellCheck={false}
                    placeholder={t('usernamePlaceholder')}
                    value={page.username}
                    onChange={(e) => page.setUsername(e.target.value)}
                  />
                  <button type="submit" className="btn-primary" disabled={page.isSending}>
                    <UserPlus size={16} />
                    {t('addBtn')}
                  </button>
                </div>
              </form>
            </section>

            <section className={styles.card}>
              <h3>
                {t('incomingRequests')}
                {page.incomingRequests.length > 0 && (
                  <span className={styles.count}>{page.incomingRequests.length}</span>
                )}
              </h3>
              {page.incomingRequests.length === 0 && <EmptyText>{t('noIncoming')}</EmptyText>}
              {page.incomingRequests.map((r) => (
                <div key={r.id} className={styles.row}>
                  <UserLink base={profileBase} username={r.senderUsername} />
                  <div className={styles.actions}>
                    <button
                      type="button"
                      className="btn-primary"
                      disabled={isBusy(r.id)}
                      onClick={() => page.accept(r.id)}
                    >
                      <Check size={12} />
                      {t('acceptBtn')}
                    </button>
                    <button
                      type="button"
                      className="btn-secondary"
                      disabled={isBusy(r.id)}
                      onClick={() => page.reject(r.id)}
                    >
                      <X size={12} />
                      {t('rejectBtn')}
                    </button>
                  </div>
                </div>
              ))}
            </section>

            <section className={styles.card}>
              <h3>{t('sentRequests')}</h3>
              {page.sentRequests.length === 0 && <EmptyText>{t('noSentRequests')}</EmptyText>}
              {page.sentRequests.map((r) => {
                const isPending = r.status === 'pending';
                const actionLabel = t(isPending ? 'cancelBtn' : 'clearBtn');
                return (
                  <div key={r.id} className={styles.row}>
                    <UserLink base={profileBase} username={r.receiverUsername} />
                    <div className={styles.actions}>
                      <span className={isPending ? styles.pending : styles.rejected}>
                        {isPending ? <Clock size={12} /> : <XCircle size={12} />}
                        {t(isPending ? 'statusPending' : 'statusRejected')}
                      </span>
                      <button
                        type="button"
                        className={styles.withdraw}
                        aria-label={actionLabel}
                        title={actionLabel}
                        disabled={isBusy(r.id)}
                        onClick={() => page.withdraw(r.id)}
                      >
                        <X size={12} />
                      </button>
                    </div>
                  </div>
                );
              })}
            </section>
          </div>

          <section className={styles.card}>
            <h3>
              {t('activeConnections')} ({page.connections.length})
            </h3>
            {page.connections.length === 0 && <EmptyText>{t('noActiveConnections')}</EmptyText>}
            {page.connections.map((c) => (
              <div key={c.id} className={styles.row}>
                <Link to={`${profileBase}/${c.username}`} className={styles.person}>
                  <span className={styles.avatar}>{c.username.substring(0, 2).toUpperCase()}</span>
                  <span>
                    <strong>@{c.username}</strong>
                    <small>{t(c.role === ROLES.MFR ? 'mfr' : 'seller')}</small>
                  </span>
                </Link>
                <div className={styles.actions}>
                  <Link to={`${profileBase}/${c.username}`} className="btn-secondary">
                    {t('viewProfile')}
                  </Link>
                  <button
                    type="button"
                    className={`btn-secondary ${styles.disconnect}`}
                    disabled={isBusy(c.id)}
                    onClick={() => page.disconnect(c.id)}
                  >
                    <Trash2 size={13} />
                    {t('disconnectBtn')}
                  </button>
                </div>
              </div>
            ))}
          </section>
        </div>
      </DataStatus>
    </div>
  );
}

function UserLink({ base, username }: { base: string; username: string }) {
  return (
    <Link to={`${base}/${username}`} className={styles.username}>
      @{username}
    </Link>
  );
}

function EmptyText({ children }: { children: ReactNode }) {
  return <p className={styles.empty}>{children}</p>;
}
