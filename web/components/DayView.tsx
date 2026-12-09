"use client";

import Link from "next/link";
import { useState } from "react";
import { errorMessage } from "@/lib/api";
import { addDays, relativeDay } from "@/lib/dates";
import {
  useClearEntry,
  useDay,
  useDeleteTask,
  useMoveTaskToToday,
  useSaveTask,
  useSetEntry,
  useSettings,
} from "@/lib/queries";
import { describeSchedule } from "@/lib/schedule";
import type { DayHabit, Entry, Habit, IsoDate, Task, TaskInput, WeeklyHabit } from "@/lib/types";
import { EnableRemindersCard } from "./PushControls";
import { CheckButton, LoadState, NavArrow, PageHeader, ProgressSummary, Section } from "./ui";

const taskInput = (t: Task, changes: Partial<TaskInput>): TaskInput => ({
  title: t.title,
  localDate: t.localDate,
  areaId: t.areaId,
  estimatedMinutes: t.estimatedMinutes,
  status: t.status,
  note: t.note,
  sortOrder: t.sortOrder,
  ...changes,
});

export function DayView({ date }: { date: IsoDate | null }) {
  const day = useDay(date);
  const settings = useSettings();
  const [actionError, setActionError] = useState<string | null>(null);

  if (!day.data) return <LoadState isPending={day.isPending} error={day.error} />;

  const d = day.data;
  const isToday = d.date === d.today;
  const isFuture = d.date > d.today;
  const workDays = settings.data?.workDays ?? "None";
  const planned = d.habits.filter((h) => h.isPlanned);
  const unplanned = d.habits.filter((h) => !h.isPlanned);

  return (
    <>
      <PageHeader title={relativeDay(d.date, d.today)}>
        <div className="flex items-center gap-2">
          <NavArrow href={`/day?date=${addDays(d.date, -1)}`} dir="prev" label="Previous day" />
          {!isToday && (
            <Link href="/" className="btn-outline">
              Today
            </Link>
          )}
          <NavArrow href={`/day?date=${addDays(d.date, 1)}`} dir="next" label="Next day" />
        </div>
      </PageHeader>

      <ProgressSummary totals={d.totals} scope="day" />

      {isToday && <EnableRemindersCard />}

      {(isToday || d.focusMinutes > 0) && (
        <div className="mb-5 flex flex-wrap items-center gap-3">
          {isToday && (
            <Link href="/focus" className="btn-primary">
              Start focus
            </Link>
          )}
          {d.focusMinutes > 0 && (
            <Link href={`/sessions?week=${d.date}`} className="text-sm text-muted underline-offset-2 hover:underline">
              {d.focusMinutes} min of focus{isToday ? " today" : ""} · history
            </Link>
          )}
        </div>
      )}

      {actionError && (
        <p role="alert" className="card mb-4 border-danger p-3 text-sm text-danger">
          {actionError}
        </p>
      )}

      {isToday && d.stillOpenFromEarlier.length > 0 && (
        <Section title="Still open from earlier">
          <ul className="card divide-y divide-border bg-warn-soft/40">
            {d.stillOpenFromEarlier.map((t) => (
              <TaskRow key={t.id} task={t} showDate today={d.today} onError={setActionError} />
            ))}
          </ul>
        </Section>
      )}

      <Section title="Habits">
        {planned.length === 0 ? (
          <p className="card p-4 text-sm text-muted">No habits planned for this day.</p>
        ) : (
          <ul className="card divide-y divide-border">
            {planned.map((h) => (
              <HabitRow key={h.habit.id} item={h} date={d.date} disabled={isFuture} canFocus={isToday} workDays={workDays} onError={setActionError} />
            ))}
          </ul>
        )}
      </Section>

      {d.weekly.length > 0 && (
        <Section title="This week">
          <ul className="card divide-y divide-border">
            {d.weekly.map((w) => (
              <WeeklyRow key={w.habit.id} item={w} date={d.date} disabled={isFuture} canFocus={isToday} onError={setActionError} />
            ))}
          </ul>
        </Section>
      )}

      <Section title="Tasks">
        <ul className="card divide-y divide-border">
          {d.tasks.map((t) => (
            <TaskRow key={t.id} task={t} today={d.today} onError={setActionError} />
          ))}
          <li className="p-3">
            <AddTask date={d.date} onError={setActionError} />
          </li>
        </ul>
      </Section>

      {unplanned.length > 0 && !isFuture && (
        <details className="mb-6">
          <summary className="cursor-pointer text-sm font-semibold uppercase tracking-wide text-muted">
            Not planned for this day ({unplanned.length})
          </summary>
          <p className="mt-2 mb-2 text-sm text-muted">Doing one anyway counts as a bonus.</p>
          <ul className="card divide-y divide-border">
            {unplanned.map((h) => (
              <HabitRow key={h.habit.id} item={h} date={d.date} canFocus={isToday} workDays={workDays} onError={setActionError} />
            ))}
          </ul>
        </details>
      )}
    </>
  );
}

