// The focus timer is computed from server timestamps, never from a client-side counter.
// clockOffsetMs = serverNow − clientNow at fetch time, so a wrong device clock doesn't skew it.

import type { Session } from "./types";

export function clockOffsetMs(serverNowIso: string, clientNowMs: number): number {
  return Date.parse(serverNowIso) - clientNowMs;
}

/** Seconds of focus so far: closed segments + the open segment up to (corrected) now. */
export function elapsedSeconds(
  s: Pick<Session, "closedSeconds" | "openSegmentStartedAt">,
  clientNowMs: number,
  offsetMs: number,
): number {
  if (!s.openSegmentStartedAt) return s.closedSeconds;
  const running = (clientNowMs + offsetMs - Date.parse(s.openSegmentStartedAt)) / 1000;
  return s.closedSeconds + Math.max(0, Math.floor(running));
}

/** 25:03 or 1:05:09 */
export function formatClock(totalSeconds: number): string {
  const t = Math.max(0, Math.floor(totalSeconds));
  const h = Math.floor(t / 3600);
  const m = Math.floor((t % 3600) / 60);
  const s = t % 60;
  const mm = String(m).padStart(h > 0 ? 2 : 1, "0");
  const ss = String(s).padStart(2, "0");
  return h > 0 ? `${h}:${mm}:${ss}` : `${mm}:${ss}`;
}

/** 45 min, 1 h 5 min */
export function formatMinutes(totalSeconds: number): string {
  const min = Math.round(totalSeconds / 60);
  if (min < 60) return `${min} min`;
  const h = Math.floor(min / 60);
  const m = min % 60;
  return m ? `${h} h ${m} min` : `${h} h`;
}

/** "08:05" from a local "YYYY-MM-DDTHH:mm:ss" string. */
export function localTime(local: string | null): string {
  return local ? local.slice(11, 16) : "";
}
