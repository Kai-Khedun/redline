import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";

// Vitest runs without globals, so Testing Library's automatic cleanup has to be registered here.
afterEach(cleanup);

// The test browser lays nothing out and draws nothing, so nothing changes size and there is no graphics chip.
class NeverChanges { observe() {} unobserve() {} disconnect() {} }
Object.assign(globalThis, { ResizeObserver: NeverChanges, IntersectionObserver: NeverChanges });
HTMLCanvasElement.prototype.getContext = (() => null) as typeof HTMLCanvasElement.prototype.getContext;
window.matchMedia ??= ((query: string) => ({ matches: false, media: query, addEventListener() {}, removeEventListener() {} })) as unknown as typeof window.matchMedia;
