import React, { createContext, useState, useContext, useCallback, useEffect } from 'react';
import { QueryClientProvider } from '@tanstack/react-query';
import { api, User } from '../services/apiClient';
import { createQueryClient } from '../services/queryClient';
import { clearSession, readSession, storeSession } from '../services/session';
import { useToast } from './ToastContext';
import { extractErrorMessage } from '../utils/errorUtils';
import { AUTH_STORAGE_KEYS, AUTH_EVENTS } from '../constants/authKeys';

interface AuthContextType {
  user: User | null;
  login: (session: User) => void;
  logout: () => void;
}

const AuthContext = createContext<AuthContextType | null>(null);

/**
 * Her oturumun önbelleği ayrıdır: önceki hesabın geç gelen yanıtı veya zamanlanmış işi yalnız
 * kendi önbelleğine yazabilir, yeni hesabın ekranına ulaşamaz.
 */
const openSession = (user: User | null) => ({ user, queryClient: createQueryClient() });

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const { showToast } = useToast();
  const [{ user, queryClient }, setSession] = useState(() => openSession(readSession()));

  const switchUser = useCallback((next: User | null) => setSession(openSession(next)), []);

  const login = useCallback(
    (session: User) => {
      storeSession(session);
      switchUser(session);
    },
    [switchUser],
  );

  const endSession = useCallback(() => {
    clearSession();
    switchUser(null);
  }, [switchUser]);

  const logout = useCallback(() => {
    api.logout().catch(() => {
      // Sunucuya ulaşılamasa da bu cihazdaki oturum kapanır.
    });
    endSession();
  }, [endSession]);

  // Başka sekmede çıkış yapılır veya hesap değişirse bu sekme de aynı oturuma geçer.
  useEffect(() => {
    const handleStorage = (event: StorageEvent) => {
      if (event.key !== null && event.key !== AUTH_STORAGE_KEYS.userId) return;
      const session = readSession();
      if (session?.userId !== user?.userId) switchUser(session);
    };
    window.addEventListener('storage', handleStorage);
    return () => window.removeEventListener('storage', handleStorage);
  }, [switchUser, user?.userId]);

  // Listen to automatic token invalidation events from API client
  useEffect(() => {
    const handleUnauthorized = () => {
      endSession();
      showToast(extractErrorMessage('Oturum süresi doldu. Lütfen tekrar giriş yapın.'), true);
    };
    window.addEventListener(AUTH_EVENTS.unauthorized, handleUnauthorized);
    return () => window.removeEventListener(AUTH_EVENTS.unauthorized, handleUnauthorized);
  }, [endSession, showToast]);

  return (
    <AuthContext.Provider
      value={{
        user,
        login,
        logout,
      }}
    >
      {/* Hesap değişince ekranlar baştan kurulur; önceki hesabın form taslağı kalmaz. */}
      <QueryClientProvider key={user?.userId} client={queryClient}>
        {children}
      </QueryClientProvider>
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth must be used within AuthProvider');
  return context;
}
