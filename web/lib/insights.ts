// Supportive wording and the consistency-calendar scale. Never streak-loss or guilt language.

import type { HabitStanding, Rate, Totals } from "./types";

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

export function standingsRangeDays(range: "week" | "30d"): 7 | 30 {
  return range === "week" ? 7 : 30;
}

export function rankLabel(rank: number): string {
  const n = Math.max(1, Math.floor(rank));
  const mod100 = n % 100;
  if (mod100 >= 11 && mod100 <= 13) return `${n}th`;
  const mod10 = n % 10;
  if (mod10 === 1) return `${n}st`;
  if (mod10 === 2) return `${n}nd`;
  if (mod10 === 3) return `${n}rd`;
  return `${n}th`;
}

export function streakLabel(standing: Pick<HabitStanding, "isFlexible" | "currentStreak">): string | null {
  if (standing.isFlexible || standing.currentStreak <= 0) return null;
  return standing.currentStreak === 1 ? "1-day streak" : `${standing.currentStreak}-day streak`;
}

export function standingRateLabel(rate: number | null): string {
  return rate === null ? "–" : `${rate}%`;
}

export function standingCompletionLabel(standing: Pick<HabitStanding, "planned" | "done">): string {
  if (standing.planned === 0) return standing.done > 0 ? `${standing.done} bonus` : "Nothing planned";
  return `${standing.done} of ${standing.planned}`;
}

export function standingsSummary(habits: readonly HabitStanding[], rangeDays: number): string {
  if (habits.length === 0) {
    return `Nothing planned in the last ${rangeDays} days yet. Whenever you set a habit, your steadiest ones will appear here.`;
  }
  if (!habits.some((h) => h.done > 0)) {
    return "A fresh stretch ahead. Even one check-in gets things moving.";
  }
  const top = habits[0];
  if (top.rate === null) {
    return `${top.title} has ${top.done} bonus ${top.done === 1 ? "check-in" : "check-ins"} in the last ${rangeDays} days.`;
  }
  if (top.rate >= 80) {
    return `${top.title} is leading the way at ${top.rate}% over the last ${rangeDays} days.`;
  }
  return `${top.title} is out in front at ${top.rate}%. Every check-in adds up.`;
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
