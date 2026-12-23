import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api, ConnectionRequest, ConnectionUser } from '../services/apiClient';
import { toDataState } from '../utils/dataState';

const NO_CONNECTIONS: ConnectionUser[] = [];
const NO_REQUESTS: ConnectionRequest[] = [];

/** `connections` öteki ikisinin de ön ekidir: yalnız onu tazelemek için `exact: true` verilir. */
export const connectionKeys = {
  connections: ['connections'] as const,
  incoming: ['connections', 'incoming'] as const,
  sent: ['connections', 'sent'] as const,
};

export function useConnectionsQuery() {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: connectionKeys.connections,
    queryFn: () => api.getConnections(),
    enabled: !!user,
  });
  return { connections: query.data ?? NO_CONNECTIONS, state: toDataState(query) };
}

export function useIncomingRequestsQuery() {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: connectionKeys.incoming,
    queryFn: () => api.getIncomingRequests(),
    enabled: !!user,
  });
  return { incomingRequests: query.data ?? NO_REQUESTS, state: toDataState(query) };
}

export function useSentRequestsQuery() {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: connectionKeys.sent,
    queryFn: () => api.getSentRequests(),
    enabled: !!user,
  });
  return { sentRequests: query.data ?? NO_REQUESTS, state: toDataState(query) };
}
