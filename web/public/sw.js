// Redline service worker: makes the athlete app installable and lets it open without a connection.
// Pages: network first, falling back to the cached app shell. Built assets (hashed names, never change): cache first.
// The API is never cached, so data shown is always live (or an error when offline).
const CACHE = "redline-shell-v2";
// Where the app lives: "/" on a server, "/redline/" on GitHub Pages.
const HOME = new URL("./", self.location).pathname;

self.addEventListener("install", (event) => {
  event.waitUntil(caches.open(CACHE).then((cache) => cache.add(HOME)));
  self.skipWaiting();
});

self.addEventListener("activate", (event) => {
  event.waitUntil(caches.keys().then((keys) => Promise.all(keys.filter((k) => k !== CACHE).map((k) => caches.delete(k)))));
  self.clients.claim();
});

self.addEventListener("fetch", (event) => {
  const url = new URL(event.request.url);
  if (event.request.mode === "navigate") {
    event.respondWith(fetch(event.request).catch(() => caches.match(HOME)));
  } else if (url.origin === self.location.origin && url.pathname.startsWith(`${HOME}assets/`)) {
    event.respondWith(
      caches.match(event.request).then((hit) => hit ?? fetch(event.request).then((response) => {
        const copy = response.clone();
        void caches.open(CACHE).then((cache) => cache.put(event.request, copy));
        return response;
      })),
    );
  }
});
