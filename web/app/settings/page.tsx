"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useMemo, useState } from "react";
import { DevicePushPanel } from "@/components/PushControls";
import { LoadState, PageHeader, Section } from "@/components/ui";
import { api, errorMessage, refreshAntiforgery } from "@/lib/api";
import { DAY_NAMES } from "@/lib/dates";
import { useMe, useSaveSettings, useSettings } from "@/lib/queries";
import { formatWeekDays, orderedDays, parseWeekDays, shortDay } from "@/lib/schedule";
import type { DayName, Settings } from "@/lib/types";

function Toggle({ label, hint, checked, onChange, children }: { label: string; hint: string; checked: boolean; onChange: (v: boolean) => void; children?: React.ReactNode }) {
  const id = `t-${label.replace(/\W+/g, "-").toLowerCase()}`;
  return (
    <div className="flex flex-wrap items-center justify-between gap-2">
      <label htmlFor={id} className="flex min-w-0 flex-1 cursor-pointer items-start gap-3">
        <input id={id} type="checkbox" className="mt-1 size-4 accent-accent" checked={checked} onChange={(e) => onChange(e.target.checked)} />
        <span>
          <span className="block text-sm font-medium">{label}</span>
          <span className="block text-xs text-muted">{hint}</span>
        </span>
      </label>
      {checked && children}
    </div>
  );
}

function TimeInput({ id, label, value, onChange }: { id: string; label: string; value: string | null; onChange: (v: string | null) => void }) {
  return (
    <>
      <label htmlFor={id} className="sr-only">{label}</label>
      <input id={id} type="time" className="input w-32" value={value?.slice(0, 5) ?? ""} onChange={(e) => onChange(e.target.value ? `${e.target.value}:00` : null)} />
    </>
  );
}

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
          </div>
        </Section>

        <Section title="Notifications">
          <div id="notifications" className="card space-y-5 p-4">
            <DevicePushPanel />
            <hr className="border-border" />
            <fieldset className="space-y-3">
              <legend className="label">What to send</legend>
              <Toggle label="Habit reminders" hint="At each habit's reminder time (set it in Manage). Skipped if it's already done." checked={form.notifyHabitReminders} onChange={(v) => set({ notifyHabitReminders: v })} />
              <Toggle label="Evening planning nudge" hint="&quot;Plan tomorrow?&quot;" checked={form.notifyPlanningNudge} onChange={(v) => set({ notifyPlanningNudge: v })}>
                <TimeInput id="plan-at" label="Planning nudge time" value={form.planningNudgeAt} onChange={(v) => set({ planningNudgeAt: v })} />
              </Toggle>
              <Toggle label="Daily review" hint="&quot;Here's your day&quot;" checked={form.notifyDailyReview} onChange={(v) => set({ notifyDailyReview: v })}>
                <TimeInput id="review-at" label="Daily review time" value={form.dailyReviewAt} onChange={(v) => set({ dailyReviewAt: v })} />
              </Toggle>
              <Toggle label="Forgotten timer" hint="When a focus session keeps running." checked={form.notifyForgottenTimer} onChange={(v) => set({ notifyForgottenTimer: v })}>
                <label htmlFor="timer-hours" className="sr-only">Hours before the forgotten-timer reminder</label>
                <span className="flex items-center gap-2 text-sm text-muted">
                  after
                  <input id="timer-hours" type="number" min={1} max={24} className="input w-20" value={form.forgottenTimerHours}
                    onChange={(e) => set({ forgottenTimerHours: Number(e.target.value) || 1 })} />
                  hours
                </span>
              </Toggle>
              <Toggle label="Weekly summary" hint="09:00 on the first day of your week." checked={form.notifyWeeklySummary} onChange={(v) => set({ notifyWeeklySummary: v })} />
            </fieldset>
            <fieldset>
              <legend className="label">Quiet hours</legend>
              <p className="mb-2 text-xs text-muted">Nothing buzzes in this window. Anything due waits until it ends; several waiting reminders arrive as one.</p>
              <div className="flex flex-wrap items-center gap-2">
                <TimeInput id="quiet-start" label="Quiet hours start" value={form.quietHoursStart} onChange={(v) => set({ quietHoursStart: v })} />
                <span className="text-sm text-muted">to</span>
                <TimeInput id="quiet-end" label="Quiet hours end" value={form.quietHoursEnd} onChange={(v) => set({ quietHoursEnd: v })} />
                {(form.quietHoursStart || form.quietHoursEnd) && (
                  <button type="button" className="btn-ghost" onClick={() => set({ quietHoursStart: null, quietHoursEnd: null })}>Clear</button>
                )}
              </div>
            </fieldset>
          </div>
        </Section>

        <div className="mb-6 flex items-center gap-3">
          <button type="submit" className="btn-primary" disabled={save.isPending}>{save.isPending ? "Saving…" : "Save settings"}</button>
          {status && <p role="status" className="text-sm text-muted">{status}</p>}
        </div>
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
          {me.data?.autoLogin ? (
            <p className="text-sm text-muted">
              Login is switched off on this server, so anyone with the link can open Daymark.
              Turn it back on by setting <code className="text-text">Auth:Disabled</code> to <code className="text-text">false</code>.
            </p>
          ) : (
            <>
              <p className="text-sm text-muted">Signed in as <span className="font-medium text-text">{me.data?.email}</span></p>
              <button type="button" className="btn-outline" onClick={signOut}>Sign out</button>
            </>
          )}
        </div>
      </Section>
    </>
  );
}

