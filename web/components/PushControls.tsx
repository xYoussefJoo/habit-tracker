"use client";

import { useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useEffect, useState } from "react";
import { api, errorMessage } from "@/lib/api";
import { currentPlatform, currentSubscription, disablePush, enablePush, isIos, pushSupport, type PushSupport } from "@/lib/push";
import { usePushDevices } from "@/lib/queries";

type DeviceState = "checking" | "on" | "off";

function useDevicePush() {
  const [support] = useState<PushSupport>(() => (typeof window === "undefined" ? "unsupported" : pushSupport(currentPlatform())));
  const [permission, setPermission] = useState<NotificationPermission>(() =>
    typeof window !== "undefined" && "Notification" in window ? Notification.permission : "default",
  );
  const [state, setState] = useState<DeviceState>("checking");

  useEffect(() => {
    if (support !== "supported") return;
    currentSubscription()
      .then((s) => setState(s && Notification.permission === "granted" ? "on" : "off"))
      .catch(() => setState("off"));
  }, [support]);

  return { support, permission, setPermission, state: support === "supported" ? state : "off", setState };
}

/** iPhone guidance: push only works after Add to Home Screen + opening from there. */
function IosGuidance() {
  return (
    <div className="rounded-xl bg-surface-2 p-3 text-sm">
      <p className="font-medium">On iPhone, reminders need the app on your Home Screen.</p>
      <ol className="mt-1 list-decimal pl-5 text-muted">
        <li>In Safari, tap the Share button.</li>
        <li>Choose <span className="font-medium text-text">Add to Home Screen</span>.</li>
        <li>Open Daymark from the new icon, then come back here.</li>
      </ol>
    </div>
  );
}

/** Settings: enable/disable on this device + test. */
export function DevicePushPanel() {
  const qc = useQueryClient();
  const devices = usePushDevices();
  const { support, permission, setPermission, state, setState } = useDevicePush();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  async function run(fn: () => Promise<string>) {
    setBusy(true);
    setMessage(null);
    try {
      setMessage(await fn());
    } catch (err) {
      setMessage(errorMessage(err));
    } finally {
      setBusy(false);
      qc.invalidateQueries({ queryKey: ["push-devices"] });
      qc.invalidateQueries({ queryKey: ["inbox"] });
    }
  }

  const enable = () =>
    run(async () => {
      const result = await enablePush();
      setPermission(Notification.permission);
      if (result === "denied") return "Notifications are blocked for this site. You can allow them in your browser's site settings.";
      setState("on");
      return "Notifications are on for this device.";
    });

  const disable = () =>
    run(async () => {
      await disablePush();
      setState("off");
      return "Notifications are off for this device.";
    });

  const test = () =>
    run(async () => {
      const r = await api<{ devices: number; delivered: number; removed: number }>("/push/test", "POST");
      if (r.devices === 0) return "No devices are set up yet. It's in your inbox, though.";
      return `Sent to ${r.delivered} of ${r.devices} device${r.devices === 1 ? "" : "s"}.`;
    });

  return (
    <div className="space-y-3">
      {support === "ios-needs-home-screen" && <IosGuidance />}
      {support === "unsupported" && (
        <p className="text-sm text-muted">This browser can&apos;t receive push notifications. Reminders still appear in your inbox.</p>
      )}
      {support === "supported" && permission === "denied" && (
        <p className="text-sm text-muted">Notifications are blocked for this site. Allow them in your browser&apos;s site settings, then come back.</p>
      )}

      <div className="flex flex-wrap items-center gap-2">
        {support === "supported" && state === "off" && permission !== "denied" && (
          <button type="button" className="btn-primary" disabled={busy} onClick={enable}>
            Enable notifications on this device
          </button>
        )}
        {support === "supported" && state === "on" && (
          <>
            <span className="text-sm font-medium">On for this device</span>
            <button type="button" className="btn-ghost" disabled={busy} onClick={disable}>Turn off here</button>
          </>
        )}
        <button type="button" className="btn-outline" disabled={busy} onClick={test}>Send test</button>
      </div>

      <p className="text-xs text-muted">
        {devices.data ? `${devices.data.count} device${devices.data.count === 1 ? "" : "s"} set up.` : ""}
      </p>
      {message && <p role="status" className="text-sm">{message}</p>}
    </div>
  );
}

const DISMISS_KEY = "habits.remindersCardDismissed";

function readDismissed(): boolean {
  try {
    return localStorage.getItem(DISMISS_KEY) === "1";
  } catch {
    return false;
  }
}

/** Today: a one-time, dismissible invitation. Permission is only requested when "Turn on" is tapped. */
export function EnableRemindersCard() {
  const qc = useQueryClient();
  const devices = usePushDevices();
  const { support, permission, state, setState } = useDevicePush();
  const [dismissed, setDismissed] = useState(readDismissed);
  const [error, setError] = useState<string | null>(null);

  const iosHint = typeof window !== "undefined" && isIos({ userAgent: navigator.userAgent, maxTouchPoints: navigator.maxTouchPoints });
  const show =
    !dismissed && devices.data?.count === 0 && state === "off" && permission === "default" &&
    (support === "supported" || (support === "ios-needs-home-screen" && iosHint));
  if (!show) return null;

  function dismiss() {
    try {
      localStorage.setItem(DISMISS_KEY, "1");
    } catch {
      /* private mode: just hide for now */
    }
    setDismissed(true);
  }

  return (
    <section aria-label="Reminders" className="card mb-5 p-4">
      <p className="font-medium">Get gentle reminders?</p>
      <p className="mt-1 text-sm text-muted">A nudge at the times you choose for each habit. You can change or turn them off any time.</p>
      {support === "ios-needs-home-screen" ? (
        <div className="mt-3"><IosGuidance /></div>
      ) : (
        <div className="mt-3 flex flex-wrap gap-2">
          <button
            type="button"
            className="btn-primary"
            onClick={() =>
              enablePush()
                .then((r) => {
                  if (r === "enabled") setState("on");
                  else dismiss();
                  qc.invalidateQueries({ queryKey: ["push-devices"] });
                })
                .catch((e) => setError(errorMessage(e)))
            }
          >
            Turn on
          </button>
          <button type="button" className="btn-ghost" onClick={dismiss}>Not now</button>
          <Link href="/settings" className="btn-ghost">Settings</Link>
        </div>
      )}
      {error && <p role="alert" className="mt-2 text-sm text-danger">{error}</p>}
    </section>
  );
}
