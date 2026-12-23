import { create } from "zustand";
import { persist } from "zustand/middleware";

export type Role = "HeadOfPerformance" | "Coach" | "Physio" | "Athlete";

/** What the API returns on sign-in (POST /api/auth/login, /api/auth/demo, /api/onboarding/{token}/account). */
export interface AuthSession {
  accessToken: string;
  expiresUtc: string;
  role: string;
  athleteId?: number | null;
  displayName: string;
  isDemo: boolean;
}

interface SessionState {
  /** The signed JWT, sent as "Authorization: Bearer …". Null when signed out. */
  token: string | null;
  expiresUtc: string | null;
  /** The role and athlete id inside the token: the web app uses them to pick pages; the API enforces them. */
  role: Role;
  athleteId: number | null;
  displayName: string;
  isDemo: boolean;
  signIn: (session: AuthSession) => void;
  signOut: () => void;
  /** The server no longer accepts the token. Remembers whether it was a demo sign-in, so the app knows where to go next. */
  expire: () => void;
}

const SIGNED_OUT = { token: null, expiresUtc: null, role: "HeadOfPerformance" as Role, athleteId: null, displayName: "", isDemo: false };

/**
 * Who is signed in. Kept in localStorage so a reload or a new tab stays signed in until the token expires (8 hours).
 * The API checks the token on every request; this store only decides which pages to show.
 */
export const useSession = create<SessionState>()(
  persist(
    (set) => ({
      ...SIGNED_OUT,
      signIn: (s) =>
        set({
          token: s.accessToken,
          expiresUtc: s.expiresUtc,
          role: s.role as Role,
          athleteId: s.role === "Athlete" ? (s.athleteId ?? null) : null,
          displayName: s.displayName,
          isDemo: s.isDemo,
        }),
      signOut: () => set(SIGNED_OUT),
      expire: () => set({ token: null, expiresUtc: null }),
    }),
    { name: "redline.session", version: 2, migrate: () => SIGNED_OUT }, // v1 held a demo role without a token
  ),
);

/** True when there is a token that has not expired yet. */
export function isSignedIn(state: { token: string | null; expiresUtc: string | null }, now = Date.now()): boolean {
  return state.token !== null && state.expiresUtc !== null && Date.parse(state.expiresUtc) > now;
}
