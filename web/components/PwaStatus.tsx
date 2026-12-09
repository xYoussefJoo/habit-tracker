"use client";

import { useEffect, useState, useSyncExternalStore } from "react";

// Registers the service worker, shows an offline banner, and offers "New version available — Reload".

function subscribeOnline(cb: () => void) {
  window.addEventListener("online", cb);
  window.addEventListener("offline", cb);
  return () => {
    window.removeEventListener("online", cb);
    window.removeEventListener("offline", cb);
  };
}

export function useOnline(): boolean {
  return useSyncExternalStore(subscribeOnline, () => navigator.onLine, () => true);
}

export function PwaStatus() {
  const online = useOnline();
  const [waiting, setWaiting] = useState<ServiceWorker | null>(null);

  useEffect(() => {
    if (!("serviceWorker" in navigator)) return;
    let reloading = false;
    const onControllerChange = () => {
      if (reloading) return;
      reloading = true;
      window.location.reload();
    };

    navigator.serviceWorker
      .register("/sw.js", { scope: "/" })
      .then((reg) => {
        if (reg.waiting && navigator.serviceWorker.controller) setWaiting(reg.waiting);
        reg.addEventListener("updatefound", () => {
          const next = reg.installing;
          next?.addEventListener("statechange", () => {
            // "installed" with an existing controller = an update is ready (not the first install).
            if (next.state === "installed" && navigator.serviceWorker.controller) setWaiting(next);
          });
        });
        // Hand the build assets this page already loaded to the cache, so it opens offline next time.
        const urls = performance
          .getEntriesByType("resource")
          .map((e) => e.name)
          .filter((u) => u.startsWith(`${location.origin}/_next/static/`));
        navigator.serviceWorker.ready.then((r) => r.active?.postMessage({ type: "CACHE_URLS", urls }));
        // Check for a new version whenever the app comes back to the foreground.
        document.addEventListener("visibilitychange", () => {
          if (document.visibilityState === "visible") reg.update().catch(() => undefined);
        });
      })
      .catch(() => undefined);

    navigator.serviceWorker.addEventListener("controllerchange", onControllerChange);
    return () => navigator.serviceWorker.removeEventListener("controllerchange", onControllerChange);
  }, []);

  return (
    <>
      {!online && (
        <p role="status" className="card mb-4 border-warn bg-warn-soft p-3 text-sm text-warn">
          You&apos;re offline. You can look around, but changes need a connection.
        </p>
      )}
      {waiting && (
        <div role="status" className="card mb-4 flex items-center justify-between gap-3 p-3 text-sm">
          <span>A new version is available.</span>
          <button type="button" className="btn-primary" onClick={() => waiting.postMessage({ type: "SKIP_WAITING" })}>
            Reload
          </button>
        </div>
      )}
    </>
  );
}
