import { FormEvent, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { combineDataStates } from '../utils/dataState';
import {
  connectionKeys,
  useConnectionsQuery,
  useIncomingRequestsQuery,
  useSentRequestsQuery,
} from './useConnectionsData';
import useRequest from './useRequest';

const SEND_KEY = 'send';

/** Bağlantılar sayfası: istek gönderme, gelen isteği yanıtlama, bağlantıyı kaldırma. */
export default function useConnections() {
  const queryClient = useQueryClient();
  const { showToast } = useToast();
  const { t } = useSettings();
  const confirm = useConfirm();
  const { request, busyKeys } = useRequest();
  const { connections, state: connectionsState } = useConnectionsQuery();
  const { incomingRequests, state: incomingState } = useIncomingRequestsQuery();
  const { sentRequests, state: sentState } = useSentRequestsQuery();
  const [username, setUsername] = useState('');

  /** İşlemi yapar ve üç listeyi birden tazeler; satır, liste yenilenene kadar beklemede kalır. */
  const change = (key: string, job: () => Promise<unknown>) =>
    request(key, async () => {
      await job();
      await queryClient.invalidateQueries({ queryKey: connectionKeys.connections });
    });

  const handleSend = async (e: FormEvent) => {
    e.preventDefault();
    const receiver = username.trim().replace(/^@/, '');
    if (!receiver) {
      showToast(t('addUsernamePrompt'), true);
      return;
    }
    const isSent = await change(SEND_KEY, () => api.sendConnectionRequest(receiver));
    if (!isSent) return;
    setUsername('');
    showToast(t('connReqSuccess'));
  };

  const accept = (requestId: string) => change(requestId, () => api.acceptRequest(requestId));

  const reject = async (requestId: string) => {
    const accepted = await confirm({
      title: t('rejectRequestTitle'),
      message: t('rejectRequestConfirm'),
      confirmText: t('rejectBtn'),
      isDestructive: true,
    });
    if (accepted) await change(requestId, () => api.rejectRequest(requestId));
  };

  const withdraw = (requestId: string) => change(requestId, () => api.deleteSentRequest(requestId));

  const disconnect = async (userId: string) => {
    const accepted = await confirm({
      title: t('removeConnectionTitle'),
      message: t('removeConnectionConfirm'),
      confirmText: t('disconnectConfirmBtn'),
      isDestructive: true,
    });
    if (accepted) await change(userId, () => api.removeConnection(userId));
  };

  return {
    state: combineDataStates(connectionsState, incomingState, sentState),
    connections,
    incomingRequests,
    // Kabul edilen istek zaten bağlantı listesindedir.
    sentRequests: sentRequests.filter((r) => r.status !== 'accepted'),
    username,
    setUsername,
    isSending: busyKeys.has(SEND_KEY),
    busyKeys,
    handleSend,
    accept,
    reject,
    withdraw,
    disconnect,
  };
}
