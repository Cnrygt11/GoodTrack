import React, { createContext, useState, useContext, useCallback, useEffect } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, User } from '../services/apiClient';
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

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const { showToast } = useToast();
  const queryClient = useQueryClient();
  const [user, setUser] = useState<User | null>(readSession);

  // Önbellek kullanıcıya özeldir; kullanıcı değişince önceki hesabın verisi ekranda kalmamalı.
  const switchUser = useCallback(
    (next: User | null) => {
      void queryClient.cancelQueries();
      queryClient.clear();
      setUser(next);
    },
    [queryClient],
  );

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
    <AuthContext.Provider value={{
      user,
      login,
      logout
    }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth must be used within AuthProvider');
  return context;
}

