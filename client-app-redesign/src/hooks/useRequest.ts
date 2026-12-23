import { useCallback, useRef, useState } from 'react';
import { useToast } from '../context/ToastContext';
import { extractErrorMessage } from '../utils/errorUtils';

/**
 * Sunucuda değişiklik yapan işlemlerin ortak davranışı: aynı işlem sürerken tekrar tıklama yok
 * sayılır, hata kırmızı bildirimle gösterilir. `request` işlem başarılı olursa true döner.
 */
export default function useRequest() {
  const { showToast } = useToast();
  const running = useRef(new Set<string>());
  const [busyKeys, setBusyKeys] = useState<ReadonlySet<string>>(new Set());

  const request = useCallback(
    async (key: string, job: () => Promise<unknown>): Promise<boolean> => {
      if (running.current.has(key)) return false;
      running.current.add(key);
      setBusyKeys(new Set(running.current));
      try {
        await job();
        return true;
      } catch (err: unknown) {
        showToast(extractErrorMessage(err), true);
        return false;
      } finally {
        running.current.delete(key);
        setBusyKeys(new Set(running.current));
      }
    },
    [showToast],
  );

  return { request, busyKeys };
}
