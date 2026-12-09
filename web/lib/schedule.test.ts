import { describe, expect, it } from "vitest";
import { describeSchedule, formatWeekDays, orderedDays, parseWeekDays } from "./schedule";
import type { Schedule } from "./types";

const sched = (s: Partial<Schedule>): Schedule => ({
  id: "x",
  effectiveFrom: "2026-12-01",
  type: "Daily",
  days: "None",
  timesPerWeek: null,
  ...s,
});

describe("week days flags", () => {
  it("parses the API's flag strings", () => {
    expect(parseWeekDays("None")).toEqual([]);
    expect(parseWeekDays("All")).toHaveLength(7);
    expect(parseWeekDays("Monday, Friday")).toEqual(["Monday", "Friday"]);
  });

  it("formats back, in a stable order", () => {
    expect(formatWeekDays(["Friday", "Monday"])).toBe("Monday, Friday");
    expect(formatWeekDays([])).toBe("None");
    expect(formatWeekDays(parseWeekDays("All"))).toBe("All");
  });

  it("round-trips", () => {
    const v = "Sunday, Monday, Tuesday, Wednesday, Thursday";
    expect(formatWeekDays(parseWeekDays(v))).toBe(v);
  });

  it("orders days from the week start", () => {
    expect(orderedDays("Monday")[0]).toBe("Monday");
    expect(orderedDays("Monday")[6]).toBe("Sunday");
  });
});

describe("describeSchedule", () => {
  const work = "Sunday, Monday, Tuesday, Wednesday, Thursday";

  it("labels each schedule type", () => {
    expect(describeSchedule(sched({ type: "Daily" }), work)).toBe("Every day");
    expect(describeSchedule(sched({ type: "Weekdays" }), work)).toBe("Work days (Sun, Mon, Tue, Wed, Thu)");
    expect(describeSchedule(sched({ type: "SpecificDays", days: "Monday, Friday" }), work)).toBe("Mon, Fri");
    expect(describeSchedule(sched({ type: "TimesPerWeek", timesPerWeek: 3 }), work)).toBe("3× a week");
    expect(describeSchedule(null, work)).toBe("No schedule");
  });
});
