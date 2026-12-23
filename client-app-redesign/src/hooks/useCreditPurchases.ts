import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api, CreditPackage, UserCredit } from '../services/apiClient';
import type { TranslationKey } from '../services/translations';
import { toDataState } from '../utils/dataState';
import { creditsKeys } from './useCredits';
import useRequest from './useRequest';

const CHANGE_KEY = 'change';
const NO_PACKAGES: CreditPackage[] = [];

/** Kredi sayfasındaki işlemler: paket alma, plan yükseltme, planı iptal etme ve sürdürme. */
export default function useCreditPurchases() {
  const queryClient = useQueryClient();
  const { showToast } = useToast();
  const { t } = useSettings();
  const { request, busyKeys } = useRequest();
  const packagesQuery = useQuery({
    queryKey: creditsKeys.packages,
    queryFn: () => api.getCreditPackages(),
    staleTime: Infinity,
  });

  const change = (successText: TranslationKey, job: () => Promise<UserCredit>) =>
    request(CHANGE_KEY, async () => {
      queryClient.setQueryData(creditsKeys.credits, await job()); // Yanıt güncel bakiyedir.
      void queryClient.invalidateQueries({ queryKey: creditsKeys.history });
      showToast(t(successText));
    });

  return {
    packages: packagesQuery.data ?? NO_PACKAGES,
    state: toDataState(packagesQuery),
    isBusy: busyKeys.has(CHANGE_KEY),
    upgradePlan: (plan: string) => change('upgradeSuccess', () => api.upgradePlan(plan)),
    buyPackage: (id: string) => change('topUpSuccess', () => api.topUpCredits(id)),
    cancelPlan: () => change('planCancelSuccess', () => api.setPlanCancellation(true)),
    resumePlan: () => change('planResumeSuccess', () => api.setPlanCancellation(false)),
  };
}
