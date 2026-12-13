import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, apiGet, apiPost } from "../../api/client";
import type { CheckInAnswers, ConsentCentre, Me } from "../../api/types";
import { useSession } from "../../state/session";

// The athlete app talks to /api/me and /api/checkins with the Athlete role's headers; the API returns only the
// signed-in athlete's own data, and each write needs the consent that covers it.

function useKeys() {
  const { role, athleteId } = useSession();
  return { role, athleteId, me: [role, athleteId, "me"], consent: [role, athleteId, "me-consent"] };
}

export function useMe() {
  const { role, athleteId, me } = useKeys();
  return useQuery<Me, ApiError>({ queryKey: me, queryFn: () => apiGet("/api/me", role, athleteId), retry: false });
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
  const { role, athleteId } = useKeys();
  const refresh = useRefresh();
  return useMutation<Me, ApiError, CheckInAnswers>({ mutationFn: (body) => apiPost("/api/checkins/wellness", body, role, athleteId), onSuccess: refresh });
}

export function useRate() {
  const { role, athleteId } = useKeys();
  const refresh = useRefresh();
  return useMutation<Me, ApiError, { sessionId: number; rpe: number }>({ mutationFn: (body) => apiPost("/api/checkins/rpe", body, role, athleteId), onSuccess: refresh });
}

export function useConsentCentre() {
  const { role, athleteId, consent } = useKeys();
  return useQuery<ConsentCentre, ApiError>({ queryKey: consent, queryFn: () => apiGet("/api/me/consent", role, athleteId), retry: false });
}

export function useSetConsent() {
  const client = useQueryClient();
  const { role, athleteId, consent } = useKeys();
  return useMutation<ConsentCentre, ApiError, { choices: Record<string, boolean>; guardian: unknown }>({
    mutationFn: (body) => apiPost("/api/me/consent", body, role, athleteId),
    onSuccess: (centre) => {
      // Consent changes what every view may show: refetch everything for this role.
      void client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== "meta" });
      client.setQueryData(consent, centre);
    },
  });
}
