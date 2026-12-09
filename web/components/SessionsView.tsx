"use client";

import Link from "next/link";
import { useState } from "react";
import { ApiError, errorMessage } from "@/lib/api";
import { addDays, formatDay, relativeDay, weekStart as weekStartOf } from "@/lib/dates";
import { useAreas, useDay, useDeleteSession, useHabits, useSaveSession, useSessions, useSettings } from "@/lib/queries";
import { formatMinutes, localTime } from "@/lib/timer";
import type { IsoDate, Session, SessionInput } from "@/lib/types";
import { parseTarget } from "./FocusView";
import { LoadState, NavArrow, PageHeader } from "./ui";

export function SessionsView({ week }: { week: IsoDate | null }) {
  const day = useDay(null);
  const settings = useSettings();
  if (!day.data || !settings.data) return <LoadState isPending={day.isPending || settings.isPending} error={day.error ?? settings.error} />;
  const start = weekStartOf(week ?? day.data.today, settings.data.weekStartsOn);
  return <SessionsWeek start={start} today={day.data.today} isCurrent={!week} />;
}

function SessionsWeek({ start, today, isCurrent }: { start: IsoDate; today: IsoDate; isCurrent: boolean }) {
  const end = addDays(start, 6);
  const sessions = useSessions(start, end);
  const [adding, setAdding] = useState(false);
  const [editing, setEditing] = useState<string | null>(null);

  const byDate = new Map<IsoDate, Session[]>();
  for (const s of sessions.data ?? []) byDate.set(s.localDate, [...(byDate.get(s.localDate) ?? []), s]);
  const total = (sessions.data ?? []).reduce((sum, s) => sum + s.durationSeconds, 0);

  return (
    <>
      <PageHeader title="Focus history">
        <div className="flex items-center gap-2">
          <NavArrow href={`/sessions?week=${addDays(start, -7)}`} dir="prev" label="Previous week" />
          {!isCurrent && <Link href="/sessions" className="btn-outline">This week</Link>}
          <NavArrow href={`/sessions?week=${addDays(start, 7)}`} dir="next" label="Next week" />
        </div>
      </PageHeader>

      <div className="card mb-5 flex flex-wrap items-center justify-between gap-3 p-4">
        <div>
          <p className="text-sm text-muted">{formatDay(start)} – {formatDay(end)}</p>
          <p className="text-lg font-semibold">{formatMinutes(total)} of focus</p>
        </div>
        {!adding && <button type="button" className="btn-primary" onClick={() => setAdding(true)}>+ Add manually</button>}
      </div>

      {adding && (
        <div className="card mb-5">
          <SessionForm today={today} onDone={() => setAdding(false)} />
        </div>
      )}

      {sessions.isPending || sessions.error ? (
        <LoadState isPending={sessions.isPending} error={sessions.error} />
      ) : byDate.size === 0 ? (
        <p className="card p-4 text-sm text-muted">No focus sessions this week yet.</p>
      ) : (
        [...byDate.entries()].map(([date, list]) => (
          <section key={date} className="mb-5" aria-label={relativeDay(date, today)}>
            <h2 className="mb-2 text-sm font-semibold uppercase tracking-wide text-muted">
              {relativeDay(date, today)} · {formatMinutes(list.reduce((s, x) => s + x.durationSeconds, 0))}
            </h2>
            <ul className="card divide-y divide-border">
              {list.map((s) =>
                editing === s.id ? (
                  <li key={s.id}>
                    <SessionForm session={s} today={today} onDone={() => setEditing(null)} />
                  </li>
                ) : (
                  <SessionRow key={s.id} session={s} onEdit={() => setEditing(s.id)} />
                ),
              )}
            </ul>
          </section>
        ))
      )}
    </>
  );
}

function SessionRow({ session: s, onEdit }: { session: Session; onEdit: () => void }) {
  const del = useDeleteSession();
  const open = s.state !== "Finished";
  return (
    <li className="flex items-start gap-3 p-3">
      <div className="min-w-0 flex-1">
        <p className="font-medium">
          {localTime(s.startedAtLocal)}–{open ? "now" : localTime(s.endedAtLocal)}
          <span className="ml-2 font-normal text-muted">{formatMinutes(s.durationSeconds)}</span>
        </p>
        <p className="text-sm text-muted">
          {s.label ?? "No link"}
          {s.isManual && " · added manually"}
          {open && ` · ${s.state.toLowerCase()}`}
        </p>
        {s.note && <p className="mt-1 text-sm italic text-muted">“{s.note}”</p>}
      </div>
      {open ? (
        <Link href="/focus" className="btn-outline">Open</Link>
      ) : (
        <>
          <button type="button" className="btn-ghost" onClick={onEdit}>Edit</button>
          <button
            type="button"
            className="btn-ghost text-danger"
            disabled={del.isPending}
            onClick={() => { if (confirm("Delete this session?")) del.mutate(s.id); }}
          >
            Delete
          </button>
        </>
      )}
    </li>
  );
}

