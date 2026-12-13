import { Suspense, lazy } from "react";
import { Navigate, Route, Routes } from "react-router";
import { CommandCentre } from "../features/squad/CommandCentre";
import { Player360 } from "../features/player/Player360";
import { ComingSoon } from "../features/placeholders/ComingSoon";
import { Loading } from "../ui/Panel";
import { useSession } from "../state/session";
import { Layout } from "./Layout";

// The Pulse pulls in three.js and SignalR: load it only when someone opens it.
const PulseLanding = lazy(() => import("../features/pulse/PulsePage").then((m) => ({ default: m.PulseLanding })));
const PulsePage = lazy(() => import("../features/pulse/PulsePage"));
const PlannerPage = lazy(() => import("../features/planner/PlannerPage"));

export function App() {
  const { role, athleteId } = useSession();
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={role === "Athlete" && athleteId ? <Navigate to={`/players/${athleteId}`} replace /> : <CommandCentre />} />
        <Route path="players/:id" element={<Player360 />} />
        <Route path="pulse" element={<Suspense fallback={<Loading />}><PulseLanding /></Suspense>} />
        <Route path="pulse/:sessionId" element={<Suspense fallback={<Loading />}><PulsePage /></Suspense>} />
        <Route path="planner" element={<Suspense fallback={<Loading />}><PlannerPage /></Suspense>} />
        <Route path="rtp" element={<ComingSoon title="Return to play" phase={5} />} />
        <Route path="data-trust" element={<ComingSoon title="Data trust" phase={5} />} />
        <Route path="setup" element={<ComingSoon title="Onboarding" phase={5} />} />
        <Route path="*" element={<ComingSoon title="Not found" phase={3} />} />
      </Route>
    </Routes>
  );
}
