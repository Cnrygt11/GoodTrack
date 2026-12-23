import React from 'react';
import { useNavigate } from 'react-router-dom';
import { Store, AlertCircle, CheckCircle2, Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { useEtsyIntegration } from '../../hooks/useEtsyIntegration';
import useCredits from '../../hooks/useCredits';
import { ROUTES } from '../../constants/routes';
import { EtsyStoreConnector } from './parts/EtsyStoreConnector';
import { EtsyActiveStoresList } from './parts/EtsyActiveStoresList';
import styles from './EtsyIntegration.module.css';

export default function EtsyIntegration() {
  const { t } = useSettings();
  const navigate = useNavigate();
  const { plan, isLoading: planLoading } = useCredits();
  const planAllowsEtsy = plan.toLowerCase() !== 'free';
  const {
    loading,
    connections,
    error,
    connectLoading,
    platformWebhookConfigured,
    syncListingsLoading,
    syncOrdersLoading,
    actionSuccessMessage,
    connectEtsy,
    disconnectShop,
    syncListings,
    syncOrders,
    importOlderOrders,
  } = useEtsyIntegration();

  const handleConnect = async (e: React.FormEvent) => {
    e.preventDefault();
    await connectEtsy();
  };

  if (loading || planLoading) {
    return (
      <div className={styles.loadingContainer}>
        <Loader2 className="animate-spin" size={24} style={{ color: '#F1641E' }} />
        <span className={styles.loadingText}>Etsy entegrasyonu yükleniyor...</span>
      </div>
    );
  }

  return (
    <div className={styles.section}>
      <div className={styles.headerContainer}>
        <div className={styles.iconWrapper}>
          <Store size={24} style={{ color: '#F1641E' }} />
        </div>
        <div>
          <h3 className={styles.title}>Etsy Entegrasyonu</h3>
          <span className={styles.subtitle}>
            Etsy mağazanızdan siparişlerinizi ve ürünlerinizi eşitleyin.
          </span>
        </div>
      </div>

      {error && (
        <div className={styles.alertDanger}>
          <AlertCircle
            size={16}
            style={{ color: 'var(--danger)', marginTop: '2px', flexShrink: 0 }}
          />
          <span className={styles.alertDangerText}>{error}</span>
        </div>
      )}

      {actionSuccessMessage && (
        <div className={styles.alertSuccess}>
          <CheckCircle2
            size={16}
            style={{ color: 'var(--success)', marginTop: '2px', flexShrink: 0 }}
          />
          <span className={styles.alertSuccessText}>{actionSuccessMessage}</span>
        </div>
      )}

      {/* 1. Yeni Mağaza Bağlama (Form) */}
      {planAllowsEtsy ? (
        <EtsyStoreConnector connectLoading={connectLoading} handleConnect={handleConnect} />
      ) : (
        <div className={styles.card}>
          <h4 className={styles.cardTitle}>{t('etsyPlanRequiredTitle')}</h4>
          <p className={styles.cardDescription}>{t('etsyPlanRequiredText')}</p>
          <div className={styles.formActions}>
            <button
              type="button"
              className="btn-primary"
              onClick={() => navigate(ROUTES.sellerCredits)}
            >
              {t('upgradeBtn')}
            </button>
          </div>
        </div>
      )}

      {/* 2. Bağlı Mağazalar Listesi ve İşlemler (sipariş aktarımı polling ile) */}
      {connections.length > 0 ? (
        <EtsyActiveStoresList
          connections={connections}
          canSync={planAllowsEtsy}
          platformWebhookConfigured={platformWebhookConfigured}
          syncListingsLoading={syncListingsLoading}
          syncOrdersLoading={syncOrdersLoading}
          handleDisconnect={disconnectShop}
          handleSyncListings={syncListings}
          handleSyncOrders={syncOrders}
          handleImportOlderOrders={importOlderOrders}
        />
      ) : (
        <div className={styles.emptyState}>Henüz bağlanmış bir Etsy mağazası bulunmuyor.</div>
      )}

      {/* Marka ayrımı — GoodTrack, Etsy'nin resmi uygulaması değildir.
          İkinci paragraf Etsy'nin ticari API başvurusunda istediği BİREBİR atıf kalıbıdır. */}
      <p className={styles.trademarkNote}>{t('etsyTrademarkNote')}</p>
      <p className={styles.trademarkNote}>{t('etsyOfficialAttribution')}</p>
    </div>
  );
}
