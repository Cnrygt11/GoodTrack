import { useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { toDataState } from '../utils/dataState';

/** Bağlantılı kullanıcının herkese gösterilen profili. */
export default function useUserProfileDetail(username: string) {
  const query = useQuery({
    queryKey: ['userProfile', username] as const,
    queryFn: () => api.getProfileByUsername(username),
  });
  return { profile: query.data, state: toDataState(query) };
}
