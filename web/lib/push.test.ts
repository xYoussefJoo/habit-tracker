import { describe, expect, it } from "vitest";
import { deviceLabel, isIos, pushSupport, urlBase64ToUint8Array, type PlatformInfo } from "./push";

const IPHONE = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1";
const IPAD_AS_MAC = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15";
const ANDROID = "Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36";
const WIN_EDGE = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Edg/131.0";

const platform = (p: Partial<PlatformInfo>): PlatformInfo => ({
  userAgent: ANDROID,
  maxTouchPoints: 0,
  standalone: false,
  hasServiceWorker: true,
  hasPushManager: true,
  hasNotification: true,
  ...p,
});

describe("push platform detection", () => {
  it("detects iPhone and iPadOS pretending to be a Mac", () => {
    expect(isIos({ userAgent: IPHONE, maxTouchPoints: 5 })).toBe(true);
    expect(isIos({ userAgent: IPAD_AS_MAC, maxTouchPoints: 5 })).toBe(true);
    expect(isIos({ userAgent: IPAD_AS_MAC, maxTouchPoints: 0 })).toBe(false); // a real Mac
  });

  it("asks iPhone users to add to Home Screen first, then supports push from there", () => {
    expect(pushSupport(platform({ userAgent: IPHONE, maxTouchPoints: 5, hasPushManager: false }))).toBe("ios-needs-home-screen");
    expect(pushSupport(platform({ userAgent: IPHONE, maxTouchPoints: 5, standalone: true }))).toBe("supported");
  });

  it("supports Android and desktop when the APIs exist", () => {
    expect(pushSupport(platform({}))).toBe("supported");
    expect(pushSupport(platform({ userAgent: WIN_EDGE, hasPushManager: false }))).toBe("unsupported");
  });

  it("labels devices", () => {
    expect(deviceLabel(IPHONE)).toBe("Safari on iPhone");
    expect(deviceLabel(ANDROID)).toBe("Chrome on Android");
    expect(deviceLabel(WIN_EDGE)).toBe("Edge on Windows");
  });
});

describe("urlBase64ToUint8Array", () => {
  it("decodes base64url without padding", () => {
    // "hello?" in base64url is aGVsbG8_
    expect(Array.from(urlBase64ToUint8Array("aGVsbG8_"))).toEqual([104, 101, 108, 108, 111, 63]);
    expect(urlBase64ToUint8Array("AQ").length).toBe(1);
  });
});
