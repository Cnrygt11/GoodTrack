import { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { creditsKeys } from './useCredits';
import { api, type AdminUser, type SubscriptionPlanDetail } from '../services/apiClient';
import { useSettings } from '../context/SettingsContext';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { extractErrorMessage } from '../utils/errorUtils';
import useRequestId from './useRequestId';

const GRANT_KEY = ['adminUsers', 'grant'];

export function useAdminUsers() {
  const { t, language } = useSettings();
  const confirm = useConfirm();
  const { showToast } = useToast();
  const queryClient = useQueryClient();

  const {
    data: users = [],
    isLoading,
    error,
    refetch,
  } = useQuery({
    queryKey: ['adminUsers'],
    queryFn: api.getAdminUsers,
    select: (data) =>
      [...data].sort((a, b) => {
        if (a.createdAt && b.createdAt) {
          return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
        }
        return a.username.localeCompare(b.username);
      }),
  });

  const plans = useQuery({ queryKey: creditsKeys.plans, queryFn: api.getPlans });
  const onError = (err: Error) => showToast(extractErrorMessage(err), true);
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['adminUsers'] });
  const deletion = useMutation({
    mutationFn: api.deleteUser,
    onSuccess: () => {
      showToast(t('adminDeleted'));
      return refresh();
    },
    onError,
  });
  const assignment = useMutation({
    mutationFn: ({ userId, plan }: { userId: string; plan: string }) =>
      api.assignPlan(userId, plan),
    onSuccess: () => {
      showToast(t('adminSaved'));
      return refresh();
    },
    onError,
  });

  const promotion = useMutation({
    mutationFn: (user: AdminUser) => api.promoteToAdmin(user.id),
    onSuccess: (_, user) => {
      showToast(t('promoteSuccess').replace('{user}', user.username));
      return refresh();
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
      return refresh();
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

  const failure = error ?? plans.error;
  return {
    users,
    plans: plans.data ?? [],
    loading: isLoading,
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
    fetchUsers: () => Promise.all([refetch(), plans.refetch()]),
    deleteUser,
    promoteUser,
    assignPlan,
  };
}
