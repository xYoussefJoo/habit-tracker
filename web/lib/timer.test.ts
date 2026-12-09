import { describe, expect, it } from "vitest";
import { clockOffsetMs, elapsedSeconds, formatClock, formatMinutes, localTime } from "./timer";

describe("timer", () => {
  const server = "2026-12-09T10:00:00Z";

  it("is closed time only when paused", () => {
    expect(elapsedSeconds({ closedSeconds: 1200, openSegmentStartedAt: null }, Date.now(), 0)).toBe(1200);
  });

  it("adds the open segment using server time, even with a wrong device clock", () => {
    const deviceIsFiveMinutesFast = Date.parse(server) + 5 * 60_000;
    const offset = clockOffsetMs(server, deviceIsFiveMinutesFast);
    const session = { closedSeconds: 600, openSegmentStartedAt: "2026-12-09T09:50:00Z" };

    // Same instant the server answered: 10 min running + 10 min closed.
    expect(elapsedSeconds(session, deviceIsFiveMinutesFast, offset)).toBe(1200);
    // 30 s later on the device.
    expect(elapsedSeconds(session, deviceIsFiveMinutesFast + 30_000, offset)).toBe(1230);
  });

  it("never goes negative", () => {
    expect(elapsedSeconds({ closedSeconds: 0, openSegmentStartedAt: "2026-12-09T10:00:10Z" }, Date.parse(server), 0)).toBe(0);
  });

  it("formats the clock", () => {
    expect(formatClock(0)).toBe("0:00");
    expect(formatClock(25 * 60 + 3)).toBe("25:03");
    expect(formatClock(3600 + 5 * 60 + 9)).toBe("1:05:09");
  });

  it("formats minutes", () => {
    expect(formatMinutes(45 * 60)).toBe("45 min");
    expect(formatMinutes(65 * 60)).toBe("1 h 5 min");
    expect(formatMinutes(120 * 60)).toBe("2 h");
  });

  it("reads local wall time", () => {
    expect(localTime("2026-12-09T08:05:00")).toBe("08:05");
    expect(localTime(null)).toBe("");
  });
});
