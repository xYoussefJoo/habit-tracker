"use client";

import { useSyncExternalStore } from "react";
import { clockOffsetMs, elapsedSeconds } from "./timer";
import type { Session } from "./types";

// A once-a-second clock as an external store: no setState-in-effect, and it also
// ticks immediately when the tab becomes visible again.
function subscribe(onTick: () => void) {
  const id = window.setInterval(onTick, 1000);
  document.addEventListener("visibilitychange", onTick);
  return () => {
    window.clearInterval(id);
    document.removeEventListener("visibilitychange", onTick);
  };
}
const noop = () => () => {};
const nowSecond = () => Math.floor(Date.now() / 1000) * 1000;

export function useNow(ticking: boolean): number {
  return useSyncExternalStore(ticking ? subscribe : noop, nowSecond, () => 0);
}

/**
 * Live elapsed seconds for a session. The offset uses React Query's dataUpdatedAt
 * (client time the response arrived) against the server's ServerNow.
 */
export function useElapsed(session: Session | null | undefined, dataUpdatedAt: number): number {
  const running = session?.state === "Running";
  const now = useNow(running);
  if (!session) return 0;
  if (!running || now === 0) return session.durationSeconds;
  return elapsedSeconds(session, now, clockOffsetMs(session.serverNow, dataUpdatedAt));
}
