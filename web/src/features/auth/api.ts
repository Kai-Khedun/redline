import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "react-router";
import { ApiError, apiGet, apiPost } from "../../api/client";
import type { AuthOptions } from "../../api/types";
import { useSession, type AuthSession } from "../../state/session";

/** What the sign-in page can offer (demo sign-in on a local demo stack, the password rule). */
export const useAuthOptions = () =>
  useQuery<AuthOptions, ApiError>({ queryKey: ["auth-options"], queryFn: () => apiGet("/api/auth/options"), staleTime: Infinity, retry: false });

/**
 * Stores a new sign-in, drops everything cached for the previous user (so nothing one role could see leaks to the
 * next), and opens the right home page: the athlete app for athletes, the Command Centre for staff.
 */
export function useStartSession() {
  const signIn = useSession((s) => s.signIn);
  const client = useQueryClient();
  const navigate = useNavigate();
  return (session: AuthSession, to?: string) => {
    signIn(session);
    client.removeQueries({ predicate: (q) => q.queryKey[0] !== "meta" && q.queryKey[0] !== "auth-options" });
    navigate(to ?? (session.role === "Athlete" ? "/me" : "/"), { replace: true });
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
  return useMutation<AuthSession, ApiError, { role: string; athleteId?: number | null }>({
    mutationFn: (body) => apiPost("/api/auth/demo", body),
    onSuccess: (session) => start(session, session.role === "Athlete" ? undefined : to),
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
