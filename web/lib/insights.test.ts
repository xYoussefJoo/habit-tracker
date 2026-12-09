import { describe, expect, it } from "vitest";
import { calendarLevel, dayLabel, percent, rateMessage } from "./insights";

describe("insights copy", () => {
  it("is encouraging at every level and never mentions streaks", () => {
    const msgs = [
      rateMessage({ days: 7, planned: 21, done: 18 }, "week"),
      rateMessage({ days: 7, planned: 21, done: 14 }, "week"),
      rateMessage({ days: 7, planned: 21, done: 8 }, "week"),
      rateMessage({ days: 7, planned: 21, done: 2 }, "week"),
      rateMessage({ days: 7, planned: 21, done: 0 }, "week"),
      rateMessage({ days: 30, planned: 0, done: 0 }, "month"),
    ];
    expect(msgs[0]).toBe("18 of your last 21 planned habits. Steady week.");
    for (const m of msgs) expect(m.toLowerCase()).not.toMatch(/streak|fail|missed|broke/);
  });

  it("computes percentages, with no plan meaning no percentage", () => {
    expect(percent(18, 21)).toBe(86);
    expect(percent(0, 0)).toBeNull();
  });
});

describe("calendar levels", () => {
  it("separates 'nothing planned' from 'planned but not done'", () => {
    expect(calendarLevel({ planned: 0, done: 0, bonus: 0 })).toBe("none");
    expect(calendarLevel({ planned: 3, done: 0, bonus: 0 })).toBe(0);
  });

  it("scales by share done", () => {
    expect(calendarLevel({ planned: 4, done: 1, bonus: 0 })).toBe(1);
    expect(calendarLevel({ planned: 4, done: 2, bonus: 0 })).toBe(2);
    expect(calendarLevel({ planned: 4, done: 3, bonus: 0 })).toBe(3);
    expect(calendarLevel({ planned: 4, done: 4, bonus: 0 })).toBe(4);
  });

  it("shows a bonus on an unplanned day positively", () => {
    expect(calendarLevel({ planned: 0, done: 0, bonus: 2 })).toBe(1);
    expect(dayLabel({ planned: 0, done: 0, bonus: 2 })).toBe("Nothing planned, 2 bonus");
    expect(dayLabel({ planned: 3, done: 2, bonus: 1 })).toBe("2 of 3 done, +1 bonus");
  });
});
