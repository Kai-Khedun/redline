import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, apiGet, apiPatch, apiPost, apiPut } from "../../api/client";
import type { RtpBoard } from "../../api/types";
import { useSession } from "../../state/session";

/** The return-to-play board and what can be done on it: move a case, sign one off, change a target. */
export function useBoard() {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const key = [role, athleteId, "/api/rtp"];
  const board = useQuery<RtpBoard, ApiError>({ queryKey: key, queryFn: () => apiGet("/api/rtp"), retry: false });
  // A move changes availability everywhere (Command Centre, planner): refresh everything for this role.
  const onSuccess = (fresh: RtpBoard) => {
    void client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== "meta" && q.queryKey[2] !== "/api/rtp" });
    client.setQueryData(key, fresh);
  };
  const move = useMutation<RtpBoard, ApiError, { caseId: number; stage: string }>({
    mutationFn: ({ caseId, stage }) => apiPatch(`/api/rtp/${caseId}/stage`, { stage }), onSuccess,
  });
  const signOff = useMutation<RtpBoard, ApiError, { caseId: number; playerView: string; note: string }>({
    mutationFn: ({ caseId, playerView, note }) => apiPost(`/api/rtp/${caseId}/sign-off`, { playerView, note }), onSuccess,
  });
  const setTarget = useMutation<RtpBoard, ApiError, { caseId: number; criterionId: number; targetPct: number }>({
    mutationFn: ({ caseId, criterionId, targetPct }) => apiPut(`/api/rtp/${caseId}/criteria/${criterionId}`, { targetPct }), onSuccess,
  });
  return { board, move, signOff, setTarget };
}

export type Actions = ReturnType<typeof useBoard>;
