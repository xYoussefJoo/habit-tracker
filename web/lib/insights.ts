// Supportive wording and the consistency-calendar scale. Never streak-loss or guilt language.

import type { Rate, Totals } from "./types";

export function percent(done: number, planned: number): number | null {
  return planned === 0 ? null : Math.round((done / planned) * 100);
}

/** "18 of your last 21 planned habits — steady week." */
export function rateMessage(rate: Rate, unit: "week" | "month"): string {
  if (rate.planned === 0) return unit === "week" ? "No habits were planned in the last 7 days." : "No habits were planned in the last 30 days.";
  const pct = rate.done / rate.planned;
  const base = `${rate.done} of your last ${rate.planned} planned habits`;
  if (pct >= 0.85) return `${base}. ${unit === "week" ? "Steady week." : "A strong month."}`;
  if (pct >= 0.6) return `${base}. Good consistency.`;
  if (pct >= 0.3) return `${base}. Every one of them counts.`;
  if (rate.done === 0) return "A fresh start is always one habit away.";
  return `${base}. Small steps still move you forward.`;
}

/**
 * Calendar cell level for one day: "none" when nothing was planned (and no bonus),
 * otherwise 0–4 by share of planned items done. A bonus on an unplanned day shows as level 1.
 */
export type CalendarLevel = "none" | 0 | 1 | 2 | 3 | 4;

export function calendarLevel(t: Totals): CalendarLevel {
  if (t.planned === 0) return t.bonus > 0 ? 1 : "none";
  const r = t.done / t.planned;
  if (r === 0) return 0;
  if (r < 0.4) return 1;
  if (r < 0.7) return 2;
  if (r < 1) return 3;
  return 4;
}

export function dayLabel(t: Totals): string {
  if (t.planned === 0) return t.bonus > 0 ? `Nothing planned, ${t.bonus} bonus` : "Nothing planned";
  return `${t.done} of ${t.planned} done${t.bonus ? `, +${t.bonus} bonus` : ""}`;
}
