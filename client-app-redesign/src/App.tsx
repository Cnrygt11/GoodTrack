import { useLayoutEffect } from 'react';
import { BrowserRouter, useLocation, useNavigationType } from 'react-router-dom';
import { SettingsProvider } from './context/SettingsContext';
import { ConfirmProvider } from './context/ConfirmContext';
import { ToastProvider } from './context/ToastContext';
import { AuthProvider, useAuth } from './context/AuthContext';
import Layout from './components/Layout';
import AppRoutes from './routes/AppRoutes';
import Toast from './components/ui/Toast';
import { ErrorBoundary } from './components/common/ErrorBoundary';
import ServerWakeNotice from './components/common/ServerWakeNotice';
import useLiveUpdates from './hooks/useLiveUpdates';

function AppContent() {
  const { user } = useAuth();
  const location = useLocation();
  const navigation = useNavigationType();
  useLiveUpdates(user?.userId);

  useLayoutEffect(() => {
    if (!user && navigation === 'PUSH' && !location.hash) {
      window.scrollTo({ top: 0, behavior: 'instant' });
    }
  }, [location, navigation, user]);

  return (
    <>
      {user ? (
        <Layout>
          <AppRoutes />
        </Layout>
      ) : (
        <AppRoutes />
      )}
      <Toast />
      <ServerWakeNotice />
    </>
  );
}

export default function App() {
  return (
    <ErrorBoundary>
      <BrowserRouter>
        <SettingsProvider>
          <ConfirmProvider>
            <ToastProvider>
              <AuthProvider>
                <AppContent />
              </AuthProvider>
            </ToastProvider>
          </ConfirmProvider>
        </SettingsProvider>
      </BrowserRouter>
    </ErrorBoundary>
  );
}
