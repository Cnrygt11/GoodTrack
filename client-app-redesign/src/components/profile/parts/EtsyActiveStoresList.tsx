import { Store, CheckCircle2, Loader2, Sparkles, RefreshCw } from 'lucide-react';
import { useSettings } from '../../../context/SettingsContext';
import { EtsyConnectionInfo } from '../../../hooks/useEtsyIntegration';
import styles from '../EtsyIntegration.module.css';

/**
 * Bağlı Etsy mağazaları ve eşitleme işlemleri. Sipariş aktarımı Etsy Open API üzerinden
 * PERİYODİK EŞİTLEME (polling) ile yapılır — Etsy'nin genel kullanıma açık webhook'u yoktur;
 * bu yüzden arayüzde webhook/anahtar yapılandırması sunulmaz. (Platform düzeyinde bir
 * bildirim altyapısı yapılandırıldıysa yalnız bilgi notu gösterilir.)
 */
interface EtsyActiveStoresListProps {
  connections: EtsyConnectionInfo[];
  /** Free planda eşitleme kapalıdır; bağlantı yine de kesilebilir. */
  canSync: boolean;
  platformWebhookConfigured: boolean;
  syncListingsLoading: boolean;
  syncOrdersLoading: boolean;
  handleDisconnect: (shopId: string) => Promise<void>;
  handleSyncListings: () => Promise<void>;
  handleSyncOrders: () => Promise<void>;
  handleImportOlderOrders: () => Promise<void>;
}

export function EtsyActiveStoresList({
  connections,
  canSync,
  platformWebhookConfigured,
  syncListingsLoading,
  syncOrdersLoading,
  handleDisconnect,
  handleSyncListings,
  handleSyncOrders,
  handleImportOlderOrders,
}: EtsyActiveStoresListProps) {
  const { t } = useSettings();
  return (
    <div className={styles.connectionList}>
      <h4 className={styles.listHeader}>Bağlı Etsy Mağazalarınız ({connections.length})</h4>

      {connections.map((conn) => (
        <div key={conn.shopId} className={styles.storeCard}>
          <div className={styles.storeHeader}>
            <div className={styles.storeInfoContainer}>
              <div className={styles.storeIconCircle}>
                <Store size={24} style={{ color: 'var(--success)' }} />
              </div>
              <div>
                <h4 className={styles.storeTitle}>
                  <CheckCircle2 size={16} />
                  {conn.shopName} Bağlandı
                </h4>
                <span className={styles.storeMeta}>
                  Mağaza No: {conn.shopId} • Bağlantı yenilenme tarihi:{' '}
                  {new Date(conn.tokenExpiresAt).toLocaleDateString('tr-TR')}
                </span>
              </div>
            </div>
            <button
              className={`btn-secondary ${styles.disconnectBtn}`}
              onClick={() => handleDisconnect(conn.shopId)}
            >
              Bağlantıyı Kes
            </button>
          </div>

          {canSync && platformWebhookConfigured && (
            <div className={styles.webhookSection}>
              <div className={styles.webhookInfoNote}>
                <CheckCircle2 size={14} style={{ color: 'var(--success)', flexShrink: 0 }} />
                <span>
                  Sipariş bildirimleri otomatik olarak yapılandırıldı; ek bir işlem yapmanıza gerek
                  yok.
                </span>
              </div>
            </div>
          )}
        </div>
      ))}

      {canSync && (
        <div className={styles.syncGrid}>
          <div className={styles.syncCard}>
            <h5 className={styles.syncTitle}>Kataloğu Eşitle</h5>
            <p className={styles.syncNote}>{t('etsyCatalogAuto')}</p>
            <button
              className={`btn-primary ${styles.etsyButton} ${styles.syncListingsBtn}`}
              onClick={handleSyncListings}
              disabled={syncListingsLoading}
            >
              {syncListingsLoading ? (
                <Loader2 className="animate-spin" size={14} />
              ) : (
                <Sparkles size={14} />
              )}
              Tümü Kataloğa Çek
            </button>
          </div>

          <div className={styles.syncCard}>
            <h5 className={styles.syncTitle}>Siparişleri Tara</h5>
            <p className={styles.syncNote}>{t('etsyOrdersScope')}</p>
            <button
              className={`btn-secondary ${styles.syncOrdersBtn}`}
              onClick={handleSyncOrders}
              disabled={syncOrdersLoading}
            >
              {syncOrdersLoading ? (
                <Loader2 className="animate-spin" size={14} />
              ) : (
                <RefreshCw size={14} />
              )}
              Şimdi Eşitle
            </button>
            <button
              type="button"
              className={styles.olderOrdersBtn}
              onClick={handleImportOlderOrders}
              disabled={syncOrdersLoading}
            >
              {t('etsyOlderAction')}
            </button>
          </div>
        </div>
      )}
    </div>
  );
}
