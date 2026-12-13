/// <reference types="vitest/config" />
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// In development the API runs on :5206 (dotnet run) and Vite proxies /api to it, so no CORS is needed.
const apiTarget = process.env.VITE_API_TARGET ?? "http://localhost:5206";

export default defineConfig({
  plugins: [react(), tailwindcss()],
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
