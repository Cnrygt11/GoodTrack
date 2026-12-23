import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api, SubscriptionPlanDetail } from '../services/apiClient';
import { ROLES } from '../utils/constants';
import { combineDataStates, toDataState } from '../utils/dataState';

export const creditsKeys = {
  credits: ['credits'] as const,
  plans: ['credits', 'plans'] as const,
  packages: ['credits', 'packages'] as const,
  history: ['credits', 'history'] as const,
};

/** Kredi, planın aylık kredisinin bu oranına inince "azaldı" sayılır (Free 1, Pro 15, Enterprise 50). */
const LOW_CREDIT_RATIO = 0.1;

const NO_PLANS: SubscriptionPlanDetail[] = [];

/** Satıcının kredi bakiyesi ve planı. */
export default function useCredits() {
  const { user } = useAuth();
  const enabled = user?.role === ROLES.SELLER;
  const creditsQuery = useQuery({
    queryKey: creditsKeys.credits,
    queryFn: () => api.getCredits(),
    enabled,
  });
  const plansQuery = useQuery({
    queryKey: creditsKeys.plans,
    queryFn: () => api.getPlans(),
    enabled,
    staleTime: Infinity, // Plan listesi yalnız yeni sürümle değişir.
  });

  const credits = creditsQuery.data;
  const plans = plansQuery.data ?? NO_PLANS;
  const balance = credits?.credits ?? 0;
  const plan = credits?.plan ?? 'Free';
  const monthlyCredits =
    plans.find((p) => p.plan.toLowerCase() === plan.toLowerCase())?.credits ?? 0;
  /** Bakiye sunucudan gelmeden 0 değerine göre uyarı veya kilit gösterilmez. */
  const isLoaded = credits !== undefined;

  return {
    isLoaded,
    state: combineDataStates(toDataState(creditsQuery), toDataState(plansQuery)),
    balance,
    isLow: isLoaded && balance <= Math.ceil(monthlyCredits * LOW_CREDIT_RATIO),
    /** Bakiyenin yenilemede silinmeyen kısmı (satın alınan ve yöneticinin eklediği). */
    purchasedCredits: credits?.purchasedCredits ?? 0,
    plan,
    isPaidPlan: plan.toLowerCase() !== 'free',
    renewsAt: credits?.renewsAt ?? '',
    /** Plan iptal edildi: renewsAt tarihine kadar sürer, sonra Free olur. */
    cancelAtPeriodEnd: credits?.cancelAtPeriodEnd ?? false,
    plans,
  };
}
