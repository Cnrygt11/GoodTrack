import { useEffect, useState } from 'react';

/** Yazarken her harfte istek gitmesin diye beklenen süre. */
const DELAY_MS = 300;

/** Değerin, yazma durduktan sonraki hâli. */
export default function useDebouncedValue(value: string): string {
  const [settled, setSettled] = useState(value);

  useEffect(() => {
    const timer = window.setTimeout(() => setSettled(value), DELAY_MS);
    return () => window.clearTimeout(timer);
  }, [value]);

  return settled;
}