function entryLabel(entry: Entry | null) {
  if (!entry) return null;
  if (entry.status === "Skipped") return "Rest day";
  return entry.source === "FocusSession" ? "Done (focus session)" : "Done";
}

function HabitRow({
  item,
  date,
  disabled,
  canFocus,
  workDays,
  onError,
}: {
  item: DayHabit;
  date: IsoDate;
  disabled?: boolean;
  canFocus: boolean;
  workDays: string;
  onError: (msg: string | null) => void;
}) {
  const h = item.habit;
  // Timed habits show progress toward the target; sessions complete them automatically (rule 4).
  const detail =
    h.kind === "Timed" && h.targetMinutes
      ? `${item.focusMinutes} of ${h.targetMinutes} min${h.goal ? ` · ${h.goal}` : ""}`
      : (h.goal ?? describeSchedule(h.currentSchedule, workDays));
  return (
    <HabitLine
      habit={h}
      entry={item.entry}
      date={date}
      disabled={disabled}
      canFocus={canFocus}
      detail={detail}
      progress={h.kind === "Timed" && h.targetMinutes ? { done: Math.min(item.focusMinutes, h.targetMinutes), target: h.targetMinutes, continuous: true } : undefined}
      onError={onError}
    />
  );
}

function WeeklyRow({
  item,
  date,
  disabled,
  canFocus,
  onError,
}: {
  item: WeeklyHabit;
  date: IsoDate;
  disabled?: boolean;
  canFocus: boolean;
  onError: (msg: string | null) => void;
}) {
  return (
    <HabitLine
      habit={item.habit}
      entry={item.entry}
      date={date}
      disabled={disabled}
      canFocus={canFocus}
      detail={`${item.done} of ${item.target} this week`}
      progress={{ done: item.done, target: item.target }}
      onError={onError}
    />
  );
}

function HabitLine({
  habit,
  entry,
  date,
  disabled,
  canFocus,
  detail,
  progress,
  onError,
}: {
  habit: Habit;
  entry: Entry | null;
  date: IsoDate;
  disabled?: boolean;
  canFocus: boolean;
  detail: string;
  progress?: { done: number; target: number; continuous?: boolean };
  onError: (msg: string | null) => void;
}) {
  const setEntry = useSetEntry();
  const clearEntry = useClearEntry();
  const [menuOpen, setMenuOpen] = useState(false);
  const [noteOpen, setNoteOpen] = useState(false);
  const [note, setNote] = useState(entry?.note ?? "");
  const busy = setEntry.isPending || clearEntry.isPending;
  const isDone = entry?.status === "Done";
  const label = entryLabel(entry);

  const run = (p: Promise<unknown>) => {
    onError(null);
    p.catch((e) => onError(errorMessage(e)));
  };

  const toggle = () =>
    run(isDone ? clearEntry.mutateAsync({ habitId: habit.id, date }) : setEntry.mutateAsync({ habitId: habit.id, date, status: "Done", note: entry?.note }));

  return (
    <li className="p-3">
      <div className="flex items-center gap-3">
        <CheckButton checked={isDone} onClick={toggle} disabled={disabled || busy} label={`${isDone ? "Undo" : "Mark"} ${habit.title}${isDone ? "" : " done"}`} />
        <div className="min-w-0 flex-1">
          <p className={`font-medium ${entry?.status === "Skipped" ? "text-muted" : ""}`}>{habit.title}</p>
          <p className="truncate text-sm text-muted">
            {label && <span className="font-medium text-text">{label} · </span>}
            {detail}
          </p>
          {progress &&
            (progress.continuous ? (
              <div className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-surface-2" aria-hidden="true">
                <div className="h-full rounded-full bg-accent" style={{ width: `${(progress.done / progress.target) * 100}%` }} />
              </div>
            ) : (
              <div className="mt-1.5 flex gap-1" aria-hidden="true">
                {Array.from({ length: progress.target }, (_, i) => (
                  <span key={i} className={`h-1.5 flex-1 rounded-full ${i < progress.done ? "bg-accent" : "bg-surface-2"}`} />
                ))}
              </div>
            ))}
          {entry?.note && !noteOpen && <p className="mt-1 text-sm italic text-muted">“{entry.note}”</p>}
        </div>
        {!disabled && (
          <div className="relative">
            <button
              type="button"
              className="btn-ghost size-9 px-0"
              aria-label={`More actions for ${habit.title}`}
              aria-expanded={menuOpen}
              onClick={() => setMenuOpen((o) => !o)}
            >
              <span aria-hidden="true">⋯</span>
            </button>
            {menuOpen && (
              <div role="menu" className="card absolute right-0 z-10 mt-1 w-44 p-1 shadow-lg" onKeyDown={(e) => e.key === "Escape" && setMenuOpen(false)}>
                {entry?.status !== "Skipped" && (
                  <MenuItem onClick={() => { setMenuOpen(false); run(setEntry.mutateAsync({ habitId: habit.id, date, status: "Skipped", note: entry?.note })); }}>
                    Rest day (skip)
                  </MenuItem>
                )}
                {entry && (
                  <MenuItem onClick={() => { setMenuOpen(false); run(clearEntry.mutateAsync({ habitId: habit.id, date })); }}>
                    Undo
                  </MenuItem>
                )}
                <MenuItem onClick={() => { setMenuOpen(false); setNote(entry?.note ?? ""); setNoteOpen(true); }}>
                  {entry?.note ? "Edit note" : "Add note"}
                </MenuItem>
                {canFocus && (
                  <Link href={`/focus?habit=${habit.id}`} role="menuitem" className="block w-full rounded-lg px-3 py-2 text-left text-sm hover:bg-surface-2">
                    Start session
                  </Link>
                )}
              </div>
            )}
          </div>
        )}
      </div>

      {noteOpen && (
        <form
          className="mt-3 flex gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            setNoteOpen(false);
            run(setEntry.mutateAsync({ habitId: habit.id, date, status: entry?.status ?? "Done", note: note.trim() || null }));
          }}
        >
          <label htmlFor={`note-${habit.id}`} className="sr-only">Note for {habit.title}</label>
          <input id={`note-${habit.id}`} className="input" value={note} onChange={(e) => setNote(e.target.value)} placeholder="How did it go?" maxLength={1000} autoFocus />
          <button type="submit" className="btn-primary">Save</button>
          <button type="button" className="btn-ghost" onClick={() => setNoteOpen(false)}>Cancel</button>
        </form>
      )}
    </li>
  );
}

