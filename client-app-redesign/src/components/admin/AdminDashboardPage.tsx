import { CreditGrantDialog } from './CreditGrantDialog';
import { PasswordResetLinkCard } from './PasswordResetLinkCard';
import { Plus, Trash2, Users, UserCheck, ShieldCheck, Loader2, RefreshCw } from 'lucide-react';
import { useAuth } from '../../context/AuthContext';
import { useSettings } from '../../context/SettingsContext';
import { useAdminUsers } from '../../hooks/useAdminUsers';
import Pagination from '../ui/Pagination';
import styles from './AdminDashboardPage.module.css';

export default function AdminDashboardPage() {
  const { t, language } = useSettings();
  const { user } = useAuth();
  const {
    users,
    stats,
    search,
    setSearch,
    page,
    totalPages,
    setPage,
    plans,
    loading,
    error,
    busy,
    recipient,
    selectRecipient,
    grantCredits,
    grantError,
    promoting,
    deleting,
    assigning,
    fetchUsers,
    deleteUser,
    promoteUser,
    assignPlan,
  } = useAdminUsers();

  if (loading) {
    return (
      <div className="profile-loading-container profile-loading-container--full">
        <Loader2 className="animate-spin" size={40} />
      </div>
    );
  }

  return (
    <div className={styles.dashboard}>
      {/* Stats Summary Section */}
      <div className="admin-stats-grid">
        <div className="admin-stat-card">
          <div className="admin-stat-title">{t('totalUsers')}</div>
          <div className={styles.statRow}>
            <span>{stats?.total ?? '—'}</span>
            <Users size={28} className="text-muted admin-stat-total-icon" />
          </div>
        </div>

        <div className="admin-stat-card seller-only">
          <div className="admin-stat-title">{t('roleSellerLabel')}</div>
          <div className={styles.statRow}>
            <span>{stats?.sellers ?? '—'}</span>
            <UserCheck size={28} className={styles.statIcon} />
          </div>
        </div>

        <div className="admin-stat-card mfr-only">
          <div className="admin-stat-title">{t('roleMfrLabel')}</div>
          <div className={styles.statRow}>
            <span>{stats?.manufacturers ?? '—'}</span>
            <UserCheck size={28} className={styles.statIcon} />
          </div>
        </div>

        <div className="admin-stat-card admin-only">
          <div className="admin-stat-title">{t('roleAdminLabel')}</div>
          <div className={styles.statRow}>
            <span>{stats?.admins ?? '—'}</span>
            <ShieldCheck size={28} className={styles.statIcon} />
          </div>
        </div>
      </div>

      {error && (
        <div role="alert" className={styles.alertBox}>
          <span>{error}</span>
          <button
            type="button"
            className={`btn-secondary ${styles.refreshButton}`}
            onClick={() => fetchUsers()}
          >
            <RefreshCw size={12} />
            <span>{t('retryAction')}</span>
          </button>
        </div>
      )}

      <PasswordResetLinkCard />

      {/* Users Table Card */}
      <div className="admin-table-container">
        <div className="admin-table-header">
          <h2>{t('tabUsers')}</h2>
          <input
            type="search"
            className={styles.search}
            aria-label={t('adminUserSearch')}
            placeholder={t('adminUserSearch')}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <button
            type="button"
            className="btn-secondary btn-icon"
            onClick={() => fetchUsers()}
            title={t('adminRefresh')}
            disabled={busy}
          >
            <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
          </button>
        </div>

        <div className="admin-table-wrapper">
          {users.length === 0 ? (
            error ? null : (
              <div className={styles.emptyState}>{t('noUsersFound')}</div>
            )
          ) : (
            <table className="admin-table">
              <thead>
                <tr>
                  <th>{t('columnUsername')}</th>
                  <th>{t('adminContact')}</th>
                  <th>{t('columnRole')}</th>
                  <th>{t('adminPlan')}</th>
                  <th>{t('columnCreatedAt')}</th>
                  <th>{t('columnActions')}</th>
                </tr>
              </thead>
              <tbody>
                {users.map((u) => (
                  <tr key={u.id}>
                    <td>
                      <strong>{u.username}</strong>
                      <span className={styles.secondary}>
                        {u.firstName} {u.lastName}
                      </span>
                    </td>
                    <td>
                      {u.email}
                      <span className={styles.secondary}>{u.phoneNumber}</span>
                    </td>
                    <td>
                      <span className={`admin-role-badge ${u.role}`}>
                        {u.role === 'admin'
                          ? t('roleAdminLabel')
                          : u.role === 'mfr'
                            ? t('roleMfrLabel')
                            : t('roleSellerLabel')}
                      </span>
                    </td>
                    <td className={u.role === 'seller' ? undefined : styles.noPlan}>
                      {u.role === 'seller' && u.plan ? (
                        <>
                          <select
                            className={styles.plan}
                            aria-label={`${u.username} · ${t('adminPlan')}`}
                            value={u.plan}
                            disabled={busy || !plans.length}
                            onChange={(e) => {
                              const target = plans.find((p) => p.plan === e.target.value);
                              if (target) assignPlan(u, target);
                            }}
                          >
                            {!plans.length && <option>{u.plan}</option>}
                            {plans.map((p) => (
                              <option key={p.plan} value={p.plan}>
                                {p.plan} · {t('adminMonthly').replace('{count}', String(p.credits))}
                              </option>
                            ))}
                          </select>
                          <div className={styles.balanceRow}>
                            <span className={styles.secondary}>
                              {assigning === u.id ? (
                                <Loader2 className="animate-spin" size={14} />
                              ) : (
                                t('adminBalance').replace('{count}', String(u.credits))
                              )}
                            </span>
                            <button
                              type="button"
                              className={styles.addCredits}
                              disabled={busy}
                              aria-label={`${t('grantCredits')} · ${u.username}`}
                              onClick={() => selectRecipient(u)}
                            >
                              <Plus size={14} /> {t('grantCredits')}
                            </button>
                          </div>
                        </>
                      ) : (
                        '—'
                      )}
                    </td>
                    <td>
                      <span className={styles.mobileLabel}>{t('columnCreatedAt')} </span>
                      {u.createdAt ? new Date(u.createdAt).toLocaleDateString(language) : '—'}
                    </td>
                    <td>
                      <div className={styles.actions}>
                        {u.role !== 'admin' && (
                          <button
                            type="button"
                            className={styles.promote}
                            onClick={() => promoteUser(u)}
                            disabled={busy}
                            title={t('promoteAction')}
                            aria-label={`${t('promoteAction')} · ${u.username}`}
                          >
                            {promoting === u.id ? (
                              <Loader2 size={18} className="animate-spin" />
                            ) : (
                              <ShieldCheck size={18} />
                            )}
                          </button>
                        )}
                        {user?.userId !== u.id && (
                          <button
                            type="button"
                            className={styles.remove}
                            onClick={() => deleteUser(u)}
                            disabled={busy}
                            title={t('btnDeleteUser')}
                            aria-label={`${t('btnDeleteUser')} · ${u.username}`}
                          >
                            {deleting === u.id ? (
                              <Loader2 size={18} className="animate-spin" />
                            ) : (
                              <Trash2 size={18} />
                            )}
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
        <Pagination currentPage={page} totalPages={totalPages} onPageChange={setPage} />
      </div>
      {recipient && (
        <CreditGrantDialog
          user={recipient}
          busy={busy}
          error={grantError}
          onSubmit={grantCredits}
          onCancel={() => selectRecipient(null)}
        />
      )}
    </div>
  );
}
