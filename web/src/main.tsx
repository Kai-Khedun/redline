import "@fontsource/big-shoulders-display/600";
import "@fontsource/big-shoulders-display/800";
import "@fontsource/geist-sans/400";
import "@fontsource/geist-sans/500";
import "@fontsource/geist-mono/400";
import "./styles.css";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router";
import { App } from "./app/App";
import { publicFile } from "./online/online";
import { InfoDrawerProvider } from "./ui/InfoDrawer";

const queryClient = new QueryClient();

// The athlete app is installable (brief §4.6). Only in production builds: in development a cached shell would hide changes.
if (import.meta.env.PROD && "serviceWorker" in navigator) {
  window.addEventListener("load", () => void navigator.serviceWorker.register(publicFile("sw.js")).catch(() => undefined));
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      {/* Pages that animate wrap themselves in MotionConfig reducedMotion="user" (brief §9), so the animation library
          only loads with them; CSS animations stop under prefers-reduced-motion in styles.css. */}
      {/* A page change is urgent. As a React transition (the router's default) it waits for every other update, and the
          match replay sends those non-stop: on a slow laptop the next page took six seconds to appear. */}
      <BrowserRouter basename={import.meta.env.BASE_URL} useTransitions={false}>
        <InfoDrawerProvider>
          <App />
        </InfoDrawerProvider>
      </BrowserRouter>
    </QueryClientProvider>
  </StrictMode>,
);
