"use client";

import Link from "next/link";
import { useState } from "react";
import { ApiError, errorMessage } from "@/lib/api";
import { useActiveSession, useAreas, useDay, useDeleteSession, useHabits, useSessionAction, useStartSession } from "@/lib/queries";
import { formatClock, formatMinutes } from "@/lib/timer";
import type { SessionLinks } from "@/lib/types";
import { useElapsed } from "@/lib/useNow";
import { LoadState, PageHeader } from "./ui";

/** Encodes the "what" picker: habit:<id> | task:<id> | "" */
export function parseTarget(value: string): Pick<SessionLinks, "habitId" | "taskId"> {
  if (value.startsWith("habit:")) return { habitId: value.slice(6), taskId: null };
  if (value.startsWith("task:")) return { habitId: null, taskId: value.slice(5) };
  return { habitId: null, taskId: null };
}

export function FocusView({ habit, task }: { habit: string | null; task: string | null }) {
  const active = useActiveSession();

  return (
    <>
      <PageHeader title="Focus">
        <Link href="/sessions" className="btn-outline">History</Link>
      </PageHeader>
      {active.isPending ? (
        <LoadState isPending error={null} />
      ) : active.data ? (
        <ActiveTimer />
      ) : (
        <StartForm initialTarget={habit ? `habit:${habit}` : task ? `task:${task}` : ""} />
      )}
    </>
  );
}

function ActiveTimer() {
  const active = useActiveSession();
  const action = useSessionAction();
  const discard = useDeleteSession();
  const [finishing, setFinishing] = useState(false);
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const s = active.data!;
  const elapsed = useElapsed(s, active.dataUpdatedAt);
  const paused = s.state === "Paused";

  const run = (p: Promise<unknown>) => {
    setError(null);
    p.catch((e) => setError(errorMessage(e)));
  };

  return (
    // Hero card: cream serif digits on forest, amber underline while running (4.8:1 on the forest track).
    <section className="hero px-6 py-8 text-center" aria-label="Current session">
      <p className="text-sm font-medium text-hero-muted">{s.label ?? "Focus time"}</p>
      <p role="timer" aria-label={`Elapsed ${formatMinutes(elapsed)}`} className={`display mt-3 text-7xl font-semibold tabular-nums sm:text-8xl ${paused ? "text-hero-muted" : ""}`}>
        {formatClock(elapsed)}
      </p>
      {/* Amber timer highlight: solid while running, a quiet track when paused (the label says which). */}
      <span aria-hidden="true" className={`mx-auto mt-3 mb-5 block h-1.5 w-28 rounded-full ${paused ? "bg-hero-track" : "bg-highlight"}`} />
      <p className="mb-7 inline-flex items-center gap-2 text-sm font-semibold" aria-live="polite">
        <span aria-hidden="true" className={`size-2 rounded-full ${paused ? "bg-hero-muted" : "animate-pulse bg-highlight"}`} />
        {paused ? "Paused" : "Running"}
      </p>

      {error && <p role="alert" className="mx-auto mb-4 max-w-md rounded-xl bg-surface px-3 py-2 text-sm text-danger">{error}</p>}

      {!finishing ? (
        <div className="flex flex-wrap justify-center gap-2">
          {paused ? (
            <button type="button" className="btn-hero-primary min-w-32" disabled={action.isPending} onClick={() => run(action.mutateAsync({ id: s.id, action: "resume" }))}>
              Resume
            </button>
          ) : (
            <button type="button" className="btn-on-hero min-w-32" disabled={action.isPending} onClick={() => run(action.mutateAsync({ id: s.id, action: "pause" }))}>
              Pause
            </button>
          )}
          <button type="button" className="btn-hero-primary min-w-32" onClick={() => { setNote(s.note ?? ""); setFinishing(true); }}>
            Finish
          </button>
        </div>
      ) : (
        <form
          className="mx-auto max-w-md space-y-3 text-left"
          onSubmit={(e) => {
            e.preventDefault();
            run(action.mutateAsync({ id: s.id, action: "finish", note: note.trim() || null }).then(() => setFinishing(false)));
          }}
        >
          <label htmlFor="finish-note" className="mb-1 block text-sm font-medium text-hero-fg">How did it go? <span className="font-normal text-hero-muted">(optional)</span></label>
          <textarea id="finish-note" className="input min-h-20 py-2" value={note} maxLength={2000} onChange={(e) => setNote(e.target.value)} autoFocus />
          <div className="flex flex-wrap gap-2">
            <button type="submit" className="btn-hero-primary" disabled={action.isPending}>Save and finish</button>
            <button type="button" className="btn-on-hero" onClick={() => setFinishing(false)}>Back</button>
            <button
              type="button"
              className="btn-on-hero ml-auto"
              onClick={() => { if (confirm("Discard this session? Its time won't be saved.")) run(discard.mutateAsync(s.id)); }}
            >
              Discard
            </button>
          </div>
        </form>
      )}
    </section>
  );
}

