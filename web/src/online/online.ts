/**
 * The online copy of Redline (docs/ONLINE.md) is a set of files with no server behind it. Pages ask the same questions
 * as always; this module decides who answers: the API, or the answers the API gave when the copy was made, with the real
 * C# engine running in the browser for anything that has to be worked out.
 */
export const ONLINE = import.meta.env.VITE_ONLINE === "1";

/** fetch() for the API's paths. */
export const request = (path: string, init?: RequestInit): Promise<Response> =>
  ONLINE ? import("./answers").then((m) => m.answer(path, init)) : fetch(path, init);

/** A file that is served next to the app, wherever the app lives: "/" on a server, "/redline/" on GitHub Pages. */
export const publicFile = (name: string) => `${import.meta.env.BASE_URL}${name}`;

/** This app's own address for a page, to share as a link or a QR code. */
export const pageAddress = (path: string) => `${window.location.origin}${publicFile(path.replace(/^\//, ""))}`;

/** The part of a SignalR connection the match replay uses. */
export interface ReplayConnection {
  on(method: "frames", handler: (batch: never) => void): void;
  onreconnected(callback: () => void): void;
  start(): Promise<void>;
  invoke(method: string, ...args: unknown[]): Promise<unknown>;
  stop(): Promise<void>;
}
