"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useMemo, useState } from "react";
import { LoadState, PageHeader, Section } from "@/components/ui";
import { api, errorMessage, refreshAntiforgery } from "@/lib/api";
import { DAY_NAMES } from "@/lib/dates";
import { useMe, useSaveSettings, useSettings } from "@/lib/queries";
import { formatWeekDays, orderedDays, parseWeekDays, shortDay } from "@/lib/schedule";
import type { DayName, Settings } from "@/lib/types";

// Phase 2 covers the planning settings and sign-out. Quiet hours, notification
// toggles, export and "enable notifications on this device" arrive in Phase 4/5.
export default function SettingsPage() {
  const settings = useSettings();
  if (!settings.data) return <LoadState isPending={settings.isPending} error={settings.error} />;
  return <SettingsForm initial={settings.data} />;
}

function SettingsForm({ initial }: { initial: Settings }) {
  const me = useMe();
  const save = useSaveSettings();
  const router = useRouter();
  const qc = useQueryClient();
  const [form, setForm] = useState<Settings>(initial);
  const [status, setStatus] = useState<string | null>(null);
  const zones = useMemo(() => (typeof Intl.supportedValuesOf === "function" ? Intl.supportedValuesOf("timeZone") : []), []);

  const workDays = parseWeekDays(form.workDays);
  const set = (changes: Partial<Settings>) => setForm({ ...form, ...changes });

  async function signOut() {
    await api("/auth/logout", "POST").catch(() => undefined);
    await refreshAntiforgery();
    qc.clear();
    router.replace("/login");
  }

  return (
    <>
      <PageHeader title="Settings" />
      <form
        onSubmit={(e) => {
          e.preventDefault();
          setStatus(null);
          save.mutateAsync(form).then(() => setStatus("Saved.")).catch((err) => setStatus(errorMessage(err)));
        }}
      >
        <Section title="Your day">
          <div className="card space-y-4 p-4">
            <div>
              <label htmlFor="tz" className="label">Time zone</label>
              <select id="tz" className="input" value={form.timeZone} onChange={(e) => set({ timeZone: e.target.value })}>
                {!zones.includes(form.timeZone) && <option value={form.timeZone}>{form.timeZone}</option>}
                {zones.map((z) => (
                  <option key={z} value={z}>{z}</option>
                ))}
              </select>
            </div>
            <div className="grid gap-4 sm:grid-cols-2">
              <div>
                <label htmlFor="daystart" className="label">Day starts at</label>
                <input id="daystart" type="time" className="input" value={form.dayStartsAt.slice(0, 5)} onChange={(e) => set({ dayStartsAt: `${e.target.value}:00` })} required />
                <p className="mt-1 text-xs text-muted">Anything before this still counts as the previous day.</p>
              </div>
              <div>
                <label htmlFor="weekstart" className="label">Week starts on</label>
                <select id="weekstart" className="input" value={form.weekStartsOn} onChange={(e) => set({ weekStartsOn: e.target.value as DayName })}>
                  {DAY_NAMES.map((d) => (
                    <option key={d} value={d}>{d}</option>
                  ))}
                </select>
              </div>
            </div>
            <fieldset>
              <legend className="label">Work days</legend>
              <p className="mb-2 text-xs text-muted">Used by habits scheduled on &quot;Work days&quot;.</p>
              <div className="flex flex-wrap gap-1.5">
                {orderedDays(form.weekStartsOn).map((d) => (
                  <button
                    key={d}
                    type="button"
                    aria-pressed={workDays.includes(d)}
                    onClick={() => set({ workDays: formatWeekDays(workDays.includes(d) ? workDays.filter((x) => x !== d) : [...workDays, d]) })}
                    className="btn-outline min-w-12 px-2 aria-pressed:border-accent aria-pressed:bg-accent aria-pressed:text-accent-fg"
                  >
                    {shortDay(d)}
                  </button>
                ))}
              </div>
            </fieldset>
            <div className="flex items-center gap-3">
              <button type="submit" className="btn-primary" disabled={save.isPending}>{save.isPending ? "Saving…" : "Save"}</button>
              {status && <p role="status" className="text-sm text-muted">{status}</p>}
            </div>
          </div>
        </Section>
      </form>

      <Section title="Your data">
        <div className="card flex flex-wrap items-center justify-between gap-3 p-4">
          <p className="text-sm text-muted">Download everything: habits, entries, tasks and focus sessions.</p>
          <div className="flex gap-2">
            {/* Same-origin GET with the auth cookie; the API sends Content-Disposition: attachment. */}
            <a href="/api/export?format=json" download className="btn-outline">JSON</a>
            <a href="/api/export?format=csv" download className="btn-outline">CSV (zip)</a>
          </div>
        </div>
      </Section>

      <Section title="Account">
        <div className="card flex flex-wrap items-center justify-between gap-3 p-4">
          <p className="text-sm text-muted">Signed in as <span className="font-medium text-text">{me.data?.email}</span></p>
          <button type="button" className="btn-outline" onClick={signOut}>Sign out</button>
        </div>
      </Section>
    </>
  );
}

