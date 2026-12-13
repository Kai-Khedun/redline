import { create } from "zustand";
import { persist } from "zustand/middleware";

export type Role = "HeadOfPerformance" | "Coach" | "Physio" | "Athlete";

interface SessionState {
  role: Role;
  athleteId: number | null;
  setRole: (role: Role, athleteId?: number | null) => void;
}

/** The demo role switcher's state. The API enforces every permission; this only decides which headers to send. */
export const useSession = create<SessionState>()(
  persist(
    (set) => ({
      role: "HeadOfPerformance",
      athleteId: null,
      setRole: (role, athleteId = null) => set({ role, athleteId: role === "Athlete" ? athleteId : null }),
    }),
    { name: "redline.session" },
  ),
);
