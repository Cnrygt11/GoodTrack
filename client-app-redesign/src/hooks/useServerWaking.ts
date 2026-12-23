import { useEffect, useState } from 'react';
import { getServerUrl } from '../services/apiClient';

const NOTICE_DELAY_MS = 4000;
const RETRY_DELAY_MS = 3000;

/** Boştayken uyuyan sunucunun uyanması bir dakikayı bulabilir; ilk yanıt gecikirse true döner. */
export default function useServerWaking() {
  const [isWaking, setIsWaking] = useState(false);

  useEffect(() => {
    let isActive = true;
    let retryTimer: number | undefined;
    const noticeTimer = window.setTimeout(() => setIsWaking(navigator.onLine), NOTICE_DELAY_MS);

    const ping = async () => {
      try {
        await fetch(getServerUrl('/health'), { mode: 'no-cors', cache: 'no-store' });
        window.clearTimeout(noticeTimer);
        if (isActive) setIsWaking(false);
      } catch {
        if (isActive) retryTimer = window.setTimeout(() => void ping(), RETRY_DELAY_MS);
      }
    };
    void ping();

    return () => {
      isActive = false;
      window.clearTimeout(noticeTimer);
      window.clearTimeout(retryTimer);
    };
  }, []);

  return isWaking;
}
