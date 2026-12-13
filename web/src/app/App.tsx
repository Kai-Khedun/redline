import { Navigate, Route, Routes } from "react-router";
import { CommandCentre } from "../features/squad/CommandCentre";
import { Player360 } from "../features/player/Player360";
import { ComingSoon } from "../features/placeholders/ComingSoon";
import { useSession } from "../state/session";
import { Layout } from "./Layout";

export function App() {
  const { role, athleteId } = useSession();
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={role === "Athlete" && athleteId ? <Navigate to={`/players/${athleteId}`} replace /> : <CommandCentre />} />
        <Route path="players/:id" element={<Player360 />} />
        <Route path="pulse" element={<ComingSoon title="The Pulse" phase={4} />} />
        <Route path="planner" element={<ComingSoon title="What-If Planner" phase={5} />} />
        <Route path="rtp" element={<ComingSoon title="Return to play" phase={5} />} />
        <Route path="data-trust" element={<ComingSoon title="Data trust" phase={5} />} />
        <Route path="setup" element={<ComingSoon title="Onboarding" phase={5} />} />
        <Route path="*" element={<ComingSoon title="Not found" phase={3} />} />
      </Route>
    </Routes>
  );
}
