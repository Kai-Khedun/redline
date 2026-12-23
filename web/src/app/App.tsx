import { Suspense, lazy, useLayoutEffect } from "react";
import { Navigate, Route, Routes, useLocation, useNavigationType } from "react-router";
import { NotFound } from "../features/notfound/NotFound";
import { ONLINE } from "../online/online";
import { Loading } from "../ui/Panel";
import { isSignedIn, useSession } from "../state/session";
import { Layout } from "./Layout";
import { PublicShell } from "./PublicShell";

// Every page is its own chunk, loaded when opened: an athlete on a phone never downloads the staff pages (and
// three.js and SignalR only load for the pages with a stadium).
const CommandCentre = lazy(() => import("../features/squad/CommandCentre").then((m) => ({ default: m.CommandCentre })));
const Player360 = lazy(() => import("../features/player/Player360").then((m) => ({ default: m.Player360 })));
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
const LandingPage = lazy(() => import("../features/landing/LandingPage"));
const SignInPage = lazy(() => import("../features/auth/SignInPage"));
const RunPage = lazy(() => import("../features/runs/RunPage"));
const LivePage = lazy(() => (ONLINE ? import("../features/live/OnlineLive").then((m) => ({ default: m.OnlineLive })) : import("../features/live/LivePage")));
const TrackPage = lazy(() => (ONLINE ? import("../features/live/OnlineLive").then((m) => ({ default: m.OnlineTrack })) : import("../features/live/TrackPage")));
const WeeklyReportPage = lazy(() => import("../features/reports/WeeklyReportPage"));

/** Every staff and athlete page needs a sign-in. Without one, the front door shows what Redline is and the rest asks you to sign in. */
function RequireSignIn() {
  const session = useSession();
  const location = useLocation();
  if (!isSignedIn(session)) {
    if (location.pathname === "/") return <Suspense fallback={<div className="min-h-screen bg-bg" data-loading="" />}><LandingPage /></Suspense>;
    // "/" sends a signed-in player on to /me. When a demo player's sign-in has ended, that must not strand them on the
    // sign-in page: back to the front door.
    if (location.pathname === "/me" && session.isDemo) return <Navigate to="/" replace />;
    return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  }
  return <Layout />;
}

/** Open to everyone: inside the app when signed in, on its own page when not. */
function OpenPage() {
  const session = useSession();
  return isSignedIn(session) ? <Layout /> : <PublicShell />;
}

/**
 * A new page starts at its top, as a page load would; going back keeps the browser's own position. Signing in counts as
 * a new page too: "/" is the long landing page before it and Today after it.
 */
function useStartAtTop() {
  const { pathname } = useLocation();
  const how = useNavigationType();
  const signedIn = isSignedIn(useSession());
  useLayoutEffect(() => {
    if (how !== "POP") window.scrollTo({ top: 0, behavior: "instant" });
  }, [pathname, signedIn, how]);
}

export function App() {
  useStartAtTop();
  const { role, athleteId } = useSession();
  return (
    <Routes>
      {/* Magic links open full-screen on a phone, outside the staff layout, and need no sign-in: the link is the key. */}
      <Route path="join/:token" element={<Suspense fallback={<Loading />}><JoinPage /></Suspense>} />
      <Route path="guardian/:token" element={<Suspense fallback={<Loading />}><GuardianPage /></Suspense>} />
      <Route path="login" element={<Suspense fallback={<Loading />}><SignInPage /></Suspense>} />
      <Route path="track/:code" element={<Suspense fallback={<Loading />}><TrackPage /></Suspense>} />
      <Route element={<OpenPage />}>
        <Route path="run" element={<Suspense fallback={<Loading />}><RunPage /></Suspense>} />
      </Route>
      <Route element={<RequireSignIn />}>
        <Route path="live" element={<Suspense fallback={<Loading />}><LivePage /></Suspense>} />
        <Route index element={role === "Athlete" && athleteId ? <Navigate to="/me" replace /> : <Suspense fallback={<Loading />}><CommandCentre /></Suspense>} />
        <Route path="me" element={<Suspense fallback={<Loading />}><MePage /></Suspense>} />
        <Route path="me/privacy" element={<Suspense fallback={<Loading />}><PrivacyPage /></Suspense>} />
        <Route path="players/:id" element={<Suspense fallback={<Loading />}><Player360 /></Suspense>} />
        <Route path="pulse" element={<Suspense fallback={<Loading />}><PulseLanding /></Suspense>} />
        <Route path="pulse/:sessionId" element={<Suspense fallback={<Loading />}><PulsePage /></Suspense>} />
        <Route path="planner" element={<Suspense fallback={<Loading />}><PlannerPage /></Suspense>} />
        <Route path="rtp" element={<Suspense fallback={<Loading />}><RtpPage /></Suspense>} />
        <Route path="data-trust" element={<Suspense fallback={<Loading />}><DataTrustPage /></Suspense>} />
        <Route path="reports/weekly" element={<Suspense fallback={<Loading />}><WeeklyReportPage /></Suspense>} />
        <Route path="setup" element={<Suspense fallback={<Loading />}><SetupPage /></Suspense>} />
        <Route path="*" element={<NotFound />} />
      </Route>
    </Routes>
  );
}
