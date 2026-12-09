// Service worker: offline app shell, Web Push, and a "new version available" update flow.
// BUILD_ID is replaced at build time (scripts/stamp-sw.mjs) so every deploy changes this file.
const BUILD_ID = "__BUILD_ID__";
const SHELL = `shell-${BUILD_ID}`;
const STATIC = "static-v1"; // /_next/static files are content-hashed, so they never need busting

const PAGES = ["/", "/day", "/week", "/focus", "/insights", "/sessions", "/manage", "/settings", "/more", "/notifications", "/login"];
const PRECACHE = [...PAGES, "/manifest.webmanifest", "/icons/icon-192.png", "/icons/badge-96.png"];

self.addEventListener("install", (event) => {
  // No skipWaiting here: an update waits until the page asks (the "Reload" banner).
  event.waitUntil(caches.open(SHELL).then((c) => c.addAll(PRECACHE)));
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    (async () => {
      const keys = await caches.keys();
      await Promise.all(keys.filter((k) => k.startsWith("shell-") && k !== SHELL).map((k) => caches.delete(k)));
      await self.clients.claim();
    })(),
  );
});

self.addEventListener("message", (event) => {
  const msg = event.data || {};
  if (msg.type === "SKIP_WAITING") self.skipWaiting();
  // The page sends the build assets it already loaded, so the first visit also works offline later.
  if (msg.type === "CACHE_URLS" && Array.isArray(msg.urls)) {
    event.waitUntil(caches.open(STATIC).then((c) => Promise.all(msg.urls.map((u) => c.add(u).catch(() => undefined)))));
  }
});

self.addEventListener("fetch", (event) => {
  const req = event.request;
  if (req.method !== "GET") return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin) return;
  if (url.pathname.startsWith("/api/")) return; // API is network-only; writes need a connection

  if (url.pathname.startsWith("/_next/static/")) {
    event.respondWith(cacheFirst(req));
    return;
  }
  if (req.mode === "navigate") {
    event.respondWith(networkFirst(req, url.pathname, true));
    return;
  }
  // Route payloads (*.txt), manifest, icons: network first, cached copy offline (query ignored).
  event.respondWith(networkFirst(req, url.pathname + (url.pathname.endsWith(".txt") ? "" : url.search), false));
});

async function cacheFirst(req) {
  const cached = await caches.match(req);
  if (cached) return cached;
  const res = await fetch(req);
  if (res.ok) (await caches.open(STATIC)).put(req, res.clone());
  return res;
}

async function networkFirst(req, cacheKey, isPage) {
  try {
    const res = await fetch(req);
    if (res.ok) (await caches.open(SHELL)).put(cacheKey, res.clone());
    return res;
  } catch {
    const cached = (await caches.match(cacheKey)) || (isPage ? await caches.match("/") : undefined);
    return cached || new Response("You're offline.", { status: 503, headers: { "Content-Type": "text/plain" } });
  }
}

// ---------- Push ----------

self.addEventListener("push", (event) => {
  let data = {};
  try {
    data = event.data ? event.data.json() : {};
  } catch {
    data = { title: "Daymark", body: event.data ? event.data.text() : "" };
  }
  event.waitUntil(
    self.registration.showNotification(data.title || "Daymark", {
      body: data.body || "",
      icon: "/icons/icon-192.png",
      badge: "/icons/badge-96.png",
      tag: data.tag || undefined, // same tag replaces instead of stacking duplicates
      data: { url: data.url || "/" },
    }),
  );
});

self.addEventListener("notificationclick", (event) => {
  event.notification.close();
  const target = new URL(event.notification.data?.url || "/", self.location.origin).href;
  event.waitUntil(
    (async () => {
      const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
      const client = windows.find((w) => new URL(w.url).origin === self.location.origin);
      if (client) {
        await client.focus();
        if ("navigate" in client) return client.navigate(target).catch(() => self.clients.openWindow(target));
        return undefined;
      }
      return self.clients.openWindow(target);
    })(),
  );
});