/** Add or edit a finished session in local wall time. An end time earlier than the start means the next day. */
function SessionForm({ session, today, onDone }: { session?: Session; today: IsoDate; onDone: () => void }) {
  const habits = useHabits(true);
  const areas = useAreas();
  const save = useSaveSession();
  const [date, setDate] = useState<IsoDate>(session?.startedAtLocal.slice(0, 10) ?? today);
  const [from, setFrom] = useState(localTime(session?.startedAtLocal ?? null) || "09:00");
  const [to, setTo] = useState(localTime(session?.endedAtLocal ?? null) || "10:00");
  const [target, setTarget] = useState(session?.habitId ? `habit:${session.habitId}` : session?.taskId ? `task:${session.taskId}` : "");
  const [areaId, setAreaId] = useState(session?.areaId ?? "");
  const [note, setNote] = useState(session?.note ?? "");
  const [error, setError] = useState<string | null>(null);
  const [overlap, setOverlap] = useState(false);

  function input(): SessionInput {
    const endDate = to <= from ? addDays(date, 1) : date;
    return {
      startLocal: `${date}T${from}:00`,
      endLocal: `${endDate}T${to}:00`,
      ...parseTarget(target),
      areaId: areaId || null,
      note: note.trim() || null,
    };
  }

  async function submit(force: boolean) {
    setError(null);
    try {
      await save.mutateAsync({ id: session?.id, input: input(), force });
      onDone();
    } catch (err) {
      // Rule 7: overlap is a warning the user can override.
      if (err instanceof ApiError && err.code === "session_overlap") setOverlap(true);
      else setError(errorMessage(err));
    }
  }

  const idp = session?.id ?? "new";
  const linkedTask = session?.taskId;

  return (
    <form
      className="space-y-4 p-4"
      aria-label={session ? "Edit session" : "Add a session"}
      onSubmit={(e) => {
        e.preventDefault();
        submit(false);
      }}
    >
      <div className="grid gap-4 sm:grid-cols-3">
        <div>
          <label htmlFor={`${idp}-date`} className="label">Date</label>
          <input id={`${idp}-date`} type="date" className="input" required max={today} value={date} onChange={(e) => setDate(e.target.value)} />
        </div>
        <div>
          <label htmlFor={`${idp}-from`} className="label">Start</label>
          <input id={`${idp}-from`} type="time" className="input" required value={from} onChange={(e) => setFrom(e.target.value)} />
        </div>
        <div>
          <label htmlFor={`${idp}-to`} className="label">End</label>
          <input id={`${idp}-to`} type="time" className="input" required value={to} onChange={(e) => setTo(e.target.value)} />
          {to <= from && <p className="mt-1 text-xs text-muted">Ends the next day.</p>}
        </div>
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <div>
          <label htmlFor={`${idp}-target`} className="label">Linked to</label>
          <select id={`${idp}-target`} className="input" value={target} onChange={(e) => setTarget(e.target.value)}>
            <option value="">No link</option>
            {linkedTask && <option value={`task:${linkedTask}`}>Task: {session?.label}</option>}
            {habits.data?.filter((h) => !h.isArchived || `habit:${h.id}` === target).map((h) => (
              <option key={h.id} value={`habit:${h.id}`}>{h.title}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor={`${idp}-area`} className="label">Area</label>
          <select id={`${idp}-area`} className="input" value={areaId} onChange={(e) => setAreaId(e.target.value)}>
            <option value="">None</option>
            {areas.data?.map((a) => (
              <option key={a.id} value={a.id}>{a.name}</option>
            ))}
          </select>
        </div>
      </div>
      <div>
        <label htmlFor={`${idp}-note`} className="label">Note <span className="font-normal text-muted">(optional)</span></label>
        <input id={`${idp}-note`} className="input" maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />
      </div>

      {error && <p role="alert" className="text-sm text-danger">{error}</p>}
      {overlap ? (
        <div role="alertdialog" aria-labelledby={`${idp}-overlap`} className="rounded-xl border border-warn bg-warn-soft p-3">
          <p id={`${idp}-overlap`} className="text-sm font-medium">This overlaps another session.</p>
          <div className="mt-2 flex gap-2">
            <button type="button" className="btn-primary" disabled={save.isPending} onClick={() => submit(true)}>Save anyway</button>
            <button type="button" className="btn-ghost" onClick={() => setOverlap(false)}>Change times</button>
          </div>
        </div>
      ) : (
        <div className="flex gap-2">
          <button type="submit" className="btn-primary" disabled={save.isPending}>{session ? "Save" : "Add session"}</button>
          <button type="button" className="btn-ghost" onClick={onDone}>Cancel</button>
        </div>
      )}
    </form>
  );
}
