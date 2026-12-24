import { useState } from 'react';
import { api } from '../services/apiClient';
import type { CatalogProduct } from '../types/api';

/** Katalog görselini büyütme. Liste yalnız küçük görseli taşır; tam görsel ilk açılışta çekilir. */
export default function useCatalogImage({ id, image, thumbnailImage }: CatalogProduct) {
  const [isOpen, setIsOpen] = useState(false);
  const [fullImage, setFullImage] = useState<string | null>(null);
  const thumbnail = thumbnailImage ?? image;

  const open = () => {
    setIsOpen(true);
    if (fullImage) return;
    api
      .getCatalogById(id)
      .then((full) => setFullImage(full.image))
      .catch(() => {
        // Tam görsel alınamazsa küçük görsel gösterilmeye devam eder.
      });
  };

  return { isOpen, thumbnail, source: fullImage ?? thumbnail, open, close: () => setIsOpen(false) };
}
