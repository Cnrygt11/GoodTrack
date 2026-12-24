import { useCallback, useRef } from 'react';

/**
 * Tek bir gönderme niyetinin kimliği. Yanıt kaybolur ve kullanıcı aynı içeriği yeniden gönderirse kimlik
 * değişmez, sunucu işlemi ikinci kez yapmaz. İçerik değişince veya işlem bitince yeni kimlik üretilir.
 */
export default function useRequestId() {
  const current = useRef<{ content: string; id: string } | null>(null);

  const requestIdFor = useCallback((content: string) => {
    if (current.current?.content !== content) {
      current.current = { content, id: crypto.randomUUID() };
    }
    return current.current.id;
  }, []);

  const finishRequest = useCallback(() => {
    current.current = null;
  }, []);

  return { requestIdFor, finishRequest };
}
