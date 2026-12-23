import { ChangeEvent, FormEvent, useState } from 'react';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { compressImage } from '../utils/imageHelper';
import type useOrderMutation from './useOrderMutation';

export type DefectType = 'defective' | 'missing';

/** Satıcının teslim alınan sipariş için hata veya eksik bildirme penceresi. */
export default function useDefectReport({ run, busyIds }: ReturnType<typeof useOrderMutation>) {
  const { showToast } = useToast();
  const { t } = useSettings();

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

  const handleImageChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const input = e.target;
    const file = input.files?.[0];
    if (!file) return;
    try {
      setImage(await compressImage(file));
      setImageName(file.name);
    } catch {
      showToast(t('imageCompressionError'), true);
    } finally {
      input.value = ''; // Aynı dosya yeniden seçilebilsin.
    }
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
      isSaving: report !== null && busyIds.has(report.orderId),
      onImageChange: handleImageChange,
      onSubmit: handleSubmit,
    },
  };
}
