import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../api/client";
import { request } from "../../online/online";
import type { GuardianView, MintCard, Onboarding } from "../../api/types";

// The athlete's and guardian's links carry their own token: no sign-in is needed (or sent).

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await request(path, init);
  if (!response.ok) {
    let detail = response.statusText;
    try {
      const body = (await response.json()) as { detail?: string; title?: string };
      detail = body.detail ?? body.title ?? detail;
    } catch {
      // not JSON
    }
    throw new ApiError(response.status, detail);
  }
  return (await response.json()) as T;
}

const post = <T>(path: string, body?: unknown) =>
  call<T>(path, { method: "POST", headers: { "Content-Type": "application/json" }, body: body === undefined ? undefined : JSON.stringify(body) });

export const useOnboarding = (token: string) =>
  useQuery<Onboarding, ApiError>({ queryKey: ["join", token], queryFn: () => call(`/api/onboarding/${token}`), retry: false });

/** Posts one onboarding step and puts the returned state straight into the cache. */
export function useStep(token: string, step: string) {
  const client = useQueryClient();
  return useMutation<Onboarding, ApiError, unknown>({
    mutationFn: (body) => post<Onboarding>(`/api/onboarding/${token}/${step}`, body ?? {}),
    onSuccess: (state) => client.setQueryData(["join", token], state),
  });
}

export const useCard = (token: string, enabled: boolean) =>
  useQuery<MintCard, ApiError>({ queryKey: ["join-card", token], queryFn: () => call(`/api/onboarding/${token}/card`), enabled, retry: false });

export function useMint(token: string) {
  const client = useQueryClient();
  return useMutation<MintCard, ApiError, void>({
    mutationFn: () => post<MintCard>(`/api/onboarding/${token}/card`),
    onSuccess: (card) => {
      client.setQueryData(["join-card", token], card);
      void client.invalidateQueries({ queryKey: ["join", token] });
    },
  });
}

export const useGuardian = (token: string) =>
  useQuery<GuardianView, ApiError>({ queryKey: ["guardian", token], queryFn: () => call(`/api/guardian/${token}`), retry: false });

export function useGuardianDecision(token: string) {
  const client = useQueryClient();
  return useMutation<GuardianView, ApiError, Record<string, boolean>>({
    mutationFn: (decisions) => post<GuardianView>(`/api/guardian/${token}/consent`, { decisions }),
    onSuccess: (view) => client.setQueryData(["guardian", token, "done"], view),
  });
}
