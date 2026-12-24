import { useState } from 'react';
import { api } from '../services/apiClient';
import { type ShowcaseImage, toShowcaseImages } from '../utils/profileValues';
import useRequest from './useRequest';

/** Üreticinin vitrin görselleri; dizin listesi yalnız sayısını taşır, görseller istenince çekilir. */
export default function useManufacturerGallery(manufacturerId: string) {
  const { request, busyKeys } = useRequest();
  const [images, setImages] = useState<ShowcaseImage[] | null>(null);

  const load = () =>
    request(manufacturerId, async () =>
      setImages(toShowcaseImages(await api.getManufacturerGallery(manufacturerId), 'gallery')),
    );

  return { images, isLoading: busyKeys.has(manufacturerId), load };
}
