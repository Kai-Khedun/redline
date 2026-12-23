import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, apiGet, apiPost } from "../../api/client";
import type { AuthOptions } from "../../api/types";
import { useGo } from "../../app/transition";
import { useSession, type AuthSession } from "../../state/session";

/**
 * What the sign-in page can offer (demo sign-in on a local demo stack, the password rule). The layout waits for it, and
 * so do parts inside the layout: retryOnMount is off so that, after a failure, showing those parts doesn't ask again,
 * which would hide the layout to wait, fail, show them, and go round for ever.
 */
export const useAuthOptions = () =>
  useQuery<AuthOptions, ApiError>({ queryKey: ["auth-options"], queryFn: () => apiGet("/api/auth/options"), staleTime: Infinity, retry: false, retryOnMount: false });

/**
 * Stores a new sign-in, drops everything cached for the previous user (so nothing one role could see leaks to the
 * next), and opens the right home page: the athlete app for athletes, Today for staff. `dot` is a player whose dot travels there.
 */
export function useStartSession() {
  const signIn = useSession((s) => s.signIn);
  const client = useQueryClient();
  const go = useGo();
  return (session: AuthSession, to?: string, dot?: number) => {
    const before = () => {
      signIn(session);
      client.removeQueries({ predicate: (q) => q.queryKey[0] !== "meta" && q.queryKey[0] !== "auth-options" });
    };
    void go(to ?? (session.role === "Athlete" ? "/me" : "/"), { replace: true, before, ...(dot === undefined ? {} : { dot }) });
  };
}

export function useLogin(to?: string) {
  const start = useStartSession();
  return useMutation<AuthSession, ApiError, { email: string; password: string }>({
    mutationFn: (body) => apiPost("/api/auth/login", body),
    onSuccess: (session) => start(session, session.role === "Athlete" ? undefined : to),
  });
}

/** One-click demo sign-in as a role (the presenter's role switcher). Staff go back to <to> if given. */
export function useDemoLogin(to?: string) {
  const start = useStartSession();
  return useMutation<AuthSession, ApiError, { role: string; athleteId?: number | null; dot?: number | undefined }>({
    mutationFn: ({ role, athleteId }) => apiPost("/api/auth/demo", { role, athleteId }),
    onSuccess: (session, { dot }) => start(session, session.role === "Athlete" ? undefined : to, dot),
  });
}

export function useSignOut() {
  const signOut = useSession((s) => s.signOut);
  const client = useQueryClient();
  return () => {
    signOut();
    client.removeQueries({ predicate: (q) => q.queryKey[0] !== "meta" && q.queryKey[0] !== "auth-options" });
  };
}
