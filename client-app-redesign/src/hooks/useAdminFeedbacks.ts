import { useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';

/** Kullanıcıların gönderdiği geri bildirimler (yönetici). */
export default function useAdminFeedbacks() {
  return useQuery({ queryKey: ['adminFeedbacks'], queryFn: () => api.getAdminFeedbacks() });
}
