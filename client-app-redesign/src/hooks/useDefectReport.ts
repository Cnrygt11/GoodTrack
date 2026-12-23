import { FormEvent, useState } from 'react';
import { useSettings } from '../context/SettingsContext';
import { api } from '../services/apiClient';
import { compressImage, takeFiles } from '../utils/imageHelper';
import type useOrderMutation from './useOrderMutation';
import useRequest from './useRequest';

const IMAGE_KEY = 'image';

export type DefectType = 'defective' | 'missing';

/** Satıcının teslim alınan sipariş için hata veya eksik bildirme penceresi. */
export default function useDefectReport({ run, busyIds }: ReturnType<typeof useOrderMutation>) {
  const { t } = useSettings();
  const { request, busyKeys } = useRequest();

  const [report, setReport] = useState<{ orderId: string; type: DefectType } | null>(null);
  const [note, setNote] = useState('');
  const [image, setImage] = useState<string | null>(null);
  const [imageName, setImageName] = useState('');

  const open = (orderId: string, type: DefectType) => {
    setReport({ orderId, type });
    setNote('');
    setImage(null);
    setImageName('');
  };

  const changeImage = (input: HTMLInputElement) => {
    const [file] = takeFiles(input);
    if (!file) return;
    void request(IMAGE_KEY, async () => {
      setImage(await compressImage(file));
      setImageName(file.name);
    });
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!report) return;
    const { orderId, type } = report;
    const isSaved = await run({
      orderId,
      patch: { status: type, defectNote: note, hasDefectImage: image !== null },
      request: () => api.updateOrderStatus(orderId, type, note, image),
      successMessage: t('statusUpdatedSuccess'),
    });
    if (isSaved) setReport(null); // Hata olursa pencere yazılanlarla açık kalır.
  };

  return {
    open,
    modal: {
      isOpen: report !== null,
      onClose: () => setReport(null),
      note,
      setNote,
      image,
      imageName,
      isBusy: busyKeys.size > 0 || (report !== null && busyIds.has(report.orderId)),
      changeImage,
      onSubmit: handleSubmit,
    },
  };
}
