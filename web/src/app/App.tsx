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
const SetupPage = lazy(() => import("../features/onboarding/SetupPage"));
const JoinPage = lazy(() => import("../features/onboarding/JoinPage"));
const GuardianPage = lazy(() => import("../features/onboarding/GuardianPage"));
const MePage = lazy(() => import("../features/me/MePage"));
const RtpPage = lazy(() => import("../features/rtp/RtpPage"));
const DataTrustPage = lazy(() => import("../features/trust/DataTrustPage"));
const PrivacyPage = lazy(() => import("../features/me/PrivacyPage"));

export function App() {
  const { role, athleteId } = useSession();
  return (
    <Routes>
      {/* Magic links open full-screen on a phone, outside the staff layout. */}
      <Route path="join/:token" element={<Suspense fallback={<Loading />}><JoinPage /></Suspense>} />
      <Route path="guardian/:token" element={<Suspense fallback={<Loading />}><GuardianPage /></Suspense>} />
      <Route element={<Layout />}>
        <Route index element={role === "Athlete" && athleteId ? <Navigate to="/me" replace /> : <CommandCentre />} />
        <Route path="me" element={<Suspense fallback={<Loading />}><MePage /></Suspense>} />
        <Route path="me/privacy" element={<Suspense fallback={<Loading />}><PrivacyPage /></Suspense>} />
        <Route path="players/:id" element={<Player360 />} />
        <Route path="pulse" element={<Suspense fallback={<Loading />}><PulseLanding /></Suspense>} />
        <Route path="pulse/:sessionId" element={<Suspense fallback={<Loading />}><PulsePage /></Suspense>} />
        <Route path="planner" element={<Suspense fallback={<Loading />}><PlannerPage /></Suspense>} />
        <Route path="rtp" element={<Suspense fallback={<Loading />}><RtpPage /></Suspense>} />
        <Route path="data-trust" element={<Suspense fallback={<Loading />}><DataTrustPage /></Suspense>} />
        <Route path="setup" element={<Suspense fallback={<Loading />}><SetupPage /></Suspense>} />
        <Route path="*" element={<ComingSoon title="Not found" phase={3} />} />
      </Route>
    </Routes>
  );
}
