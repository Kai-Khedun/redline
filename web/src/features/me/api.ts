import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, apiGet, apiPost } from "../../api/client";
import type { CheckInAnswers, ConsentCentre, Me, MintCard, Run, RunSummary } from "../../api/types";
import { useSession } from "../../state/session";

// The athlete app talks to /api/me and /api/checkins with the athlete's sign-in token; the API returns only the
// signed-in athlete's own data, and each write needs the consent that covers it.

function useKeys() {
  const { role, athleteId } = useSession();
  return { me: [role, athleteId, "me"], consent: [role, athleteId, "me-consent"] };
}

export function useMe() {
  const { me } = useKeys();
  return useQuery<Me, ApiError>({ queryKey: me, queryFn: () => apiGet("/api/me"), retry: false });
}

/** The athlete's own card, if they have minted it. */
export function useMyCard() {
  const { role, athleteId } = useSession();
  return useQuery<MintCard, ApiError>({ queryKey: [role, athleteId, "card"], queryFn: () => apiGet("/api/me/card"), retry: false });
}

/** The newest run the athlete kept, whole, ready to replay; null if there is none. */
export function useLatestRun() {
  const { role, athleteId } = useSession();
  return useQuery<Run | null, ApiError>({
    queryKey: [role, athleteId, "runs", "latest"],
    queryFn: async () => {
      const [latest] = await apiGet<RunSummary[]>("/api/me/runs");
      return latest ? apiGet<Run>(`/api/me/runs/${latest.id}`) : null;
    },
    retry: false,
  });
}

/** After a write every other view of this athlete (Player 360) is stale too: drop it all except the static meta. */
function useRefresh() {
  const client = useQueryClient();
  const { me } = useKeys();
  return (fresh: Me) => {
    void client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== "meta" && q.queryKey[2] !== "me" });
    client.setQueryData(me, fresh);
  };
}

export function useCheckIn() {
  const refresh = useRefresh();
  return useMutation<Me, ApiError, CheckInAnswers>({ mutationFn: (body) => apiPost("/api/checkins/wellness", body), onSuccess: refresh });
}

export function useRate() {
  const refresh = useRefresh();
  return useMutation<Me, ApiError, { sessionId: number; rpe: number }>({ mutationFn: (body) => apiPost("/api/checkins/rpe", body), onSuccess: refresh });
}

export function useConsentCentre() {
  const { consent } = useKeys();
  return useQuery<ConsentCentre, ApiError>({ queryKey: consent, queryFn: () => apiGet("/api/me/consent"), retry: false });
}

export function useSetConsent() {
  const client = useQueryClient();
  const { consent } = useKeys();
  return useMutation<ConsentCentre, ApiError, { choices: Record<string, boolean>; guardian: unknown }>({
    mutationFn: (body) => apiPost("/api/me/consent", body),
    onSuccess: (centre) => {
      // Consent changes what every view may show: refetch everything for this role.
      void client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== "meta" });
      client.setQueryData(consent, centre);
    },
  });
}