function MenuItem({ onClick, children }: { onClick: () => void; children: React.ReactNode }) {
  return (
    <button type="button" role="menuitem" onClick={onClick} className="block w-full rounded-lg px-3 py-2 text-left text-sm hover:bg-surface-2">
      {children}
    </button>
  );
}

function TaskRow({ task, today, showDate, onError }: { task: Task; today: IsoDate; showDate?: boolean; onError: (msg: string | null) => void }) {
  const save = useSaveTask();
  const del = useDeleteTask();
  const move = useMoveTaskToToday();
  const done = task.status === "Done";
  const busy = save.isPending || del.isPending || move.isPending;

  const run = (p: Promise<unknown>) => {
    onError(null);
    p.catch((e) => onError(errorMessage(e)));
  };

  return (
    <li className="flex items-center gap-3 p-3">
      <CheckButton
        checked={done}
        disabled={busy}
        label={`${done ? "Reopen" : "Complete"} ${task.title}`}
        onClick={() => run(save.mutateAsync({ id: task.id, input: taskInput(task, { status: done ? "Open" : "Done" }) }))}
      />
      <div className="min-w-0 flex-1">
        <p className={`font-medium ${done ? "text-muted line-through" : ""}`}>{task.title}</p>
        <p className="text-sm text-muted">
          {showDate && task.localDate && <span>From {relativeDay(task.localDate, today)}</span>}
          {showDate && task.localDate && task.estimatedMinutes ? " · " : ""}
          {task.estimatedMinutes ? `~${task.estimatedMinutes} min` : ""}
        </p>
      </div>
      {showDate ? (
        <button type="button" className="btn-outline" disabled={busy} onClick={() => run(move.mutateAsync(task.id))}>
          Move to today
        </button>
      ) : (
        <button type="button" className="btn-ghost size-9 px-0 text-muted" disabled={busy} aria-label={`Delete ${task.title}`} onClick={() => run(del.mutateAsync(task.id))}>
          <span aria-hidden="true">×</span>
        </button>
      )}
    </li>
  );
}

function AddTask({ date, onError }: { date: IsoDate; onError: (msg: string | null) => void }) {
  const save = useSaveTask();
  const [title, setTitle] = useState("");
  const [minutes, setMinutes] = useState("");

  return (
    <form
      className="flex flex-wrap gap-2"
      onSubmit={(e) => {
        e.preventDefault();
        if (!title.trim()) return;
        onError(null);
        save
          .mutateAsync({
            input: { title: title.trim(), localDate: date, areaId: null, estimatedMinutes: minutes ? Number(minutes) : null, status: "Open", note: null, sortOrder: 0 },
          })
          .then(() => { setTitle(""); setMinutes(""); })
          .catch((err) => onError(errorMessage(err)));
      }}
    >
      <label htmlFor="new-task" className="sr-only">New task</label>
      <input id="new-task" className="input min-w-40 flex-1" placeholder="Add a task for this day" value={title} onChange={(e) => setTitle(e.target.value)} maxLength={300} />
      <label htmlFor="new-task-min" className="sr-only">Estimated minutes</label>
      <input id="new-task-min" className="input w-24" type="number" min={1} max={1440} placeholder="min" value={minutes} onChange={(e) => setMinutes(e.target.value)} />
      <button type="submit" className="btn-primary" disabled={save.isPending || !title.trim()}>
        Add
      </button>
    </form>
  );
}
