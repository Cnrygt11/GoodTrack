import { useLocation, useNavigate } from 'react-router-dom';
import { ROUTES } from '../constants/routes';
import { useAuth } from '../context/AuthContext';
import { ROLES } from '../utils/constants';

/** Önceki sayfaya, sayfa adresle doğrudan açıldıysa sipariş listesine döner. */
export default function useGoBack() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const isFirstPage = useLocation().key === 'default';

  return () => {
    if (isFirstPage) navigate(user?.role === ROLES.MFR ? ROUTES.mfrOrders : ROUTES.sellerOrders);
    else navigate(-1);
  };
}
