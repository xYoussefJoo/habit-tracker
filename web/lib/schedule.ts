// Helpers for the WeekDays flags value ("None" | "All" | "Monday, Friday") and schedule labels.

import { DAY_NAMES } from "./dates";
import type { DayName, Schedule, WeekDaysValue } from "./types";

export function parseWeekDays(value: WeekDaysValue | null | undefined): DayName[] {
  if (!value || value === "None") return [];
  if (value === "All") return [...DAY_NAMES];
  const names = value.split(",").map((s) => s.trim());
  return DAY_NAMES.filter((d) => names.includes(d));
}

export function formatWeekDays(days: DayName[]): WeekDaysValue {
  const unique = DAY_NAMES.filter((d) => days.includes(d));
  if (unique.length === 0) return "None";
  if (unique.length === 7) return "All";
  return unique.join(", ");
}

export function shortDay(day: DayName): string {
  return day.slice(0, 3);
}

/** Days in display order, starting from the user's week start. */
export function orderedDays(weekStartsOn: DayName): DayName[] {
  const i = DAY_NAMES.indexOf(weekStartsOn);
  return [...DAY_NAMES.slice(i), ...DAY_NAMES.slice(0, i)];
}

export function describeSchedule(schedule: Schedule | null, workDays: WeekDaysValue): string {
  if (!schedule) return "No schedule";
  switch (schedule.type) {
    case "Daily":
      return "Every day";
    case "Weekdays":
      return `Work days (${parseWeekDays(workDays).map(shortDay).join(", ")})`;
    case "SpecificDays": {
      const days = parseWeekDays(schedule.days);
      return days.length ? days.map(shortDay).join(", ") : "No days picked";
    }
    case "TimesPerWeek":
      return `${schedule.timesPerWeek ?? 0}× a week`;
  }
}
