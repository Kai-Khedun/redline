import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { request } from "../online/online";
import { useSession } from "../state/session";
import { ApiError, apiGet, apiPost } from "./client";
import type {
  AthleteSummary, CmjView, GrowthView, HrvView, LoadView, MedicalView, Meta, MetricInfo, PulseHeatmap, PulseManifest, PulseReplay,
  PlannerRequest, PlannerResponse, PlannerSetup, PulseSummary, SquadOverview, UsualLines, WellnessView,
} from "./types";

/** Every query is keyed by role, so switching role refetches and nothing cached for one role leaks to another. */
function useApi<T>(path: string, enabled = true) {
  const { role, athleteId } = useSession();
  return useQuery<T, ApiError>({
    queryKey: [role, athleteId, path],
    queryFn: () => apiGet<T>(path),
    enabled,
    retry: (count, error) => error.status >= 500 && count < 2,
    staleTime: 60_000,
  });
}

export function useMeta() {
  return useQuery<Meta, ApiError>({
    queryKey: ["meta"],
    queryFn: async () => {
      const response = await request("/api/meta");
      if (!response.ok) throw new ApiError(response.status, response.statusText);
      return (await response.json()) as Meta;
    },
    staleTime: Infinity,
    retryOnMount: false, // the layout waits for this one too: see useAuthOptions
  });
}

/** The formula catalog for the ⓘ drawers, fetched the first time a drawer opens (it needs a sign-in). */
export const useMetrics = (enabled: boolean) => useApi<MetricInfo[]>("/api/metrics", enabled);
export const useOverview = (enabled = true) => useApi<SquadOverview>("/api/squad/overview", enabled);
export const useSummary = (id: number) => useApi<AthleteSummary>(`/api/athletes/${id}/summary`);
export const useLines = (id: number) => useApi<UsualLines>(`/api/athletes/${id}/lines`);
export const useLoad = (id: number) => useApi<LoadView>(`/api/athletes/${id}/load`);
export const useWellness = (id: number, enabled: boolean) => useApi<WellnessView>(`/api/athletes/${id}/wellness`, enabled);
export const useHrv = (id: number, enabled: boolean) => useApi<HrvView>(`/api/athletes/${id}/hrv`, enabled);
export const useCmj = (id: number) => useApi<CmjView>(`/api/athletes/${id}/cmj`);
export const useMedical = (id: number, enabled: boolean) => useApi<MedicalView>(`/api/athletes/${id}/medical`, enabled);
export const useGrowth = (id: number, enabled: boolean) => useApi<GrowthView>(`/api/athletes/${id}/growth`, enabled);

export const usePulseReplays = () => useApi<PulseReplay[]>("/api/pulse");
export const usePulseManifest = (sessionId: number) => useApi<PulseManifest>(`/api/pulse/${sessionId}`);
export const usePulseSummary = (sessionId: number, enabled: boolean) => useApi<PulseSummary>(`/api/pulse/${sessionId}/summary`, enabled);
export const usePulseHeatmap = (sessionId: number, objectId: number | null) =>
  useApi<PulseHeatmap>(`/api/pulse/${sessionId}/heatmap/${objectId ?? 0}`, objectId !== null);

export const usePlannerSetup = () => useApi<PlannerSetup>("/api/planner");

/** Projections for a plan (POST, but cached by plan like a read: the same plan gives the same answer). */
export function usePlannerProjection(request: PlannerRequest | null) {
  const { role, athleteId } = useSession();
  return useQuery<PlannerResponse, ApiError>({
    queryKey: [role, athleteId, "planner-project", JSON.stringify(request)],
    queryFn: () => apiPost<PlannerResponse>("/api/planner/project", request),
    enabled: request !== null,
    placeholderData: keepPreviousData,
    retry: false,
    staleTime: Infinity,
  });
}
