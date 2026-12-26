import { useQueryClient } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { apiGet } from "../../api/client";
import { Go } from "../../app/transition";
import { useSession } from "../../state/session";

/** A link to a player. The page's code and data load on hover, so the player's dot can travel straight to it. */
export function PlayerLink({ id, className, children }: { id: number; className?: string; children: ReactNode }) {
  const client = useQueryClient();
  const { role, athleteId } = useSession();
  const prepare = () => Promise.all([
    import("./Player360"),
    ...["summary", "lines"].map((part) => {
      const path = `/api/athletes/${id}/${part}`;
      return client.prefetchQuery({ queryKey: [role, athleteId, path], queryFn: () => apiGet(path), staleTime: 60_000 });
    }),
  ]);
  return <Go to={`/players/${id}`} options={{ dot: id, prepare }} onHover={() => void prepare()} {...(className ? { className } : {})}>{children}</Go>;
}
