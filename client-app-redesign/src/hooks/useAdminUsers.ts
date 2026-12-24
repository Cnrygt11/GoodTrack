import { useState } from 'react';
import { keepPreviousData, useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { creditsKeys } from './useCredits';
import { api, type AdminUser, type SubscriptionPlanDetail } from '../services/apiClient';
import { useSettings } from '../context/SettingsContext';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { extractErrorMessage } from '../utils/errorUtils';
import useDebouncedValue from './useDebouncedValue';
import useRequestId from './useRequestId';
import useServerPage, { pageCount } from './useServerPage';

const PAGE_SIZE = 20;

const adminUserKeys = {
  all: ['adminUsers'] as const,
  pages: ['adminUsers', 'page'] as const,
  page: (search: string, page: number) => ['adminUsers', 'page', { search, page }] as const,
  stats: ['adminUsers', 'stats'] as const,
};
const GRANT_KEY = ['adminUsers', 'grant'];

export function useAdminUsers() {
  const { t, language } = useSettings();
  const confirm = useConfirm();
  const { showToast } = useToast();
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const searched = useDebouncedValue(search.trim());
  const { page, setPage } = useServerPage(searched);
  const list = useQuery({
    queryKey: adminUserKeys.page(searched, page),
    queryFn: () => api.getAdminUsers(searched, page, PAGE_SIZE),
    placeholderData: keepPreviousData,
  });
  const stats = useQuery({ queryKey: adminUserKeys.stats, queryFn: () => api.getUserStats() });
  const totalPages = pageCount(list.data?.totalCount ?? 0, PAGE_SIZE);
  if (list.data && !list.isPlaceholderData && page > totalPages) setPage(totalPages);

  const plans = useQuery({ queryKey: creditsKeys.plans, queryFn: api.getPlans });
  const onError = (err: Error) => showToast(extractErrorMessage(err), true);
  /** Plan ve kredi yalnız satırı, silme ve yetki verme kullanıcı sayılarını da değiştirir. */
  const refreshRows = () => queryClient.invalidateQueries({ queryKey: adminUserKeys.pages });
  const refreshAll = () => queryClient.invalidateQueries({ queryKey: adminUserKeys.all });
  const deletion = useMutation({
    mutationFn: api.deleteUser,
    onSuccess: () => {
      showToast(t('adminDeleted'));
      return refreshAll();
    },
    onError,
  });
  const assignment = useMutation({
    mutationFn: ({ userId, plan }: { userId: string; plan: string }) =>
      api.assignPlan(userId, plan),
    onSuccess: () => {
      showToast(t('adminSaved'));
      return refreshRows();
    },
    onError,
  });

  const promotion = useMutation({
    mutationFn: (user: AdminUser) => api.promoteToAdmin(user.id),
    onSuccess: (_, user) => {
      showToast(t('promoteSuccess').replace('{user}', user.username));
      return refreshAll();
    },
    onError,
  });

  const { requestIdFor, finishRequest } = useRequestId();
  const [recipient, setRecipient] = useState<AdminUser | null>(null);
  const grant = useMutation({
    mutationKey: GRANT_KEY,
    mutationFn: ({ user, amount }: { user: AdminUser; amount: number }) =>
      api.grantCredits(user.id, amount, requestIdFor(`${user.id}:${amount}`)),
    retry: false,
    onSuccess: (balance, { user, amount }) => {
      setRecipient(null);
      finishRequest();
      showToast(
        t('grantSuccess')
          .replace('{user}', user.username)
          .replace('{amount}', String(amount))
          .replace('{balance}', String(balance)),
      );
      return refreshRows();
    },
  });

  async function deleteUser(user: AdminUser) {
    if (
      await confirm({
        title: t('btnDeleteUser'),
        message: t('userDeleteConfirm').replace('{user}', user.username),
      })
    ) {
      deletion.mutate(user.id);
    }
  }

  async function promoteUser(user: AdminUser) {
    if (
      await confirm({
        title: t('promoteAction'),
        message: t('promoteConfirm').replace('{user}', user.username),
      })
    ) {
      promotion.mutate(user);
    }
  }

  async function assignPlan(user: AdminUser, target: SubscriptionPlanDetail) {
    if (target.plan === user.plan) return;
    const prompt = t('adminAssign')
      .replace('{user}', user.username)
      .replace('{plan}', target.plan)
      .replace('{count}', String(target.credits));
    if (await confirm({ title: t('adminPlan'), message: prompt, isDestructive: false })) {
      assignment.mutate({ userId: user.id, plan: target.plan });
    }
  }

  const failure = list.error ?? stats.error ?? plans.error;
  return {
    users: list.data?.items ?? [],
    stats: stats.data,
    search,
    setSearch,
    page,
    totalPages,
    setPage,
    plans: plans.data ?? [],
    loading: list.isLoading,
    error: failure ? extractErrorMessage(failure, language) : null,
    busy: deletion.isPending || assignment.isPending || grant.isPending || promotion.isPending,
    recipient,
    selectRecipient: (user: AdminUser | null) => {
      grant.reset();
      finishRequest();
      setRecipient(user);
    },
    grantError: grant.isError
      ? { amount: grant.variables.amount, message: extractErrorMessage(grant.error, language) }
      : null,
    grantCredits: (amount: number) => {
      // Çift tıklamanın ikincisi ekran yenilenmeden gelebilir; isPending o an hâlâ false olur.
      if (recipient && queryClient.isMutating({ mutationKey: GRANT_KEY }) === 0) {
        grant.mutate({ user: recipient, amount });
      }
    },
    promoting: promotion.isPending ? promotion.variables.id : null,
    deleting: deletion.isPending ? deletion.variables : null,
    assigning: assignment.isPending ? assignment.variables.userId : null,
    fetchUsers: () => Promise.all([list.refetch(), stats.refetch(), plans.refetch()]),
    deleteUser,
    promoteUser,
    assignPlan,
  };
}
