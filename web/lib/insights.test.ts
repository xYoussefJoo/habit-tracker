import { describe, expect, it } from "vitest";
import {
  calendarLevel,
  dayLabel,
  percent,
  rankLabel,
  rateMessage,
  standingCompletionLabel,
  standingRateLabel,
  standingsRangeDays,
  standingsSummary,
  streakLabel,
} from "./insights";
import type { HabitStanding } from "./types";

function standing(overrides: Partial<HabitStanding> = {}): HabitStanding {
  return {
    habitId: "h1",
    title: "Read",
    areaId: null,
    areaColor: null,
    isFlexible: false,
    planned: 10,
    done: 8,
    rate: 80,
    currentStreak: 3,
    focusMinutes: 0,
    ...overrides,
  };
}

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

describe("best habits helpers", () => {
  it("maps range toggles to 7 or 30 days", () => {
    expect(standingsRangeDays("week")).toBe(7);
    expect(standingsRangeDays("30d")).toBe(30);
  });

  it("formats ordinal rank labels including teens", () => {
    expect(rankLabel(1)).toBe("1st");
    expect(rankLabel(2)).toBe("2nd");
    expect(rankLabel(3)).toBe("3rd");
    expect(rankLabel(4)).toBe("4th");
    expect(rankLabel(11)).toBe("11th");
    expect(rankLabel(12)).toBe("12th");
    expect(rankLabel(13)).toBe("13th");
    expect(rankLabel(21)).toBe("21st");
  });

  it("formats positive streaks only for scheduled habits", () => {
    expect(streakLabel({ isFlexible: false, currentStreak: 1 })).toBe("1-day streak");
    expect(streakLabel({ isFlexible: false, currentStreak: 6 })).toBe("6-day streak");
    expect(streakLabel({ isFlexible: false, currentStreak: 0 })).toBeNull();
    expect(streakLabel({ isFlexible: true, currentStreak: 4 })).toBeNull();
  });

  it("formats rates and completion counts including unplanned bonus habits", () => {
    expect(standingRateLabel(90)).toBe("90%");
    expect(standingRateLabel(null)).toBe("–");
    expect(standingCompletionLabel({ planned: 20, done: 18 })).toBe("18 of 20");
    expect(standingCompletionLabel({ planned: 0, done: 2 })).toBe("2 bonus");
    expect(standingCompletionLabel({ planned: 0, done: 0 })).toBe("Nothing planned");
  });

  it("writes supportive standings summaries without guilt or streak-loss language", () => {
    const msgs = [
      standingsSummary([], 7),
      standingsSummary([], 30),
      standingsSummary([standing({ done: 0, rate: 0, currentStreak: 0 })], 7),
      standingsSummary([standing({ title: "Read", rate: 90, done: 9, planned: 10 })], 30),
      standingsSummary([standing({ title: "Stretch", rate: 50, done: 5, planned: 10 })], 7),
      standingsSummary([standing({ title: "Walk", rate: null, planned: 0, done: 2 })], 7),
    ];
    expect(msgs[3]).toBe("Read is leading the way at 90% over the last 30 days.");
    for (const m of msgs) expect(m.toLowerCase()).not.toMatch(/lost|fail|missed|broke|behind/);
  });
});
