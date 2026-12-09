// Browser side of Web Push: platform detection, the permission/subscribe flow, and helpers.
// Permission is only ever requested from a button tap (Settings or the Today card), never on load.

import { api } from "./api";

export type PushSupport =
  | "supported"
  | "ios-needs-home-screen" // iPhone/iPad Safari: push only works when opened from the Home Screen
  | "unsupported";

export interface PlatformInfo {
  userAgent: string;
  maxTouchPoints: number;
  standalone: boolean;
  hasServiceWorker: boolean;
  hasPushManager: boolean;
  hasNotification: boolean;
}

export function isIos(p: Pick<PlatformInfo, "userAgent" | "maxTouchPoints">): boolean {
  // iPadOS reports itself as a Mac, but with touch points.
  return /iPhone|iPad|iPod/.test(p.userAgent) || (/Macintosh/.test(p.userAgent) && p.maxTouchPoints > 1);
}

export function pushSupport(p: PlatformInfo): PushSupport {
  if (isIos(p) && !p.standalone) return "ios-needs-home-screen";
  return p.hasServiceWorker && p.hasPushManager && p.hasNotification ? "supported" : "unsupported";
}

export function currentPlatform(): PlatformInfo {
  const nav = navigator as Navigator & { standalone?: boolean };
  return {
    userAgent: nav.userAgent,
    maxTouchPoints: nav.maxTouchPoints ?? 0,
    standalone: nav.standalone === true || window.matchMedia("(display-mode: standalone)").matches,
    hasServiceWorker: "serviceWorker" in nav,
    hasPushManager: "PushManager" in window,
    hasNotification: "Notification" in window,
  };
}

/** VAPID public key (base64url) → the bytes PushManager.subscribe expects. */
export function urlBase64ToUint8Array(base64Url: string): Uint8Array<ArrayBuffer> {
  const padding = "=".repeat((4 - (base64Url.length % 4)) % 4);
  const base64 = (base64Url + padding).replace(/-/g, "+").replace(/_/g, "/");
  const raw = atob(base64);
  const out = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
  return out;
}

/** A short label so the user can tell devices apart. */
export function deviceLabel(userAgent: string): string {
  const os = /iPhone/.test(userAgent) ? "iPhone" : /iPad/.test(userAgent) ? "iPad" : /Android/.test(userAgent) ? "Android"
    : /Windows/.test(userAgent) ? "Windows" : /Mac/.test(userAgent) ? "Mac" : /Linux/.test(userAgent) ? "Linux" : "Device";
  const browser = /Edg\//.test(userAgent) ? "Edge" : /Firefox\//.test(userAgent) ? "Firefox" : /Chrome\//.test(userAgent) ? "Chrome"
    : /Safari\//.test(userAgent) ? "Safari" : "Browser";
  return `${browser} on ${os}`;
}

export async function currentSubscription(): Promise<PushSubscription | null> {
  if (!("serviceWorker" in navigator)) return null;
  const reg = await navigator.serviceWorker.getRegistration();
  return (await reg?.pushManager.getSubscription()) ?? null;
}

/** Must be called from a user gesture (button tap). */
export async function enablePush(): Promise<"enabled" | "denied"> {
  const permission = await Notification.requestPermission();
  if (permission !== "granted") return "denied";

  const { publicKey } = await api<{ publicKey: string }>("/push/vapid-public-key");
  const reg = await navigator.serviceWorker.ready;
  const sub =
    (await reg.pushManager.getSubscription()) ??
    (await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: urlBase64ToUint8Array(publicKey) }));

  const json = sub.toJSON();
  await api("/push/subscribe", "POST", {
    endpoint: json.endpoint,
    keys: { p256dh: json.keys?.p256dh, auth: json.keys?.auth },
    deviceLabel: deviceLabel(navigator.userAgent),
  });
  return "enabled";
}

export async function disablePush(): Promise<void> {
  const sub = await currentSubscription();
  if (!sub) return;
  await api("/push/subscribe", "DELETE", { endpoint: sub.endpoint }).catch(() => undefined);
  await sub.unsubscribe();
}
