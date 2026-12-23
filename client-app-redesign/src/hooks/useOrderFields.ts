import { FormEvent, useState } from 'react';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { useExtraFieldDefs } from './useCatalogData';
import useRequest from './useRequest';

const CREATE_KEY = 'create';

/** Satıcının kendi tanımladığı sipariş alanları: ekleme penceresi ve silme. */
export default function useOrderFields() {
  const { extraFieldDefs, state, loadExtraFields } = useExtraFieldDefs();
  const { showToast } = useToast();
  const { t } = useSettings();
  const confirm = useConfirm();
  const { request, busyKeys } = useRequest();

  const [isModalOpen, setIsModalOpen] = useState(false);
  const [name, setName] = useState('');
  const [type, setType] = useState('text');
  const [options, setOptions] = useState('');

  const handleSubmit = (e: FormEvent) => {
    e.preventDefault();
    const trimmedName = name.trim();
    if (!trimmedName) {
      showToast(t('featureNameRequired'), true);
      return;
    }
    const optionList =
      type === 'select'
        ? options
            .split(',')
            .map((option) => option.trim())
            .filter(Boolean)
        : [];
    if (type === 'select' && optionList.length === 0) {
      showToast(t('featureOptionsRequired'), true);
      return;
    }

    void request(CREATE_KEY, async () => {
      await api.createField({ name: trimmedName, type, options: optionList });
      showToast(t('featureAddSuccess'));
      await loadExtraFields();
      setIsModalOpen(false);
      setName('');
      setType('text');
      setOptions('');
    });
  };

  const removeField = async (id: string) => {
    const accepted = await confirm({
      title: t('removeFeatureTitle'),
      message: t('removeFeatureConfirm'),
      confirmText: t('removeTitle'),
      isDestructive: true,
    });
    if (!accepted) return;
    await request(id, async () => {
      await api.deleteField(id);
      showToast(t('featureDelSuccess'));
      await loadExtraFields();
    });
  };

  return {
    extraFieldDefs,
    state,
    removeField,
    openModal: () => setIsModalOpen(true),
    modal: {
      isOpen: isModalOpen,
      onClose: () => setIsModalOpen(false),
      name,
      setName,
      type,
      setType,
      options,
      setOptions,
      isSaving: busyKeys.has(CREATE_KEY),
      onSubmit: handleSubmit,
    },
  };
}
