import { useCallback } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useSettings } from '../context/SettingsContext';
import { extractErrorMessage } from '../utils/errorUtils';
import { api, CreditPackage, SubscriptionPlanDetail } from '../services/apiClient';

/**
 * React Query anahtarları — kredi/plan verisini geçersiz kılmak (invalidate) için paylaşılır.
 */
export const creditsKeys = {
  credits: ['credits'] as const,
  plans: ['credits', 'plans'] as const,
  packages: ['credits', 'packages'] as const,
  history: ['credits', 'history'] as const,
};

/** Kredi, planın aylık kredisinin bu oranına inince "azaldı" sayılır (Free 1, Pro 15, Enterprise 50). */
const LOW_CREDIT_RATIO = 0.1;

/**
 * Return type interface for the useCredits custom hook.
 */
export interface UseCreditsReturn {
  /** The current user's remaining credits */
  balance: number;
  /** Bakiyenin yenilemede silinmeyen kısmı (satın alınan ve yöneticinin eklediği) */
  purchasedCredits: number;
  /** Bakiye sunucudan geldi mi; gelmeden 0 değerine göre uyarı gösterilmez */
  isLoaded: boolean;
  /** Bakiye planın aylık kredisine göre azaldı mı */
  isLow: boolean;
  /** The current subscription plan name */
  plan: string;
  /** Renewal date of the current plan cycle */
  renewsAt: string;
  /** Plan iptal edildi mi: renewsAt tarihine kadar sürer, sonra Free olur */
  cancelAtPeriodEnd: boolean;
  /** List of all available subscription plans and details */
  planDetails: SubscriptionPlanDetail[];
  /** Satın alınabilir tek seferlik kredi paketleri */
  packages: CreditPackage[];
  /** Loading state flag */
  isLoading: boolean;
  /** Action state flag for upgrading process */
  isUpgrading: boolean;
  /** Kredi paketi satın alma işlemi sürüyor mu */
  isToppingUp: boolean;
  /** İptal veya iptalden vazgeçme işlemi sürüyor mu */
  isChangingCancellation: boolean;
  /** Planı dönem sonunda iptal eder (true) veya iptali geri alır (false) */
  setPlanCancellation: (cancel: boolean) => Promise<void>;
  /** Upgrades the user's plan to the target plan */
  upgradePlan: (planName: string) => Promise<boolean>;
  /** Kredi paketi satın alır; başarıda bakiye cache'i güncellenir */
  topUp: (packageId: string) => Promise<boolean>;
  /** Refetches the user's credit status from backend */
  fetchCredits: () => Promise<void>;
}

/**
 * Abonelik/kredi durumunu React Query ile yöneten hook. Sunucu durumu artık
 * DataContext yerine React Query cache'inde tutulur (yalnız seller rolü için çekilir).
 */
export default function useCredits(): UseCreditsReturn {
  const { user } = useAuth();
  const { showToast } = useToast();
  const { t } = useSettings();
  const queryClient = useQueryClient();

  const isSeller = user?.role === 'seller';

  const creditsQuery = useQuery({
    queryKey: creditsKeys.credits,
    queryFn: () => api.getCredits(),
    enabled: isSeller,
  });

  const plansQuery = useQuery({
    queryKey: creditsKeys.plans,
    queryFn: () => api.getPlans(),
    enabled: isSeller,
  });

  const packagesQuery = useQuery({
    queryKey: creditsKeys.packages,
    queryFn: () => api.getCreditPackages(),
    enabled: isSeller,
  });

  const upgradeMutation = useMutation({
    mutationFn: (planName: string) => api.upgradePlan(planName),
    onSuccess: (res) => {
      // Yanıt güncel UserCredit kaydının kendisidir; cache'i doğrudan tazele.
      queryClient.setQueryData(creditsKeys.credits, res);
      queryClient.invalidateQueries({ queryKey: creditsKeys.history });
    },
  });

  const topUpMutation = useMutation({
    mutationFn: (packageId: string) => api.topUpCredits(packageId),
    onSuccess: (res) => {
      queryClient.setQueryData(creditsKeys.credits, res);
      queryClient.invalidateQueries({ queryKey: creditsKeys.history });
    },
  });

  const cancellationMutation = useMutation({
    mutationFn: (cancel: boolean) => api.setPlanCancellation(cancel),
    onSuccess: (res) => {
      queryClient.setQueryData(creditsKeys.credits, res);
    },
  });

  const setPlanCancellation = useCallback(
    async (cancel: boolean): Promise<void> => {
      try {
        await cancellationMutation.mutateAsync(cancel);
        showToast(t(cancel ? 'planCancelSuccess' : 'planResumeSuccess'));
      } catch (err: unknown) {
        showToast(extractErrorMessage(err), true);
      }
    },
    [cancellationMutation, showToast, t],
  );

  const upgradePlan = useCallback(
    async (planName: string): Promise<boolean> => {
      try {
        await upgradeMutation.mutateAsync(planName);
        showToast(t('upgradeSuccess'));
        return true;
      } catch (err: unknown) {
        showToast(extractErrorMessage(err), true);
        return false;
      }
    },
    [upgradeMutation, showToast, t],
  );

  const topUp = useCallback(
    async (packageId: string): Promise<boolean> => {
      try {
        await topUpMutation.mutateAsync(packageId);
        showToast(t('topUpSuccess'));
        return true;
      } catch (err: unknown) {
        showToast(extractErrorMessage(err), true);
        return false;
      }
    },
    [topUpMutation, showToast, t],
  );

  const fetchCredits = useCallback(async () => {
    await queryClient.invalidateQueries({ queryKey: creditsKeys.credits });
  }, [queryClient]);

  const balance = creditsQuery.data?.credits ?? 0;
  const plan = creditsQuery.data?.plan ?? 'Free';
  const monthlyCredits =
    plansQuery.data?.find((p) => p.plan.toLowerCase() === plan.toLowerCase())?.credits ?? 0;

  return {
    balance,
    purchasedCredits: creditsQuery.data?.purchasedCredits ?? 0,
    isLoaded: creditsQuery.data !== undefined,
    isLow: creditsQuery.data !== undefined && balance <= Math.ceil(monthlyCredits * LOW_CREDIT_RATIO),
    plan,
    renewsAt: creditsQuery.data?.renewsAt ?? '',
    cancelAtPeriodEnd: creditsQuery.data?.cancelAtPeriodEnd ?? false,
    planDetails: plansQuery.data ?? [],
    packages: packagesQuery.data ?? [],
    isLoading: creditsQuery.isLoading,
    isUpgrading: upgradeMutation.isPending,
    isToppingUp: topUpMutation.isPending,
    isChangingCancellation: cancellationMutation.isPending,
    setPlanCancellation,
    upgradePlan,
    topUp,
    fetchCredits,
  };
}