function StartForm({ initialTarget }: { initialTarget: string }) {
  const habits = useHabits(false);
  const areas = useAreas();
  const day = useDay(null);
  const start = useStartSession();
  const [target, setTarget] = useState(initialTarget);
  const [areaId, setAreaId] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [openConflict, setOpenConflict] = useState(false);

  const openTasks = [...(day.data?.stillOpenFromEarlier ?? []), ...(day.data?.tasks ?? [])].filter((t) => t.status === "Open");

  async function begin(finishOpen: boolean) {
    setError(null);
    try {
      await start.mutateAsync({ links: { ...parseTarget(target), areaId: areaId || null }, note: note.trim() || null, finishOpen });
      setOpenConflict(false);
    } catch (err) {
      // Rule 5: another session is open (e.g. started on another device) — ask first.
      if (err instanceof ApiError && err.code === "session_open") setOpenConflict(true);
      else setError(errorMessage(err));
    }
  }

  return (
    <section className="card space-y-4 p-5" aria-label="Start a session">
      {day.data && day.data.focusMinutes > 0 && (
        <p className="rounded-xl bg-accent-soft px-3 py-2 text-sm">
          {day.data.focusMinutes} min of focus today so far.
        </p>
      )}
      <div>
        <label htmlFor="focus-target" className="label">What are you focusing on?</label>
        <select id="focus-target" className="input" value={target} onChange={(e) => setTarget(e.target.value)}>
          <option value="">Just focus (no link)</option>
          {habits.data && habits.data.length > 0 && (
            <optgroup label="Habits">
              {habits.data.map((h) => (
                <option key={h.id} value={`habit:${h.id}`}>
                  {h.title}{h.kind === "Timed" ? ` (${h.targetMinutes} min goal)` : ""}
                </option>
              ))}
            </optgroup>
          )}
          {openTasks.length > 0 && (
            <optgroup label="Open tasks">
              {openTasks.map((t) => (
                <option key={t.id} value={`task:${t.id}`}>{t.title}</option>
              ))}
            </optgroup>
          )}
        </select>
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <div>
          <label htmlFor="focus-area" className="label">Area <span className="font-normal text-muted">(optional)</span></label>
          <select id="focus-area" className="input" value={areaId} onChange={(e) => setAreaId(e.target.value)}>
            <option value="">None</option>
            {areas.data?.filter((a) => !a.isArchived).map((a) => (
              <option key={a.id} value={a.id}>{a.name}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="focus-note" className="label">Intention <span className="font-normal text-muted">(optional)</span></label>
          <input id="focus-note" className="input" value={note} maxLength={2000} onChange={(e) => setNote(e.target.value)} placeholder="Finish chapter 3" />
        </div>
      </div>

      {error && <p role="alert" className="text-sm text-danger">{error}</p>}

      {openConflict ? (
        <div role="alertdialog" aria-labelledby="conflict-title" className="rounded-xl border border-warn bg-warn-soft p-4">
          <p id="conflict-title" className="font-medium">Another session is still running.</p>
          <p className="mt-1 text-sm text-muted">Finish it and start this one?</p>
          <div className="mt-3 flex flex-wrap gap-2">
            <button type="button" className="btn-primary" disabled={start.isPending} onClick={() => begin(true)}>Finish it and start</button>
            <button type="button" className="btn-ghost" onClick={() => setOpenConflict(false)}>Keep the current one</button>
          </div>
        </div>
      ) : (
        <button type="button" className="btn-primary w-full py-3 text-base" disabled={start.isPending} onClick={() => begin(false)}>
          {start.isPending ? "Starting…" : "Start focus"}
        </button>
      )}
    </section>
  );
}
