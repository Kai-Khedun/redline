/// <reference types="vitest/config" />
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// In development the API runs on :5206 (dotnet run) and Vite proxies /api to it, so no CORS is needed.
const apiTarget = process.env.VITE_API_TARGET ?? "http://localhost:5206";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  // The only chunk over 500 kB is three.js for The Pulse's 3D pitch (~960 kB, ~255 kB gzipped). It loads only on that
  // page, after the page has painted; the main bundle every page needs is ~315 kB.
  build: { chunkSizeWarningLimit: 1000 },
  server: {
    port: 5173,
    // /hubs is SignalR (The Pulse): WebSockets need ws: true.
    proxy: { "/api": apiTarget, "/health": apiTarget, "/hubs": { target: apiTarget, ws: true } },
  },
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test-setup.ts"],
    css: false,
  },
});
