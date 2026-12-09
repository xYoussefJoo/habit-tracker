import { describe, expect, it } from "vitest";
import { addDays, dayOfWeek, formatDay, isIsoDate, relativeDay, weekDates, weekStart } from "./dates";

describe("dates", () => {
  it("validates ISO dates, including impossible ones", () => {
    expect(isIsoDate("2026-12-09")).toBe(true);
    expect(isIsoDate("2026-02-30")).toBe(false);
    expect(isIsoDate("2026-12-9")).toBe(false);
    expect(isIsoDate(null)).toBe(false);
  });

  it("adds days across month and year boundaries", () => {
    expect(addDays("2026-12-31", 1)).toBe("2027-01-01");
    expect(addDays("2026-03-01", -1)).toBe("2026-02-28");
    expect(addDays("2028-03-01", -1)).toBe("2028-02-29");
  });

  it("knows the day of week", () => {
    expect(dayOfWeek("2026-12-09")).toBe(3); // Wednesday
  });

  it("finds the week start for any setting", () => {
    expect(weekStart("2026-12-09", "Monday")).toBe("2026-12-07");
    expect(weekStart("2026-12-09", "Saturday")).toBe("2026-12-05");
    expect(weekStart("2026-12-07", "Monday")).toBe("2026-12-07");
    expect(weekStart("2026-12-06", "Monday")).toBe("2026-11-30"); // Sunday belongs to the previous week
  });

  it("lists the 7 days of a week", () => {
    expect(weekDates("2026-12-28")).toEqual([
      "2026-12-28", "2026-12-29", "2026-12-30", "2026-12-31", "2027-01-01", "2027-01-02", "2027-01-03",
    ]);
  });

  it("formats without being shifted by the browser time zone", () => {
    expect(formatDay("2026-12-09")).toContain("9");
    expect(formatDay("2026-12-09")).toContain("Wed");
  });

  it("uses friendly names near today", () => {
    expect(relativeDay("2026-12-09", "2026-12-09")).toBe("Today");
    expect(relativeDay("2026-12-08", "2026-12-09")).toBe("Yesterday");
    expect(relativeDay("2026-12-10", "2026-12-09")).toBe("Tomorrow");
  });
});
